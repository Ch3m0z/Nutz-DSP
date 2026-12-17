using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Nutz
{
    public enum UiStyle { Glass = 0, Flat = 1, Sketch = 2, Metal = 3 }

    /// <summary>Preset de colores: un color por sección (en modo oscuro; en claro se oscurecen).</summary>
    public sealed class ColorPreset
    {
        public string Name;                    // en español (se traduce al mostrar)
        public string Tip;
        public Dictionary<string, Color> Sections = new Dictionary<string, Color>();
        public Dictionary<string, Color> Knobs = new Dictionary<string, Color>();   // solo "Multicolor"

        public ColorPreset(string name, string tip, params int[] rgb)
        {
            Name = name; Tip = tip;
            for (int i = 0; i < rgb.Length && i < Skin.SectionKeys.Length; i++)
                Sections[Skin.SectionKeys[i]] = Color.FromArgb(255, Color.FromArgb(rgb[i]));
        }
    }

    /// <summary>
    /// Apariencia de la interfaz: modo claro/oscuro, estilo de los controles (vidrio, plano, caricatura,
    /// metálico) y presets de color. Los controles llaman a estos métodos para dibujarse.
    /// </summary>
    public static class Skin
    {
        public static UiStyle Style = UiStyle.Glass;
        public static bool Light;

        /// <summary>Secciones a las que un preset da color (Bajos = bass/graves, Voces, EQ y Resultado = graph
        /// son las curvas de la gráfica, por eso cada preset usa tonos distinguibles para ellas).</summary>
        public static readonly string[] SectionKeys = { "gen", "voice", "master", "bass", "graves", "eq", "graph" };

        public static readonly List<ColorPreset> Presets = new List<ColorPreset>
        {
            //                                                     generador  voces     master    subgraves graves    EQ        respuesta
            new ColorPreset("Radioactivo", "Verde puro, cian y lima.", 0x39FF14, 0x00E5FF, 0xA6FF00, 0x00FF7F, 0x66FFCC, 0xDFFF00, 0x00BFFF),
            new ColorPreset("Cherry",      "Rojos oscuros y claros.", 0xD2042D, 0xFF85A1, 0xFF2E4C, 0xC8102E, 0xFF8FA3, 0xFF4040, 0xFFD1DC),
            new ColorPreset("Lavanda",     "Violeta puro y morados.", 0x8000FF, 0xC77DFF, 0x9D4EDD, 0x8000FF, 0xB57EDC, 0xE0AAFF, 0xFF77FF),
            new ColorPreset("Océano",      "Azules y turquesas.",     0x0077FF, 0x00D4FF, 0x4DA3FF, 0x2F6BFF, 0x00B3B3, 0x7FDBFF, 0xC8F4FF),
            new ColorPreset("Atardecer",   "Naranjas, ámbar y dorados.", 0xFF5E00, 0xFFC300, 0xFF8C42, 0xFF3D00, 0xFFD166, 0xFF9F1C, 0xFFE5B4),
            new ColorPreset("Bosque",      "Verdes de bosque y musgo.", 0x2ECC71, 0xA3E635, 0x16A34A, 0x22C55E, 0x84CC16, 0xD9F99D, 0x4ADE80),
            new ColorPreset("Neón",        "Rosa, cian, amarillo y violeta neón.", 0xFF00A8, 0x00F0FF, 0xFFE600, 0xFF2D95, 0x7CFF00, 0xFFE600, 0xB026FF),
            new ColorPreset("Plata",       "Blancos y grises.",       0xFFFFFF, 0xC8C8C8, 0xE6E6E6, 0xFFFFFF, 0xB4B4B4, 0x9A9A9A, 0xDCDCDC),
        };

        public static Color Ink { get { return Light ? Color.FromArgb(48, 52, 56) : Color.FromArgb(222, 226, 224); } }

        /// <summary>Colores base del modo claro u oscuro.</summary>
        public static void SetMode(bool light)
        {
            Light = light;
            if (light)
            {
                Theme.Back = Color.FromArgb(218, 222, 220);
                Theme.PanelTop = Color.FromArgb(250, 251, 250);
                Theme.PanelBottom = Color.FromArgb(232, 235, 233);
                Theme.Border = Color.FromArgb(178, 186, 181);
                Theme.Track = Color.FromArgb(206, 211, 208);
                Theme.Text = Color.FromArgb(26, 30, 28);
                Theme.Dim = Color.FromArgb(96, 104, 99);
                Theme.PlotBack = Color.FromArgb(244, 246, 245);
                Theme.Grid = Color.FromArgb(214, 219, 216);
                Theme.Grid0 = Color.FromArgb(160, 168, 163);
            }
            else
            {
                Theme.Back = Color.FromArgb(9, 10, 9);
                Theme.PanelTop = Color.FromArgb(30, 33, 31);
                Theme.PanelBottom = Color.FromArgb(17, 19, 18);
                Theme.Border = Color.FromArgb(48, 54, 50);
                Theme.Track = Color.FromArgb(36, 41, 38);
                Theme.Text = Color.FromArgb(226, 236, 228);
                Theme.Dim = Color.FromArgb(128, 140, 131);
                Theme.PlotBack = Color.FromArgb(14, 16, 15);
                Theme.Grid = Color.FromArgb(38, 44, 40);
                Theme.Grid0 = Color.FromArgb(70, 80, 74);
            }
        }

        /// <summary>Color de acento adaptado al modo: en modo claro se oscurece para que contraste.</summary>
        public static Color ForMode(Color c)
        {
            if (!Light) return c;
            double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
            double k = lum > 0.55 ? 0.62 : lum > 0.35 ? 0.78 : 0.92;
            return Color.FromArgb(255, (int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
        }

        /// <summary>Color de texto legible a partir de un acento: aclara los acentos muy oscuros sobre fondo
        /// oscuro y oscurece los muy claros sobre fondo claro (las barras y arcos usan el acento tal cual).</summary>
        public static Color Readable(Color c)
        {
            double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
            if (!Light && lum < 0.5)
            {
                double k = Math.Min(0.6, (0.5 - lum) * 1.3);
                return Color.FromArgb(255, (int)(c.R + (255 - c.R) * k), (int)(c.G + (255 - c.G) * k), (int)(c.B + (255 - c.B) * k));
            }
            if (Light && lum > 0.6)
            {
                double k = Math.Min(0.5, (lum - 0.6) * 1.4);
                return Color.FromArgb(255, (int)(c.R * (1 - k)), (int)(c.G * (1 - k)), (int)(c.B * (1 - k)));
            }
            return c;
        }

        public static Color Disabled { get { return Light ? Color.FromArgb(170, 176, 172) : Color.FromArgb(70, 78, 72); } }

        // ================================================================ utilidades de boceto (caricatura)

        /// <summary>Puntos con un temblor de lápiz reproducible (misma semilla = mismo trazo).</summary>
        static PointF[] Wobble(PointF[] pts, int seed, float amp)
        {
            var rnd = new Random(seed);
            var o = new PointF[pts.Length];
            for (int i = 0; i < pts.Length; i++)
                o[i] = new PointF(pts[i].X + (float)(rnd.NextDouble() - 0.5) * 2 * amp, pts[i].Y + (float)(rnd.NextDouble() - 0.5) * 2 * amp);
            return o;
        }

        /// <summary>Trazo de lápiz: dos pasadas ligeramente distintas.</summary>
        public static void Pencil(Graphics g, Color c, float w, PointF[] pts, bool closed, int seed, float amp)
        {
            if (pts.Length < 2) return;
            for (int pass = 0; pass < 2; pass++)
                using (var p = new Pen(Theme.A(c, pass == 0 ? 210 : 120), pass == 0 ? w : w * 0.7f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    var q = Wobble(pts, seed + pass * 7919, amp);
                    if (closed) g.DrawClosedCurve(p, q, 0.4f, FillMode.Alternate); else g.DrawCurve(p, q, 0.4f);
                }
        }

        public static PointF[] RectPts(RectangleF r, float step)
        {
            var l = new List<PointF>();
            Action<float, float, float, float> side = (x0, y0, x1, y1) =>
            {
                float len = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
                int n = Math.Max(2, (int)(len / step));
                for (int i = 0; i < n; i++) l.Add(new PointF(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n));
            };
            side(r.Left, r.Top, r.Right, r.Top); side(r.Right, r.Top, r.Right, r.Bottom);
            side(r.Right, r.Bottom, r.Left, r.Bottom); side(r.Left, r.Bottom, r.Left, r.Top);
            return l.ToArray();
        }

        public static PointF[] ArcPts(RectangleF r, float start, float sweep, int n)
        {
            var o = new PointF[n + 1];
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            for (int i = 0; i <= n; i++)
            {
                double a = (start + sweep * i / n) * Math.PI / 180;
                o[i] = new PointF(cx + (float)Math.Cos(a) * r.Width / 2, cy + (float)Math.Sin(a) * r.Height / 2);
            }
            return o;
        }

        /// <summary>Sombreado a rayas diagonales dentro de una figura.</summary>
        public static void Hatch(Graphics g, GraphicsPath clip, RectangleF r, Color c, float gap, int seed)
        {
            var old = g.Clip;
            g.SetClip(clip, CombineMode.Intersect);
            var rnd = new Random(seed);
            using (var p = new Pen(c, 1f))
                for (float x = r.Left - r.Height; x < r.Right; x += gap)
                {
                    float j = (float)(rnd.NextDouble() - 0.5) * 1.5f;
                    g.DrawLine(p, x + j, r.Bottom, x + r.Height + j, r.Top);
                }
            g.Clip = old;
        }

        // ================================================================ metal cepillado

        public static Color MetalHi { get { return Light ? Color.FromArgb(244, 245, 247) : Color.FromArgb(120, 124, 129); } }
        public static Color MetalLo { get { return Light ? Color.FromArgb(176, 180, 186) : Color.FromArgb(40, 43, 46); } }

        /// <summary>Relleno de metal cepillado (líneas horizontales finas).</summary>
        public static void Brushed(Graphics g, GraphicsPath path, RectangleF r, int seed) { Brushed(g, path, r, seed, MetalHi, MetalLo); }

        /// <summary>Metal de los paneles: más oscuro que el de los controles para que el texto contraste.</summary>
        public static Color PanelMetalHi { get { return Light ? Color.FromArgb(240, 242, 244) : Color.FromArgb(62, 66, 70); } }
        public static Color PanelMetalLo { get { return Light ? Color.FromArgb(200, 204, 209) : Color.FromArgb(24, 26, 28); } }

        public static void Brushed(Graphics g, GraphicsPath path, RectangleF r, int seed, Color hi, Color lo)
        {
            using (var lb = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), hi, lo, 90f))
                g.FillPath(lb, path);
            var old = g.Clip;
            g.SetClip(path, CombineMode.Intersect);
            var rnd = new Random(seed);
            for (float y = r.Top; y < r.Bottom; y += 1.5f)
            {
                int a = rnd.Next(4, 26);
                using (var p = new Pen(rnd.Next(2) == 0 ? Color.FromArgb(a, 255, 255, 255) : Color.FromArgb(a, 0, 0, 0), 1))
                    g.DrawLine(p, r.Left, y, r.Right, y);
            }
            // brillo diagonal
            using (var lb = new LinearGradientBrush(r, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(Light ? 90 : 45, 255, 255, 255), 25f))
            {
                var cb = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(Light ? 90 : 50, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) },
                    Positions = new[] { 0f, 0.45f, 1f }
                };
                lb.InterpolationColors = cb;
                g.FillPath(lb, path);
            }
            g.Clip = old;
        }

        static void Bevel(Graphics g, GraphicsPath path, float w)
        {
            using (var p = new Pen(Color.FromArgb(Light ? 200 : 110, 255, 255, 255), w)) { var m = new Matrix(); m.Translate(-0.6f, -0.6f); using (var c = (GraphicsPath)path.Clone()) { c.Transform(m); g.DrawPath(p, c); } }
            using (var p = new Pen(Color.FromArgb(Light ? 120 : 170, 0, 0, 0), w)) { var m = new Matrix(); m.Translate(0.6f, 0.6f); using (var c = (GraphicsPath)path.Clone()) { c.Transform(m); g.DrawPath(p, c); } }
        }

        // ================================================================ secciones

        public static void Panel(Graphics g, int W, int H, Color accent, int seed)
        {
            g.Clear(Theme.Back);
            var r = new RectangleF(0.5f, 0.5f, W - 1.5f, H - 1.5f);
            switch (Style)
            {
                case UiStyle.Flat:
                    using (var path = Theme.Round(r, 6))
                    {
                        using (var b = new SolidBrush(Theme.PanelTop)) g.FillPath(b, path);
                        using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
                    }
                    using (var b = new SolidBrush(accent)) g.FillRectangle(b, 10, 0, W - 20, 3);
                    break;
                case UiStyle.Sketch:
                    using (var b = new SolidBrush(Theme.PanelTop)) g.FillRectangle(b, 3, 3, W - 6, H - 6);
                    Pencil(g, Ink, 1.6f, RectPts(new RectangleF(3, 3, W - 7, H - 7), 26), true, seed, 1.6f);
                    Pencil(g, accent, 2.2f, new[] { new PointF(14, 4), new PointF(W * 0.35f, 3), new PointF(W * 0.7f, 5), new PointF(W - 14, 4) }, false, seed + 3, 1.2f);
                    break;
                case UiStyle.Metal:
                    using (var path = Theme.Round(r, 5))
                    {
                        Brushed(g, path, r, seed, PanelMetalHi, PanelMetalLo);
                        Bevel(g, path, 1.2f);
                    }
                    for (int i = 2; i >= 1; i--)
                        using (var p = new Pen(Theme.A(accent, 40), 2 + i * 2)) g.DrawLine(p, 14, 2, W - 14, 2);
                    using (var p = new Pen(accent, 2)) g.DrawLine(p, 14, 2, W - 14, 2);
                    break;
                default:   // vidrio
                    using (var path = Theme.Round(r, 10))
                    {
                        using (var lb = new LinearGradientBrush(new RectangleF(0, 0, W, H + 1), Theme.PanelTop, Theme.PanelBottom, 90f))
                            g.FillPath(lb, path);
                        using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
                    }
                    for (int i = 3; i >= 1; i--)
                        using (var p = new Pen(Theme.A(accent, 30), 2 + i * 2)) g.DrawLine(p, 14, 1, W - 14, 1);
                    using (var p = new Pen(accent, 2)) g.DrawLine(p, 14, 1, W - 14, 1);
                    break;
            }
        }

        // ================================================================ perillas

        public static void KnobTrack(Graphics g, RectangleF arcR, float rw, int seed)
        {
            if (Style == UiStyle.Sketch)
            {
                Pencil(g, Theme.A(Ink, 120), Math.Max(1.2f, rw * 0.35f), ArcPts(arcR, 135, 270, 28), false, seed + 11, 1f);
                return;
            }
            float w = Style == UiStyle.Flat ? rw * 0.7f : rw;
            using (var p = new Pen(Theme.Track, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, arcR, 135, 270);
        }

        public static void KnobArc(Graphics g, Color c, RectangleF arcR, float start, float sweep, float rw, int seed)
        {
            switch (Style)
            {
                case UiStyle.Flat:
                    using (var p = new Pen(c, rw * 0.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, arcR, start, sweep);
                    break;
                case UiStyle.Sketch:
                    Pencil(g, c, Math.Max(2f, rw * 0.8f), ArcPts(arcR, start, sweep, Math.Max(3, (int)(sweep / 10))), false, seed + 13, 1.1f);
                    break;
                case UiStyle.Metal:
                    for (int i = 2; i >= 1; i--)
                        using (var p = new Pen(Theme.A(c, 35), rw + i * rw * 0.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, arcR, start, sweep);
                    using (var p = new Pen(c, rw * 0.85f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, arcR, start, sweep);
                    break;
                default:
                    Theme.GlowArc(g, c, arcR, start, sweep, rw);
                    break;
            }
        }

        public static void KnobBody(Graphics g, RectangleF body, Color acc, bool hover, float d, int seed)
        {
            switch (Style)
            {
                case UiStyle.Flat:
                    using (var b = new SolidBrush(Light ? Color.FromArgb(240, 242, 241) : Color.FromArgb(48, 53, 50))) g.FillEllipse(b, body);
                    using (var p = new Pen(hover ? acc : Theme.Border, 1.4f)) g.DrawEllipse(p, body);
                    break;
                case UiStyle.Sketch:
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(body);
                        using (var b = new SolidBrush(Theme.PanelTop)) g.FillPath(b, path);
                        var shade = new RectangleF(body.X + body.Width * 0.35f, body.Y + body.Height * 0.35f, body.Width, body.Height);
                        using (var sp = new GraphicsPath()) { sp.AddEllipse(body); Hatch(g, sp, shade, Theme.A(Ink, 70), 5, seed + 5); }
                    }
                    Pencil(g, Ink, 1.6f, ArcPts(body, 0, 360, 24), true, seed + 17, 1.3f);
                    break;
                case UiStyle.Metal:
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(body);
                        // borde moleteado
                        using (var p = new Pen(Light ? Color.FromArgb(120, 0, 0, 0) : Color.FromArgb(150, 0, 0, 0), 1))
                        {
                            float cx = body.X + body.Width / 2, cy = body.Y + body.Height / 2, rr = body.Width / 2;
                            for (int i = 0; i < 48; i++)
                            {
                                double a = i * Math.PI * 2 / 48;
                                g.DrawLine(p, cx + (float)Math.Cos(a) * (rr + 1.5f), cy + (float)Math.Sin(a) * (rr + 1.5f), cx + (float)Math.Cos(a) * (rr - 1), cy + (float)Math.Sin(a) * (rr - 1));
                            }
                        }
                        using (var pg = new PathGradientBrush(path))
                        {
                            pg.CenterPoint = new PointF(body.X + body.Width * 0.45f, body.Y + body.Height * 0.4f);
                            pg.CenterColor = MetalHi; pg.SurroundColors = new[] { MetalLo };
                            g.FillPath(pg, path);
                        }
                        // cepillado circular
                        var rnd = new Random(seed);
                        var old = g.Clip; g.SetClip(path, CombineMode.Intersect);
                        for (float k = 2; k < body.Width / 2; k += 1.6f)
                        {
                            int a = rnd.Next(5, 28);
                            using (var p = new Pen(rnd.Next(2) == 0 ? Color.FromArgb(a, 255, 255, 255) : Color.FromArgb(a, 0, 0, 0), 1))
                                g.DrawEllipse(p, body.X + body.Width / 2 - k, body.Y + body.Height / 2 - k, 2 * k, 2 * k);
                        }
                        using (var lb = new LinearGradientBrush(body, Color.FromArgb(Light ? 120 : 70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 45f))
                            g.FillPath(lb, path);
                        g.Clip = old;
                        Bevel(g, path, 1.2f);
                    }
                    break;
                default:   // vidrio
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(body);
                        using (var pg = new PathGradientBrush(path))
                        {
                            pg.CenterPoint = new PointF(body.X + body.Width * 0.38f, body.Y + body.Height * 0.3f);
                            pg.CenterColor = Light ? Color.FromArgb(240, 250, 252, 251) : Color.FromArgb(235, 78, 88, 82);
                            pg.SurroundColors = new[] { Light ? Color.FromArgb(250, 150, 160, 155) : Color.FromArgb(250, 8, 10, 9) };
                            g.FillPath(pg, path);
                        }
                        using (var pg = new PathGradientBrush(path))
                        {
                            pg.CenterPoint = new PointF(body.X + body.Width * 0.5f, body.Bottom - body.Height * 0.12f);
                            pg.CenterColor = Theme.A(acc, hover ? 120 : 80);
                            pg.SurroundColors = new[] { Color.FromArgb(0, acc) };
                            g.FillPath(pg, path);
                        }
                    }
                    using (var lb = new LinearGradientBrush(body, Color.FromArgb(170, 255, 255, 255), Color.FromArgb(25, 255, 255, 255), 90f))
                    using (var p = new Pen(lb, Math.Max(1.2f, d * 0.012f)))
                        g.DrawEllipse(p, body);
                    var spec = new RectangleF(body.X + body.Width * 0.17f, body.Y + body.Height * 0.06f, body.Width * 0.66f, body.Height * 0.42f);
                    using (var lb = new LinearGradientBrush(new RectangleF(spec.X, spec.Y - 1, spec.Width, spec.Height + 2),
                                                            Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillEllipse(lb, spec);
                    break;
            }
        }

        public static void KnobPointer(Graphics g, float cx, float cy, RectangleF body, double ang, Color acc, float d, int seed)
        {
            float pr = body.Width / 2 * 0.72f, dot = Math.Max(3, d * 0.07f);
            float px = cx + (float)Math.Cos(ang) * pr, py = cy + (float)Math.Sin(ang) * pr;
            switch (Style)
            {
                case UiStyle.Flat:
                    using (var p = new Pen(acc, Math.Max(2.5f, d * 0.04f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(p, cx + (float)Math.Cos(ang) * pr * 0.35f, cy + (float)Math.Sin(ang) * pr * 0.35f, px, py);
                    break;
                case UiStyle.Sketch:
                    Pencil(g, acc, Math.Max(2.2f, d * 0.035f), new[] { new PointF(cx, cy), new PointF((cx + px) / 2, (cy + py) / 2), new PointF(px, py) }, false, seed + 19, 0.8f);
                    break;
                case UiStyle.Metal:
                    using (var p = new Pen(Color.FromArgb(Light ? 140 : 190, 0, 0, 0), Math.Max(3f, d * 0.05f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(p, cx + (float)Math.Cos(ang) * pr * 0.45f, cy + (float)Math.Sin(ang) * pr * 0.45f, px, py);
                    using (var p = new Pen(acc, Math.Max(1.6f, d * 0.025f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(p, cx + (float)Math.Cos(ang) * pr * 0.45f, cy + (float)Math.Sin(ang) * pr * 0.45f, px, py);
                    break;
                default:
                    for (int i = 3; i >= 1; i--)
                        using (var b = new SolidBrush(Theme.A(acc, 40)))
                            g.FillEllipse(b, px - dot / 2 - i * dot * 0.4f, py - dot / 2 - i * dot * 0.4f, dot + i * dot * 0.8f, dot + i * dot * 0.8f);
                    using (var b = new SolidBrush(Color.FromArgb(240, 255, 255, 255))) g.FillEllipse(b, px - dot / 2, py - dot / 2, dot, dot);
                    break;
            }
        }

        // ================================================================ botones

        /// <summary>Dibuja el fondo del botón y devuelve el color del texto.</summary>
        public static Color Button(Graphics g, RectangleF r, Color acc, bool lit, bool hover, bool enabled, int seed)
        {
            switch (Style)
            {
                case UiStyle.Flat:
                    using (var path = Theme.Round(r, 5))
                    {
                        using (var b = new SolidBrush(lit ? acc : hover ? Theme.A(acc, 40) : Theme.PanelBottom)) g.FillPath(b, path);
                        using (var p = new Pen(acc, 1.2f)) g.DrawPath(p, path);
                    }
                    return lit ? Contrast(acc) : enabled ? Theme.Text : Theme.Dim;
                case UiStyle.Sketch:
                    using (var path = new GraphicsPath())
                    {
                        path.AddRectangle(r);
                        if (lit) { using (var b = new SolidBrush(Theme.A(acc, 60))) g.FillPath(b, path); Hatch(g, path, r, Theme.A(acc, 170), 4.5f, seed + 2); }
                        else if (hover) using (var b = new SolidBrush(Theme.A(acc, 30))) g.FillPath(b, path);
                    }
                    Pencil(g, lit || hover ? acc : Ink, 1.5f, RectPts(r, 16), true, seed, 1.1f);
                    return enabled ? Theme.Text : Theme.Dim;
                case UiStyle.Metal:
                    using (var path = Theme.Round(r, 4))
                    {
                        Brushed(g, path, r, seed);
                        if (lit) using (var b = new SolidBrush(Theme.A(acc, 95))) g.FillPath(b, path);
                        Bevel(g, path, 1.2f);
                        if (lit || hover)
                            using (var p = new Pen(lit ? acc : Theme.A(acc, 150), 1.4f)) g.DrawPath(p, path);
                    }
                    return enabled ? (Light || !lit ? Theme.Text : Color.White) : Theme.Dim;
                default:   // vidrio
                    using (var path = Theme.Round(r, 7))
                    {
                        if (lit || hover)
                            for (int i = 3; i >= 1; i--)
                                using (var p = new Pen(Theme.A(acc, lit ? 40 : 22), i * 2.2f)) g.DrawPath(p, path);
                        Color top = Light ? Color.FromArgb(252, 253, 252) : Color.FromArgb(44, 49, 46);
                        Color bot = Light ? Color.FromArgb(222, 226, 224) : Color.FromArgb(22, 25, 23);
                        using (var lb = new LinearGradientBrush(new RectangleF(r.X - 3, r.Y - 3, r.Width + 7, r.Height + 7),
                                lit ? Theme.A(acc, 90) : top, lit ? Theme.A(acc, 40) : bot, 90f))
                            g.FillPath(lb, path);
                        using (var p = new Pen(acc, 1.4f)) g.DrawPath(p, path);
                    }
                    return lit ? (Light ? Theme.Text : Color.White) : enabled ? Theme.Text : Theme.Dim;
            }
        }

        static Color Contrast(Color c)
        {
            double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
            return lum > 0.55 ? Color.FromArgb(20, 22, 21) : Color.White;
        }

        // ================================================================ deslizadores

        public static void SliderTrack(Graphics g, RectangleF tr, int seed)
        {
            switch (Style)
            {
                case UiStyle.Sketch:
                    Pencil(g, Theme.A(Ink, 150), 1.2f, RectPts(tr, 14), true, seed + 23, 0.8f);
                    break;
                case UiStyle.Metal:
                    using (var path = Theme.Round(tr, tr.Width / 2))
                    {
                        using (var b = new SolidBrush(Light ? Color.FromArgb(150, 155, 160) : Color.FromArgb(10, 11, 12))) g.FillPath(b, path);
                        using (var p = new Pen(Color.FromArgb(Light ? 150 : 90, 255, 255, 255), 1)) g.DrawLine(p, tr.X, tr.Bottom, tr.Right, tr.Bottom);
                    }
                    break;
                default:
                    using (var path = Theme.Round(tr, Style == UiStyle.Flat ? 2 : Math.Min(tr.Width, tr.Height) / 2))
                    using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, path);
                    break;
            }
        }

        /// <summary>Barra de valor rellena (con brillo en vidrio y metal).</summary>
        public static void Bar(Graphics g, RectangleF bar, Color acc, float glow, int seed)
        {
            if (bar.Width <= 0 || bar.Height <= 0) return;
            switch (Style)
            {
                case UiStyle.Flat:
                    using (var b = new SolidBrush(acc)) g.FillRectangle(b, bar);
                    break;
                case UiStyle.Sketch:
                    using (var path = new GraphicsPath())
                    {
                        path.AddRectangle(RectangleF.Inflate(bar, 1, 0));
                        Hatch(g, path, bar, acc, 3.2f, seed + 29);
                    }
                    Pencil(g, acc, 1.3f, RectPts(bar, 12), true, seed + 31, 0.7f);
                    break;
                default:
                    for (int i = 3; i >= 1; i--)
                        using (var b = new SolidBrush(Theme.A(acc, Style == UiStyle.Metal ? 18 : 26))) g.FillRectangle(b, RectangleF.Inflate(bar, i * glow, 0));
                    using (var b = new SolidBrush(acc)) g.FillRectangle(b, bar);
                    break;
            }
        }

        public static void Thumb(Graphics g, RectangleF thumb, Color acc, bool active, int seed)
        {
            switch (Style)
            {
                case UiStyle.Flat:
                    using (var path = Theme.Round(thumb, 3))
                    {
                        using (var b = new SolidBrush(Light ? Color.White : Color.FromArgb(70, 76, 72))) g.FillPath(b, path);
                        using (var p = new Pen(active ? acc : Theme.Border, 1.4f)) g.DrawPath(p, path);
                    }
                    break;
                case UiStyle.Sketch:
                    using (var b = new SolidBrush(Theme.PanelTop)) g.FillRectangle(b, thumb);
                    Pencil(g, active ? acc : Ink, 1.5f, RectPts(thumb, 8), true, seed + 37, 0.9f);
                    Pencil(g, Theme.A(Ink, 160), 1f, new[] { new PointF(thumb.X + 3, thumb.Y + thumb.Height / 2), new PointF(thumb.Right - 3, thumb.Y + thumb.Height / 2) }, false, seed + 41, 0.5f);
                    break;
                case UiStyle.Metal:
                    using (var path = Theme.Round(thumb, 2.5f))
                    {
                        Brushed(g, path, thumb, seed + 43);
                        Bevel(g, path, 1f);
                        using (var p = new Pen(Color.FromArgb(Light ? 110 : 160, 0, 0, 0), 1))
                            for (int i = -1; i <= 1; i++) g.DrawLine(p, thumb.X + 4, thumb.Y + thumb.Height / 2 + i * 2.5f, thumb.Right - 4, thumb.Y + thumb.Height / 2 + i * 2.5f);
                        if (active) using (var p = new Pen(acc, 1.2f)) g.DrawPath(p, path);
                    }
                    break;
                default:
                    using (var path = Theme.Round(thumb, thumb.Height * 0.35f))
                    {
                        using (var lb = new LinearGradientBrush(thumb, Light ? Color.FromArgb(245, 252, 253, 252) : Color.FromArgb(235, 96, 106, 100),
                                                                Light ? Color.FromArgb(250, 190, 198, 194) : Color.FromArgb(245, 18, 21, 19), 90f))
                            g.FillPath(lb, path);
                        using (var p = new Pen(active ? acc : Theme.A(Light ? Color.Black : Color.White, 120), 1.2f)) g.DrawPath(p, path);
                    }
                    using (var p = new Pen(Theme.A(Color.White, 150), 1)) g.DrawLine(p, thumb.X + 3, thumb.Y + 2, thumb.Right - 3, thumb.Y + 2);
                    break;
            }
        }
    }
}
