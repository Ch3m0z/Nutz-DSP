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
        public const int Bands = 32;
        public Color Accent = Theme.Green;
        public float RiseMs = 0;          // 0 = instantánea
        public float FallDbPerSec = 300;  // velocidad de caída
        public float RangeDb = 60;        // rango vertical
        public float GainDb = 0;          // desplazamiento de la escala
        public bool Peaks = true;         // marcas de pico

        readonly float[] level = new float[Bands], peak = new float[Bands];
        readonly int[] peakAge = new int[Bands];
        readonly string[] labels = new string[Bands];

        public SpectrumView()
        {
            for (int i = 0; i < Bands; i++) { level[i] = -120; peak[i] = -120; }
            var f = DspProcessor.Freqs(32);
            for (int i = 0; i < Bands; i++)
                labels[i] = f[i] >= 1000 ? (f[i] / 1000).ToString(f[i] >= 9950 ? "0" : "0.#") + "k" : f[i].ToString("0");
        }

        /// <summary>Nueva lectura: energía media por banda (seno a 0 dBFS = 0,5) y tiempo transcurrido.</summary>
        public void Push(float[] ms, double dtMs)
        {
            double rise = RiseMs <= 0.5 ? 1 : 1 - Math.Exp(-dtMs / RiseMs);
            double fall = FallDbPerSec * dtMs / 1000;
            for (int i = 0; i < Bands; i++)
            {
                double db = 10 * Math.Log10(Math.Max(1e-14, ms[i] * 2)) + GainDb;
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
            using (var b = new SolidBrush(Color.FromArgb(10, 12, 11))) g.FillRectangle(b, r);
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
        public event EventHandler Changed;
        readonly Section panel;

        public VizForm(Color accent)
        {
            Text = "Visualizador — ajustes";
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(600, 250);
            panel = new Section { Title = "VISUALIZADOR · MOVIMIENTO", Accent = accent, Bounds = new Rectangle(10, 10, 580, 230) };
            Controls.Add(panel);
            EventHandler fire = (s, e) => { var h = Changed; if (h != null) h(this, EventArgs.Empty); };
            Func<string, float, float, float, float, Func<float, string>, string, Knob> mk = (title, min, max, step, def, fmt, tip) =>
            {
                var k = new Knob { Title = title, Min = min, Max = max, Step = step, Default = def, Accent = accent, Format = fmt };
                k.Value = def;
                k.ValueChanged += fire;
                new ToolTip().SetToolTip(k, tip + "\nClic en el número para escribirlo · doble clic = por defecto.");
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
            new ToolTip().SetToolTip(PeaksBtn, "Marcas de pico sobre cada barra.");
            PeaksBtn.SetBounds(580 - 110, 4, 100, 30);
            panel.Controls.Add(PeaksBtn);
        }

        public void SetAccent(Color c) { PopupColors.Apply(panel, c); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
    }
}
