using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Nutz
{
    /// <summary>Logo de Nutʒ DSP: una nuez café sobre una onda senoidal azul.</summary>
    public static class Logo
    {
        public const string Name = "Nutʒ";
        public static readonly Color Brown = Color.FromArgb(196, 132, 74);
        public static readonly Color Blue = Color.FromArgb(70, 170, 255);

        /// <summary>Dibuja el emblema dentro del rectángulo r.</summary>
        public static void DrawEmblem(Graphics g, RectangleF r)
        {
            var oldSm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = Math.Min(r.Width, r.Height);
            float cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;

            // --- onda senoidal azul (detrás de la nuez)
            var pts = new PointF[96];
            float amp = s * 0.24f, x0 = r.Left + s * 0.06f, ww = s * 0.88f;
            for (int i = 0; i < pts.Length; i++)
            {
                float t = i / (float)(pts.Length - 1);
                pts[i] = new PointF(x0 + t * ww, cy + amp * (float)Math.Sin(2 * Math.PI * 2 * t));
            }
            Func<float, Pen> wave = wdt => new Pen(Color.Black, wdt) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            using (var p = wave(s * 0.13f)) { p.Color = Color.FromArgb(50, Blue); g.DrawLines(p, pts); }
            using (var p = wave(s * 0.07f)) { p.Color = Color.FromArgb(150, Blue); g.DrawLines(p, pts); }
            using (var p = wave(s * 0.03f)) { p.Color = Color.FromArgb(170, 225, 255); g.DrawLines(p, pts); }

            // --- nuez: contorno redondeado e irregular (cáscara rugosa), algo más estrecha arriba
            float rx = s * 0.25f, ry = s * 0.29f;
            var outline = new PointF[120];
            for (int i = 0; i < outline.Length; i++)
            {
                double th = 2 * Math.PI * i / outline.Length;
                double bump = 1 + 0.035 * Math.Sin(11 * th) + 0.02 * Math.Sin(17 * th + 1.3);
                double taper = 1 - 0.10 * Math.Max(0, -Math.Sin(th));   // arriba (sin<0) un poco más estrecha
                outline[i] = new PointF(cx + (float)(rx * Math.Cos(th) * bump * taper), cy + (float)(ry * Math.Sin(th) * bump));
            }
            using (var path = new GraphicsPath())
            {
                path.AddClosedCurve(outline, 0.4f);
                using (var m = new Matrix()) using (var sh = (GraphicsPath)path.Clone())
                {
                    m.Translate(s * 0.02f, s * 0.03f); sh.Transform(m);
                    using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillPath(b, sh);
                }
                using (var b = new PathGradientBrush(path))
                {
                    b.CenterPoint = new PointF(cx - rx * 0.3f, cy - ry * 0.35f);
                    b.CenterColor = Color.FromArgb(205, 145, 85);
                    b.SurroundColors = new[] { Color.FromArgb(92, 54, 24) };
                    g.FillPath(b, path);
                }

                // surcos de la cáscara: trazos ondulados tipo "cerebro" en cada mitad
                var clip = g.Clip;
                g.SetClip(path, CombineMode.Intersect);
                var rnd = new Random(7);
                using (var dark = new Pen(Color.FromArgb(170, 74, 40, 16), s * 0.018f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var lite = new Pen(Color.FromArgb(70, 255, 215, 160), s * 0.010f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    for (int side = -1; side <= 1; side += 2)
                        for (int row = 0; row < 6; row++)
                        {
                            float yy = cy - ry * 0.78f + row * ry * 0.31f;
                            var q = new PointF[5];
                            for (int j = 0; j < q.Length; j++)
                            {
                                float xx = cx + side * (rx * 0.12f + j * rx * 0.2f);
                                q[j] = new PointF(xx, yy + (float)((rnd.NextDouble() - 0.5) * ry * 0.22));
                            }
                            g.DrawCurve(dark, q, 0.6f);
                            var q2 = new PointF[q.Length];
                            for (int j = 0; j < q.Length; j++) q2[j] = new PointF(q[j].X, q[j].Y - s * 0.014f);
                            g.DrawCurve(lite, q2, 0.6f);
                        }
                }
                // brillo
                using (var b = new SolidBrush(Color.FromArgb(45, 255, 240, 210)))
                    g.FillEllipse(b, cx - rx * 0.8f, cy - ry * 0.75f, rx * 0.55f, ry * 0.5f);
                g.Clip = clip;

                // costura central en relieve
                using (var p = new Pen(Color.FromArgb(60, 32, 12), s * 0.045f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(p, cx, cy - ry * 0.98f, cx + rx * 0.10f, cy - ry * 0.35f, cx - rx * 0.10f, cy + ry * 0.35f, cx, cy + ry * 0.98f);
                using (var p = new Pen(Color.FromArgb(200, 225, 165, 105), s * 0.016f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(p, cx, cy - ry * 0.92f, cx + rx * 0.10f, cy - ry * 0.35f, cx - rx * 0.10f, cy + ry * 0.35f, cx, cy + ry * 0.92f);
                // punta
                using (var b = new SolidBrush(Color.FromArgb(70, 40, 16)))
                    g.FillEllipse(b, cx - s * 0.018f, cy - ry - s * 0.022f, s * 0.036f, s * 0.04f);
                using (var p = new Pen(Color.FromArgb(58, 32, 12), s * 0.018f)) g.DrawPath(p, path);
            }
            g.SmoothingMode = oldSm;
        }

        public static Bitmap Render(int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                DrawEmblem(g, new RectangleF(0, 0, size, size));
            }
            return bmp;
        }

        public static Icon MakeIcon(int size)
        {
            using (var bmp = Render(size)) return Icon.FromHandle(bmp.GetHicon());
        }
    }
}
