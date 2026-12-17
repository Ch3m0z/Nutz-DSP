using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Nutz
{
    public partial class MainForm : Form
    {
        const string AppName = "Nutʒ DSP";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly string AppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NutzDSP");
        static readonly string PresetDir = Path.Combine(AppDataDir, "Presets");
        static readonly string UiFile = Path.Combine(AppDataDir, "ui.ini");
        static readonly string VizFile = Path.Combine(AppDataDir, "viz.ini");

        readonly DspParams P = new DspParams();
        SharedState shared;
        bool loading;

        NeonButton btnActivate, btnBypass, btnSave, btnLoad, btnReset, btnAlign, btnEqOn;
        NeonButton btnFlatLow, btnFlatMid, btnFlatHigh;   // BAJOS PLANOS / VOZ PLANA / AGUDOS PLANOS
        NeonButton[] btnBands;
        NeonButton btnEqCfg;             // ⚙ del ecualizador: ganancia máxima
        EqGainForm eqGainForm;
        static readonly int[] BandChoices = { 8, 16, 32 };
        NeonButton btnAntiClip, btnLimiter, btnLimSettings;
        Label lblGr;
        CpuMeter lblCpu;                 // barra de carga de CPU (debajo de IN/OUT)
        int cpuLate0 = -1, cpuShownTick;
        float cpuAvgAcc, cpuMaxAcc; int cpuAccN;
        Led ledClip;                     // foquito "!" de clipping junto a AJUSTAR SIN CLIPPING
        int clipUntil;
        Color clipColor = Theme.Red;
        SpectrumView spectrum;           // visualizador de 32 bandas
        VizForm vizForm;
        NeonButton btnCurves, btnViz, btnVizCfg;
        Timer vizTimer;
        readonly float[] vizBuf = new float[32];
        int vizLastTick, vizLastBeat;
        bool vizMode;
        LimiterForm limForm;
        TopForm voiceTopForm;
        NeonButton btnVoiceTop, btnGenCfg;
        VSlider vVHpS;
        BandUi subUi, gravesUi;          // CONTROL DE SUBGRAVES y CONTROL DE GRAVES
        Form genForm;                    // ventana ⚙ del generador
        Section secGenCfg;
        ResponseGraph graph;
        Section secGraph;
        readonly float[] peakHistory = new float[250];   // ~10 s de picos antes del master (cada 40 ms)
        int peakPos;
        string flashMsg;
        int flashUntil;
        NeonButton[] modeButtons;
        Label lblStatus, lblHint;
        LevelMeter meterIn, meterOut;
        Section secGen, secVoice, secMaster, secEq;
        Knob kVHpF, kMaster, kGrain, kDetect, kStab, kAtt, kRel;
        VSlider sFine;
        // matriz 2×2 de modos: ORIGINAL, DIVISOR / SINTE, PITCH
        static readonly int[] ButtonModes = { DspParams.ModeOriginal, DspParams.ModeDivider, DspParams.ModeSynth, DspParams.ModePitch };
        readonly EqSlider[] eq = new EqSlider[DspProcessor.Bands];
        readonly Dictionary<Section, ColorSwatch> swatches = new Dictionary<Section, ColorSwatch>();
        readonly Dictionary<string, Color> uiColors = new Dictionary<string, Color>();
        readonly ToolTip tips = new ToolTip { InitialDelay = 900, AutoPopDelay = 6000 };
        Timer meterTimer, statusTimer;
        int lastBeat, lastBeatTick;
        bool everBeat;

        public MainForm()
        {
            Text = AppName;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = Theme.Font(13, false);
            DoubleBuffered = true;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimumSize = new Size(1040, 680);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1200, 730);
            Icon = Logo.MakeIcon(64);

            BuildTopBar();
            BuildGenerator();
            BuildSections();
            BuildEq();
            LoadUiColors();

            try { shared = SharedState.Open(true); }
            catch (Exception ex)
            {
                MessageBox.Show(L.T("No se pudo abrir") + " " + SharedState.FilePath + ":\n" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            LoadFromShared();
            LoadVizSettings();

            // Si el plugin instalado es de una versión anterior, actualizarlo en silencio.
            try { if (Eapo.Active && Eapo.NeedsUpdate()) Eapo.Activate(); } catch (Exception) { }

            meterTimer = new Timer { Interval = 40 };
            meterTimer.Tick += (s, e) => UpdateMeters();
            meterTimer.Start();
            statusTimer = new Timer { Interval = 400 };
            statusTimer.Tick += (s, e) => UpdateStatus();
            statusTimer.Start();
            UpdateStatus();
            DoLayout();
            InitAppearance();
            UpdateTopBarColors();
            InitKeyNav();
        }

        // ------------------------------------------------------------------ construcción

        void BuildTopBar()
        {
            lblStatus = new Label { AutoSize = false, AutoEllipsis = true, ForeColor = Theme.Text, BackColor = Color.Transparent, Font = Theme.Font(14, true), TextAlign = ContentAlignment.BottomLeft };
            lblHint = new Label { AutoSize = false, ForeColor = Theme.Dim, BackColor = Color.Transparent, Font = Theme.Font(12, false), TextAlign = ContentAlignment.TopLeft };
            Controls.Add(lblStatus);
            Controls.Add(lblHint);

            btnActivate = new NeonButton { Text = "ACTIVAR EN WINDOWS", Accent = Theme.Green, FontPx = 14 };
            btnActivate.Click += (s, e) => ToggleIntegration();
            Controls.Add(btnActivate);

            btnBypass = new NeonButton { Text = "BYPASS", Accent = Theme.Amber, Toggle = true, FontPx = 14 };
            btnBypass.Click += (s, e) => ParamsChanged();
            Controls.Add(btnBypass);

            btnSave = new NeonButton { Text = "Guardar preset", Accent = Theme.Lime, FontPx = 11.5f };
            btnSave.Click += (s, e) => SavePreset();
            btnLoad = new NeonButton { Text = "Cargar preset", Accent = Theme.Lime, FontPx = 11.5f };
            btnLoad.Click += (s, e) => LoadPreset();
            btnReset = new NeonButton { Text = "Valores de fábrica", Accent = Theme.Dim, FontPx = 11.5f };
            btnReset.Click += (s, e) =>
            {
                if (MessageBox.Show(this, L.T("¿Restablecer todos los controles de sonido?"), AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    ApplyParams(new DspParams());
            };
            Controls.AddRange(new Control[] { btnSave, btnLoad, btnReset });

            meterIn = new LevelMeter { Label = "IN" };
            meterOut = new LevelMeter { Label = "OUT" };
            lblCpu = new CpuMeter();
            L.Tip(tips, lblCpu, () => L.T("Carga del DSP: parte del tiempo de cada bloque de audio que usa Nutʒ (media · pico).\n") +
                L.T("Si se acerca al 100 % el audio puede cortarse. 'tarde' = bloques que no llegaron a tiempo."));
            Controls.Add(lblCpu);
            Controls.Add(meterIn);
            Controls.Add(meterOut);
            BuildAppearanceButtons();
        }

        Section AddSection(string key, string title, Color accent)
        {
            var sec = new Section { Title = title, Accent = accent, Name = key };
            Controls.Add(sec);
            var sw = new ColorSwatch { Color = accent };
            sw.ColorChanged += (s, e) => SetSectionColor(sec, sw.Color, true);
            L.Tip(tips, sw, () => L.T("Color de esta sección"));
            sec.Controls.Add(sw);
            swatches[sec] = sw;
            return sec;
        }

        Knob AddKnob(Control parent, string id, string title, float min, float max, float step, float def, Func<float, string> fmt, string tip)
        {
            var sec = (Section)parent;
            var k = new Knob { Name = id, Title = title, Min = min, Max = max, Step = step, Default = def, Accent = sec.Accent, Format = fmt };
            k.Value = def;
            k.ValueChanged += (s, e) => ParamsChanged();
            k.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) PickKnobColor(k); };
            L.Tip(tips, k, () => L.T(tip) + L.T("\nArrastra (Shift = fino) · rueda · clic en el número = escribir · doble clic = por defecto · clic derecho = color"));
            parent.Controls.Add(k);
            return k;
        }

        static string Hz(float v) { return v.ToString("0") + " Hz"; }
        static string Slope(float v) { return "-" + v.ToString("0") + " dB/oct"; }
        static string Db(float v) { return (v > 0 ? "+" : "") + v.ToString("0.0") + " dB"; }
        static string Ms(float v) { return v.ToString("0") + " ms"; }

        void BuildGenerator()
        {
            secGen = AddSection("gen", "GENERADOR DE SUBGRAVES", Theme.Lime);

            string[] names = { "ORIGINAL", "DIVISOR", "SINTE", "PITCH" };
            string[] modeTips =
            {
                "Original: sin generador. La señal original va directa a CONTROL DE GRAVES\n(se activa CONTROL DE GRAVES y se desactiva CONTROL DE SUBGRAVES).",
                "Divisor de octava estilo analógico: muy estable, sonido más 'sintético'.",
                "Sintetizador: detecta la nota del bajo y genera una senoidal pura. El sub más limpio y profundo.",
                "Pitch shift: baja una octava todo el contenido de graves (lo más natural, conserva el timbre)."
            };
            modeButtons = new NeonButton[4];
            for (int i = 0; i < 4; i++)
            {
                int mode = ButtonModes[i];
                var b = new NeonButton { Text = names[i], Accent = secGen.Accent, FontPx = 13 };
                b.Click += (s, e) => SetMode(mode);
                string mt = modeTips[i];
                L.Tip(tips, b, () => L.T(mt));
                secGen.Controls.Add(b);
                modeButtons[i] = b;
            }

            sFine = new VSlider
            {
                Name = "fine", Title = "AFINACIÓN", Min = -1, Max = 1, Step = 0.01f, WheelStep = 0.05f, Default = 0, Accent = secGen.Accent,
                Format = v => (-12 + v).ToString("0.00") + " st",
                // se escribe en semitonos: "-12.5" (absoluto) o "-0.5" (ajuste fino)
                Parse = t => { var x = ValueEntry.Parse(t, -1); if (!x.HasValue) return null; return Math.Abs(x.Value) > 2 ? x.Value + 12 : x.Value; }
            };
            sFine.Value = 0;
            sFine.ValueChanged += (s, e) => ParamsChanged();
            sFine.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) PickKnobColor(sFine); };
            L.Tip(tips, sFine, () => L.T("Afinación del sub: -12 semitonos ±1 (PITCH y SINTE).\nArrastra · rueda · clic en el número = escribir · doble clic = -12 exacto."));
            secGen.Controls.Add(sFine);

            kDetect = AddKnob(secGen, "detect", "DETECCIÓN", 80, 400, 5, 250, Hz,
                "Límite superior de los graves que se analizan para generar el sub.");

            btnGenCfg = new NeonButton { Text = "⚙", Accent = secGen.Accent, FontPx = 15 };
            btnGenCfg.Click += (s, e) => ShowPopup(genForm);
            L.Tip(tips, btnGenCfg, () => L.T("Configuración del generador: grano, estabilizador, ataque, liberación y alinear fase"));
            secGen.Controls.Add(btnGenCfg);

            // ventana emergente con el resto de controles del generador
            genForm = new Form
            {
                BackColor = Theme.Back, ForeColor = Theme.Text,
                FormBorderStyle = FormBorderStyle.FixedToolWindow, StartPosition = FormStartPosition.CenterParent,
                ShowInTaskbar = false, ClientSize = new Size(600, 250)
            };
            L.Bind(genForm, "Generador de subgraves — configuración");
            genForm.FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; genForm.Hide(); } };
            secGenCfg = new Section { Title = "GENERADOR · CONFIGURACIÓN", Accent = secGen.Accent, Name = "gencfg", Bounds = new Rectangle(10, 10, 580, 230) };
            genForm.Controls.Add(secGenCfg);

            btnAlign = new NeonButton { Text = "ALINEAR FASE", Accent = secGen.Accent, Toggle = true, Checked = true, FontPx = 12 };
            btnAlign.Click += (s, e) => ParamsChanged();
            L.Tip(tips, btnAlign, () => L.T("Solo PITCH: alinea la onda de cada grano con el anterior para que no se cancelen (elimina el vaivén)."));
            secGenCfg.Controls.Add(btnAlign);
            btnAlign.SetBounds(580 - 160, 4, 150, 30);

            kGrain = AddKnob(secGenCfg, "grain", "GRANO", 20, 150, 1, 70, Ms,
                "Solo PITCH: duración de cada grano. Más largo = más suave en notas graves; más corto = sigue mejor los golpes.");
            kStab = AddKnob(secGenCfg, "stab", "ESTABILIZADOR", 0, 100, 1, 50, v => v.ToString("0") + " %",
                "Mantiene el nivel del sub igual al del bajo original y rellena caídas de volumen.");
            kAtt = AddKnob(secGenCfg, "attack", "ATAQUE", 1, 100, 1, 10, Ms,
                "DIVISOR y SINTE: rapidez con que el sub sigue la entrada de cada golpe.");
            kRel = AddKnob(secGenCfg, "release", "LIBERACIÓN", 20, 1000, 5, 150, Ms,
                "DIVISOR y SINTE: cuánto tarda el sub en desvanecerse tras cada golpe.");
            Knob[] gk = { kGrain, kStab, kAtt, kRel };
            for (int i = 0; i < gk.Length; i++) gk[i].SetBounds(14 + i * 140, 44, 130, 176);
        }

        void BuildSections()
        {
            subUi = new BandUi(this, "bass", "", "CONTROL DE SUBGRAVES", Theme.Green, "del sub");
            gravesUi = new BandUi(this, "graves", "g.", "CONTROL DE GRAVES", Theme.Amber, "de los graves");

            secVoice = AddSection("voice", "VOCES  ·  ORIGINAL", Theme.Aqua);
            kVHpF = AddKnob(secVoice, "vhpf", "PASA ALTOS", 0, 100, 1, 40, v => v < 1 ? "OFF" : Hz(v), "Pasa altos de la señal original (0 = apagado).");
            kVHpF.Reverse = true;
            vVHpS = AddVSlider(secVoice, "vhps", "PENDIENTE", "Pendiente del pasa altos de voces.", 12);
            voiceTopForm = new TopForm("Voces — configuración", "VOCES · CONFIGURACIÓN", DspParams.VoiceMaxMin, DspParams.VoiceMaxMax, 100,
                "Frecuencia más alta a la que puede llegar el pasa altos de voces.\nLa perilla PASA ALTOS trabaja de 0 hasta este tope.", secVoice.Accent);
            voiceTopForm.Changed += (s, e) => { ApplyVoiceRanges(); ParamsChanged(); };
            btnVoiceTop = new NeonButton { Text = "⚙", Accent = secVoice.Accent, FontPx = 15 };
            btnVoiceTop.Click += (s, e) => ShowPopup(voiceTopForm);
            L.Tip(tips, btnVoiceTop, () => L.T("Configuración: frecuencia tope y pendiente máxima"));
            secVoice.Controls.Add(btnVoiceTop);

            secMaster = AddSection("master", "MASTER", Theme.Lime);
            kMaster = AddKnob(secMaster, "master", "VOLUMEN", -30, 6, 0.5f, 0, Db, "Volumen general.");
            btnAntiClip = new NeonButton { Text = "AJUSTAR SIN CLIPPING", Accent = secMaster.Accent, FontPx = 12 };
            btnAntiClip.Click += (s, e) => AutoMaster();
            L.Tip(tips, btnAntiClip, () => L.T("Ajusta el VOLUMEN al máximo posible sin que los picos (sobre todo del bajo)\nsuperen 0 dBFS, según lo que ha sonado en los últimos 10 segundos."));
            btnLimiter = new NeonButton { Text = "LIMITADOR", Accent = secMaster.Accent, Toggle = true, Checked = true, FontPx = 12 };
            btnLimiter.Click += (s, e) => ParamsChanged();
            L.Tip(tips, btnLimiter, () => L.T("Encendido: limitador limpio, evita la distorsión.\nApagado: saturador a toda potencia (distorsiona como un amplificador forzado)."));
            btnLimSettings = new NeonButton { Text = "⚙", Accent = secMaster.Accent, FontPx = 15 };
            btnLimSettings.Click += (s, e) => ShowPopup(limForm);
            L.Tip(tips, btnLimSettings, () => L.T("Ajustes del limitador"));
            ledClip = new Led { Label = "!" };
            L.Tip(tips, ledClip, () => L.T("Clipping: se enciende cuando la señal pasa del límite.\n") +
                L.T("Rojo = hay distorsión (limitador apagado: el saturador está recortando).\n") +
                L.T("Ámbar = la señal pasa de 0 dBFS pero el limitador encendido la contiene (sin distorsión).\n") +
                L.T("Usa AJUSTAR SIN CLIPPING para corregirlo."));
            secMaster.Controls.Add(ledClip);
            lblGr = new Label { AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Dim, Font = Theme.Font(11.5f, true), TextAlign = ContentAlignment.MiddleLeft };
            secMaster.Controls.AddRange(new Control[] { btnAntiClip, btnLimiter, btnLimSettings, lblGr });

            limForm = new LimiterForm(secMaster.Accent);
            limForm.Changed += (s, e) => ParamsChanged();
        }
        void UpdateEqUi() { foreach (var q in eq) q.Enabled = btnEqOn.Checked; btnFlatLow.Enabled = btnFlatMid.Enabled = btnFlatHigh.Enabled = btnEqOn.Checked; }

        void ShowPopup(Form f) { if (!f.Visible) f.Show(this); f.Activate(); }

        /// <summary>Ajusta el rango de voces a su frecuencia tope y pendiente máxima.</summary>
        void ApplyVoiceRanges()
        {
            float vt = voiceTopForm.Freq.Value, vs = voiceTopForm.Slope.Value;
            float vh = kVHpF.Value;
            kVHpF.Max = vt; kVHpF.Value = Math.Min(vh, vt); kVHpF.Invalidate();
            { float x = vVHpS.Value; vVHpS.Max = vs; vVHpS.Value = Math.Min(x, vs); vVHpS.Invalidate(); }
            L.Tip(tips, kVHpF, () => L.T("Pasa altos de la señal original (0–") + vt.ToString("0") + L.T(" Hz, 0 = apagado)."));
        }

        VSlider AddVSlider(Section sec, string id, string title, string tip, float def = 24)
        {
            var v = new VSlider { Name = id, Title = title, Min = 6, Max = 36, Step = 6, Default = def, Accent = sec.Accent, Format = x => "-" + x.ToString("0") + " dB" };
            v.Value = def;
            v.ValueChanged += (s, e) => ParamsChanged();
            v.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) PickKnobColor(v); };
            L.Tip(tips, v, () => L.T(tip) + L.T("\nArrastra · rueda · clic en el número = escribir · doble clic = por defecto · clic derecho = color\n(pendiente máxima ajustable en ⚙)"));
            sec.Controls.Add(v);
            return v;
        }

        void BuildEq()
        {
            secGraph = AddSection("graph", "RESPUESTA", Theme.Lime);
            graph = new ResponseGraph { Params = P };
            secGraph.Controls.Add(graph);
            spectrum = new SpectrumView { Accent = secGraph.Accent, Visible = false };
            secGraph.Controls.Add(spectrum);
            btnCurves = new NeonButton { Text = "CURVAS", Accent = secGraph.Accent, Toggle = true, Checked = true, FontPx = 11.5f };
            btnViz = new NeonButton { Text = "VISUALIZADOR", Accent = secGraph.Accent, Toggle = true, FontPx = 11.5f };
            btnCurves.Click += (s, e) => SetVizMode(false);
            btnViz.Click += (s, e) => SetVizMode(true);
            L.Tip(tips, btnCurves, () => L.T("Curvas de respuesta: bajos, voces, EQ y resultado."));
            L.Tip(tips, btnViz, () => L.T("Visualizador de 32 bandas de la música que está sonando, en tiempo real."));
            btnVizCfg = new NeonButton { Text = "⚙", Accent = secGraph.Accent, FontPx = 15, Visible = false };
            btnVizCfg.Click += (s, e) => ShowPopup(vizForm);
            L.Tip(tips, btnVizCfg, () => L.T("Movimiento de las barras: subida, caída, rango, ganancia y picos"));
            secGraph.Controls.AddRange(new Control[] { btnCurves, btnViz, btnVizCfg });
            vizForm = new VizForm(secGraph.Accent);
            vizForm.Changed += (s, e) => { ApplyVizSettings(); SaveVizSettings(); };
            vizTimer = new Timer { Interval = 16 };
            vizTimer.Tick += (s, e) => UpdateSpectrum();

            secEq = AddSection("eq", "ECUALIZADOR  ·  32 BANDAS", Theme.Green);
            for (int i = 0; i < eq.Length; i++)
            {
                eq[i] = new EqSlider { Accent = secEq.Accent };
                int idx = i;
                eq[i].ValueChanged += (s, e) => EqMoved(idx);
                secEq.Controls.Add(eq[i]);
            }
            Func<string, double, double, string, NeonButton> flat = (text, lo, hi, tip) =>
            {
                var b = new NeonButton { Text = text, Accent = secEq.Accent, FontPx = 11 };
                b.Click += (s, e) => FlatRange(lo, hi);
                L.Tip(tips, b, () => L.T(tip));
                secEq.Controls.Add(b);
                return b;
            };
            btnFlatLow = flat("BAJOS PLANOS", 0, 200, "Pone a 0 dB todas las bandas por debajo de 200 Hz.");
            btnFlatMid = flat("VOZ PLANA", 200, 2000, "Pone a 0 dB todas las bandas entre 200 Hz y 2 kHz.");
            btnFlatHigh = flat("AGUDOS PLANOS", 2000, 1e9, "Pone a 0 dB todas las bandas por encima de 2 kHz.");
            btnEqOn = new NeonButton { Text = "ON", Accent = secEq.Accent, Toggle = true, Checked = true, FontPx = 12 };
            btnEqOn.Click += (s, e) => { btnEqOn.Text = btnEqOn.Checked ? "ON" : "OFF"; UpdateEqUi(); ParamsChanged(); };
            L.Tip(tips, btnEqOn, () => L.T("Enciende o apaga el ecualizador de 32 bandas\n(los valores de las bandas se conservan)."));
            secEq.Controls.Add(btnEqOn);
            btnEqCfg = new NeonButton { Text = "⚙", Accent = secEq.Accent, FontPx = 15 };
            btnEqCfg.Click += (s, e) => ShowPopup(eqGainForm);
            L.Tip(tips, btnEqCfg, () => L.T("Configuración del EQ: número de bandas, ganancia máxima, tipo de refuerzo y deslizadores"));
            secEq.Controls.Add(btnEqCfg);
            eqGainForm = new EqGainForm(secEq.Accent);
            btnBands = eqGainForm.BandBtns;   // 8 / 16 / 32 están en la ventana de configuración
            for (int i = 0; i < btnBands.Length; i++)
            {
                int n = BandChoices[i];
                btnBands[i].Click += (s, e) => SetEqBands(n);
            }
            eqGainForm.Changed += (s, e) => { ApplyEqRange(); ParamsChanged(); };
            L.Tip(tips, btnEqCfg, () => L.T("Configuración del EQ: ganancia máxima, tipo de refuerzo y comportamiento de los deslizadores"));
            UpdateEqBandsUi();
        }

        // posiciones exactas (sin redondear) para que el arrastre LIGADO de los vecinos sea suave
        readonly float[] eqExact = new float[DspProcessor.Bands];
        bool eqLinking;

        /// <summary>
        /// Un deslizador del EQ cambió. En modo LIGADOS, sus vecinos inmediatos se mueven la mitad
        /// del mismo desplazamiento (solo cuando lo mueve el usuario, no al cargar presets).
        /// </summary>
        void EqMoved(int idx)
        {
            if (loading || eqLinking || !eqGainForm.Linked)
            {
                eqExact[idx] = eq[idx].Value;
                if (!loading && !eqLinking) ParamsChanged();
                return;
            }
            float delta = eq[idx].Value - eqExact[idx];
            eqExact[idx] = eq[idx].Value;
            eqLinking = true;
            int n = EqCount;
            float lim = eqGainForm.MaxGain.Value;
            foreach (int j in new[] { idx - 1, idx + 1 })
            {
                if (j < 0 || j >= n) continue;
                eqExact[j] = Math.Max(-lim, Math.Min(lim, eqExact[j] + delta * 0.5f));
                eq[j].Value = eqExact[j];
            }
            eqLinking = false;
            ParamsChanged();
        }

        /// <summary>Aplica la ganancia máxima (±dB) a todos los deslizadores del EQ.</summary>
        void ApplyEqRange()
        {
            bool was = loading;
            loading = true;
            float m = eqGainForm.MaxGain.Value;
            foreach (var q in eq) q.SetRange(m);
            loading = was;
        }

        // ------------------------------------------------------------------ visualizador

        void SetVizMode(bool on)
        {
            vizMode = on;
            spectrum.Visible = on;
            graph.Visible = !on;
            btnCurves.Checked = !on; btnViz.Checked = on;
            btnCurves.Invalidate(); btnViz.Invalidate();
            btnVizCfg.Visible = on;
            vizLastTick = Environment.TickCount;
            vizTimer.Enabled = on;
            ParamsChanged();          // avisa al plugin para que calcule (o deje de calcular) el espectro
            SaveVizSettings();
        }

        void UpdateSpectrum()
        {
            int now = Environment.TickCount;
            double dt = Math.Max(1, Math.Min(100, now - vizLastTick));
            vizLastTick = now;
            bool live = shared != null && now - lastBeatTick < 1500;
            if (live)
            {
                int beat = shared.Heartbeat;
                if (beat == vizLastBeat) return;        // aún no hay bloque nuevo: mantener
                vizLastBeat = beat;
                shared.TakeSpectrum(vizBuf);
            }
            else Array.Clear(vizBuf, 0, vizBuf.Length);
            spectrum.Push(vizBuf, dt);
        }

        void ApplyVizSettings()
        {
            spectrum.RiseMs = vizForm.Rise.Value;
            spectrum.FallDbPerSec = vizForm.Fall.Value;
            spectrum.RangeDb = vizForm.Range.Value;
            spectrum.GainDb = vizForm.Gain.Value;
            spectrum.Peaks = vizForm.PeaksBtn.Checked;
            if (spectrum.BandCount != vizForm.Bands) spectrum.BandCount = vizForm.Bands;
            spectrum.Invalidate();
        }

        void SaveVizSettings()
        {
            try
            {
                Directory.CreateDirectory(AppDataDir);
                File.WriteAllLines(VizFile, new[]
                {
                    "mode=" + (vizMode ? 1 : 0), "rise=" + vizForm.Rise.Value.ToString(Inv), "fall=" + vizForm.Fall.Value.ToString(Inv),
                    "range=" + vizForm.Range.Value.ToString(Inv), "gain=" + vizForm.Gain.Value.ToString(Inv), "peaks=" + (vizForm.PeaksBtn.Checked ? 1 : 0), "bands=" + vizForm.Bands
                });
            }
            catch (Exception) { }
        }

        void LoadVizSettings()
        {
            bool mode = false;
            try
            {
                if (File.Exists(VizFile))
                    foreach (var line in File.ReadAllLines(VizFile))
                    {
                        int i = line.IndexOf('=');
                        float v;
                        if (i <= 0 || !float.TryParse(line.Substring(i + 1), NumberStyles.Float, Inv, out v)) continue;
                        switch (line.Substring(0, i))
                        {
                            case "mode": mode = v != 0; break;
                            case "rise": vizForm.Rise.Value = v; break;
                            case "fall": vizForm.Fall.Value = v; break;
                            case "range": vizForm.Range.Value = v; break;
                            case "gain": vizForm.Gain.Value = v; break;
                            case "peaks": vizForm.PeaksBtn.Checked = v != 0; break;
                            case "bands": vizForm.Bands = (int)v; break;
                        }
                    }
            }
            catch (Exception) { }
            ApplyVizSettings();
            SetVizMode(mode);
        }

        /// <summary>Pone a 0 dB las bandas cuya frecuencia está en [lo, hi) Hz (BAJOS / VOZ / AGUDOS PLANOS).</summary>
        void FlatRange(double lo, double hi)
        {
            int n = EqCount;
            double[] f = DspProcessor.Freqs(n);
            loading = true;
            for (int i = 0; i < n; i++)
                if (f[i] >= lo && f[i] < hi) eq[i].Value = 0;
            loading = false;
            ParamsChanged();
        }

        int EqCount { get { return DspProcessor.NormBands(P.EqBands); } }

        /// <summary>Cambia el número de bandas conservando la forma de la curva (interpolación en frecuencia logarítmica).</summary>
        void SetEqBands(int n)
        {
            n = DspProcessor.NormBands(n);
            int old = EqCount;
            if (n != old)
            {
                double[] fo = DspProcessor.Freqs(old), fn = DspProcessor.Freqs(n);
                var go = new float[old];
                for (int i = 0; i < old; i++) go[i] = eq[i].Value;
                loading = true;
                for (int i = 0; i < eq.Length; i++)
                {
                    float v = 0;
                    if (i < n)
                    {
                        double x = Math.Log(fn[i] / fo[0]) / Math.Log(fo[old - 1] / fo[0]) * (old - 1);
                        int a = Math.Max(0, Math.Min(old - 2, (int)Math.Floor(x)));
                        double t = Math.Max(0, Math.Min(1, x - a));
                        v = (float)(go[a] + (go[a + 1] - go[a]) * t);
                    }
                    eq[i].Value = v;
                }
                loading = false;
                P.EqBands = n;
            }
            UpdateEqBandsUi();
            DoLayout();
            ParamsChanged();
        }

        void UpdateEqBandsUi()
        {
            int n = EqCount;
            double[] f = DspProcessor.Freqs(n);
            for (int i = 0; i < eq.Length; i++)
            {
                eq[i].Visible = i < n;
                if (i < n) eq[i].FreqLabel = f[i] >= 1000 ? (f[i] / 1000).ToString(f[i] >= 9950 ? "0" : "0.#", Inv) + "k" : f[i].ToString("0");
                eq[i].Invalidate();
            }
            for (int i = 0; i < btnBands.Length; i++) { btnBands[i].Checked = BandChoices[i] == n; btnBands[i].Invalidate(); }
            // con poco ancho, título corto para no tapar los botones
            secEq.Title = secEq.Width > 0 && secEq.Width < 560 ? "EQ · " + n : (secEq.Width < 720 ? "EQ  ·  " : "ECUALIZADOR  ·  ") + n + " BANDAS";
            secEq.Invalidate();
            L.Tip(tips, btnEqOn, () => L.T("Enciende o apaga el ecualizador de ") + n + L.T(" bandas\n(los valores de las bandas se conservan)."));
        }

        // ------------------------------------------------------------------ colores

        void SetSectionColor(Section sec, Color c, bool save)
        {
            sec.Accent = c;
            swatches[sec].Color = c;
            var secs = sec == secGen && secGenCfg != null ? new Control[] { sec, secGenCfg } : new Control[] { sec };
            if (sec == secGen && secGenCfg != null) { secGenCfg.Accent = c; secGenCfg.Invalidate(); }
            foreach (Control ctlSec in secs)
            foreach (Control ctl in ctlSec.Controls)
            {
                var k = ctl as Knob; if (k != null) { k.Accent = c; uiColors.Remove("knob." + k.Name); k.Invalidate(); }
                var h = ctl as HSlider; if (h != null) { h.Accent = c; uiColors.Remove("knob." + h.Name); h.Invalidate(); }
                var b = ctl as NeonButton; if (b != null && b != btnReset) { b.Accent = c; b.Invalidate(); }
                var q = ctl as EqSlider; if (q != null) { q.Accent = c; q.Invalidate(); }
                var v = ctl as VSlider; if (v != null) { v.Accent = c; uiColors.Remove("knob." + v.Name); v.Invalidate(); }
            }
            sec.Invalidate();
            if (graph != null)
            {
                if (subUi != null && gravesUi != null && sec == (P.Mode == DspParams.ModeOriginal ? gravesUi.Sec : subUi.Sec)) graph.BassColor = c;
                else if (sec == secVoice) graph.VoiceColor = c;
                else if (sec == secEq) graph.EqColor = c;
                else if (sec == secGraph) graph.TotalColor = c;
                graph.Invalidate();
            }
            if (subUi != null && sec == subUi.Sec) subUi.SetAccent(c);
            if (gravesUi != null && sec == gravesUi.Sec) gravesUi.SetAccent(c);
            if (sec == secVoice && voiceTopForm != null) voiceTopForm.SetAccent(c);
            if (sec == secEq && eqGainForm != null) eqGainForm.SetAccent(c);
            if (sec == secGraph && spectrum != null) { spectrum.Accent = c; spectrum.Invalidate(); if (vizForm != null) vizForm.SetAccent(c); }
            if (sec == secMaster && limForm != null) limForm.SetAccent(c);
            if (sec == secGen && secGenCfg != null) PopupColors.Apply(secGenCfg, c);
            uiColors["section." + sec.Name] = c;
            UpdateTopBarColors();
            if (save) SaveUiColors();
        }

        /// <summary>
        /// Los botones de la barra superior toman los colores del preset (de las secciones):
        /// ACTIVAR = generador, BYPASS = voces, presets = master, valores de fábrica = graves,
        /// TEMAS e IDIOMA = respuesta.
        /// </summary>
        void UpdateTopBarColors()
        {
            if (btnThemes == null || secGen == null || secVoice == null || secMaster == null || secGraph == null || gravesUi == null) return;
            if (Eapo.Installed) btnActivate.Accent = secGen.Accent;
            barTab.Accent = secGraph.Accent; barTab.Invalidate();
            btnBypass.Accent = secVoice.Accent;
            btnSave.Accent = btnLoad.Accent = secMaster.Accent;
            btnReset.Accent = gravesUi.Sec.Accent;
            btnThemes.Accent = btnLang.Accent = secGraph.Accent;
            foreach (var b in new[] { btnActivate, btnBypass, btnSave, btnLoad, btnReset, btnThemes, btnLang }) b.Invalidate();
        }

        void PickKnobColor(Control ctl)
        {
            var k = ctl as Knob;
            var h = ctl as HSlider;
            var v = ctl as VSlider;
            Color cur = k != null ? k.Accent : h != null ? h.Accent : v.Accent, c;
            if (!ColorPicker.Pick(this, cur, out c)) return;
            if (k != null) k.Accent = c; else if (h != null) h.Accent = c; else v.Accent = c;
            ctl.Invalidate();
            uiColors["knob." + ctl.Name] = c;
            SaveUiColors();
        }

        void LoadUiColors()
        {
            try
            {
                if (!File.Exists(UiFile)) return;
                foreach (var line in File.ReadAllLines(UiFile))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string key = line.Substring(0, i).Trim(), val = line.Substring(i + 1).Trim();
                    int rgb;
                    if (!int.TryParse(val.TrimStart('#'), NumberStyles.HexNumber, Inv, out rgb)) continue;
                    var c = Color.FromArgb(255, Color.FromArgb(rgb));
                    if (key.StartsWith("section."))
                    {
                        var sec = swatches.Keys.FirstOrDefault(x => x.Name == key.Substring(8));
                        if (sec != null) SetSectionColor(sec, c, false);
                    }
                }
                // Los colores individuales se aplican después de los de sección
                foreach (var line in File.ReadAllLines(UiFile))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0 || !line.StartsWith("knob.")) continue;
                    int rgb;
                    if (!int.TryParse(line.Substring(i + 1).Trim().TrimStart('#'), NumberStyles.HexNumber, Inv, out rgb)) continue;
                    var c = Color.FromArgb(255, Color.FromArgb(rgb));
                    string id = line.Substring(5, i - 5).Trim();
                    foreach (var sec in swatches.Keys.Concat(new[] { secGenCfg }))
                    {
                        var ctl = sec.Controls[id];
                        var k = ctl as Knob; if (k != null) k.Accent = c;
                        var h = ctl as HSlider; if (h != null) h.Accent = c;
                        var v = ctl as VSlider; if (v != null) v.Accent = c;
                        if (ctl != null) uiColors["knob." + id] = c;
                    }
                }
            }
            catch (Exception) { }
        }

        void SaveUiColors()
        {
            try
            {
                Directory.CreateDirectory(AppDataDir);
                File.WriteAllLines(UiFile, uiColors.Select(kv => kv.Key + "=#" + (kv.Value.ToArgb() & 0xFFFFFF).ToString("X6")).ToArray());
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------------ distribución (escalable)

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (secEq != null) DoLayout();
        }

        void DoLayout()
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            if (W < 100 || H < 100) return;
            const int m = 14, gap = 12;
            // barra superior visible: 92 px + pestaña; oculta: solo la pestaña
            int topH = topHidden ? 18 : 106;
            SuspendLayout();
            barTab.SetBounds(W / 2 - 46, topH - 16, 92, 16);
            barTab.BringToFront();

            // Barra superior
            int right = W - m;
            int meterW = Math.Min(230, W / 6);
            meterIn.SetBounds(right - meterW, 10, meterW, 16);
            meterOut.SetBounds(right - meterW, 32, meterW, 16);
            lblCpu.SetBounds(right - meterW, 58, meterW, 16);
            right -= meterW + gap;
            int pw = 140;
            btnSave.SetBounds(right - pw, 6, pw, 28);
            btnLoad.SetBounds(right - pw, 34, pw, 28);
            btnReset.SetBounds(right - pw, 62, pw, 28);
            right -= pw + 6;
            // ACTIVAR y BYPASS arriba; TEMAS e IDIOMA debajo de ellos
            btnBypass.SetBounds(right - 104, 6, 104, 44);
            btnLang.SetBounds(right - 104, 54, 104, 34);
            right -= 104 + 6;
            btnActivate.SetBounds(right - 214, 6, 214, 44);
            btnThemes.SetBounds(right - 214, 54, 214, 34);
            right -= 214 + gap;
            int logoW = 300;
            lblStatus.SetBounds(m + logoW, 14, Math.Max(50, right - m - logoW), 30);
            lblHint.SetBounds(m + logoW, 46, Math.Max(50, right - m - logoW), 44);

            int avail = H - topH - m;
            int row1H = Clamp((int)(avail * 0.30), 170, 280);
            int row2H = Clamp((int)(avail * 0.35), 190, 320);
            int y = topH;
            int availW = W - 2 * m - 2 * gap;

            // --- Fila 1: generador (izquierda) · voces · master (derecha) ---
            int knobH = row1H - 48;
            int knobW = (int)(knobH * 0.8);
            int sliderW = Math.Max(54, (int)(knobW * 0.62));
            int mbw = 100;   // ancho de los botones de modo
            Func<int, int> genWf = kw => 12 + 2 * mbw + 6 + 22 + sliderW + 16 + kw + 16;
            Func<int, int> voiceWf = kw => Math.Max(kw + sliderW + 48, 250);   // cabe el título "VOCES · ORIGINAL" y su ⚙
            Func<int, int> masterMin = kw => kw + 250;
            while (genWf(knobW) + voiceWf(knobW) + masterMin(knobW) > availW && knobW > 70) knobW -= 4;
            knobH = Math.Min(knobH, (int)(knobW * 1.3));
            int genW = genWf(knobW), voiceW = voiceWf(knobW);
            int spare1 = availW - genW - voiceW - masterMin(knobW);
            genW += spare1 / 4; voiceW += spare1 / 4;
            int masterW = availW - genW - voiceW;
            secGen.SetBounds(m, y, genW, row1H);
            secVoice.SetBounds(m + genW + gap, y, voiceW, row1H);
            secMaster.SetBounds(m + genW + voiceW + 2 * gap, y, masterW, row1H);
            int ky = 40 + (row1H - 40 - knobH) / 2;

            // generador: matriz 2×2 de modos, afinación vertical y DETECCIÓN
            {
                int bh = Math.Min(38, (row1H - 62) / 2);
                int gy = 40 + (row1H - 40 - (2 * bh + 8)) / 2;
                for (int i = 0; i < 4; i++)
                    modeButtons[i].SetBounds(12 + (i % 2) * (mbw + 6), gy + (i / 2) * (bh + 8), mbw, bh);
                float gspace = (genW - (12 + 2 * mbw + 6) - sliderW - knobW - 12) / 3f;
                int sx = 12 + 2 * mbw + 6 + (int)gspace;
                sFine.SetBounds(sx, ky, sliderW, knobH);
                kDetect.SetBounds(sx + sliderW + (int)gspace, ky, knobW, knobH);
                btnGenCfg.SetBounds(genW - 36 - 34, 5, 28, 28);
            }
            // voces: perilla de pasa altos + deslizador de pendiente
            {
                float vspace = (voiceW - 16 - knobW - sliderW) / 3f;
                kVHpF.SetBounds(8 + (int)vspace, ky, knobW, knobH);
                vVHpS.SetBounds(8 + (int)(2 * vspace) + knobW, ky, sliderW, knobH);
                btnVoiceTop.SetBounds(voiceW - 36 - 34, 5, 28, 28);
            }
            // master
            {
                int masterExtra = 210;
                int mk = Math.Min(knobW, masterW - masterExtra - 10);
                kMaster.SetBounds(10, ky, mk, knobH);
                int bx = 10 + mk + 10, bwm = Math.Min(230, masterW - bx - 12), bh = Math.Min(38, (row1H - 64) / 3);
                int by = 42 + (row1H - 50 - 3 * bh - 12) / 2;
                btnAntiClip.SetBounds(bx, by, bwm - bh - 4, bh);
                ledClip.SetBounds(bx + bwm - bh, by, bh, bh);
                btnLimiter.SetBounds(bx, by + bh + 6, bwm - bh - 4, bh);
                btnLimSettings.SetBounds(bx + bwm - bh, by + bh + 6, bh, bh);
                lblGr.SetBounds(bx + 4, by + 2 * (bh + 6), bwm, bh);
            }
            y += row1H + gap;

            // --- Fila 2: CONTROL DE SUBGRAVES (izquierda) y CONTROL DE GRAVES (derecha) ---
            {
                int bandW = (W - 2 * m - gap) / 2;
                int kh2 = row2H - 48, kw2 = (int)(kh2 * 0.8), sw2 = Math.Max(54, (int)(kw2 * 0.62));
                subUi.Sec.SetBounds(m, y, bandW, row2H);
                gravesUi.Sec.SetBounds(m + bandW + gap, y, W - 2 * m - gap - bandW, row2H);
                subUi.Layout(subUi.Sec.Width, row2H, kw2, kh2, sw2);
                gravesUi.Layout(gravesUi.Sec.Width, row2H, kw2, kh2, sw2);
            }
            y += row2H + gap;

            // --- Ecualizador (izquierda) y gráfica (derecha), mitad y mitad ---
            int eqH = H - y - m;
            int halfW = (W - 2 * m - gap) / 2;
            // ecualizador a la izquierda, gráfica a la derecha
            secEq.SetBounds(m, y, halfW, eqH);
            int graphW = W - 2 * m - gap - halfW;
            secGraph.SetBounds(m + halfW + gap, y, graphW, eqH);
            graph.SetBounds(8, 38, graphW - 16, eqH - 44);
            spectrum.Bounds = graph.Bounds;
            btnCurves.SetBounds(130, 5, 86, 28);
            btnViz.SetBounds(220, 5, 128, 28);
            btnVizCfg.SetBounds(graphW - 36 - 34, 5, 28, 28);
            int nEq = EqCount;
            UpdateEqBandsUi();
            float sw = (secEq.Width - 20) / (float)nEq;
            bool every = sw >= 24;
            int ew = (int)Math.Min(Math.Ceiling(sw), 44);   // con pocas bandas, deslizadores no demasiado anchos
            for (int i = 0; i < nEq; i++)
            {
                eq[i].SetBounds(10 + (int)(i * sw + (sw - ew) / 2), 40, ew, eqH - 50);
                eq[i].ShowLabel = every || i % 2 == 0;
            }
            {
                // de derecha a izquierda: AGUDOS PLANOS, VOZ PLANA, BAJOS PLANOS, ON, ⚙
                int x = secEq.Width - 38;
                foreach (var b in new[] { btnFlatHigh, btnFlatMid, btnFlatLow })
                {
                    int w = b == btnFlatHigh ? 112 : b == btnFlatMid ? 84 : 104;
                    x -= w + 4;
                    b.SetBounds(x, 5, w, 28);
                }
                x -= 56; btnEqOn.SetBounds(x, 5, 52, 28);
                x -= 32; btnEqCfg.SetBounds(x, 5, 28, 28);
            }

            foreach (var kv in swatches) kv.Value.SetBounds(kv.Key.Width - 36, 6, 26, 26);

            ResumeLayout();
            Invalidate();
        }

        static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }

        static void PlaceKnobs(Control sec, Knob[] knobs, int kw, int kh, int rowH)
        {
            float slot = (sec.Width - 16) / (float)knobs.Length;
            int y = 40 + (rowH - 40 - kh) / 2;
            for (int i = 0; i < knobs.Length; i++)
                knobs[i].SetBounds(8 + (int)(i * slot + (slot - kw) / 2), y, kw, kh);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            Theme.Prepare(g);
            // logo: emblema (nuez sobre onda senoidal) + "Nutʒ DSP"
            if (topHidden) return;   // barra superior oculta: sin logo
            Logo.DrawEmblem(g, new RectangleF(8, 6, 84, 84));
            var f = Theme.Font(40, true);
            float tx = 96, ty = 4;
            for (int i = 4; i >= 1; i--)
                using (var b = new SolidBrush(Theme.A(Logo.Brown, 16)))
                {
                    g.DrawString(Logo.Name, f, b, tx - i, ty); g.DrawString(Logo.Name, f, b, tx + i, ty);
                    g.DrawString(Logo.Name, f, b, tx, ty - i); g.DrawString(Logo.Name, f, b, tx, ty + i);
                }
            using (var b = new SolidBrush(Logo.Brown)) g.DrawString(Logo.Name, f, b, tx, ty);
            float nameW = g.MeasureString(Logo.Name, f, PointF.Empty, StringFormat.GenericTypographic).Width;
            using (var b = new SolidBrush(Logo.Blue)) g.DrawString("DSP", Theme.Font(40, false), b, tx + nameW + 10, ty);
            using (var b = new SolidBrush(Theme.Dim)) g.DrawString(L.T("restaurador de bajos"), Theme.Font(12.5f, false), b, tx + 3, 60);
        }

        // ------------------------------------------------------------------ parámetros

        void SetMode(int mode)
        {
            P.Mode = mode;
            UpdateModeUi();
            ParamsChanged();
        }

        void UpdateModeUi()
        {
            for (int i = 0; i < modeButtons.Length; i++) { modeButtons[i].Checked = ButtonModes[i] == P.Mode; modeButtons[i].Invalidate(); }
            bool orig = P.Mode == DspParams.ModeOriginal, pitch = P.Mode == DspParams.ModePitch;
            kGrain.Enabled = pitch;
            btnAlign.Enabled = pitch;
            sFine.Enabled = pitch || P.Mode == DspParams.ModeSynth;
            kAtt.Enabled = kRel.Enabled = P.Mode == DspParams.ModeDivider || P.Mode == DspParams.ModeSynth;
            kStab.Enabled = !orig;
            kDetect.Enabled = !orig;
            // ORIGINAL → CONTROL DE GRAVES activo; DIVISOR/SINTE/PITCH → CONTROL DE SUBGRAVES activo
            subUi.SetActive(!orig);
            gravesUi.SetActive(orig);
            subUi.UpdateTitle(P.Sub);
            gravesUi.UpdateTitle(P.Graves);
            graph.BassColor = (orig ? gravesUi : subUi).Sec.Accent;
            graph.Recompute();
        }

        void ParamsChanged()
        {
            if (loading) return;
            subUi.ReadInto(P.Sub);
            gravesUi.ReadInto(P.Graves);
            P.FineSemis = sFine.Value; P.GrainMs = kGrain.Value; P.Align = btnAlign.Checked;
            P.DetectHz = kDetect.Value; P.Stabilizer = kStab.Value; P.AttackMs = kAtt.Value; P.ReleaseMs = kRel.Value;
            P.VoiceHpFreq = kVHpF.Value; P.VoiceHpSlope = vVHpS.Value;
            P.VoiceSlopeMax = voiceTopForm.Slope.Value;
            P.MasterDb = kMaster.Value; P.Bypass = btnBypass.Checked;
            P.LimOn = btnLimiter.Checked;
            P.LimCeilDb = limForm.Ceil.Value; P.LimAttMs = limForm.Attack.Value;
            P.LimRelMs = limForm.Release.Value; P.LimHoldMs = limForm.Hold.Value;
            P.VoiceMaxHz = voiceTopForm.Freq.Value;
            for (int i = 0; i < eq.Length; i++) P.Eq[i] = i < EqCount ? eq[i].Value : 0;
            P.EqOn = btnEqOn.Checked;
            P.EqMaxDb = eqGainForm.MaxGain.Value;
            P.EqWide = eqGainForm.Wide; P.EqLinked = eqGainForm.Linked;
            P.VizOn = vizMode;
            if (shared != null) shared.Write(P); // el plugin lo aplica en el siguiente bloque de audio
            subUi.UpdateTitle(P.Sub);
            gravesUi.UpdateTitle(P.Graves);
            graph.Recompute();
        }

        void ApplyParams(DspParams src)
        {
            loading = true;
            subUi.Apply(src.Sub);
            gravesUi.Apply(src.Graves);
            voiceTopForm.Freq.Value = (float)src.VoiceTop; voiceTopForm.Slope.Value = src.VoiceSlopeMax;
            ApplyVoiceRanges();
            P.Mode = DspParams.ValidMode(src.Mode) ? src.Mode : 0;
            sFine.Value = src.FineSemis; kGrain.Value = src.GrainMs;
            btnAlign.Checked = src.Align; btnAlign.Invalidate();
            kDetect.Value = src.DetectHz; kStab.Value = src.Stabilizer; kAtt.Value = src.AttackMs; kRel.Value = src.ReleaseMs;
            kVHpF.Value = src.VoiceHpFreq; vVHpS.Value = src.VoiceHpSlope;
            kMaster.Value = src.MasterDb;
            btnBypass.Checked = src.Bypass; btnBypass.Invalidate();
            btnLimiter.Checked = src.LimOn; btnLimiter.Invalidate();
            limForm.Ceil.Value = src.LimCeilDb; limForm.Attack.Value = src.LimAttMs;
            limForm.Release.Value = src.LimRelMs; limForm.Hold.Value = src.LimHoldMs;
            eqGainForm.MaxGain.Value = src.EqMaxDb;
            eqGainForm.Wide = src.EqWide; eqGainForm.Linked = src.EqLinked;
            ApplyEqRange();
            P.EqBands = DspProcessor.NormBands(src.EqBands);
            for (int i = 0; i < eq.Length; i++) eq[i].Value = i < P.EqBands ? src.Eq[i] : 0;
            UpdateEqBandsUi();
            DoLayout();
            btnEqOn.Checked = src.EqOn; btnEqOn.Text = src.EqOn ? "ON" : "OFF"; btnEqOn.Invalidate(); UpdateEqUi();
            loading = false;
            UpdateModeUi();
            ParamsChanged();
        }

        void LoadFromShared()
        {
            if (shared == null) { UpdateModeUi(); return; }
            var p = new DspParams();
            shared.Read(p);
            ApplyParams(p);
        }

        // ------------------------------------------------------------------ integración con Windows

        void ToggleIntegration()
        {
            try
            {
                if (!Eapo.Installed)
                {
                    Process.Start("https://sourceforge.net/projects/equalizerapo/");
                    return;
                }
                if (Eapo.Active) Eapo.Deactivate();
                else Eapo.Activate();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            everBeat = false;
            UpdateStatus();
        }

        void UpdateStatus()
        {
            bool installed = Eapo.Installed, active = installed && Eapo.Active;
            int now = Environment.TickCount;
            int beat = shared != null ? shared.Heartbeat : 0;
            if (beat != lastBeat) { lastBeat = beat; lastBeatTick = now; everBeat = true; }
            bool processing = active && everBeat && now - lastBeatTick < 1500;

            string status, hint;
            Color color;
            if (!installed)
            {
                status = L.T("✖  Falta Equalizer APO");
                hint = L.T("Nutʒ DSP se integra en Windows mediante Equalizer APO (gratuito). Instálalo y vuelve a abrir Nutʒ DSP.");
                color = Theme.Red;
                btnActivate.Text = "DESCARGAR EQUALIZER APO";
            }
            else if (!active)
            {
                status = L.T("○  Desactivado");
                hint = L.T("Pulsa ACTIVAR EN WINDOWS y todo el audio del sistema pasará por Nutʒ DSP.");
                color = Theme.Dim;
                btnActivate.Text = "ACTIVAR EN WINDOWS";
            }
            else if (processing)
            {
                status = "●  " + L.T("Procesando") + "  ·  " + shared.SampleRate + " Hz";
                hint = P.Bypass ? L.T("BYPASS activo: estás escuchando el sonido original.") :
                       L.T("Cambios al instante. Puedes cerrar esta ventana: el procesado sigue activo.");
                color = P.Bypass ? Theme.Amber : Theme.Green;
                btnActivate.Text = "DESACTIVAR";
            }
            else
            {
                status = L.T("●  Activo  ·  esperando audio");
                hint = L.T("Reproduce algo. Si no reacciona, revisa el Configurator de Equalizer APO.");
                color = Theme.Lime;
                btnActivate.Text = "DESACTIVAR";
            }
            btnActivate.Checked = active;
            btnActivate.Accent = installed ? (secGen != null ? secGen.Accent : Theme.Green) : Theme.Amber;
            btnActivate.Invalidate();
            if (lblStatus.Text != status) lblStatus.Text = status;
            if (lblStatus.ForeColor != color) lblStatus.ForeColor = color;
            if (flashMsg != null && Environment.TickCount - flashUntil < 0) hint = flashMsg;
            if (lblHint.Text != hint) lblHint.Text = hint;
        }

        void UpdateMeters()
        {
            float ip = 0, op = 0;
            if (shared != null && Environment.TickCount - lastBeatTick < 1500) shared.TakePeaks(out ip, out op);
            meterIn.Push(ip);
            meterOut.Push(op);
            UpdateCpu();

            float pre = 0, mg = 1;
            if (shared != null && Environment.TickCount - lastBeatTick < 1500) shared.TakeMasterStats(out pre, out mg);
            // foquito de clipping: nivel después del master por encima del límite
            //   limitador apagado → el saturador recorta desde 0,8 (-1,9 dBFS): distorsión (rojo)
            //   limitador encendido → pasa de 0 dBFS pero el limitador la contiene (ámbar)
            double post = pre * Math.Pow(10, P.MasterDb / 20);
            if (!P.Bypass && post > (P.LimOn ? 1.0 : 0.8))
            {
                clipUntil = Environment.TickCount + 500;
                clipColor = P.LimOn ? Theme.Amber : Theme.Red;
            }
            ledClip.SetState(Environment.TickCount - clipUntil < 0, clipColor);
            peakHistory[peakPos] = pre;
            peakPos = (peakPos + 1) % peakHistory.Length;
            grDisplay = Math.Min(mg, grDisplay + (1 - grDisplay) * 0.15f);
            string gr;
            Color gc;
            if (!P.LimOn) { gr = L.T("Saturador (limitador apagado)"); gc = Theme.Dim; }
            else
            {
                double db = 20 * Math.Log10(Math.Max(grDisplay, 1e-4));
                gr = L.T("Reducción") + "  " + (db < -0.05 ? db.ToString("0.0") : "0.0") + " dB";
                gc = db < -6 ? Theme.Red : db < -1 ? Theme.Amber : Theme.Dim;
            }
            if (lblGr.Text != gr) lblGr.Text = gr;
            if (lblGr.ForeColor != gc) lblGr.ForeColor = gc;
        }

        float grDisplay = 1;

        /// <summary>Medidor de CPU (debajo de IN/OUT): se actualiza cada medio segundo.</summary>
        int cpuTipTick;
        const string CpuTipA = "Carga del DSP: parte del tiempo de cada bloque de audio que usa Nutʒ.\n",
                     CpuTipB = "Barra = media · marca blanca = pico. Si se acerca al 100 % el audio puede cortarse.";

        void UpdateCpu()
        {
            bool live = shared != null && Environment.TickCount - lastBeatTick < 1500;
            if (live)
            {
                float avg, max; int late;
                shared.TakeCpu(out avg, out max, out late);
                if (cpuLate0 < 0) cpuLate0 = late;
                if (avg > 0) { cpuAvgAcc += avg; cpuAccN++; }
                cpuMaxAcc = Math.Max(cpuMaxAcc, max);
                if (Environment.TickCount - cpuShownTick < 250) return;
                cpuShownTick = Environment.TickCount;
                float a = cpuAccN > 0 ? cpuAvgAcc / cpuAccN : 0;
                int lateNow = late - cpuLate0;
                lblCpu.Set(a, cpuMaxAcc, lateNow > 0);
                string t = "CPU " + (a * 100).ToString("0.0") + " %  ·  " + L.T("pico") + " " + (cpuMaxAcc * 100).ToString("0.0") + " %" + (lateNow > 0 ? "  ·  " + lateNow + " " + L.T("bloques tarde") : "");
                if (Environment.TickCount - cpuTipTick > 1000) { cpuTipTick = Environment.TickCount; L.Tip(tips, lblCpu, () => t + "\n" + L.T(CpuTipA) + L.T(CpuTipB)); }
                cpuAvgAcc = 0; cpuMaxAcc = 0; cpuAccN = 0;
            }
            else lblCpu.Set(-1, 0, false);
        }

        /// <summary>Ajusta el master al máximo sin clipping según los picos de los últimos ~10 s.</summary>
        void AutoMaster()
        {
            float peak = peakHistory.Max();
            if (peak < 1e-4f)
            {
                Flash(L.T("Reproduce música unos segundos y vuelve a pulsar AJUSTAR SIN CLIPPING."), 5000);
                return;
            }
            double peakDb = 20 * Math.Log10(peak);
            double target = Math.Floor((-peakDb - 0.3) * 2) / 2;   // 0,3 dB de margen, pasos de 0,5 dB hacia abajo
            double applied = Math.Max(kMaster.Min, Math.Min(kMaster.Max, target));
            kMaster.Value = (float)applied;
            string msg = L.T("Pico antes del master:") + " " + peakDb.ToString("+0.0;-0.0") + " dBFS  →  " + L.T("VOLUMEN") + " " + applied.ToString("+0.0;-0.0") + " dB";
            if (applied > target + 0.01) msg += "  " + L.T("(al mínimo: baja la GANANCIA del bajo)");
            else if (applied < target - 0.01) msg += "  " + L.T("(al máximo permitido)");
            Flash(msg, 6000);
        }

        void Flash(string msg, int ms)
        {
            flashMsg = msg;
            flashUntil = Environment.TickCount + ms;
            lblHint.Text = msg;
        }

        // ------------------------------------------------------------------ presets

        void SavePreset()
        {
            Directory.CreateDirectory(PresetDir);
            using (var dlg = new SaveFileDialog { Filter = "Preset Nutʒ DSP (*.nzp)|*.nzp", DefaultExt = "nzp", InitialDirectory = PresetDir })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var lines = new List<string> { "# Nutz DSP preset v5" };
                Action<string, float> put = (k, v) => lines.Add(k + "=" + v.ToString(Inv));
                put("sweep", P.BassSweep); put("wide", P.BassWide); put("lps", P.BassLpSlope); put("hps", P.BassHpSlope);
                put("btype", P.BassFilterType); put("bhpf", P.BassHpFreq); put("blpf", P.BassLpFreq);
                put("bslopeMax", P.BassSlopeMax); put("vslopeMax", P.VoiceSlopeMax);
                put("limOn", P.LimOn ? 1 : 0); put("limCeil", P.LimCeilDb); put("limAtt", P.LimAttMs); put("limRel", P.LimRelMs); put("limHold", P.LimHoldMs);
                put("bassMax", P.BassMaxHz); put("voiceMax", P.VoiceMaxHz);
                var gr = P.Graves;   // CONTROL DE GRAVES
                put("g.type", gr.FilterType); put("g.sweep", gr.Sweep); put("g.wide", gr.Wide); put("g.hpf", gr.HpFreq); put("g.lpf", gr.LpFreq);
                put("g.hps", gr.HpSlope); put("g.lps", gr.LpSlope); put("g.gain", gr.GainDb); put("g.on", gr.On ? 1 : 0);
                put("g.max", gr.MaxHz); put("g.slopeMax", gr.SlopeMax);
                put("gain", P.BassGainDb); put("vhpf", P.VoiceHpFreq); put("vhps", P.VoiceHpSlope); put("master", P.MasterDb);
                put("mode", P.Mode); put("fine", P.FineSemis); put("grain", P.GrainMs); put("align", P.Align ? 1 : 0);
                put("detect", P.DetectHz); put("stab", P.Stabilizer); put("attack", P.AttackMs); put("release", P.ReleaseMs);
                lines.Add("bassOn=" + (P.BassOn ? "1" : "0"));
                put("eqBands", P.EqBands); put("eqMax", P.EqMaxDb); put("eqWide", P.EqWide ? 1 : 0); put("eqLinked", P.EqLinked ? 1 : 0);
                for (int i = 0; i < 32; i++) put("eq" + i, P.Eq[i]);
                put("eqOn", P.EqOn ? 1 : 0);
                File.WriteAllLines(dlg.FileName, lines.ToArray());
            }
        }

        void LoadPreset()
        {
            Directory.CreateDirectory(PresetDir);
            using (var dlg = new OpenFileDialog { Filter = "Preset Nutʒ DSP (*.nzp;*.obp)|*.nzp;*.obp", InitialDirectory = PresetDir })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var d = new Dictionary<string, string>();
                    foreach (var line in File.ReadAllLines(dlg.FileName))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0 && !line.StartsWith("#")) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
                    var p = new DspParams();
                    Func<string, float, float> get = (k, def) =>
                    {
                        string s; float v;
                        return d.TryGetValue(k, out s) && float.TryParse(s, NumberStyles.Float, Inv, out v) ? v : def;
                    };
                    p.BassLpSlope = get("lps", p.BassLpSlope); p.BassHpSlope = get("hps", p.BassHpSlope);
                    if (d.ContainsKey("sweep")) { p.BassSweep = get("sweep", p.BassSweep); p.BassWide = get("wide", p.BassWide); }
                    else if (d.ContainsKey("lpf"))
                    {
                        // preset antiguo (pasa bajos / pasa altos)
                        float lpf = Math.Min(100, get("lpf", 70)), hpf = get("hpf", 12);
                        if (lpf > hpf) { p.BassSweep = (lpf + hpf) / 2; p.BassWide = lpf - hpf; }
                    }
                    p.LimOn = get("limOn", 1) != 0; p.LimCeilDb = get("limCeil", p.LimCeilDb);
                    if (d.ContainsKey("limHold"))
                    {
                        p.LimAttMs = get("limAtt", p.LimAttMs); p.LimRelMs = get("limRel", p.LimRelMs); p.LimHoldMs = get("limHold", p.LimHoldMs);
                    }
                    p.BassMaxHz = get("bassMax", p.BassMaxHz); p.VoiceMaxHz = get("voiceMax", p.VoiceMaxHz);
                    p.BassGainDb = get("gain", p.BassGainDb);
                    p.BassFilterType = get("btype", 0) == 1 ? 1 : 0;
                    p.BassHpFreq = get("bhpf", p.BassHpFreq); p.BassLpFreq = get("blpf", p.BassLpFreq);
                    p.BassSlopeMax = get("bslopeMax", Math.Max(36, Math.Max(p.BassLpSlope, p.BassHpSlope)));
                    p.VoiceSlopeMax = get("vslopeMax", 36);
                    p.VoiceHpFreq = get("vhpf", p.VoiceHpFreq); p.VoiceHpSlope = get("vhps", p.VoiceHpSlope);
                    p.MasterDb = get("master", p.MasterDb);
                    p.Mode = (int)get("mode", p.Mode); if (!DspParams.ValidMode(p.Mode)) p.Mode = 0; p.FineSemis = get("fine", p.FineSemis); p.GrainMs = get("grain", p.GrainMs);
                    p.Align = get("align", 1) != 0; p.DetectHz = get("detect", p.DetectHz); p.Stabilizer = get("stab", p.Stabilizer);
                    p.AttackMs = get("attack", p.AttackMs); p.ReleaseMs = get("release", p.ReleaseMs);
                    p.BassOn = get("bassOn", 1) != 0;
                    if (d.ContainsKey("g.type"))
                    {
                        var gr = p.Graves;
                        gr.FilterType = get("g.type", 0) == 1 ? 1 : 0;
                        gr.Sweep = get("g.sweep", gr.Sweep); gr.Wide = get("g.wide", gr.Wide);
                        gr.HpFreq = get("g.hpf", gr.HpFreq); gr.LpFreq = get("g.lpf", gr.LpFreq);
                        gr.HpSlope = get("g.hps", gr.HpSlope); gr.LpSlope = get("g.lps", gr.LpSlope);
                        gr.GainDb = get("g.gain", gr.GainDb); gr.On = get("g.on", 1) != 0;
                        gr.MaxHz = get("g.max", gr.MaxHz); gr.SlopeMax = get("g.slopeMax", gr.SlopeMax);
                    }
                    p.Bypass = btnBypass.Checked;
                    p.EqBands = DspProcessor.NormBands((int)get("eqBands", 32));
                    p.EqMaxDb = Math.Max(0, Math.Min(DspParams.EqMaxLimit, get("eqMax", 12)));
                    p.EqWide = get("eqWide", 0) != 0; p.EqLinked = get("eqLinked", 0) != 0;
                    for (int i = 0; i < 32; i++) p.Eq[i] = get("eq" + i, 0);
                    p.EqOn = get("eqOn", 1) != 0;
                    ApplyParams(p);
                }
                catch (Exception ex) { MessageBox.Show(this, L.T("No se pudo leer el preset:") + " " + ex.Message, AppName); }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (shared != null)
            {
                // sin ventana no hace falta calcular el espectro en el plugin
                try { P.VizOn = false; shared.Write(P); } catch (Exception) { }
                shared.Dispose();
            }
            base.OnFormClosed(e);
        }
    }
}
