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
    public class MainForm : Form
    {
        const string AppName = "Nutʒ DSP";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly string AppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NutzDSP");
        static readonly string PresetDir = Path.Combine(AppDataDir, "Presets");
        static readonly string UiFile = Path.Combine(AppDataDir, "ui.ini");

        readonly DspParams P = new DspParams();
        SharedState shared;
        bool loading;

        NeonButton btnActivate, btnBypass, btnBassOn, btnSave, btnLoad, btnReset, btnFlat, btnAlign, btnEqOn;
        NeonButton[] btnBands;
        static readonly int[] BandChoices = { 8, 16, 32 };
        NeonButton btnAntiClip, btnLimiter, btnLimSettings;
        Label lblGr;
        LimiterForm limForm;
        TopForm bassTopForm, voiceTopForm;
        NeonButton btnBassTop, btnVoiceTop;
        VSlider vSlopeL, vSlopeR, vVHpS;
        Knob kBassHp, kBassLp;
        NeonButton btnTypeBand, btnTypeIndep;
        Label lblType;
        ResponseGraph graph;
        Section secGraph;
        readonly float[] peakHistory = new float[250];   // ~10 s de picos antes del master (cada 40 ms)
        int peakPos;
        string flashMsg;
        int flashUntil;
        NeonButton[] modeButtons;
        Label lblStatus, lblHint;
        LevelMeter meterIn, meterOut;
        Section secGen, secBass, secVoice, secMaster, secEq;
        Knob kSweep, kWide, kGain, kVHpF, kMaster, kGrain, kDetect, kStab, kAtt, kRel;
        HSlider sFine;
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
                MessageBox.Show("No se pudo abrir " + SharedState.FilePath + ":\n" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            LoadFromShared();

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
                if (MessageBox.Show(this, "¿Restablecer todos los controles de sonido?", AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    ApplyParams(new DspParams());
            };
            Controls.AddRange(new Control[] { btnSave, btnLoad, btnReset });

            meterIn = new LevelMeter { Label = "IN" };
            meterOut = new LevelMeter { Label = "OUT" };
            Controls.Add(meterIn);
            Controls.Add(meterOut);
        }

        Section AddSection(string key, string title, Color accent)
        {
            var sec = new Section { Title = title, Accent = accent, Name = key };
            Controls.Add(sec);
            var sw = new ColorSwatch { Color = accent };
            sw.ColorChanged += (s, e) => SetSectionColor(sec, sw.Color, true);
            tips.SetToolTip(sw, "Color de esta sección");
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
            tips.SetToolTip(k, tip + "\nArrastra (Shift = fino) · rueda · clic en el número = escribir · doble clic = por defecto · clic derecho = color");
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

            string[] names = { "PITCH", "DIVISOR", "SINTE" };
            string[] modeTips =
            {
                "Pitch shift: baja una octava todo el contenido de graves (lo más natural, conserva el timbre).",
                "Divisor de octava estilo analógico: muy estable, sonido más 'sintético'.",
                "Sintetizador: detecta la nota del bajo y genera una senoidal pura. El sub más limpio y profundo."
            };
            modeButtons = new NeonButton[3];
            for (int i = 0; i < 3; i++)
            {
                int mode = i;
                var b = new NeonButton { Text = names[i], Accent = secGen.Accent, FontPx = 13 };
                b.Click += (s, e) => SetMode(mode);
                tips.SetToolTip(b, modeTips[i]);
                secGen.Controls.Add(b);
                modeButtons[i] = b;
            }

            sFine = new HSlider
            {
                Name = "fine", Title = "AFINACIÓN DEL SUB", Min = -1, Max = 1, Step = 0.01f, WheelStep = 0.05f, Default = 0, Accent = secGen.Accent,
                Format = v => (-12 + v).ToString("0.00") + " st  ·  ×" + Math.Pow(2, (-12 + v) / 12.0).ToString("0.000"),
                // se escribe en semitonos: "-12.5" (absoluto) o "-0.5" (ajuste fino)
                Parse = t => { var x = ValueEntry.Parse(t.Split('·')[0], -1); if (!x.HasValue) return null; return Math.Abs(x.Value) > 2 ? x.Value + 12 : x.Value; }
            };
            sFine.ValueChanged += (s, e) => ParamsChanged();
            sFine.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) PickKnobColor(sFine); };
            tips.SetToolTip(sFine, "Ajuste fino ±1 semitono alrededor de la octava (-12). Shift = más fino, doble clic = -12 exacto.");
            secGen.Controls.Add(sFine);

            btnAlign = new NeonButton { Text = "ALINEAR FASE", Accent = secGen.Accent, Toggle = true, Checked = true, FontPx = 12 };
            btnAlign.Click += (s, e) => ParamsChanged();
            tips.SetToolTip(btnAlign, "Solo PITCH: alinea la onda de cada grano con el anterior para que no se cancelen (elimina el vaivén).");
            secGen.Controls.Add(btnAlign);

            kGrain = AddKnob(secGen, "grain", "GRANO", 20, 150, 1, 70, Ms,
                "Solo PITCH: duración de cada grano. Más largo = más suave en notas graves; más corto = sigue mejor los golpes.");
            kDetect = AddKnob(secGen, "detect", "DETECCIÓN", 80, 400, 5, 250, Hz,
                "Límite superior de los graves que se analizan para generar el sub.");
            kStab = AddKnob(secGen, "stab", "ESTABILIZADOR", 0, 100, 1, 50, v => v.ToString("0") + " %",
                "Mantiene el nivel del sub igual al del bajo original y rellena caídas de volumen.");
            kAtt = AddKnob(secGen, "attack", "ATAQUE", 1, 100, 1, 10, Ms,
                "DIVISOR y SINTE: rapidez con que el sub sigue la entrada de cada golpe.");
            kRel = AddKnob(secGen, "release", "LIBERACIÓN", 20, 1000, 5, 150, Ms,
                "DIVISOR y SINTE: cuánto tarda el sub en desvanecerse tras cada golpe.");
        }

        void BuildSections()
        {
            secBass = AddSection("bass", "BAJOS  ·  PASA BANDA", Theme.Green);
            kSweep = AddKnob(secBass, "sweep", "SWEEP", 0, 100, 1, 41, Hz, "Centro del pasa banda (0–100 Hz): mueve toda la banda del sub.");
            kWide = AddKnob(secBass, "wide", "WIDE", 4, 100, 1, 58, Hz, "Ancho del pasa banda en Hz.\nEstrecho = sub concentrado en una zona; ancho = cubre más notas.");
            vSlopeL = AddVSlider(secBass, "slopeL", "PEND. IZQ.", "Pendiente del lado izquierdo (graves) del pasa banda.");
            vSlopeR = AddVSlider(secBass, "slopeR", "PEND. DER.", "Pendiente del lado derecho (agudos) del pasa banda.");
            // modo independiente: pasa altos (0 hasta el pasa bajos) y pasa bajos (20 Hz hasta el tope)
            kBassHp = AddKnob(secBass, "bhpf", "PASA ALTOS", 0, 70, 1, 12, v => v < 1 ? "OFF" : Hz(v), "Pasa altos del sub (0 = apagado). Llega como máximo hasta el pasa bajos.");
            kBassLp = AddKnob(secBass, "blpf", "PASA BAJOS", 20, 100, 1, 70, Hz, "Pasa bajos del sub (desde 20 Hz hasta la frecuencia tope).");
            kBassLp.ValueChanged += (s, e) => UpdateHpRange();
            lblType = new Label { Text = "TIPO DE FILTRO", AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Dim,
                                  Font = Theme.Font(11, true), TextAlign = ContentAlignment.MiddleLeft };
            btnTypeBand = new NeonButton { Text = "PASA BANDA", Accent = secBass.Accent, Toggle = true, Checked = true, FontPx = 11 };
            btnTypeIndep = new NeonButton { Text = "INDEPENDIENTES", Accent = secBass.Accent, Toggle = true, FontPx = 11 };
            btnTypeBand.Click += (s, e) => SetBassType(DspParams.FilterBandPass);
            btnTypeIndep.Click += (s, e) => SetBassType(DspParams.FilterIndependent);
            tips.SetToolTip(btnTypeBand, "Pasa banda: SWEEP (centro) y WIDE (ancho).");
            tips.SetToolTip(btnTypeIndep, "Independientes: pasa altos y pasa bajos por separado.");
            secBass.Controls.AddRange(new Control[] { lblType, btnTypeBand, btnTypeIndep });
            UpdateBassTypeUi();
            kGain = AddKnob(secBass, "gain", "GANANCIA", -15, 30, 0.5f, 0, Db, "Nivel del sub generado (hasta +30 dB).");
            btnBassOn = new NeonButton { Text = "ON", Accent = secBass.Accent, Toggle = true, Checked = true, FontPx = 12 };
            btnBassOn.Click += (s, e) => { btnBassOn.Text = btnBassOn.Checked ? "ON" : "OFF"; ParamsChanged(); };
            secBass.Controls.Add(btnBassOn);
            bassTopForm = new TopForm("Filtros del bajo — configuración", "BAJOS · CONFIGURACIÓN", DspParams.BassMaxMin, DspParams.BassMaxMax, 100,
                "Frecuencia más alta a la que pueden llegar los filtros del bajo\n(SWEEP/WIDE o el pasa bajos independiente).", secBass.Accent);
            bassTopForm.Changed += (s, e) => { ApplyRanges(); ParamsChanged(); };
            btnBassTop = new NeonButton { Text = "⚙", Accent = secBass.Accent, FontPx = 15 };
            btnBassTop.Click += (s, e) => ShowPopup(bassTopForm);
            tips.SetToolTip(btnBassTop, "Configuración: frecuencia tope y pendiente máxima");
            secBass.Controls.Add(btnBassTop);

            secVoice = AddSection("voice", "VOCES  ·  ORIGINAL", Theme.Aqua);
            kVHpF = AddKnob(secVoice, "vhpf", "PASA ALTOS", 0, 100, 1, 40, v => v < 1 ? "OFF" : Hz(v), "Pasa altos de la señal original (0 = apagado).");
            vVHpS = AddVSlider(secVoice, "vhps", "PENDIENTE", "Pendiente del pasa altos de voces.", 12);
            voiceTopForm = new TopForm("Voces — configuración", "VOCES · CONFIGURACIÓN", DspParams.VoiceMaxMin, DspParams.VoiceMaxMax, 100,
                "Frecuencia más alta a la que puede llegar el pasa altos de voces.\nLa perilla PASA ALTOS trabaja de 0 hasta este tope.", secVoice.Accent);
            voiceTopForm.Changed += (s, e) => { ApplyRanges(); ParamsChanged(); };
            btnVoiceTop = new NeonButton { Text = "⚙", Accent = secVoice.Accent, FontPx = 15 };
            btnVoiceTop.Click += (s, e) => ShowPopup(voiceTopForm);
            tips.SetToolTip(btnVoiceTop, "Configuración: frecuencia tope y pendiente máxima");
            secVoice.Controls.Add(btnVoiceTop);

            secMaster = AddSection("master", "MASTER", Theme.Lime);
            kMaster = AddKnob(secMaster, "master", "VOLUMEN", -30, 6, 0.5f, 0, Db, "Volumen general.");
            btnAntiClip = new NeonButton { Text = "AJUSTAR SIN CLIPPING", Accent = secMaster.Accent, FontPx = 12 };
            btnAntiClip.Click += (s, e) => AutoMaster();
            tips.SetToolTip(btnAntiClip, "Ajusta el VOLUMEN al máximo posible sin que los picos (sobre todo del bajo)\nsuperen 0 dBFS, según lo que ha sonado en los últimos 10 segundos.");
            btnLimiter = new NeonButton { Text = "LIMITADOR", Accent = secMaster.Accent, Toggle = true, Checked = true, FontPx = 12 };
            btnLimiter.Click += (s, e) => ParamsChanged();
            tips.SetToolTip(btnLimiter, "Encendido: limitador limpio, evita la distorsión.\nApagado: saturador a toda potencia (distorsiona como un amplificador forzado).");
            btnLimSettings = new NeonButton { Text = "⚙", Accent = secMaster.Accent, FontPx = 15 };
            btnLimSettings.Click += (s, e) => ShowPopup(limForm);
            tips.SetToolTip(btnLimSettings, "Ajustes del limitador");
            lblGr = new Label { AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Dim, Font = Theme.Font(11.5f, true), TextAlign = ContentAlignment.MiddleLeft };
            secMaster.Controls.AddRange(new Control[] { btnAntiClip, btnLimiter, btnLimSettings, lblGr });

            limForm = new LimiterForm(secMaster.Accent);
            limForm.Changed += (s, e) => ParamsChanged();
        }
        void UpdateEqUi() { foreach (var q in eq) q.Enabled = btnEqOn.Checked; btnFlat.Enabled = btnEqOn.Checked; }

        void ShowPopup(Form f) { if (!f.Visible) f.Show(this); f.Activate(); }

        /// <summary>Ajusta el rango de las perillas de filtros a la frecuencia tope elegida.</summary>
        void ApplyRanges()
        {
            float bt = bassTopForm.Freq.Value, vt = voiceTopForm.Freq.Value;
            float sw = kSweep.Value, wd = kWide.Value, vh = kVHpF.Value;
            kSweep.Max = bt; kWide.Max = bt; kVHpF.Max = vt;
            kSweep.Value = Math.Min(sw, bt); kWide.Value = Math.Min(wd, bt); kVHpF.Value = Math.Min(vh, vt);
            float lp = kBassLp.Value;
            kBassLp.Max = bt; kBassLp.Value = Math.Min(lp, bt);
            UpdateHpRange();
            float bs = bassTopForm.Slope.Value, vs = voiceTopForm.Slope.Value;
            foreach (var v in new[] { vSlopeL, vSlopeR }) { float x = v.Value; v.Max = bs; v.Value = Math.Min(x, bs); v.Invalidate(); }
            { float x = vVHpS.Value; vVHpS.Max = vs; vVHpS.Value = Math.Min(x, vs); vVHpS.Invalidate(); }
            kSweep.Invalidate(); kWide.Invalidate(); kVHpF.Invalidate(); kBassLp.Invalidate();
            tips.SetToolTip(kSweep, "Centro del pasa banda (0–" + bt.ToString("0") + " Hz): mueve toda la banda del sub.");
            tips.SetToolTip(kVHpF, "Pasa altos de la señal original (0–" + vt.ToString("0") + " Hz, 0 = apagado).");
        }

        /// <summary>El pasa altos independiente nunca pasa del pasa bajos (no se solapan).</summary>
        void UpdateHpRange()
        {
            float hp = kBassHp.Value;
            kBassHp.Max = Math.Max(1, kBassLp.Value - 2);
            kBassHp.Value = Math.Min(hp, kBassHp.Max);
            kBassHp.Invalidate();
        }

        void SetBassType(int type)
        {
            P.BassFilterType = type;
            UpdateBassTypeUi();
            ParamsChanged();
        }

        void UpdateBassTypeUi()
        {
            bool band = P.BassFilterType != DspParams.FilterIndependent;
            btnTypeBand.Checked = band; btnTypeIndep.Checked = !band;
            btnTypeBand.Invalidate(); btnTypeIndep.Invalidate();
            kSweep.Visible = kWide.Visible = band;
            kBassHp.Visible = kBassLp.Visible = !band;
            vSlopeL.Title = band ? "PEND. IZQ." : "PEND. P.ALTOS";
            vSlopeR.Title = band ? "PEND. DER." : "PEND. P.BAJOS";
            vSlopeL.Invalidate(); vSlopeR.Invalidate();
        }

        VSlider AddVSlider(Section sec, string id, string title, string tip, float def = 24)
        {
            var v = new VSlider { Name = id, Title = title, Min = 6, Max = 36, Step = 6, Default = def, Accent = sec.Accent, Format = x => "-" + x.ToString("0") + " dB" };
            v.Value = def;
            v.ValueChanged += (s, e) => ParamsChanged();
            v.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) PickKnobColor(v); };
            tips.SetToolTip(v, tip + "\nArrastra · rueda · clic en el número = escribir · doble clic = por defecto · clic derecho = color\n(pendiente máxima ajustable en ⚙)");
            sec.Controls.Add(v);
            return v;
        }

        void BuildEq()
        {
            secGraph = AddSection("graph", "RESPUESTA  ·  CURVAS", Theme.Lime);
            graph = new ResponseGraph { Params = P };
            secGraph.Controls.Add(graph);

            secEq = AddSection("eq", "ECUALIZADOR  ·  32 BANDAS", Theme.Green);
            for (int i = 0; i < eq.Length; i++)
            {
                eq[i] = new EqSlider { Accent = secEq.Accent };
                eq[i].ValueChanged += (s, e) => ParamsChanged();
                secEq.Controls.Add(eq[i]);
            }
            btnFlat = new NeonButton { Text = "EQ plano", Accent = secEq.Accent, FontPx = 12 };
            btnFlat.Click += (s, e) =>
            {
                loading = true;
                foreach (var s2 in eq) s2.Value = 0;
                loading = false;
                ParamsChanged();
            };
            secEq.Controls.Add(btnFlat);
            btnEqOn = new NeonButton { Text = "ON", Accent = secEq.Accent, Toggle = true, Checked = true, FontPx = 12 };
            btnEqOn.Click += (s, e) => { btnEqOn.Text = btnEqOn.Checked ? "ON" : "OFF"; UpdateEqUi(); ParamsChanged(); };
            tips.SetToolTip(btnEqOn, "Enciende o apaga el ecualizador de 32 bandas\n(los valores de las bandas se conservan).");
            secEq.Controls.Add(btnEqOn);
            btnBands = new NeonButton[BandChoices.Length];
            for (int i = 0; i < BandChoices.Length; i++)
            {
                int n = BandChoices[i];
                var b = new NeonButton { Text = n.ToString(), Accent = secEq.Accent, Toggle = true, Checked = n == 32, FontPx = 12 };
                b.Click += (s, e) => SetEqBands(n);
                tips.SetToolTip(b, "Ecualizador de " + n + " bandas.\nAl cambiar, la curva actual se adapta a las nuevas bandas.");
                btnBands[i] = b;
                secEq.Controls.Add(b);
            }
            UpdateEqBandsUi();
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
            secEq.Title = "ECUALIZADOR  ·  " + n + " BANDAS";
            secEq.Invalidate();
            tips.SetToolTip(btnEqOn, "Enciende o apaga el ecualizador de " + n + " bandas\n(los valores de las bandas se conservan).");
        }

        // ------------------------------------------------------------------ colores

        void SetSectionColor(Section sec, Color c, bool save)
        {
            sec.Accent = c;
            swatches[sec].Color = c;
            foreach (Control ctl in sec.Controls)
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
                if (sec == secBass) graph.BassColor = c;
                else if (sec == secVoice) graph.VoiceColor = c;
                else if (sec == secEq) graph.EqColor = c;
                else if (sec == secGraph) graph.TotalColor = c;
                graph.Invalidate();
            }
            if (sec == secBass && bassTopForm != null) { bassTopForm.Freq.Accent = c; bassTopForm.Freq.Invalidate(); }
            if (sec == secVoice && voiceTopForm != null) { voiceTopForm.Freq.Accent = c; voiceTopForm.Freq.Invalidate(); }
            if (sec == secMaster && limForm != null) foreach (var k in new[] { limForm.Ceil, limForm.Attack, limForm.Release, limForm.Hold }) { k.Accent = c; k.Invalidate(); }
            uiColors["section." + sec.Name] = c;
            if (save) SaveUiColors();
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
                    foreach (var sec in swatches.Keys)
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
            const int m = 14, gap = 12, topH = 92;
            SuspendLayout();

            // Barra superior
            int right = W - m;
            int meterW = Math.Min(230, W / 6);
            meterIn.SetBounds(right - meterW, 22, meterW, 16);
            meterOut.SetBounds(right - meterW, 46, meterW, 16);
            right -= meterW + gap;
            int pw = 140;
            btnSave.SetBounds(right - pw, 6, pw, 28);
            btnLoad.SetBounds(right - pw, 34, pw, 28);
            btnReset.SetBounds(right - pw, 62, pw, 28);
            right -= pw + 6;
            btnBypass.SetBounds(right - 104, 18, 104, 50);
            right -= 104 + 6;
            btnActivate.SetBounds(right - 214, 18, 214, 50);
            right -= 214 + gap;
            int logoW = 300;
            lblStatus.SetBounds(m + logoW, 14, Math.Max(50, right - m - logoW), 30);
            lblHint.SetBounds(m + logoW, 46, Math.Max(50, right - m - logoW), 44);

            int avail = H - topH - m;
            int genH = Clamp((int)(avail * 0.27), 150, 230);
            int rowH = Clamp((int)(avail * 0.33), 170, 300);
            int y = topH;

            // --- Generador ---
            secGen.SetBounds(m, y, W - 2 * m, genH);
            int leftW = Math.Min(420, (int)(secGen.Width * 0.34));
            int bw = (leftW - 12 - 2 * 6) / 3;
            for (int i = 0; i < 3; i++) modeButtons[i].SetBounds(12 + i * (bw + 6), 40, bw, 34);
            sFine.SetBounds(6, 80, leftW, Math.Max(52, genH - 88));
            Knob[] gk = { kGrain, kDetect, kStab, kAtt, kRel };
            int gkh = genH - 44, gkw = Math.Min((int)(gkh * 0.82), (secGen.Width - leftW - 30) / gk.Length);
            float slot = (secGen.Width - leftW - 24) / (float)gk.Length;
            for (int i = 0; i < gk.Length; i++)
                gk[i].SetBounds(leftW + 16 + (int)(i * slot + (slot - gkw) / 2), 38, gkw, gkh);
            btnAlign.SetBounds(secGen.Width - 36 - 150, 4, 144, 30);
            y += genH + gap;

            // --- Bajos / voces / master ---
            int knobH = rowH - 48;
            int knobW = (int)(knobH * 0.8);
            int sliderW = Math.Max(54, (int)(knobW * 0.62));
            int masterExtra = 210;
            int availW = W - 2 * m - 2 * gap;
            int need = 6 * knobW + 2 * sliderW + masterExtra + 72;
            if (need > availW)
            {
                knobW = (availW - masterExtra - 72 - 2 * sliderW) / 6;
                knobH = Math.Min(knobH, (int)(knobW * 1.3));
                need = 6 * knobW + 2 * sliderW + masterExtra + 72;
            }
            int spare = availW - need;
            int bassW = 3 * knobW + 2 * sliderW + 24 + spare * 5 / 9;
            int voiceW = 2 * knobW + 24 + spare * 2 / 9;
            int masterW = availW - bassW - voiceW;
            secBass.SetBounds(m, y, bassW, rowH);
            secVoice.SetBounds(m + bassW + gap, y, voiceW, rowH);
            secMaster.SetBounds(m + bassW + voiceW + 2 * gap, y, masterW, rowH);

            // bajos: SWEEP, WIDE, pendiente izq., pendiente der., GANANCIA
            // fila del selector de tipo de filtro
            lblType.SetBounds(14, 38, 110, 24);
            btnTypeBand.SetBounds(124, 38, 104, 24);
            btnTypeIndep.SetBounds(232, 38, 124, 24);
            int bkH = Math.Min(knobH, rowH - 70);
            Control[] bassCtl = { kSweep, kWide, vSlopeL, vSlopeR, kGain };
            // las perillas reciben su ancho completo; los dos deslizadores van juntos como pareja
            int inner = bassW - 16, pairGap = 6;
            int bk = Math.Min(knobW, (inner - 2 * sliderW - pairGap - 4 * 8) / 3);   // nunca se solapan
            int[] bwid = { bk, bk, sliderW, sliderW, bk };
            float space = Math.Max(4, (inner - 3 * bk - 2 * sliderW - pairGap) / 5f);
            int ky = 40 + (rowH - 40 - knobH) / 2;
            float bxp = 8 + space;
            int bky = 64 + (rowH - 64 - bkH) / 2;
            for (int i = 0; i < 5; i++)
            {
                bassCtl[i].SetBounds((int)bxp, bky, bwid[i], bkH);
                bxp += bwid[i] + (i == 2 ? pairGap : space);
            }
            kBassHp.Bounds = kSweep.Bounds;
            kBassLp.Bounds = kWide.Bounds;
            // voces: perilla de pasa altos + deslizador de pendiente
            {
                float vspace = (voiceW - 16 - knobW - sliderW) / 3f;
                kVHpF.SetBounds(8 + (int)vspace, ky, knobW, knobH);
                vVHpS.SetBounds(8 + (int)(2 * vspace) + knobW, ky, sliderW, knobH);
            }
            btnBassOn.SetBounds(bassW - 36 - 66, 5, 60, 28);
            btnBassTop.SetBounds(bassW - 36 - 66 - 34, 5, 28, 28);
            btnVoiceTop.SetBounds(voiceW - 36 - 34, 5, 28, 28);

            int mk = Math.Min(knobW, masterW - masterExtra - 10);
            kMaster.SetBounds(10, ky, mk, knobH);
            int bx = 10 + mk + 10, bwm = Math.Min(230, masterW - bx - 12), bh = Math.Min(38, (rowH - 64) / 3);
            int by = 42 + (rowH - 50 - 3 * bh - 12) / 2;
            btnAntiClip.SetBounds(bx, by, bwm, bh);
            btnLimiter.SetBounds(bx, by + bh + 6, bwm - bh - 4, bh);
            btnLimSettings.SetBounds(bx + bwm - bh, by + bh + 6, bh, bh);
            lblGr.SetBounds(bx + 4, by + 2 * (bh + 6), bwm, bh);
            y += rowH + gap;

            // --- Ecualizador (izquierda) y gráfica (derecha), mitad y mitad ---
            int eqH = H - y - m;
            int halfW = (W - 2 * m - gap) / 2;
            // ecualizador a la izquierda, gráfica a la derecha
            secEq.SetBounds(m, y, halfW, eqH);
            int graphW = W - 2 * m - gap - halfW;
            secGraph.SetBounds(m + halfW + gap, y, graphW, eqH);
            graph.SetBounds(8, 38, graphW - 16, eqH - 44);
            int nEq = EqCount;
            float sw = (secEq.Width - 20) / (float)nEq;
            bool every = sw >= 24;
            int ew = (int)Math.Min(Math.Ceiling(sw), 44);   // con pocas bandas, deslizadores no demasiado anchos
            for (int i = 0; i < nEq; i++)
            {
                eq[i].SetBounds(10 + (int)(i * sw + (sw - ew) / 2), 40, ew, eqH - 50);
                eq[i].ShowLabel = every || i % 2 == 0;
            }
            btnFlat.SetBounds(secEq.Width - 36 - 104, 4, 98, 30);
            btnEqOn.SetBounds(secEq.Width - 36 - 104 - 66, 5, 60, 28);
            for (int i = 0; i < btnBands.Length; i++)
                btnBands[i].SetBounds(secEq.Width - 36 - 104 - 66 - 6 - (btnBands.Length - i) * 40, 5, 36, 28);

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
            using (var b = new SolidBrush(Theme.Dim)) g.DrawString("restaurador de bajos", Theme.Font(12.5f, false), b, tx + 3, 60);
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
            for (int i = 0; i < modeButtons.Length; i++) { modeButtons[i].Checked = i == P.Mode; modeButtons[i].Invalidate(); }
            bool pitch = P.Mode == DspParams.ModePitch;
            kGrain.Enabled = pitch;
            btnAlign.Enabled = pitch;
            sFine.Enabled = P.Mode != DspParams.ModeDivider;
            kAtt.Enabled = kRel.Enabled = !pitch;
        }

        void ParamsChanged()
        {
            if (loading) return;
            P.BassSweep = kSweep.Value; P.BassWide = kWide.Value;
            P.BassHpSlope = vSlopeL.Value; P.BassLpSlope = vSlopeR.Value;
            P.BassGainDb = kGain.Value; P.BassOn = btnBassOn.Checked;
            P.FineSemis = sFine.Value; P.GrainMs = kGrain.Value; P.Align = btnAlign.Checked;
            P.DetectHz = kDetect.Value; P.Stabilizer = kStab.Value; P.AttackMs = kAtt.Value; P.ReleaseMs = kRel.Value;
            P.VoiceHpFreq = kVHpF.Value; P.VoiceHpSlope = vVHpS.Value;
            P.BassHpFreq = kBassHp.Value; P.BassLpFreq = kBassLp.Value;
            P.BassSlopeMax = bassTopForm.Slope.Value; P.VoiceSlopeMax = voiceTopForm.Slope.Value;
            P.MasterDb = kMaster.Value; P.Bypass = btnBypass.Checked;
            P.LimOn = btnLimiter.Checked;
            P.LimCeilDb = limForm.Ceil.Value; P.LimAttMs = limForm.Attack.Value;
            P.LimRelMs = limForm.Release.Value; P.LimHoldMs = limForm.Hold.Value;
            P.BassMaxHz = bassTopForm.Freq.Value; P.VoiceMaxHz = voiceTopForm.Freq.Value;
            for (int i = 0; i < eq.Length; i++) P.Eq[i] = i < EqCount ? eq[i].Value : 0;
            P.EqOn = btnEqOn.Checked;
            if (shared != null) shared.Write(P); // el plugin lo aplica en el siguiente bloque de audio
            double lo, hi;
            P.BandEdges(out lo, out hi);
            secBass.Title = "BAJOS  ·  " + (P.BassFilterType == DspParams.FilterIndependent ? "FILTROS  " : "PASA BANDA  ") + (lo < 1 ? "0" : lo.ToString("0")) + "–" + hi.ToString("0") + " Hz";
            secBass.Invalidate(new Rectangle(0, 0, secBass.Width, 36));
            graph.Recompute();
        }

        void ApplyParams(DspParams src)
        {
            loading = true;
            bassTopForm.Freq.Value = (float)src.BassTop; voiceTopForm.Freq.Value = (float)src.VoiceTop;
            bassTopForm.Slope.Value = src.BassSlopeMax; voiceTopForm.Slope.Value = src.VoiceSlopeMax;
            ApplyRanges();
            P.BassFilterType = src.BassFilterType == DspParams.FilterIndependent ? 1 : 0;
            kBassLp.Value = src.BassLpFreq; UpdateHpRange(); kBassHp.Value = src.BassHpFreq;
            UpdateBassTypeUi();
            kSweep.Value = src.BassSweep; kWide.Value = src.BassWide;
            vSlopeL.Value = src.BassHpSlope; vSlopeR.Value = src.BassLpSlope;
            kGain.Value = src.BassGainDb;
            btnBassOn.Checked = src.BassOn; btnBassOn.Text = src.BassOn ? "ON" : "OFF"; btnBassOn.Invalidate();
            P.Mode = src.Mode >= 0 && src.Mode <= 2 ? src.Mode : 0;
            sFine.Value = src.FineSemis; kGrain.Value = src.GrainMs;
            btnAlign.Checked = src.Align; btnAlign.Invalidate();
            kDetect.Value = src.DetectHz; kStab.Value = src.Stabilizer; kAtt.Value = src.AttackMs; kRel.Value = src.ReleaseMs;
            kVHpF.Value = src.VoiceHpFreq; vVHpS.Value = src.VoiceHpSlope;
            kMaster.Value = src.MasterDb;
            btnBypass.Checked = src.Bypass; btnBypass.Invalidate();
            btnLimiter.Checked = src.LimOn; btnLimiter.Invalidate();
            limForm.Ceil.Value = src.LimCeilDb; limForm.Attack.Value = src.LimAttMs;
            limForm.Release.Value = src.LimRelMs; limForm.Hold.Value = src.LimHoldMs;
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
                status = "✖  Falta Equalizer APO";
                hint = "Nutʒ DSP se integra en Windows mediante Equalizer APO (gratuito). Instálalo y vuelve a abrir Nutʒ DSP.";
                color = Theme.Red;
                btnActivate.Text = "DESCARGAR EQUALIZER APO";
            }
            else if (!active)
            {
                status = "○  Desactivado";
                hint = "Pulsa ACTIVAR EN WINDOWS y todo el audio del sistema pasará por Nutʒ DSP.";
                color = Theme.Dim;
                btnActivate.Text = "ACTIVAR EN WINDOWS";
            }
            else if (processing)
            {
                status = "●  Procesando  ·  " + shared.SampleRate + " Hz";
                hint = P.Bypass ? "BYPASS activo: estás escuchando el sonido original." :
                       "Cambios al instante. Puedes cerrar esta ventana: el procesado sigue activo.";
                color = P.Bypass ? Theme.Amber : Theme.Green;
                btnActivate.Text = "DESACTIVAR";
            }
            else
            {
                status = "●  Activo  ·  esperando audio";
                hint = "Reproduce algo. Si no reacciona, revisa el Configurator de Equalizer APO.";
                color = Theme.Lime;
                btnActivate.Text = "DESACTIVAR";
            }
            btnActivate.Checked = active;
            btnActivate.Accent = installed ? Theme.Green : Theme.Amber;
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

            float pre = 0, mg = 1;
            if (shared != null && Environment.TickCount - lastBeatTick < 1500) shared.TakeMasterStats(out pre, out mg);
            peakHistory[peakPos] = pre;
            peakPos = (peakPos + 1) % peakHistory.Length;
            grDisplay = Math.Min(mg, grDisplay + (1 - grDisplay) * 0.15f);
            string gr;
            Color gc;
            if (!P.LimOn) { gr = "Saturador (limitador apagado)"; gc = Theme.Dim; }
            else
            {
                double db = 20 * Math.Log10(Math.Max(grDisplay, 1e-4));
                gr = db < -0.05 ? "Reducción  " + db.ToString("0.0") + " dB" : "Reducción  0.0 dB";
                gc = db < -6 ? Theme.Red : db < -1 ? Theme.Amber : Theme.Dim;
            }
            if (lblGr.Text != gr) lblGr.Text = gr;
            if (lblGr.ForeColor != gc) lblGr.ForeColor = gc;
        }

        float grDisplay = 1;

        /// <summary>Ajusta el master al máximo sin clipping según los picos de los últimos ~10 s.</summary>
        void AutoMaster()
        {
            float peak = peakHistory.Max();
            if (peak < 1e-4f)
            {
                Flash("Reproduce música unos segundos y vuelve a pulsar AJUSTAR SIN CLIPPING.", 5000);
                return;
            }
            double peakDb = 20 * Math.Log10(peak);
            double target = Math.Floor((-peakDb - 0.3) * 2) / 2;   // 0,3 dB de margen, pasos de 0,5 dB hacia abajo
            double applied = Math.Max(kMaster.Min, Math.Min(kMaster.Max, target));
            kMaster.Value = (float)applied;
            string msg = "Pico antes del master: " + peakDb.ToString("+0.0;-0.0") + " dBFS  →  VOLUMEN " + applied.ToString("+0.0;-0.0") + " dB";
            if (applied > target + 0.01) msg += "  (al mínimo: baja la GANANCIA del bajo)";
            else if (applied < target - 0.01) msg += "  (al máximo permitido)";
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
                var lines = new List<string> { "# Nutz DSP preset v4" };
                Action<string, float> put = (k, v) => lines.Add(k + "=" + v.ToString(Inv));
                put("sweep", P.BassSweep); put("wide", P.BassWide); put("lps", P.BassLpSlope); put("hps", P.BassHpSlope);
                put("btype", P.BassFilterType); put("bhpf", P.BassHpFreq); put("blpf", P.BassLpFreq);
                put("bslopeMax", P.BassSlopeMax); put("vslopeMax", P.VoiceSlopeMax);
                put("limOn", P.LimOn ? 1 : 0); put("limCeil", P.LimCeilDb); put("limAtt", P.LimAttMs); put("limRel", P.LimRelMs); put("limHold", P.LimHoldMs);
                put("bassMax", P.BassMaxHz); put("voiceMax", P.VoiceMaxHz);
                put("gain", P.BassGainDb); put("vhpf", P.VoiceHpFreq); put("vhps", P.VoiceHpSlope); put("master", P.MasterDb);
                put("mode", P.Mode); put("fine", P.FineSemis); put("grain", P.GrainMs); put("align", P.Align ? 1 : 0);
                put("detect", P.DetectHz); put("stab", P.Stabilizer); put("attack", P.AttackMs); put("release", P.ReleaseMs);
                lines.Add("bassOn=" + (P.BassOn ? "1" : "0"));
                put("eqBands", P.EqBands);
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
                    p.Mode = (int)get("mode", p.Mode); p.FineSemis = get("fine", p.FineSemis); p.GrainMs = get("grain", p.GrainMs);
                    p.Align = get("align", 1) != 0; p.DetectHz = get("detect", p.DetectHz); p.Stabilizer = get("stab", p.Stabilizer);
                    p.AttackMs = get("attack", p.AttackMs); p.ReleaseMs = get("release", p.ReleaseMs);
                    p.BassOn = get("bassOn", 1) != 0;
                    p.Bypass = btnBypass.Checked;
                    p.EqBands = DspProcessor.NormBands((int)get("eqBands", 32));
                    for (int i = 0; i < 32; i++) p.Eq[i] = get("eq" + i, 0);
                    p.EqOn = get("eqOn", 1) != 0;
                    ApplyParams(p);
                }
                catch (Exception ex) { MessageBox.Show(this, "No se pudo leer el preset: " + ex.Message, AppName); }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (shared != null) shared.Dispose();
            base.OnFormClosed(e);
        }
    }
}
