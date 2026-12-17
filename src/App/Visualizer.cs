using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Nutz
{
    /// <summary>Foquito indicador (p. ej. clipping). Lit enciende la luz con el color LitColor.</summary>
    public class Led : NeonControl
    {
        public string Label = "!";
        public Color LitColor = Theme.Red;
        bool lit;

        public bool Lit
        {
            get { return lit; }
            set { if (value == lit) return; lit = value; Invalidate(); }
        }

        public void SetState(bool on, Color c)
        {
            if (on == lit && c == LitColor) return;
            lit = on; LitColor = c; Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            float d = Math.Min(Width, Height) - 4;
            var r = new RectangleF((Width - d) / 2, (Height - d) / 2, d, d);
            if (lit)
                for (int i = 3; i >= 1; i--)
                    using (var b = new SolidBrush(Theme.A(LitColor, 45)))
                        g.FillEllipse(b, RectangleF.Inflate(r, i * 1.5f, i * 1.5f));
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(r);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterPoint = new PointF(r.X + r.Width * 0.4f, r.Y + r.Height * 0.35f);
                    pg.CenterColor = lit ? Color.FromArgb(255, 255, 220, 200) : Color.FromArgb(70, 40, 36);
                    pg.SurroundColors = new[] { lit ? LitColor : Color.FromArgb(40, 16, 14) };
                    g.FillPath(pg, path);
                }
            }
            using (var p = new Pen(lit ? Theme.A(Color.White, 160) : Theme.A(Color.White, 60), 1.2f)) g.DrawEllipse(p, r);
            using (var b = new SolidBrush(lit ? Color.White : Theme.A(Color.White, 110)))
                g.DrawString(Label, Theme.Font(Math.Max(10, d * 0.55f), true), b, r, Theme.Center);
        }
    }

    /// <summary>
    /// Visualizador de espectro de 32 bandas (1/3 de octava, 20 Hz–20 kHz) en tiempo real.
    /// Subida y caída ajustables (por defecto subida instantánea y caída rápida: poca amortiguación).
    /// </summary>
    public class SpectrumView : NeonControl
    {
        public const int MaxBands = 32;
        int Bands = 32;                   // bandas mostradas: 8, 16 o 32 (se agrupan las 32 que calcula el plugin)
        public Color Accent = Theme.Green;
        public float RiseMs = 0;          // 0 = instantánea
        public float FallDbPerSec = 300;  // velocidad de caída
        public float RangeDb = 60;        // rango vertical
        public float GainDb = 0;          // desplazamiento de la escala
        public bool Peaks = true;         // marcas de pico

        readonly float[] level = new float[MaxBands], peak = new float[MaxBands];
        readonly int[] peakAge = new int[MaxBands];
        readonly string[] labels = new string[MaxBands];
        readonly float[] grouped = new float[MaxBands];

        public SpectrumView() { BandCount = 32; }

        /// <summary>Número de barras: 8, 16 o 32. Cada barra suma la energía de 32/n bandas de 1/3 de octava.</summary>
        public int BandCount
        {
            get { return Bands; }
            set
            {
                Bands = DspProcessor.NormBands(value);
                int g = MaxBands / Bands;
                var f = DspProcessor.Freqs(32);
                for (int i = 0; i < Bands; i++)
                {
                    double c = Math.Sqrt(f[i * g] * f[i * g + g - 1]);   // centro geométrico del grupo
                    labels[i] = c >= 1000 ? (c / 1000).ToString(c >= 9950 ? "0" : "0.#") + "k" : c.ToString("0");
                    level[i] = -120; peak[i] = -120; peakAge[i] = 0;
                }
                Invalidate();
            }
        }

        /// <summary>Nueva lectura: energía media por banda (seno a 0 dBFS = 0,5) y tiempo transcurrido.</summary>
        public void Push(float[] ms, double dtMs)
        {
            double rise = RiseMs <= 0.5 ? 1 : 1 - Math.Exp(-dtMs / RiseMs);
            double fall = FallDbPerSec * dtMs / 1000;
            int g = MaxBands / Bands;
            for (int i = 0; i < Bands; i++)
            {
                double sum = 0;
                for (int j = 0; j < g; j++) sum += ms[i * g + j];
                grouped[i] = (float)sum;
            }
            for (int i = 0; i < Bands; i++)
            {
                double db = 10 * Math.Log10(Math.Max(1e-14, grouped[i] * 2)) + GainDb;
                double cur = level[i];
                cur = db > cur ? cur + (db - cur) * rise : Math.Max(db, cur - fall);
                level[i] = (float)Math.Max(-150, cur);
                if (level[i] >= peak[i]) { peak[i] = level[i]; peakAge[i] = 0; }
                else if ((peakAge[i] += (int)dtMs) > 700) peak[i] = (float)Math.Max(level[i], peak[i] - 40 * dtMs / 1000);
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            float labH = 16;
            var r = new RectangleF(34, 8, Width - 42, Height - 8 - labH - 4);
            using (var b = new SolidBrush(Theme.PlotBack)) g.FillRectangle(b, r);
            // rejilla en dB
            using (var p = new Pen(Theme.A(Theme.Dim, 50), 1))
            using (var tb = new SolidBrush(Theme.Dim))
            {
                int step = RangeDb > 60 ? 12 : 6;
                for (int db = 0; db <= RangeDb; db += step)
                {
                    float y = r.Top + r.Height * db / RangeDb;
                    g.DrawLine(p, r.Left, y, r.Right, y);
                    g.DrawString(db == 0 ? "0" : "-" + db, Theme.Font(9.5f, false), tb, new RectangleF(0, y - 8, 31, 16), new StringFormat { Alignment = StringAlignment.Far });
                }
            }
            float slot = r.Width / Bands, bw = Math.Max(2, slot * 0.72f);
            for (int i = 0; i < Bands; i++)
            {
                float x = r.Left + i * slot + (slot - bw) / 2;
                float t = Math.Max(0, Math.Min(1, (level[i] + RangeDb) / RangeDb));
                float h = r.Height * t;
                if (h >= 1)
                {
                    var bar = new RectangleF(x, r.Bottom - h, bw, h);
                    using (var lb = new LinearGradientBrush(new RectangleF(x, r.Top - 1, bw, r.Height + 2),
                                                            Color.FromArgb(255, Accent), Theme.A(Accent, 70), 90f))
                        g.FillRectangle(lb, bar);
                    using (var b = new SolidBrush(Theme.A(Color.White, 70))) g.FillRectangle(b, x, r.Bottom - h, bw, Math.Min(2, h));
                }
                if (Peaks)
                {
                    float tp = Math.Max(0, Math.Min(1, (peak[i] + RangeDb) / RangeDb));
                    if (tp > 0.01f)
                        using (var b = new SolidBrush(Theme.A(Color.White, 200))) g.FillRectangle(b, x, r.Bottom - r.Height * tp - 2, bw, 2);
                }
                if (i % 2 == 0 || slot > 26)
                    using (var b = new SolidBrush(Theme.Dim))
                        g.DrawString(labels[i], Theme.Font(9.5f, false), b, new RectangleF(x - 12, r.Bottom + 3, bw + 24, labH), Theme.Center);
            }
        }
    }

    /// <summary>Ventana ⚙ del visualizador: movimiento de las barras.</summary>
    public class VizForm : Form
    {
        public readonly Knob Rise, Fall, Range, Gain;
        public readonly NeonButton PeaksBtn;
        public readonly NeonButton[] BandBtns = new NeonButton[3];
        static readonly int[] BandChoices = { 8, 16, 32 };
        int bands = 32;
        public event EventHandler Changed;

        /// <summary>Número de bandas elegido (8, 16 o 32).</summary>
        public int Bands
        {
            get { return bands; }
            set
            {
                bands = DspProcessor.NormBands(value);
                for (int i = 0; i < BandBtns.Length; i++) { BandBtns[i].Checked = BandChoices[i] == bands; BandBtns[i].Invalidate(); }
            }
        }
        readonly Section panel;

        public VizForm(Color accent)
        {
            L.Bind(this, "Visualizador — ajustes");
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(600, 250);
            panel = new Section { Title = "VISUALIZADOR", Accent = accent, Bounds = new Rectangle(10, 10, 580, 230) };
            Controls.Add(panel);
            EventHandler fire = (s, e) => { var h = Changed; if (h != null) h(this, EventArgs.Empty); };
            Func<string, float, float, float, float, Func<float, string>, string, Knob> mk = (title, min, max, step, def, fmt, tip) =>
            {
                var k = new Knob { Title = title, Min = min, Max = max, Step = step, Default = def, Accent = accent, Format = fmt };
                k.Value = def;
                k.ValueChanged += fire;
                L.Tip(null, k, () => L.T(tip) + L.T("\nClic en el número para escribirlo · doble clic = por defecto."));
                panel.Controls.Add(k);
                return k;
            };
            Rise = mk("SUBIDA", 0, 100, 1, 0, v => v < 0.5f ? "instant." : v.ToString("0") + " ms",
                "Suavizado al subir. 0 = instantánea (lo más fiel a la música).");
            Fall = mk("CAÍDA", 20, 1000, 10, 300, v => v.ToString("0") + " dB/s",
                "Velocidad con que bajan las barras. Más alto = menos amortiguación (más rápido).");
            Range = mk("RANGO", 30, 96, 6, 60, v => v.ToString("0") + " dB", "Rango vertical de la escala.");
            Gain = mk("GANANCIA", -12, 24, 1, 0, v => (v > 0 ? "+" : "") + v.ToString("0") + " dB",
                "Sube o baja las barras (solo la vista, no el sonido).");
            Knob[] ks = { Rise, Fall, Range, Gain };
            for (int i = 0; i < ks.Length; i++) ks[i].SetBounds(14 + i * 140, 44, 130, 176);
            PeaksBtn = new NeonButton { Text = "PICOS", Accent = accent, Toggle = true, Checked = true, FontPx = 12 };
            PeaksBtn.Click += fire;
            L.Tip(null, PeaksBtn, () => L.T("Marcas de pico sobre cada barra."));
            PeaksBtn.SetBounds(580 - 110, 4, 100, 30);
            panel.Controls.Add(PeaksBtn);
            var lbl = new Label { Text = "BANDAS", AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Dim,
                                  Font = Theme.Font(11, true), TextAlign = ContentAlignment.MiddleRight };
            lbl.SetBounds(180, 6, 76, 26);
            L.Bind(lbl, "BANDAS");
            panel.Controls.Add(lbl);
            for (int i = 0; i < BandChoices.Length; i++)
            {
                int n = BandChoices[i];
                var b = new NeonButton { Text = n.ToString(), Accent = accent, Toggle = true, Checked = n == 32, FontPx = 12 };
                b.Click += (s, e) => { Bands = n; fire(s, e); };
                L.Tip(null, b, () => L.T("Visualizador de ") + n + L.T(" bandas."));
                b.SetBounds(262 + i * 44, 4, 40, 30);
                BandBtns[i] = b;
                panel.Controls.Add(b);
            }
        }

        public void SetAccent(Color c) { PopupColors.Apply(panel, c); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
    }

    /// <summary>Ventana ⚙ del ecualizador: ganancia máxima de los deslizadores (±0–100 dB).</summary>
    public class EqGainForm : Form
    {
        public readonly Knob MaxGain;
        public readonly NeonButton BtnExact, BtnWide, BtnIndep, BtnLinked;
        /// <summary>Botones 8 / 16 / 32 del número de bandas (los conecta la ventana principal).</summary>
        public readonly NeonButton[] BandBtns = new NeonButton[3];
        public event EventHandler Changed;
        readonly Section panel;

        /// <summary>Refuerzo AMPLIO (true) o EXACTO (false).</summary>
        public bool Wide
        {
            get { return BtnWide.Checked; }
            set { BtnWide.Checked = value; BtnExact.Checked = !value; BtnWide.Invalidate(); BtnExact.Invalidate(); }
        }

        /// <summary>Deslizadores LIGADOS (true) o INDEPENDIENTES (false).</summary>
        public bool Linked
        {
            get { return BtnLinked.Checked; }
            set { BtnLinked.Checked = value; BtnIndep.Checked = !value; BtnLinked.Invalidate(); BtnIndep.Invalidate(); }
        }

        public EqGainForm(Color accent)
        {
            L.Bind(this, "Configuración de ganancia del EQ");
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(560, 330);
            panel = new Section { Title = "EQ · CONFIGURACIÓN", Accent = accent, Bounds = new Rectangle(10, 10, 540, 310) };
            Controls.Add(panel);
            MaxGain = new Knob { Title = "GANANCIA MÁX.", Min = 0, Max = DspParams.EqMaxLimit, Step = 1, Default = 12, Accent = accent,
                                 Format = v => "±" + v.ToString("0") + " dB" };
            MaxGain.Value = 12;
            MaxGain.ValueChanged += (s, e) => { var h = Changed; if (h != null) h(this, EventArgs.Empty); };
            L.Tip(null, MaxGain, () => L.T("Ganancia máxima de los deslizadores del ecualizador (0 a ±100 dB).\n") +
                L.T("Al reducirla, las bandas que la superen se recortan.\nClic en el número para escribirla · doble clic = ±12 dB."));
            MaxGain.SetBounds(20, 84, 150, 176);
            panel.Controls.Add(MaxGain);

            EventHandler fire = (s, e) => { var h = Changed; if (h != null) h(this, EventArgs.Empty); };
            Func<string, int, Label> label = (t, y) =>
            {
                var l = new Label { Text = t, AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Dim,
                                    Font = Theme.Font(11.5f, true), TextAlign = ContentAlignment.MiddleLeft };
                l.SetBounds(200, y, 320, 22);
                L.Bind(l, t);
                panel.Controls.Add(l);
                return l;
            };
            Func<string, int, int, int, string, NeonButton> btn = (t, x, y, w, tip) =>
            {
                var b = new NeonButton { Text = t, Accent = accent, Toggle = true, FontPx = 12 };
                b.SetBounds(x, y, w, 34);
                L.Tip(null, b, () => L.T(tip));
                panel.Controls.Add(b);
                return b;
            };
            label("BANDAS DEL ECUALIZADOR", 50);
            int[] counts = { 8, 16, 32 };
            for (int i = 0; i < 3; i++)
                BandBtns[i] = btn(counts[i].ToString(), 200 + i * 106, 76, 98, "Ecualizador de " + counts[i] + " bandas." + "\n" + "Al cambiar, la curva actual se adapta a las nuevas bandas.");
            label("TIPO DE REFUERZO DE CADA BANDA", 130);
            BtnExact = btn("EXACTO", 200, 156, 150, "Cada deslizador actúa solo en su frecuencia: picos estrechos y precisos.");
            BtnWide = btn("AMPLIO", 360, 156, 150, "Cada deslizador actúa en su frecuencia y en las vecinas (sin llegar a las\nde los siguientes deslizadores): curva más suave.");
            label("COMPORTAMIENTO DE LOS DESLIZADORES", 210);
            BtnIndep = btn("INDEPENDIENTES", 200, 236, 150, "Cada deslizador se mueve solo.");
            BtnLinked = btn("LIGADOS", 360, 236, 150, "Al mover un deslizador, arrastra a sus vecinos (la mitad del movimiento).");
            BtnExact.Click += (s, e) => { Wide = false; fire(s, e); };
            BtnWide.Click += (s, e) => { Wide = true; fire(s, e); };
            BtnIndep.Click += (s, e) => { Linked = false; fire(s, e); };
            BtnLinked.Click += (s, e) => { Linked = true; fire(s, e); };
            Wide = false; Linked = false;
        }

        public void SetAccent(Color c) { PopupColors.Apply(panel, c); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
    }
}
