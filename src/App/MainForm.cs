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
        static readonly string PresetDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OctaBass", "Presets");

        readonly DspParams P = new DspParams();
        SharedState shared;
        bool loading;

        NeonButton btnActivate, btnBypass, btnBassOn, btnSave, btnLoad, btnReset, btnFlat;
        Label lblStatus, lblHint;
        LevelMeter meterIn, meterOut;
        Section secBass, secVoice, secMaster, secEq;
        Knob kLpF, kLpS, kHpF, kHpS, kGain, kVHpF, kVHpS, kMaster;
        readonly EqSlider[] eq = new EqSlider[DspProcessor.Bands];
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
            MinimumSize = new Size(1000, 620);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1180, 720);
            Icon = MakeIcon();

            BuildTopBar();
            BuildSections();
            BuildEq();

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
            lblStatus = new Label { AutoSize = false, ForeColor = Theme.Text, BackColor = Color.Transparent, Font = Theme.Font(14, true), TextAlign = ContentAlignment.BottomLeft };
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

        Knob AddKnob(Control parent, string title, float min, float max, float step, float def, Color accent, Func<float, string> fmt)
        {
            var k = new Knob { Title = title, Min = min, Max = max, Step = step, Default = def, Accent = accent, Format = fmt };
            k.Value = def;
            k.ValueChanged += (s, e) => ParamsChanged();
            parent.Controls.Add(k);
            return k;
        }

        static string Hz(float v) { return v.ToString("0") + " Hz"; }
        static string Slope(float v) { return "-" + v.ToString("0") + " dB/oct"; }
        static string Db(float v) { return (v > 0 ? "+" : "") + v.ToString("0.0") + " dB"; }

        void BuildSections()
        {
            secBass = new Section { Title = "BAJOS  ·  OCTAVA −12", Accent = Theme.Green };
            secVoice = new Section { Title = "VOCES  ·  ORIGINAL", Accent = Theme.Aqua };
            secMaster = new Section { Title = "MASTER", Accent = Theme.Lime };
            Controls.AddRange(new Control[] { secBass, secVoice, secMaster });

            kLpF = AddKnob(secBass, "PASA BAJOS", 20, 100, 1, 70, Theme.Green, Hz);
            kLpS = AddKnob(secBass, "PENDIENTE LP", 6, 36, 6, 24, Theme.Green, Slope);
            kHpF = AddKnob(secBass, "PASA ALTOS", 0, 20, 1, 12, Theme.Green, v => v < 1 ? "OFF" : Hz(v));
            kHpS = AddKnob(secBass, "PENDIENTE HP", 6, 36, 6, 24, Theme.Green, Slope);
            kGain = AddKnob(secBass, "GANANCIA", -15, 15, 0.5f, 0, Theme.Green, Db);
            btnBassOn = new NeonButton { Text = "ON", Accent = Theme.Green, Toggle = true, Checked = true, FontPx = 12 };
            btnBassOn.Click += (s, e) => { btnBassOn.Text = btnBassOn.Checked ? "ON" : "OFF"; ParamsChanged(); };
            secBass.Controls.Add(btnBassOn);

            kVHpF = AddKnob(secVoice, "PASA ALTOS", 20, 100, 1, 40, Theme.Aqua, Hz);
            kVHpS = AddKnob(secVoice, "PENDIENTE", 6, 36, 6, 12, Theme.Aqua, Slope);

            kMaster = AddKnob(secMaster, "VOLUMEN", -30, 6, 0.5f, 0, Theme.Lime, Db);
            btnSave = new NeonButton { Text = "Guardar preset", Accent = Theme.Lime };
            btnSave.Click += (s, e) => SavePreset();
            btnLoad = new NeonButton { Text = "Cargar preset", Accent = Theme.Lime };
            btnLoad.Click += (s, e) => LoadPreset();
            btnReset = new NeonButton { Text = "Valores de fábrica", Accent = Theme.Dim };
            btnReset.Click += (s, e) =>
            {
                if (MessageBox.Show(this, "¿Restablecer todos los controles?", AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    ApplyParams(new DspParams());
            };
            secMaster.Controls.AddRange(new Control[] { btnSave, btnLoad, btnReset });
        }

        void BuildEq()
        {
            secEq = new Section { Title = "ECUALIZADOR  ·  32 BANDAS  ·  ±12 dB", Accent = Theme.Green };
            Controls.Add(secEq);
            for (int i = 0; i < eq.Length; i++)
            {
                double f = DspProcessor.BandFreqs[i];
                string lbl = f >= 1000 ? (f / 1000).ToString(f >= 9950 ? "0" : "0.#", Inv) + "k" : f.ToString("0");
                eq[i] = new EqSlider { FreqLabel = lbl };
                eq[i].ValueChanged += (s, e) => ParamsChanged();
                secEq.Controls.Add(eq[i]);
            }
            btnFlat = new NeonButton { Text = "EQ plano", Accent = Theme.Green, FontPx = 12 };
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
            lblHint.SetBounds(m + logoW, 46, Math.Max(50, right - m - logoW), 40);

            // Fila de perillas
            int rowH = Math.Max(190, Math.Min(340, (int)((H - topH - m) * 0.38)));
            int knobH = rowH - 48;
            int knobW = (int)(knobH * 0.8);
            int masterExtra = 170;
            int avail = W - 2 * m - 2 * gap;
            int needed = 8 * knobW + masterExtra + 3 * 24;
            if (needed > avail) { knobW = (avail - masterExtra - 72) / 8; knobH = Math.Min(knobH, (int)(knobW * 1.3)); }
            int spare = avail - (8 * knobW + masterExtra + 72);
            int bassW = 5 * knobW + 24 + spare * 5 / 9;
            int voiceW = 2 * knobW + 24 + spare * 2 / 9;
            int masterW = avail - bassW - voiceW;
            int y = topH;
            secBass.SetBounds(m, y, bassW, rowH);
            secVoice.SetBounds(m + bassW + gap, y, voiceW, rowH);
            secMaster.SetBounds(m + bassW + voiceW + 2 * gap, y, masterW, rowH);

            PlaceKnobs(secBass, new[] { kLpF, kLpS, kHpF, kHpS, kGain }, knobW, knobH, rowH);
            PlaceKnobs(secVoice, new[] { kVHpF, kVHpS }, knobW, knobH, rowH);
            btnBassOn.SetBounds(bassW - 70, 6, 60, 28);

            int mk = Math.Min(knobW, masterW - masterExtra - 10);
            kMaster.SetBounds(12, 40 + (rowH - 40 - knobH) / 2, mk, knobH);
            int bx = 12 + mk + 10, bw = Math.Min(200, masterW - bx - 12), bh = Math.Min(40, (rowH - 60) / 3);
            int by = 44 + (rowH - 52 - 3 * bh - 12) / 2;
            btnSave.SetBounds(bx, by, bw, bh);
            btnLoad.SetBounds(bx, by + bh + 6, bw, bh);
            btnReset.SetBounds(bx, by + 2 * (bh + 6), bw, bh);

            // Ecualizador
            int eqY = y + rowH + gap;
            int eqH = H - eqY - m;
            secEq.SetBounds(m, eqY, W - 2 * m, eqH);
            float sw = (secEq.Width - 24) / (float)eq.Length;
            for (int i = 0; i < eq.Length; i++)
                eq[i].SetBounds(12 + (int)(i * sw), 40, (int)Math.Ceiling(sw), eqH - 50);
            btnFlat.SetBounds(secEq.Width - 120, 4, 108, 32);

            ResumeLayout();
            Invalidate();
        }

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
            // Logotipo con resplandor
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

        void ParamsChanged()
        {
            if (loading) return;
            P.BassLpFreq = kLpF.Value; P.BassLpSlope = kLpS.Value;
            P.BassHpFreq = kHpF.Value; P.BassHpSlope = kHpS.Value;
            P.BassGainDb = kGain.Value; P.BassOn = btnBassOn.Checked;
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
            kVHpF.Value = src.VoiceHpFreq; kVHpS.Value = src.VoiceHpSlope;
            kMaster.Value = src.MasterDb;
            btnBypass.Checked = src.Bypass; btnBypass.Invalidate();
            for (int i = 0; i < eq.Length; i++) eq[i].Value = src.Eq[i];
            loading = false;
            ParamsChanged();
        }

        void LoadFromShared()
        {
            if (shared == null) return;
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
            btnActivate.Accent = active ? Theme.Green : installed ? Theme.Green : Theme.Amber;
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
                var lines = new List<string> { "# OctaBass DSP preset" };
                Action<string, float> put = (k, v) => lines.Add(k + "=" + v.ToString(Inv));
                put("lpf", P.BassLpFreq); put("lps", P.BassLpSlope); put("hpf", P.BassHpFreq); put("hps", P.BassHpSlope);
                put("gain", P.BassGainDb); put("vhpf", P.VoiceHpFreq); put("vhps", P.VoiceHpSlope); put("master", P.MasterDb);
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
