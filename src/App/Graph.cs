using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Nutz
{
    /// <summary>Deslizador vertical genérico con pasos (p. ej. pendientes de filtro).</summary>
    public class VSlider : NeonControl
    {
        public string Title = "";
        public float Min = 6, Max = 36, Step = 6, Default = 24;
        public float WheelStep;                 // 0 = Step
        public Func<string, float?> Parse;      // texto escrito → valor (por defecto: número, en valor absoluto)
        public Color Accent = Theme.Green;
        public Func<float, string> Format = v => v.ToString("0");
        public event EventHandler ValueChanged;
        float value = 24;
        bool dragging, hover;

        public VSlider() { Cursor = Cursors.Hand; Size = new Size(50, 150); }

        public float Value { get { return value; } set { Set(value); } }

        float TitleH { get { return Math.Max(16, Height * 0.13f); } }
        float ValueH { get { return Math.Max(18, Height * 0.15f); } }
        RectangleF Track
        {
            get
            {
                float w = Math.Max(5, Width * 0.12f);
                return new RectangleF(Width / 2f - w / 2, TitleH + 10, w, Height - TitleH - ValueH - 20);
            }
        }

        void Set(float v)
        {
            v = Math.Max(Min, Math.Min(Max, v));
            if (Step > 0) v = Min + (float)Math.Round((v - Min) / Step) * Step;
            v = Math.Max(Min, Math.Min(Max, v));   // el máximo (p. ej. 100) puede no ser múltiplo del paso
            if (Math.Abs(v - value) < 1e-5f) return;
            value = v;
            Invalidate();
            var h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        void FromY(int y)
        {
            var tr = Track;
            Set(Min + (1 - (y - tr.Top) / tr.Height) * (Max - Min));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y >= Height - ValueH && e.Clicks == 1)
            {
                // pendientes: se acepta "-48", "48" o "48 dB"
                ValueEntry.Begin(this, new RectangleF(-6, Height - ValueH - 2, Width + 12, ValueH + 4), Format(value), Accent, t =>
                {
                    if (Parse != null) { var p = Parse(t); if (p.HasValue) Set(p.Value); return; }
                    var v = ValueEntry.Parse(t, Min);
                    if (v.HasValue) Set(Math.Abs(v.Value));
                });
                return;
            }
            if (e.Button == MouseButtons.Left) { dragging = true; Capture = true; FromY(e.Y); }
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) FromY(e.Y); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Set(value + Math.Sign(e.Delta) * (WheelStep > 0 ? WheelStep : Step)); }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); Set(Default); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            Color acc = Enabled ? Accent : Color.FromArgb(70, 78, 72);
            var tr = Track;
            float t = (value - Min) / (Max - Min);
            float y = tr.Bottom - t * tr.Height;

            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(Title, Theme.Font(Math.Max(9, Height * 0.07f), true), b, new RectangleF(-20, 0, Width + 40, TitleH), Theme.Center);

            // marcas de cada paso
            int steps = Math.Max(1, (int)Math.Round((Max - Min) / Step));
            float tick = Step;
            if (steps > 24) { steps = 8; tick = (Max - Min) / 8; }   // pasos muy finos: 8 divisiones
            using (var p = new Pen(Theme.A(Theme.Dim, 110), 1))
                for (int i = 0; i <= steps; i++)
                {
                    float yy = tr.Bottom - tr.Height * Math.Min(1f, i * tick / (Max - Min));
                    g.DrawLine(p, tr.X - 9, yy, tr.X - 4, yy);
                    g.DrawLine(p, tr.Right + 4, yy, tr.Right + 9, yy);
                }

            using (var path = Theme.Round(tr, tr.Width / 2)) using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, path);
            // con rango negativo/positivo, la barra sale del cero
            float y0 = Min < 0 && Max > 0 ? tr.Bottom - (-Min / (Max - Min)) * tr.Height : tr.Bottom;
            var bar = new RectangleF(tr.X, Math.Min(y, y0), tr.Width, Math.Abs(y0 - y));
            for (int i = 3; i >= 1; i--)
                using (var b = new SolidBrush(Theme.A(acc, 26))) g.FillRectangle(b, RectangleF.Inflate(bar, i * tr.Width * 0.5f, 0));
            using (var b = new SolidBrush(acc)) g.FillRectangle(b, bar);

            float th = Math.Max(10, Width * 0.24f), tw = Math.Max(18, Width * 0.62f);
            var thumb = new RectangleF(Width / 2f - tw / 2, y - th / 2, tw, th);
            using (var path = Theme.Round(thumb, th * 0.35f))
            {
                using (var lb = new LinearGradientBrush(thumb, Color.FromArgb(235, 96, 106, 100), Color.FromArgb(245, 18, 21, 19), 90f))
                    g.FillPath(lb, path);
                using (var p = new Pen(hover || dragging ? acc : Theme.A(Color.White, 140), 1.3f)) g.DrawPath(p, path);
            }

            using (var b = new SolidBrush(acc))
                g.DrawString(Format(value), Theme.Font(Math.Max(10, Height * 0.085f), true), b,
                             new RectangleF(-20, Height - ValueH, Width + 40, ValueH), Theme.Center);
        }
    }

    /// <summary>
    /// Gráfica de respuesta en frecuencia: bajos (sección activa), pasa altos de voces,
    /// curva del ecualizador y la curva resultante (bajos + voces, con el EQ aplicado).
    /// </summary>
    public class ResponseGraph : NeonControl
    {
        public DspParams Params;
        public Color BassColor = Theme.Green, VoiceColor = Theme.Aqua, EqColor = Theme.Green, TotalColor = Color.White;
        const double FMin = 10, FMax = 20000, DbMin = -30, DbMax = 36;
        const double Fs = 48000;
        const int Points = 360;

        readonly double[] freq = new double[Points], bass = new double[Points], voice = new double[Points],
                          eqc = new double[Points], total = new double[Points];
        readonly ButterworthFilter lp = new ButterworthFilter(), hp = new ButterworthFilter(), vhp = new ButterworthFilter();
        readonly Biquad[] peaks = new Biquad[DspProcessor.Bands];

        public ResponseGraph()
        {
            for (int i = 0; i < Points; i++) freq[i] = FMin * Math.Pow(FMax / FMin, i / (double)(Points - 1));
            for (int i = 0; i < peaks.Length; i++) peaks[i] = new Biquad();
            Cursor = Cursors.Cross;
        }

        static int Order(float db) { return DspProcessor.SlopeToOrder(db); }

        /// <summary>Recalcula las curvas a partir de los parámetros actuales.</summary>
        public void Recompute()
        {
            var P = Params;
            if (P == null) return;
            double lo, hi;
            var band = P.Active;   // CONTROL DE GRAVES (ORIGINAL) o CONTROL DE SUBGRAVES
            band.Edges(out lo, out hi);
            lp.Set(Fs, hi, Order(band.LpSlope), false);
            bool hpOn = lo >= 1;
            if (hpOn) hp.Set(Fs, lo, Order(band.HpSlope), true);
            double vf = Math.Min(P.VoiceTop, P.VoiceHpFreq);
            bool vOn = vf >= 1;
            if (vOn) vhp.Set(Fs, vf, Order(P.VoiceHpSlope), true);
            bool[] on = new bool[peaks.Length];
            int nb = DspProcessor.NormBands(P.EqBands);
            double[] bf = DspProcessor.Freqs(nb);
            double q = DspProcessor.QFor(nb, P.EqWide);
            for (int k = 0; k < peaks.Length; k++)
            {
                on[k] = P.EqOn && k < nb && Math.Abs(P.Eq[k]) > 0.05;
                if (on[k]) peaks[k].SetPeak(Fs, bf[k], q, P.Eq[k]);
            }
            double bg = Math.Pow(10, band.GainDb / 20) * DspProcessor.Makeup;
            double master = Math.Pow(10, P.MasterDb / 20);
            for (int i = 0; i < Points; i++)
            {
                double w = 2 * Math.PI * freq[i] / Fs;
                double hb = band.On ? lp.Magnitude(w) * (hpOn ? hp.Magnitude(w) : 1) * bg : 0;
                double hv = vOn ? vhp.Magnitude(w) : 1;
                double he = 1;
                for (int k = 0; k < peaks.Length; k++) if (on[k]) he *= peaks[k].Magnitude(w);
                bass[i] = Db(hb);
                voice[i] = Db(hv);
                eqc[i] = Db(he);
                total[i] = Db(Math.Sqrt(hb * hb + hv * hv) * he * master);
            }
            Invalidate();
        }

        static double Db(double m) { return 20 * Math.Log10(Math.Max(m, 1e-6)); }

        RectangleF Plot { get { return new RectangleF(34, 24, Width - 44, Height - 44); } }
        float X(double f) { var r = Plot; return r.X + (float)(Math.Log(f / FMin) / Math.Log(FMax / FMin)) * r.Width; }
        float Y(double db) { var r = Plot; db = Math.Max(DbMin, Math.Min(DbMax, db)); return r.Bottom - (float)((db - DbMin) / (DbMax - DbMin)) * r.Height; }

        PointF[] Curve(double[] db)
        {
            var pts = new PointF[Points];
            for (int i = 0; i < Points; i++) pts[i] = new PointF(X(freq[i]), Y(db[i]));
            return pts;
        }

        string hoverText;
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var r = Plot;
            if (!r.Contains(e.Location)) { hoverText = null; Invalidate(); return; }
            double f = FMin * Math.Pow(FMax / FMin, (e.X - r.X) / r.Width);
            int i = (int)Math.Round((Points - 1) * Math.Log(f / FMin) / Math.Log(FMax / FMin));
            i = Math.Max(0, Math.Min(Points - 1, i));
            hoverText = (f >= 1000 ? (f / 1000).ToString("0.0") + " kHz" : f.ToString("0") + " Hz") +
                        "   resultado " + total[i].ToString("+0.0;-0.0") + " dB";
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hoverText = null; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            var r = Plot;
            using (var b = new SolidBrush(Color.FromArgb(14, 16, 15))) g.FillRectangle(b, r);

            var small = Theme.Font(10, false);
            using (var grid = new Pen(Color.FromArgb(38, 44, 40)))
            using (var grid0 = new Pen(Color.FromArgb(70, 80, 74)))
            using (var tb = new SolidBrush(Theme.Dim))
            {
                foreach (double f in new double[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 })
                {
                    float x = X(f);
                    g.DrawLine(grid, x, r.Top, x, r.Bottom);
                    string s = f >= 1000 ? (f / 1000) + "k" : f.ToString();
                    g.DrawString(s, small, tb, new RectangleF(x - 20, r.Bottom + 2, 40, 14), Theme.Center);
                }
                foreach (double f in new double[] { 30, 40, 60, 70, 80, 90 })
                    using (var p = new Pen(Color.FromArgb(28, 33, 30))) g.DrawLine(p, X(f), r.Top, X(f), r.Bottom);
                for (int db = -24; db <= 36; db += 12)
                {
                    float y = Y(db);
                    g.DrawLine(db == 0 ? grid0 : grid, r.Left, y, r.Right, y);
                    g.DrawString((db > 0 ? "+" : "") + db, small, tb, new RectangleF(0, y - 7, 30, 14), new StringFormat { Alignment = StringAlignment.Far });
                }
            }
            // zona de trabajo del pasa banda (0–tope)
            using (var b = new SolidBrush(Theme.A(BassColor, 14))) g.FillRectangle(b, r.Left, r.Top, X(Params != null ? Params.Active.Top : 100) - r.Left, r.Height);

            g.SetClip(r);
            // curva del EQ (punteada)
            using (var p = new Pen(Theme.A(EqColor, 160), 1.3f) { DashStyle = DashStyle.Dash }) g.DrawLines(p, Curve(eqc));
            // voces
            using (var p = new Pen(VoiceColor, 1.8f)) g.DrawLines(p, Curve(voice));
            // pasa banda del bajo, relleno suave
            var bp = Curve(bass);
            using (var path = new GraphicsPath())
            {
                path.AddLines(bp);
                path.AddLine(bp[Points - 1], new PointF(r.Right, r.Bottom));
                path.AddLine(new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom));
                using (var b = new SolidBrush(Theme.A(BassColor, 40))) g.FillPath(b, path);
            }
            using (var p = new Pen(BassColor, 2f)) g.DrawLines(p, bp);
            // resultado con resplandor
            var tp = Curve(total);
            for (int i = 3; i >= 1; i--)
                using (var p = new Pen(Theme.A(TotalColor, 30), 1.5f + i * 2.2f)) g.DrawLines(p, tp);
            using (var p = new Pen(TotalColor, 2.2f)) g.DrawLines(p, tp);
            g.ResetClip();

            // leyenda
            float lx = r.Left + 6, ly = 4;
            var lf = Theme.Font(11, true);
            Action<string, Color, bool> item = (txt, c, dash) =>
            {
                using (var p = new Pen(c, 2.2f) { DashStyle = dash ? DashStyle.Dash : DashStyle.Solid }) g.DrawLine(p, lx, ly + 8, lx + 16, ly + 8);
                using (var b = new SolidBrush(Theme.Text)) g.DrawString(txt, lf, b, lx + 20, ly);
                lx += 26 + g.MeasureString(txt, lf).Width;
            };
            item("Bajos", BassColor, false);
            item("Voces", VoiceColor, false);
            item("EQ", EqColor, true);
            item("Resultado", TotalColor, false);
            if (hoverText != null)
                using (var b = new SolidBrush(Theme.Text))
                    g.DrawString(hoverText, lf, b, new RectangleF(r.Left, r.Top + 4, r.Width - 6, 18), new StringFormat { Alignment = StringAlignment.Far });
        }
    }

    /// <summary>Ventana emergente con las propiedades del limitador.</summary>
    public class LimiterForm : Form
    {
        public readonly Knob Ceil, Attack, Release, Hold;
        readonly Section panel;

        /// <summary>Aplica el color de la sección MASTER a toda la ventana.</summary>
        public void SetAccent(Color c) { PopupColors.Apply(panel, c); }
        public event EventHandler Changed;

        public LimiterForm(Color accent)
        {
            Text = "Limitador — ajustes";
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(560, 240);
            DoubleBuffered = true;

            var sec = new Section { Title = "LIMITADOR", Accent = accent, Bounds = new Rectangle(10, 10, 540, 220) };
            panel = sec;
            Controls.Add(sec);
            Func<string, float, float, float, float, Func<float, string>, string, Knob> mk = (title, min, max, step, def, fmt, tip) =>
            {
                var k = new Knob { Title = title, Min = min, Max = max, Step = step, Default = def, Accent = accent, Format = fmt };
                k.Value = def;
                k.ValueChanged += (s, e) => { var h = Changed; if (h != null) h(this, EventArgs.Empty); };
                new ToolTip().SetToolTip(k, tip);
                sec.Controls.Add(k);
                return k;
            };
            Ceil = mk("TECHO", -12, 0, 0.1f, -0.3f, v => v.ToString("0.0") + " dB", "Nivel máximo de salida. La señal nunca lo supera.");
            Attack = mk("ATAQUE", 0.5f, 20, 0.5f, 5, v => v.ToString("0.0") + " ms", "Tiempo en que la ganancia baja suavemente ANTES de cada pico\n(el limitador mira el audio por adelantado: añade este retardo).\nMás largo = más limpio; nunca recorta.");
            Release = mk("LIBERACIÓN", 10, 1000, 5, 250, v => v.ToString("0") + " ms", "Rapidez con que se recupera la ganancia tras el pico.\nCorta = más volumen percibido; larga = más natural.");
            Hold = mk("RETENCIÓN", 0, 200, 1, 50, v => v.ToString("0") + " ms", "Tiempo que se mantiene la reducción antes de liberarla.\nDebe cubrir un ciclo del bajo más grave (40–60 ms) para no distorsionar.");
            Knob[] ks = { Ceil, Attack, Release, Hold };
            for (int i = 0; i < ks.Length; i++) ks[i].SetBounds(14 + i * 130, 44, 120, 160);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
    }

    /// <summary>Colorea una sección de ventana emergente y todos sus controles.</summary>
    public static class PopupColors
    {
        public static void Apply(Section sec, Color c)
        {
            if (sec == null) return;
            sec.Accent = c;
            foreach (Control ctl in sec.Controls)
            {
                var k = ctl as Knob; if (k != null) k.Accent = c;
                var v = ctl as VSlider; if (v != null) v.Accent = c;
                var b = ctl as NeonButton; if (b != null) b.Accent = c;
                ctl.Invalidate();
            }
            sec.Invalidate();
        }
    }

    /// <summary>Ventana emergente de configuración de un filtro: frecuencia tope y pendiente máxima.</summary>
    public class TopForm : Form
    {
        public readonly Knob Freq, Slope;
        Section panel;

        /// <summary>Aplica el color de la sección dueña a toda la ventana.</summary>
        public void SetAccent(Color c) { PopupColors.Apply(panel, c); }
        public event EventHandler Changed;

        public TopForm(string title, string section, float min, float max, float def, string tip, Color accent)
        {
            Text = title;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(380, 240);
            DoubleBuffered = true;
            var sec = new Section { Title = section, Accent = accent, Bounds = new Rectangle(10, 10, 360, 220) };
            panel = sec;
            Controls.Add(sec);
            EventHandler fire = (s, e) => { var h = Changed; if (h != null) h(this, EventArgs.Empty); };
            Freq = new Knob { Title = "FRECUENCIA TOPE", Min = min, Max = max, Step = 5, Default = def, Accent = accent,
                              Format = v => v.ToString("0") + " Hz" };
            Freq.Value = def;
            Freq.ValueChanged += fire;
            new ToolTip().SetToolTip(Freq, tip + "\nClic en el número para escribirlo.");
            Slope = new Knob { Title = "PENDIENTE MÁX.", Min = DspParams.SlopeMaxMin, Max = DspParams.SlopeMaxMax, Step = 2, Default = 36,
                               Accent = accent, Format = v => "-" + v.ToString("0") + " dB/oct" };
            Slope.Value = 36;
            Slope.ValueChanged += fire;
            new ToolTip().SetToolTip(Slope, "Pendiente más pronunciada que permiten los deslizadores (36 a 100 dB/oct).\nClic en el número para escribirla.");
            Freq.SetBounds(20, 44, 150, 166);
            Slope.SetBounds(190, 44, 150, 166);
            sec.Controls.Add(Freq);
            sec.Controls.Add(Slope);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
    }
}
