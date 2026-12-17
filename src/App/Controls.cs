using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Nutz
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(9, 10, 9);
        public static readonly Color PanelTop = Color.FromArgb(30, 33, 31);
        public static readonly Color PanelBottom = Color.FromArgb(17, 19, 18);
        public static readonly Color Border = Color.FromArgb(48, 54, 50);
        public static readonly Color Track = Color.FromArgb(36, 41, 38);
        public static readonly Color Text = Color.FromArgb(226, 236, 228);
        public static readonly Color Dim = Color.FromArgb(128, 140, 131);
        public static readonly Color Green = Color.FromArgb(57, 255, 20);    // verde radiactivo
        public static readonly Color Aqua = Color.FromArgb(0, 255, 170);     // voces
        public static readonly Color Lime = Color.FromArgb(212, 255, 0);     // master
        public static readonly Color Amber = Color.FromArgb(255, 184, 0);
        public static readonly Color Red = Color.FromArgb(255, 60, 60);

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        public static Font Font(float px, bool bold)
        {
            px = (float)Math.Max(6, Math.Round(px * 2) / 2);
            string key = px + (bold ? "b" : "");
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px, GraphicsUnit.Pixel);
                fonts[key] = f;
            }
            return f;
        }

        public static Color A(Color c, int alpha) { return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c); }

        public static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        /// <summary>Arco con resplandor neón.</summary>
        public static void GlowArc(Graphics g, Color c, RectangleF r, float start, float sweep, float width)
        {
            for (int i = 3; i >= 1; i--)
                using (var p = new Pen(A(c, 28), width + i * width * 0.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, r, start, sweep);
            using (var p = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(p, r, start, sweep);
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static readonly StringFormat Center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    }

    /// <summary>Control base con doble búfer y fondo transparente sobre los paneles.</summary>
    public class NeonControl : Control
    {
        public NeonControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }
    }

    /// <summary>
    /// Caja de texto flotante para escribir un valor con el teclado (Enter = aplicar, Esc = cancelar).
    /// Acepta coma o punto decimal y unidades ("45 Hz", "-6dB", "off").
    /// </summary>
    public static class ValueEntry
    {
        public static float? Parse(string s, float offValue)
        {
            if (s == null) return null;
            s = s.Trim().ToLowerInvariant();
            if (s == "off" || s == "apagado") return offValue;
            var sb = new System.Text.StringBuilder();
            foreach (char ch in s)
                if (char.IsDigit(ch) || ch == '-' || ch == '+' || ch == '.' || ch == ',') sb.Append(ch == ',' ? '.' : ch);
            float v;
            if (!float.TryParse(sb.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return null;
            if (s.EndsWith("k") || s.EndsWith("khz")) v *= 1000;
            return v;
        }

        /// <summary>Muestra la caja sobre el área indicada del control; commit recibe el texto escrito.</summary>
        public static void Begin(Control host, RectangleF area, string text, Color accent, Action<string> commit)
        {
            var parent = host.Parent;
            if (parent == null) return;
            int w = Math.Max(64, (int)area.Width), h = Math.Max(22, (int)area.Height);
            var p = parent.PointToClient(host.PointToScreen(new Point((int)(area.X + area.Width / 2 - w / 2), (int)(area.Y + area.Height / 2 - h / 2))));
            var tb = new TextBox
            {
                Text = text, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(10, 12, 11), ForeColor = accent,
                Font = Theme.Font(Math.Max(11, h * 0.55f), true), TextAlign = HorizontalAlignment.Center
            };
            tb.SetBounds(Math.Max(0, Math.Min(parent.ClientSize.Width - w, p.X)), p.Y, w, h);
            bool done = false;
            Action<bool> finish = ok =>
            {
                if (done) return;
                done = true;
                string t = tb.Text;
                parent.Controls.Remove(tb);
                tb.Dispose();
                if (ok) commit(t);
            };
            tb.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; finish(true); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; finish(false); }
            };
            tb.LostFocus += (s, e) => finish(true);
            parent.Controls.Add(tb);
            tb.BringToFront();
            tb.Focus();
            tb.SelectAll();
        }
    }

    /// <summary>Perilla de cristal: arrastrar arriba/abajo (Shift = fino), rueda, doble clic = valor por defecto.</summary>
    public class Knob : NeonControl
    {
        public string Title = "";
        public float Min, Max = 1, Step = 1, Default;
        public Color Accent = Theme.Green;
        public Func<float, string> Format = v => v.ToString("0");
        public bool Reverse;     // indicador de derecha a izquierda (perillas de pasa altos)
        public event EventHandler ValueChanged;

        float value, dragValue;
        bool dragging, hover;
        int lastY;

        public Knob() { Cursor = Cursors.SizeNS; Size = new Size(90, 120); }

        public float Value
        {
            get { return value; }
            set { SetValue(value); }
        }

        void SetValue(float v)
        {
            if (v < Min) v = Min;
            if (v > Max) v = Max;
            if (Step > 0) v = Min + (float)Math.Round((v - Min) / Step) * Step;
            if (Math.Abs(v - value) < 1e-6f) return;
            value = v;
            Invalidate();
            var h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (e.Y >= Height - Height * 0.17f && e.Clicks == 1) { BeginEntry(); return; }   // clic en el número: escribir el valor
            dragging = true; lastY = e.Y; dragValue = value; Capture = true; Focus();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            int dy = lastY - e.Y;
            lastY = e.Y;
            float sens = (ModifierKeys & Keys.Shift) != 0 ? 0.0012f : 0.006f;
            dragValue = Math.Max(Min, Math.Min(Max, dragValue + dy * (Max - Min) * sens));
            SetValue(dragValue);
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); SetValue(value + Math.Sign(e.Delta) * Step); }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); SetValue(Default); }

        /// <summary>Convierte el texto escrito en valor (por defecto: número; "off" = mínimo).</summary>
        public Func<string, float?> Parse;

        public void BeginEntry()
        {
            float valueH = Height * 0.17f;
            ValueEntry.Begin(this, new RectangleF(4, Height - valueH - 2, Width - 8, valueH + 4), Format(value), Accent, t =>
            {
                var v = Parse != null ? Parse(t) : ValueEntry.Parse(t, Min);
                if (v.HasValue) SetValue(v.Value);
            });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            Color acc = Enabled ? Accent : Color.FromArgb(70, 78, 72);
            float titleH = Height * 0.14f, valueH = Height * 0.17f;
            float d = Math.Min(Width * 0.86f, Height - titleH - valueH);
            var ring = new RectangleF((Width - d) / 2, titleH + 2, d, d);
            float t = (value - Min) / (Max - Min);
            float rw = Math.Max(2.5f, d * 0.05f);

            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(Title, Theme.Font(Math.Max(9, Height * 0.085f), true), b, new RectangleF(-10, 0, Width + 20, titleH), Theme.Center);

            // Marcas
            float cx = ring.X + d / 2, cy = ring.Y + d / 2;
            using (var p = new Pen(Theme.A(Theme.Dim, 110), 1.2f))
                for (int i = 0; i <= 10; i++)
                {
                    double a = (135 + 27 * i) * Math.PI / 180;
                    float r1 = d / 2 + rw * 0.6f, r2 = r1 + d * 0.045f;
                    g.DrawLine(p, cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1, cx + (float)Math.Cos(a) * r2, cy + (float)Math.Sin(a) * r2);
                }

            // Pista y arco de valor (bipolar si el rango cruza 0)
            var arcR = RectangleF.Inflate(ring, -rw / 2, -rw / 2);
            using (var p = new Pen(Theme.Track, rw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, arcR, 135, 270);
            // Reverse (pasa altos): el indicador se rellena desde el máximo hacia el valor (derecha → izquierda)
            float t0 = Reverse ? 1 : (Min < 0 && Max > 0) ? -Min / (Max - Min) : 0;
            float sweep = 270 * Math.Abs(t - t0);
            if (sweep > 0.5f) Theme.GlowArc(g, acc, arcR, 135 + 270 * Math.Min(t, t0), sweep, rw);

            // Cuerpo de cristal
            var body = RectangleF.Inflate(ring, -rw * 2.6f, -rw * 2.6f);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(body);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterPoint = new PointF(body.X + body.Width * 0.38f, body.Y + body.Height * 0.3f);
                    pg.CenterColor = Color.FromArgb(235, 78, 88, 82);
                    pg.SurroundColors = new[] { Color.FromArgb(250, 8, 10, 9) };
                    g.FillPath(pg, path);
                }
                // Reflejo interior del neón (cáustica inferior)
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterPoint = new PointF(body.X + body.Width * 0.5f, body.Bottom - body.Height * 0.12f);
                    pg.CenterColor = Theme.A(acc, hover ? 120 : 80);
                    pg.SurroundColors = new[] { Color.FromArgb(0, acc) };
                    g.FillPath(pg, path);
                }
            }
            // Borde de cristal
            using (var lb = new LinearGradientBrush(body, Color.FromArgb(170, 255, 255, 255), Color.FromArgb(25, 255, 255, 255), 90f))
            using (var p = new Pen(lb, Math.Max(1.2f, d * 0.012f)))
                g.DrawEllipse(p, body);
            // Brillo especular
            var spec = new RectangleF(body.X + body.Width * 0.17f, body.Y + body.Height * 0.06f, body.Width * 0.66f, body.Height * 0.42f);
            using (var lb = new LinearGradientBrush(new RectangleF(spec.X, spec.Y - 1, spec.Width, spec.Height + 2),
                                                    Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillEllipse(lb, spec);

            // Indicador luminoso
            double ang = (135 + 270 * t) * Math.PI / 180;
            float pr = body.Width / 2 * 0.72f, dot = Math.Max(3, d * 0.07f);
            float px = cx + (float)Math.Cos(ang) * pr, py = cy + (float)Math.Sin(ang) * pr;
            for (int i = 3; i >= 1; i--)
                using (var b = new SolidBrush(Theme.A(acc, 40)))
                    g.FillEllipse(b, px - dot / 2 - i * dot * 0.4f, py - dot / 2 - i * dot * 0.4f, dot + i * dot * 0.8f, dot + i * dot * 0.8f);
            using (var b = new SolidBrush(Color.FromArgb(240, 255, 255, 255))) g.FillEllipse(b, px - dot / 2, py - dot / 2, dot, dot);

            using (var b = new SolidBrush(acc))
                g.DrawString(Format(value), Theme.Font(Math.Max(11, Height * 0.11f), true), b,
                             new RectangleF(-10, Height - valueH, Width + 20, valueH), Theme.Center);
        }
    }

    /// <summary>Deslizador vertical de banda del ecualizador.</summary>
    /// <summary>Deslizador horizontal de ajuste fino (arrastrar, Shift = más fino, rueda, doble clic = por defecto).</summary>
    public class HSlider : NeonControl
    {
        public string Title = "";
        public float Min = -1, Max = 1, Step = 0.01f, Default, WheelStep = 0.05f;
        public Color Accent = Theme.Green;
        public Func<float, string> Format = v => v.ToString("0.00");
        public event EventHandler ValueChanged;
        float value, dragValue;
        bool dragging, hover;
        int lastX;

        public HSlider() { Cursor = Cursors.SizeWE; Size = new Size(300, 56); }

        /// <summary>Convierte el texto escrito en valor (por defecto: número).</summary>
        public Func<string, float?> Parse;

        public float Value { get { return value; } set { SetValue(value); } }

        void SetValue(float v)
        {
            v = Math.Max(Min, Math.Min(Max, v));
            if (Step > 0) v = Min + (float)Math.Round((v - Min) / Step) * Step;
            if (Math.Abs(v - value) < 1e-6f) return;
            value = v;
            Invalidate();
            var h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        RectangleF Track { get { return new RectangleF(12, Height * 0.55f, Width - 24, Math.Max(4, Height * 0.09f)); } }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            float fsz = Math.Max(10, Height * 0.2f);
            if (e.Y < fsz * 1.6f && e.X > Width / 2 && e.Clicks == 1)
            {
                ValueEntry.Begin(this, new RectangleF(Width - 150, 0, 142, fsz * 1.6f), Format(value), Accent, t =>
                {
                    var v = Parse != null ? Parse(t) : ValueEntry.Parse(t, Min);
                    if (v.HasValue) SetValue(v.Value);
                });
                return;
            }
            dragging = true; Capture = true; lastX = e.X; Focus();
            // clic fuera del tirador: saltar a esa posición
            var tr = Track;
            float tx = tr.X + (value - Min) / (Max - Min) * tr.Width;
            if (Math.Abs(e.X - tx) > 10) SetValue(Min + (e.X - tr.X) / tr.Width * (Max - Min));
            dragValue = value;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            int dx = e.X - lastX; lastX = e.X;
            float per = (Max - Min) / Track.Width * ((ModifierKeys & Keys.Shift) != 0 ? 0.15f : 1f);
            dragValue = Math.Max(Min, Math.Min(Max, dragValue + dx * per));
            SetValue(dragValue);
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); SetValue(value + Math.Sign(e.Delta) * WheelStep); }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); SetValue(Default); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            Color acc = Enabled ? Accent : Color.FromArgb(70, 78, 72);
            var tr = Track;
            float fs = Math.Max(10, Height * 0.2f);
            using (var b = new SolidBrush(Theme.Dim)) g.DrawString(Title, Theme.Font(fs, true), b, 8, 2);
            using (var b = new SolidBrush(acc))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Far };
                g.DrawString(Format(value), Theme.Font(fs * 1.15f, true), b, new RectangleF(0, 0, Width - 8, fs * 1.6f), sf);
            }
            using (var path = Theme.Round(tr, tr.Height / 2)) using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, path);
            // marcas: extremos y centro
            using (var p = new Pen(Theme.A(Theme.Dim, 120), 1))
                for (int i = 0; i <= 8; i++)
                {
                    float x = tr.X + tr.Width * i / 8f, h = i % 4 == 0 ? 7 : 4;
                    g.DrawLine(p, x, tr.Bottom + 3, x, tr.Bottom + 3 + h);
                }
            float t = (value - Min) / (Max - Min), t0 = (Min < 0 && Max > 0) ? -Min / (Max - Min) : 0;
            float x0 = tr.X + tr.Width * Math.Min(t, t0), x1 = tr.X + tr.Width * Math.Max(t, t0);
            if (x1 - x0 > 0.5f)
            {
                var bar = new RectangleF(x0, tr.Y, x1 - x0, tr.Height);
                for (int i = 3; i >= 1; i--)
                    using (var b = new SolidBrush(Theme.A(acc, 26))) g.FillRectangle(b, RectangleF.Inflate(bar, 0, i * tr.Height * 0.5f));
                using (var b = new SolidBrush(acc)) g.FillRectangle(b, bar);
            }
            // tirador de cristal
            float r = Math.Max(8, tr.Height * 1.9f), cx = tr.X + tr.Width * t, cy = tr.Y + tr.Height / 2;
            var knob = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(knob);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterPoint = new PointF(cx - r * 0.3f, cy - r * 0.35f);
                    pg.CenterColor = Color.FromArgb(240, 110, 122, 115);
                    pg.SurroundColors = new[] { Color.FromArgb(250, 12, 14, 13) };
                    g.FillPath(pg, path);
                }
            }
            using (var p = new Pen(hover || dragging ? acc : Theme.A(Color.White, 140), 1.4f)) g.DrawEllipse(p, knob);
            using (var b = new SolidBrush(acc)) g.FillEllipse(b, cx - r * 0.28f, cy - r * 0.28f, r * 0.56f, r * 0.56f);
        }
    }

    /// <summary>Muestra de color circular; al hacer clic abre el selector de colores.</summary>
    public class ColorSwatch : NeonControl
    {
        Color color = Theme.Green;
        bool hover;
        public event EventHandler ColorChanged;

        public ColorSwatch() { Cursor = Cursors.Hand; Size = new Size(26, 26); }
        public Color Color { get { return color; } set { color = value; Invalidate(); } }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Color c;
            if (ColorPicker.Pick(FindForm(), color, out c))
            {
                Color = c;
                var h = ColorChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            var r = new RectangleF(4, 4, Width - 9, Height - 9);
            if (hover)
                for (int i = 3; i >= 1; i--)
                    using (var p = new Pen(Theme.A(color, 45), i * 2)) g.DrawEllipse(p, r);
            using (var b = new SolidBrush(color)) g.FillEllipse(b, r);
            using (var lb = new LinearGradientBrush(r, Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillEllipse(lb, r.X + r.Width * 0.18f, r.Y + r.Height * 0.08f, r.Width * 0.64f, r.Height * 0.45f);
            using (var p = new Pen(Theme.A(Color.White, 170), 1.2f)) g.DrawEllipse(p, r);
        }
    }

    /// <summary>Selector de colores de Windows con una paleta de colores neón predefinida.</summary>
    static class ColorPicker
    {
        static int[] custom =
        {
            Bgr(57, 255, 20), Bgr(0, 255, 170), Bgr(212, 255, 0), Bgr(0, 229, 255), Bgr(255, 46, 147), Bgr(176, 38, 255),
            Bgr(255, 140, 0), Bgr(255, 234, 0), Bgr(255, 60, 60), Bgr(64, 128, 255), Bgr(255, 255, 255), Bgr(150, 255, 120),
            Bgr(0, 200, 120), Bgr(255, 110, 199), Bgr(120, 255, 240), Bgr(200, 200, 200)
        };

        static int Bgr(int r, int g, int b) { return r | (g << 8) | (b << 16); }

        public static bool Pick(IWin32Window owner, Color current, out Color result)
        {
            using (var dlg = new ColorDialog { Color = current, FullOpen = true, AnyColor = true, CustomColors = custom })
            {
                bool ok = dlg.ShowDialog(owner) == DialogResult.OK;
                custom = dlg.CustomColors;
                result = ok ? dlg.Color : current;
                return ok;
            }
        }
    }

    public class EqSlider : NeonControl
    {
        public float Min = -12, Max = 12;
        float Span { get { return Math.Max(Max - Min, 1e-3f); } }   // con ganancia máx. 0 el rango es nulo

        /// <summary>Cambia la ganancia máxima (±max dB) y recorta el valor actual si queda fuera.</summary>
        public void SetRange(float max)
        {
            Min = -max; Max = max;
            Set(value);
            Invalidate();
        }
        public string FreqLabel = "";
        public bool ShowLabel = true;
        public Color Accent = Theme.Green;
        Color Acc { get { return Enabled ? Accent : Color.FromArgb(70, 78, 72); } }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        public event EventHandler ValueChanged;
        float value;
        bool dragging, hover;

        public EqSlider() { Cursor = Cursors.Hand; Size = new Size(30, 250); }

        public float Value { get { return value; } set { Set(value); } }

        float LabelH { get { return Math.Max(16, Height * 0.07f); } }
        RectangleF Track
        {
            get
            {
                float w = Math.Max(4, Width * 0.14f);
                return new RectangleF(Width / 2f - w / 2, LabelH + 8, w, Height - 2 * LabelH - 16);
            }
        }

        void Set(float v)
        {
            v = Math.Max(Min, Math.Min(Max, (float)Math.Round(v * 2) / 2f));
            if (Math.Abs(v - value) < 1e-4f) return;
            value = v;
            Invalidate();
            var h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        void FromY(int y)
        {
            var tr = Track;
            Set(Min + (1 - (y - tr.Top) / tr.Height) * Span);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y < LabelH && e.Clicks == 1)
            {
                ValueEntry.Begin(this, new RectangleF(-14, 0, Width + 28, LabelH + 6), value.ToString("0.#"), Accent, t =>
                {
                    var v = ValueEntry.Parse(t, 0);
                    if (v.HasValue) Set(v.Value);
                });
                return;
            }
            if (e.Button == MouseButtons.Left) { dragging = true; Capture = true; FromY(e.Y); }
            else if (e.Button == MouseButtons.Right) Set(0);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) FromY(e.Y); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Set(value + Math.Sign(e.Delta) * 0.5f); }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); Set(0); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            var tr = Track;
            float zeroY = tr.Top + tr.Height / 2f;
            float y = tr.Top + (1 - (value - Min) / Span) * tr.Height;
            float fs = Math.Max(9, Math.Min(Width * 0.36f, Height * 0.045f));

            using (var path = Theme.Round(tr, tr.Width / 2))
            using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, path);
            using (var p = new Pen(Theme.A(Theme.Dim, 60))) g.DrawLine(p, 2, zeroY, Width - 2, zeroY);

            if (value != 0)
            {
                var bar = new RectangleF(tr.X, Math.Min(y, zeroY), tr.Width, Math.Abs(y - zeroY));
                for (int i = 3; i >= 1; i--)
                    using (var b = new SolidBrush(Theme.A(Acc, 26)))
                        g.FillRectangle(b, RectangleF.Inflate(bar, i * tr.Width * 0.45f, 0));
                using (var b = new SolidBrush(Acc)) g.FillRectangle(b, bar);
            }

            // Tirador de cristal
            float th = Math.Max(9, Width * 0.38f), tw = Math.Max(14, Width * 0.78f);
            var thumb = new RectangleF(Width / 2f - tw / 2, y - th / 2, tw, th);
            using (var path = Theme.Round(thumb, th * 0.35f))
            {
                using (var lb = new LinearGradientBrush(thumb, Color.FromArgb(235, 96, 106, 100), Color.FromArgb(245, 18, 21, 19), 90f))
                    g.FillPath(lb, path);
                using (var p = new Pen(value != 0 || hover ? Acc : Theme.A(Color.White, 120), 1.2f)) g.DrawPath(p, path);
            }
            using (var p = new Pen(Theme.A(Color.White, 150), 1)) g.DrawLine(p, thumb.X + 3, thumb.Y + 2, thumb.Right - 3, thumb.Y + 2);

            string v = value == 0 ? "0" : (value > 0 ? "+" : "") + value.ToString("0.#");
            using (var b = new SolidBrush(value == 0 ? Theme.Dim : Acc))
                g.DrawString(v, Theme.Font(fs, value != 0), b, new RectangleF(-8, 0, Width + 16, LabelH), Theme.Center);
            if (ShowLabel)
            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(FreqLabel, Theme.Font(fs, false), b, new RectangleF(-10, Height - LabelH, Width + 20, LabelH), Theme.Center);
        }
    }

    /// <summary>Medidor LED horizontal (-48..0 dBFS).</summary>
    /// <summary>
    /// Medidor de carga de CPU con el mismo estilo de segmentos que IN/OUT: barra = carga media,
    /// segmento blanco = pico, porcentaje a la derecha. Verde &lt; 50 %, ámbar &lt; 80 %, rojo después.
    /// </summary>
    public class CpuMeter : NeonControl
    {
        float avg = -1, peak;
        bool late;

        /// <summary>avg y peak en fracción (1 = 100 %); avg &lt; 0 = sin datos.</summary>
        public void Set(float avgLoad, float peakLoad, bool lateBlocks)
        {
            avg = avgLoad; peak = peakLoad; late = lateBlocks;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            float lw = Height * 2.4f, tw = Height * 3.2f;
            using (var b = new SolidBrush(late ? Theme.Red : Theme.Dim))
                g.DrawString("CPU", Theme.Font(Height * 0.7f, true), b, new RectangleF(0, 0, lw, Height), Theme.Center);
            int segs = 20;
            float sw = (Width - lw - tw) / segs;
            int peakSeg = avg < 0 ? -1 : Math.Min(segs - 1, (int)(Math.Min(peak, 1) * segs - 1e-4));
            for (int i = 0; i < segs; i++)
            {
                double from = (double)i / segs;
                Color c = from >= 0.8 ? Theme.Red : from >= 0.5 ? Theme.Amber : Theme.Green;
                bool on = avg >= 0 && avg > from;
                using (var b = new SolidBrush(on ? c : Theme.A(c, 28)))
                    g.FillRectangle(b, lw + i * sw + 1, 2, sw - 2, Height - 4);
                if (i == peakSeg && !on)
                    using (var p = new Pen(Theme.A(Color.White, 200), 1.5f)) g.DrawRectangle(p, lw + i * sw + 1.5f, 2.5f, sw - 3, Height - 5);
            }
            string t = avg < 0 ? "—" : (avg * 100).ToString("0") + " %";
            Color tc = avg < 0 ? Theme.Dim : peak >= 0.8f || late ? Theme.Red : peak >= 0.5f ? Theme.Amber : Theme.Text;
            using (var b = new SolidBrush(tc))
                g.DrawString(t, Theme.Font(Height * 0.72f, true), b, new RectangleF(Width - tw, 0, tw, Height), new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
        }
    }

    public class LevelMeter : NeonControl
    {
        float level;
        public string Label = "";

        public void Push(float peak) { level = Math.Max(peak, level * 0.8f); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            float lw = Height * 2.4f;
            using (var b = new SolidBrush(Theme.Dim))
                g.DrawString(Label, Theme.Font(Height * 0.7f, true), b, new RectangleF(0, 0, lw, Height), Theme.Center);
            double db = 20 * Math.Log10(Math.Max(level, 1e-6));
            int segs = 24;
            float sw = (Width - lw) / segs;
            for (int i = 0; i < segs; i++)
            {
                double segDb = -48 + 48.0 * (i + 1) / segs;
                Color c = segDb > -3 ? Theme.Red : segDb > -12 ? Theme.Amber : Theme.Green;
                bool on = db >= segDb - 48.0 / segs;
                using (var b = new SolidBrush(on ? c : Theme.A(c, 28)))
                    g.FillRectangle(b, lw + i * sw + 1, 2, sw - 2, Height - 4);
            }
        }
    }

    /// <summary>Panel con degradado gris oscuro y línea de neón superior.</summary>
    public class Section : Panel
    {
        public string Title = "";
        public Color Accent = Theme.Green;
        /// <summary>Control seleccionado con el teclado (se dibuja un marco alrededor).</summary>
        public Control Highlight;

        public Section()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Back;
        }

        public float TitleHeight { get { return 34; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            g.Clear(Theme.Back);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Round(r, 10))
            {
                using (var lb = new LinearGradientBrush(new RectangleF(0, 0, Width, Height + 1), Theme.PanelTop, Theme.PanelBottom, 90f))
                    g.FillPath(lb, path);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
            for (int i = 3; i >= 1; i--)
                using (var p = new Pen(Theme.A(Accent, 30), 2 + i * 2)) g.DrawLine(p, 14, 1, Width - 14, 1);
            using (var p = new Pen(Accent, 2)) g.DrawLine(p, 14, 1, Width - 14, 1);
            using (var b = new SolidBrush(Accent)) g.DrawString(Title, Theme.Font(14, true), b, 14, 9);
            if (Highlight != null && Highlight.Visible && Highlight.Parent == this)
            {
                var hr = RectangleF.Inflate(Highlight.Bounds, 4, 4);
                using (var path = Theme.Round(hr, 7))
                {
                    for (int i = 3; i >= 1; i--)
                        using (var p = new Pen(Theme.A(Accent, 40), 1.5f + i * 2)) g.DrawPath(p, path);
                    using (var p = new Pen(Theme.A(Color.White, 220), 1.6f) { DashStyle = DashStyle.Dash }) g.DrawPath(p, path);
                }
            }
        }
    }

    /// <summary>Botón con borde neón; con Toggle=true funciona como interruptor.</summary>
    public class NeonButton : NeonControl
    {
        public Color Accent = Theme.Green;
        public bool Toggle, Checked;
        public float FontPx = 13;
        bool hover, down;

        public NeonButton() { Cursor = Cursors.Hand; Size = new Size(120, 32); }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        /// <summary>Pulsa el botón (teclado: Enter o Espacio).</summary>
        public void Press() { OnClick(EventArgs.Empty); }

        protected override void OnClick(EventArgs e)
        {
            if (Toggle) Checked = !Checked;
            Invalidate();
            base.OnClick(e);
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            var r = new RectangleF(3, 3, Width - 7, Height - 7);
            Color acc = Enabled ? Accent : Theme.Dim;
            bool lit = Checked || down;
            using (var path = Theme.Round(r, 7))
            {
                if (lit || hover)
                    for (int i = 3; i >= 1; i--)
                        using (var p = new Pen(Theme.A(acc, lit ? 40 : 22), i * 2.2f)) g.DrawPath(p, path);
                using (var lb = new LinearGradientBrush(new RectangleF(0, 0, Width, Height),
                        lit ? Theme.A(acc, 90) : Color.FromArgb(44, 49, 46), lit ? Theme.A(acc, 40) : Color.FromArgb(22, 25, 23), 90f))
                    g.FillPath(lb, path);
                using (var p = new Pen(acc, 1.4f)) g.DrawPath(p, path);
            }
            using (var b = new SolidBrush(lit ? Color.White : Enabled ? Theme.Text : Theme.Dim))
                g.DrawString(Text, Theme.Font(FontPx, true), b, r, Theme.Center);
        }
    }
}
