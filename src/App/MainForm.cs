using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OctaBass
{
    public class MainForm : Form
    {
        const string AppName = "OctaBass DSP";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly string AppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OctaBass");
        static readonly string PresetDir = Path.Combine(AppDataDir, "Presets");
        static readonly string UiFile = Path.Combine(AppDataDir, "ui.ini");

        readonly DspParams P = new DspParams();
        SharedState shared;
        bool loading;

        NeonButton btnActivate, btnBypass, btnBassOn, btnSave, btnLoad, btnReset, btnFlat, btnAlign;
        NeonButton[] modeButtons;
        Label lblStatus, lblHint;
        LevelMeter meterIn, meterOut;
        Section secGen, secBass, secVoice, secMaster, secEq;
        Knob kLpF, kLpS, kHpF, kHpS, kGain, kVHpF, kVHpS, kMaster, kGrain, kDetect, kStab, kAtt, kRel;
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
            Icon = MakeIcon();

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
            tips.SetToolTip(k, tip + "\nArrastra (Shift = fino) · rueda · doble clic = por defecto · clic derecho = color");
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
                Format = v => (-12 + v).ToString("0.00") + " st  ·  ×" + Math.Pow(2, (-12 + v) / 12.0).ToString("0.000")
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
            secBass = AddSection("bass", "BAJOS  ·  FILTROS", Theme.Green);
            kLpF = AddKnob(secBass, "lpf", "PASA BAJOS", 20, 100, 1, 70, Hz, "Frecuencia de corte superior del sub generado.");
            kLpS = AddKnob(secBass, "lps", "PENDIENTE LP", 6, 36, 6, 24, Slope, "Pendiente del pasa bajos.");
            kHpF = AddKnob(secBass, "hpf", "PASA ALTOS", 0, 50, 1, 12, v => v < 1 ? "OFF" : Hz(v), "Filtro subsónico del sub (0 = apagado).");
            kHpS = AddKnob(secBass, "hps", "PENDIENTE HP", 6, 36, 6, 24, Slope, "Pendiente del pasa altos.");
            kGain = AddKnob(secBass, "gain", "GANANCIA", -15, 15, 0.5f, 0, Db, "Nivel del sub generado.");
            btnBassOn = new NeonButton { Text = "ON", Accent = secBass.Accent, Toggle = true, Checked = true, FontPx = 12 };
            btnBassOn.Click += (s, e) => { btnBassOn.Text = btnBassOn.Checked ? "ON" : "OFF"; ParamsChanged(); };
            secBass.Controls.Add(btnBassOn);

            secVoice = AddSection("voice", "VOCES  ·  ORIGINAL", Theme.Aqua);
            kVHpF = AddKnob(secVoice, "vhpf", "PASA ALTOS", 0, 100, 1, 40, v => v < 1 ? "OFF" : Hz(v), "Pasa altos de la señal original (0 = apagado).");
            kVHpS = AddKnob(secVoice, "vhps", "PENDIENTE", 6, 36, 6, 12, Slope, "Pendiente del pasa altos de voces.");

            secMaster = AddSection("master", "MASTER", Theme.Lime);
            kMaster = AddKnob(secMaster, "master", "VOLUMEN", -30, 6, 0.5f, 0, Db, "Volumen general.");
            btnSave = new NeonButton { Text = "Guardar preset", Accent = secMaster.Accent };
            btnSave.Click += (s, e) => SavePreset();
            btnLoad = new NeonButton { Text = "Cargar preset", Accent = secMaster.Accent };
            btnLoad.Click += (s, e) => LoadPreset();
            btnReset = new NeonButton { Text = "Valores de fábrica", Accent = Theme.Dim };
            btnReset.Click += (s, e) =>
            {
                if (MessageBox.Show(this, "¿Restablecer todos los controles de sonido?", AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    ApplyParams(new DspParams());
            };
            secMaster.Controls.AddRange(new Control[] { btnSave, btnLoad, btnReset });
        }

        void BuildEq()
        {
            secEq = AddSection("eq", "ECUALIZADOR  ·  32 BANDAS  ·  ±12 dB", Theme.Green);
            for (int i = 0; i < eq.Length; i++)
            {
                double f = DspProcessor.BandFreqs[i];
                string lbl = f >= 1000 ? (f / 1000).ToString(f >= 9950 ? "0" : "0.#", Inv) + "k" : f.ToString("0");
                eq[i] = new EqSlider { FreqLabel = lbl, Accent = secEq.Accent };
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
        }

        static Icon MakeIcon()
        {
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var b = new SolidBrush(Color.FromArgb(14, 16, 15))) g.FillEllipse(b, 1, 1, 30, 30);
                using (var p = new Pen(Theme.A(Theme.Green, 80), 5)) g.DrawArc(p, 5, 5, 22, 22, 135, 270);
                using (var p = new Pen(Theme.Green, 2.5f)) g.DrawArc(p, 5, 5, 22, 22, 135, 270);
                using (var b = new SolidBrush(Theme.Green)) g.FillEllipse(b, 12, 12, 8, 8);
            }
            return Icon.FromHandle(bmp.GetHicon());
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
            }
            sec.Invalidate();
            uiColors["section." + sec.Name] = c;
            if (save) SaveUiColors();
        }

        void PickKnobColor(Control ctl)
        {
            var k = ctl as Knob;
            var h = ctl as HSlider;
            Color cur = k != null ? k.Accent : h.Accent, c;
            if (!ColorPicker.Pick(this, cur, out c)) return;
            if (k != null) k.Accent = c; else h.Accent = c;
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
            int meterW = Math.Min(260, W / 5);
            meterIn.SetBounds(right - meterW, 22, meterW, 16);
            meterOut.SetBounds(right - meterW, 46, meterW, 16);
            right -= meterW + gap;
            btnBypass.SetBounds(right - 110, 18, 110, 50);
            right -= 110 + 6;
            btnActivate.SetBounds(right - 230, 18, 230, 50);
            right -= 230 + gap;
            int logoW = 250;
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

            // --- Filtros / voces / master ---
            int knobH = rowH - 48;
            int knobW = (int)(knobH * 0.8);
            int masterExtra = 170;
            int availW = W - 2 * m - 2 * gap;
            if (8 * knobW + masterExtra + 72 > availW) { knobW = (availW - masterExtra - 72) / 8; knobH = Math.Min(knobH, (int)(knobW * 1.3)); }
            int spare = availW - (8 * knobW + masterExtra + 72);
            int bassW = 5 * knobW + 24 + spare * 5 / 9;
            int voiceW = 2 * knobW + 24 + spare * 2 / 9;
            int masterW = availW - bassW - voiceW;
            secBass.SetBounds(m, y, bassW, rowH);
            secVoice.SetBounds(m + bassW + gap, y, voiceW, rowH);
            secMaster.SetBounds(m + bassW + voiceW + 2 * gap, y, masterW, rowH);
            PlaceKnobs(secBass, new[] { kLpF, kLpS, kHpF, kHpS, kGain }, knobW, knobH, rowH);
            PlaceKnobs(secVoice, new[] { kVHpF, kVHpS }, knobW, knobH, rowH);
            btnBassOn.SetBounds(bassW - 36 - 66, 5, 60, 28);

            int mk = Math.Min(knobW, masterW - masterExtra - 10);
            kMaster.SetBounds(12, 40 + (rowH - 40 - knobH) / 2, mk, knobH);
            int bx = 12 + mk + 10, bwm = Math.Min(200, masterW - bx - 12), bh = Math.Min(40, (rowH - 60) / 3);
            int by = 44 + (rowH - 52 - 3 * bh - 12) / 2;
            btnSave.SetBounds(bx, by, bwm, bh);
            btnLoad.SetBounds(bx, by + bh + 6, bwm, bh);
            btnReset.SetBounds(bx, by + 2 * (bh + 6), bwm, bh);
            y += rowH + gap;

            // --- Ecualizador ---
            int eqH = H - y - m;
            secEq.SetBounds(m, y, W - 2 * m, eqH);
            float sw = (secEq.Width - 24) / (float)eq.Length;
            for (int i = 0; i < eq.Length; i++)
                eq[i].SetBounds(12 + (int)(i * sw), 40, (int)Math.Ceiling(sw), eqH - 50);
            btnFlat.SetBounds(secEq.Width - 36 - 114, 4, 108, 30);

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
            var f = Theme.Font(34, true);
            for (int i = 4; i >= 1; i--)
                using (var b = new SolidBrush(Theme.A(Theme.Green, 18)))
                {
                    g.DrawString("OCTABASS", f, b, 14 - i, 12);
                    g.DrawString("OCTABASS", f, b, 14 + i, 12);
                    g.DrawString("OCTABASS", f, b, 14, 12 - i);
                    g.DrawString("OCTABASS", f, b, 14, 12 + i);
                }
            using (var b = new SolidBrush(Theme.Green)) g.DrawString("OCTABASS", f, b, 14, 12);
            using (var b = new SolidBrush(Theme.Dim)) g.DrawString("DSP  ·  restaurador de bajos", Theme.Font(12.5f, false), b, 18, 60);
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
            P.BassLpFreq = kLpF.Value; P.BassLpSlope = kLpS.Value;
            P.BassHpFreq = kHpF.Value; P.BassHpSlope = kHpS.Value;
            P.BassGainDb = kGain.Value; P.BassOn = btnBassOn.Checked;
            P.FineSemis = sFine.Value; P.GrainMs = kGrain.Value; P.Align = btnAlign.Checked;
            P.DetectHz = kDetect.Value; P.Stabilizer = kStab.Value; P.AttackMs = kAtt.Value; P.ReleaseMs = kRel.Value;
            P.VoiceHpFreq = kVHpF.Value; P.VoiceHpSlope = kVHpS.Value;
            P.MasterDb = kMaster.Value; P.Bypass = btnBypass.Checked;
            for (int i = 0; i < eq.Length; i++) P.Eq[i] = eq[i].Value;
            if (shared != null) shared.Write(P); // el plugin lo aplica en el siguiente bloque de audio
        }

        void ApplyParams(DspParams src)
        {
            loading = true;
            kLpF.Value = src.BassLpFreq; kLpS.Value = src.BassLpSlope;
            kHpF.Value = src.BassHpFreq; kHpS.Value = src.BassHpSlope;
            kGain.Value = src.BassGainDb;
            btnBassOn.Checked = src.BassOn; btnBassOn.Text = src.BassOn ? "ON" : "OFF"; btnBassOn.Invalidate();
            P.Mode = src.Mode >= 0 && src.Mode <= 2 ? src.Mode : 0;
            sFine.Value = src.FineSemis; kGrain.Value = src.GrainMs;
            btnAlign.Checked = src.Align; btnAlign.Invalidate();
            kDetect.Value = src.DetectHz; kStab.Value = src.Stabilizer; kAtt.Value = src.AttackMs; kRel.Value = src.ReleaseMs;
            kVHpF.Value = src.VoiceHpFreq; kVHpS.Value = src.VoiceHpSlope;
            kMaster.Value = src.MasterDb;
            btnBypass.Checked = src.Bypass; btnBypass.Invalidate();
            for (int i = 0; i < eq.Length; i++) eq[i].Value = src.Eq[i];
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
                hint = "OctaBass se integra en Windows mediante Equalizer APO (gratuito). Instálalo y vuelve a abrir OctaBass.";
                color = Theme.Red;
                btnActivate.Text = "DESCARGAR EQUALIZER APO";
            }
            else if (!active)
            {
                status = "○  Desactivado";
                hint = "Pulsa ACTIVAR EN WINDOWS y todo el audio del sistema pasará por OctaBass.";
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
                hint = "Reproduce algo. Si no reacciona, marca tus altavoces en el Configurator de Equalizer APO.";
                color = Theme.Lime;
                btnActivate.Text = "DESACTIVAR";
            }
            btnActivate.Checked = active;
            btnActivate.Accent = installed ? Theme.Green : Theme.Amber;
            btnActivate.Invalidate();
            if (lblStatus.Text != status) lblStatus.Text = status;
            if (lblStatus.ForeColor != color) lblStatus.ForeColor = color;
            if (lblHint.Text != hint) lblHint.Text = hint;
        }

        void UpdateMeters()
        {
            float ip = 0, op = 0;
            if (shared != null && Environment.TickCount - lastBeatTick < 1500) shared.TakePeaks(out ip, out op);
            meterIn.Push(ip);
            meterOut.Push(op);
        }

        // ------------------------------------------------------------------ presets

        void SavePreset()
        {
            Directory.CreateDirectory(PresetDir);
            using (var dlg = new SaveFileDialog { Filter = "Preset OctaBass (*.obp)|*.obp", DefaultExt = "obp", InitialDirectory = PresetDir })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var lines = new List<string> { "# OctaBass DSP preset v2" };
                Action<string, float> put = (k, v) => lines.Add(k + "=" + v.ToString(Inv));
                put("lpf", P.BassLpFreq); put("lps", P.BassLpSlope); put("hpf", P.BassHpFreq); put("hps", P.BassHpSlope);
                put("gain", P.BassGainDb); put("vhpf", P.VoiceHpFreq); put("vhps", P.VoiceHpSlope); put("master", P.MasterDb);
                put("mode", P.Mode); put("fine", P.FineSemis); put("grain", P.GrainMs); put("align", P.Align ? 1 : 0);
                put("detect", P.DetectHz); put("stab", P.Stabilizer); put("attack", P.AttackMs); put("release", P.ReleaseMs);
                lines.Add("bassOn=" + (P.BassOn ? "1" : "0"));
                for (int i = 0; i < 32; i++) put("eq" + i, P.Eq[i]);
                File.WriteAllLines(dlg.FileName, lines.ToArray());
            }
        }

        void LoadPreset()
        {
            Directory.CreateDirectory(PresetDir);
            using (var dlg = new OpenFileDialog { Filter = "Preset OctaBass (*.obp)|*.obp", InitialDirectory = PresetDir })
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
                    p.BassLpFreq = get("lpf", p.BassLpFreq); p.BassLpSlope = get("lps", p.BassLpSlope);
                    p.BassHpFreq = get("hpf", p.BassHpFreq); p.BassHpSlope = get("hps", p.BassHpSlope);
                    p.BassGainDb = get("gain", p.BassGainDb);
                    p.VoiceHpFreq = get("vhpf", p.VoiceHpFreq); p.VoiceHpSlope = get("vhps", p.VoiceHpSlope);
                    p.MasterDb = get("master", p.MasterDb);
                    p.Mode = (int)get("mode", p.Mode); p.FineSemis = get("fine", p.FineSemis); p.GrainMs = get("grain", p.GrainMs);
                    p.Align = get("align", 1) != 0; p.DetectHz = get("detect", p.DetectHz); p.Stabilizer = get("stab", p.Stabilizer);
                    p.AttackMs = get("attack", p.AttackMs); p.ReleaseMs = get("release", p.ReleaseMs);
                    p.BassOn = get("bassOn", 1) != 0;
                    p.Bypass = btnBypass.Checked;
                    for (int i = 0; i < 32; i++) p.Eq[i] = get("eq" + i, 0);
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
