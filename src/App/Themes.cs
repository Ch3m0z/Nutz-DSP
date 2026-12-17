using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Nutz
{
    /// <summary>Ajustes de apariencia guardados en %APPDATA%\NutzDSP\theme.ini: idioma, modo, estilo,
    /// preset de color y los colores "Multicolor" (los que tenía el usuario al estrenar los temas).</summary>
    public static class Appearance
    {
        static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NutzDSP", "theme.ini");
        public const string MultiName = "Multicolor";
        public static string Preset = MultiName;
        public static bool TopHidden;          // barra superior oculta
        public static readonly Dictionary<string, Color> MultiSections = new Dictionary<string, Color>();
        public static readonly Dictionary<string, Color> MultiKnobs = new Dictionary<string, Color>();
        static bool loaded;

        /// <summary>Se llama antes de crear la ventana: idioma, modo claro/oscuro y estilo.</summary>
        public static void LoadEarly()
        {
            if (loaded) return;
            loaded = true;
            bool light = false;
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        int i = line.IndexOf('=');
                        if (i <= 0) continue;
                        string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                        int rgb;
                        switch (k)
                        {
                            case "lang": L.Code = v == "en" || v == "fr" ? v : "es"; break;
                            case "light": light = v == "1"; break;
                            case "style": int st; if (int.TryParse(v, out st) && st >= 0 && st <= 3) Skin.Style = (UiStyle)st; break;
                            case "preset": Preset = v; break;
                            case "topbar_hidden": TopHidden = v == "1"; break;
                            default:
                                if (int.TryParse(v.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                                {
                                    var c = Color.FromArgb(255, Color.FromArgb(rgb));
                                    if (k.StartsWith("multi.section.")) MultiSections[k.Substring(14)] = c;
                                    else if (k.StartsWith("multi.knob.")) MultiKnobs[k.Substring(11)] = c;
                                }
                                break;
                        }
                    }
            }
            catch (Exception) { }
            Skin.SetMode(light);
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var lines = new List<string>
                {
                    "lang=" + L.Code, "light=" + (Skin.Light ? 1 : 0), "style=" + (int)Skin.Style, "preset=" + Preset, "topbar_hidden=" + (TopHidden ? 1 : 0)
                };
                foreach (var kv in MultiSections) lines.Add("multi.section." + kv.Key + "=#" + (kv.Value.ToArgb() & 0xFFFFFF).ToString("X6"));
                foreach (var kv in MultiKnobs) lines.Add("multi.knob." + kv.Key + "=#" + (kv.Value.ToArgb() & 0xFFFFFF).ToString("X6"));
                File.WriteAllLines(FilePath, lines.ToArray());
            }
            catch (Exception) { }
        }

        /// <summary>Preset "Multicolor" (colores base, en modo oscuro).</summary>
        public static ColorPreset Multicolor()
        {
            var p = new ColorPreset(MultiName, "Tus colores de siempre (los que tenías al actualizar).");
            foreach (var kv in MultiSections) p.Sections[kv.Key] = kv.Value;
            foreach (var kv in MultiKnobs) p.Knobs[kv.Key] = kv.Value;
            return p;
        }

        public static IEnumerable<ColorPreset> AllPresets()
        {
            yield return Multicolor();
            foreach (var p in Skin.Presets) yield return p;
        }
    }

    /// <summary>Pestaña al centro para ocultar o mostrar la barra superior.</summary>
    public class BarTab : NeonControl
    {
        public bool Collapsed;
        public Color Accent = Theme.Green;
        bool hover;

        public BarTab() { Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            float w = Width - 1, h = Height - 1;
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                // pestaña: base ancha abajo y esquinas redondeadas arriba
                path.AddLine(0, h, 10, 2);
                path.AddArc(10, 0, 8, 8, 180, 90);
                path.AddLine(14, 0, w - 14, 0);
                path.AddArc(w - 18, 0, 8, 8, 270, 90);
                path.AddLine(w - 10, 2, w, h);
                path.CloseFigure();
                using (var b = new SolidBrush(hover ? Theme.A(Accent, 70) : Theme.PanelTop)) g.FillPath(b, path);
                using (var p = new Pen(hover ? Accent : Theme.Border, 1.2f)) g.DrawPath(p, path);
            }
            // flecha: arriba = ocultar, abajo = mostrar
            float cx = Width / 2f, cy = Height / 2f + 1;
            var pts = Collapsed
                ? new[] { new PointF(cx - 6, cy - 3), new PointF(cx + 6, cy - 3), new PointF(cx, cy + 3) }
                : new[] { new PointF(cx - 6, cy + 3), new PointF(cx + 6, cy + 3), new PointF(cx, cy - 3) };
            using (var b = new SolidBrush(hover ? Skin.Readable(Accent) : Theme.Text)) g.FillPolygon(b, pts);
        }
    }

    /// <summary>Botón de preset: nombre y muestras de sus colores.</summary>
    public class PresetButton : NeonControl
    {
        public ColorPreset Preset;
        public Color Accent = Theme.Green;
        public bool Selected;
        bool hover;

        public PresetButton() { Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prepare(g);
            var r = new RectangleF(3, 3, Width - 7, Height - 7);
            Color tc = Skin.Button(g, r, Accent, Selected, hover, true, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this));
            using (var b = new SolidBrush(tc))
                g.DrawString(L.T(Preset.Name), Theme.Font(12, true), b, new RectangleF(r.X, r.Y + 2, r.Width, r.Height * 0.5f), Theme.Center);
            var cols = Skin.SectionKeys.Where(k => Preset.Sections.ContainsKey(k)).Select(k => Skin.ForMode(Preset.Sections[k])).ToArray();
            if (cols.Length == 0) return;
            float dot = Math.Min(12, (r.Width - 16) / cols.Length - 3), x = r.X + (r.Width - cols.Length * (dot + 3)) / 2, y = r.Y + r.Height * 0.62f;
            foreach (var c in cols)
            {
                using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y, dot, dot);
                using (var p = new Pen(Theme.A(Theme.Text, 90), 1)) g.DrawEllipse(p, x, y, dot, dot);
                x += dot + 3;
            }
        }
    }

    /// <summary>Ventana TEMAS: presets de color, modo claro/oscuro y estilo de los controles.</summary>
    public class ThemeForm : Form
    {
        public event Action<ColorPreset> PresetChosen;
        public event Action<bool> ModeChosen;
        public event Action<UiStyle> StyleChosen;
        readonly Section panel;
        readonly List<PresetButton> presetBtns = new List<PresetButton>();
        readonly NeonButton btnDark, btnLight;
        readonly NeonButton[] styleBtns = new NeonButton[4];

        public ThemeForm(Color accent)
        {
            L.Bind(this, "Temas");
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(660, 470);
            panel = new Section { Title = "TEMAS · APARIENCIA", Accent = accent, Bounds = new Rectangle(10, 10, 640, 450) };
            Controls.Add(panel);

            Func<string, int, Label> label = (t, y) =>
            {
                var l = new Label { AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Dim, Font = Theme.Font(11.5f, true), TextAlign = ContentAlignment.MiddleLeft };
                l.SetBounds(20, y, 600, 22);
                L.Bind(l, t);
                panel.Controls.Add(l);
                return l;
            };
            label("PRESETS DE COLOR", 44);
            var all = Appearance.AllPresets().ToList();
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                var b = new PresetButton { Preset = p, Accent = accent };
                b.SetBounds(16 + (i % 3) * 204, 70 + (i / 3) * 62, 198, 58);
                b.Click += (s, e) => { var h = PresetChosen; if (h != null) h(p); };
                string tip = p.Tip;
                L.Tip(null, b, () => L.T(tip) + "\n" + L.T("Aplica este preset de colores a todas las secciones."));
                presetBtns.Add(b);
                panel.Controls.Add(b);
            }
            int y2 = 70 + ((all.Count + 2) / 3) * 62 + 8;
            label("MODO", y2);
            btnDark = new NeonButton { Text = "OSCURO", Accent = accent, Toggle = true, FontPx = 12 };
            btnLight = new NeonButton { Text = "CLARO", Accent = accent, Toggle = true, FontPx = 12 };
            btnDark.SetBounds(16, y2 + 24, 150, 34);
            btnLight.SetBounds(172, y2 + 24, 150, 34);
            btnDark.Click += (s, e) => { var h = ModeChosen; if (h != null) h(false); };
            btnLight.Click += (s, e) => { var h = ModeChosen; if (h != null) h(true); };
            L.Tip(null, btnDark, () => L.T("Fondo oscuro (el actual)."));
            L.Tip(null, btnLight, () => L.T("Fondo claro."));
            panel.Controls.Add(btnDark); panel.Controls.Add(btnLight);

            int y3 = y2 + 66;
            label("ESTILO DE LOS CONTROLES", y3);
            string[] names = { "VIDRIO", "PLANO", "CARICATURA", "METÁLICO" };
            string[] tips = { "Controles y secciones de cristal (el actual).", "Controles y secciones clásicos de diseño plano.",
                              "Controles y secciones dibujados a lápiz, como un boceto.", "Controles y secciones de metal cepillado." };
            for (int i = 0; i < 4; i++)
            {
                var st = (UiStyle)i; string tip = tips[i];
                var b = new NeonButton { Text = names[i], Accent = accent, Toggle = true, FontPx = 12 };
                b.SetBounds(16 + i * 154, y3 + 24, 148, 34);
                b.Click += (s, e) => { var h = StyleChosen; if (h != null) h(st); };
                L.Tip(null, b, () => L.T(tip));
                styleBtns[i] = b;
                panel.Controls.Add(b);
            }
            ClientSize = new Size(660, y3 + 24 + 34 + 30);
            panel.Height = ClientSize.Height - 20;
        }

        /// <summary>Marca el preset, el modo y el estilo actuales.</summary>
        public void Sync(string preset, bool light, UiStyle style)
        {
            foreach (var b in presetBtns) { b.Selected = b.Preset.Name == preset; b.Invalidate(); }
            btnDark.Checked = !light; btnLight.Checked = light; btnDark.Invalidate(); btnLight.Invalidate();
            for (int i = 0; i < 4; i++) { styleBtns[i].Checked = (int)style == i; styleBtns[i].Invalidate(); }
        }

        /// <summary>El preset Multicolor se recrea con los colores capturados.</summary>
        public void RefreshMulticolor()
        {
            var m = presetBtns.FirstOrDefault(b => b.Preset.Name == Appearance.MultiName);
            if (m != null) { m.Preset = Appearance.Multicolor(); m.Invalidate(); }
        }

        public void SetAccent(Color c)
        {
            PopupColors.Apply(panel, c);
            foreach (var b in presetBtns) { b.Accent = c; b.Invalidate(); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
    }

    public partial class MainForm
    {
        NeonButton btnThemes, btnLang;
        BarTab barTab;
        bool topHidden;

        /// <summary>Oculta o muestra la barra superior (logo, estado, botones y medidores).</summary>
        void SetTopHidden(bool hidden)
        {
            topHidden = hidden;
            foreach (var c in new Control[] { lblStatus, lblHint, btnActivate, btnBypass, btnSave, btnLoad, btnReset, btnThemes, btnLang, meterIn, meterOut, lblCpu })
                c.Visible = !hidden;
            barTab.Collapsed = hidden;
            barTab.Invalidate();
            Appearance.TopHidden = hidden;
            Appearance.Save();
            DoLayout();
        }
        ThemeForm themeForm;
        ContextMenuStrip langMenu;

        void BuildAppearanceButtons()
        {
            btnThemes = new NeonButton { Text = "TEMAS", Accent = Theme.Lime, FontPx = 12.5f };
            btnThemes.Click += (s, e) => { themeForm.Sync(Appearance.Preset, Skin.Light, Skin.Style); ShowPopup(themeForm); };
            L.Tip(tips, btnThemes, () => L.T("Temas: colores, modo claro u oscuro y estilo de los controles."));
            btnLang = new NeonButton { Text = "IDIOMA", Accent = Theme.Lime, FontPx = 12.5f };
            L.Tip(tips, btnLang, () => L.T("Idioma de la interfaz"));
            langMenu = new ContextMenuStrip();
            foreach (var opt in new[] { new[] { "es", "Español" }, new[] { "en", "English" }, new[] { "fr", "Français" } })
            {
                string code = opt[0];
                var item = new ToolStripMenuItem(opt[1]) { Tag = code };
                item.Click += (s, e) => SetLanguage(code);
                langMenu.Items.Add(item);
            }
            btnLang.Click += (s, e) =>
            {
                foreach (ToolStripMenuItem it in langMenu.Items) it.Checked = (string)it.Tag == L.Code;
                langMenu.Show(btnLang, new Point(0, btnLang.Height));
            };
            Controls.Add(btnThemes);
            Controls.Add(btnLang);
            barTab = new BarTab { Accent = Theme.Lime };
            barTab.Click += (s, e) => SetTopHidden(!topHidden);
            L.Tip(tips, barTab, () => L.T(topHidden ? "Mostrar la barra superior" : "Ocultar la barra superior"));
            Controls.Add(barTab);
            L.Changed += (s, e) => OnLanguageChanged();
        }

        /// <summary>Después de crear todo: captura "Multicolor" la primera vez y prepara la ventana de temas.</summary>
        void InitAppearance()
        {
            if (Appearance.MultiSections.Count == 0)
            {
                // los colores que tenía el usuario se guardan como el preset "Multicolor"
                foreach (var sec in swatches.Keys) Appearance.MultiSections[sec.Name] = sec.Accent;
                foreach (var kv in uiColors) if (kv.Key.StartsWith("knob.")) Appearance.MultiKnobs[kv.Key.Substring(5)] = kv.Value;
                Appearance.Preset = Appearance.MultiName;
                Appearance.Save();
            }
            if (Appearance.TopHidden) SetTopHidden(true);
            themeForm = new ThemeForm(secMaster.Accent);
            themeForm.PresetChosen += p => { ApplyPreset(p); themeForm.Sync(Appearance.Preset, Skin.Light, Skin.Style); };
            themeForm.ModeChosen += light => { SetLightMode(light); themeForm.Sync(Appearance.Preset, Skin.Light, Skin.Style); };
            themeForm.StyleChosen += st => { Skin.Style = st; Appearance.Save(); RepaintAll(); themeForm.Sync(Appearance.Preset, Skin.Light, Skin.Style); };
        }

        IEnumerable<Form> AllForms()
        {
            yield return this;
            foreach (var f in new Form[] { limForm, voiceTopForm, subUi.Cfg, gravesUi.Cfg, genForm, vizForm, eqGainForm, themeForm })
                if (f != null) yield return f;
        }

        void RepaintAll()
        {
            foreach (var f in AllForms()) { f.Invalidate(true); f.Update(); }
        }

        /// <summary>Aplica un preset a todas las secciones (en modo claro, los colores se oscurecen para contrastar).</summary>
        void ApplyPreset(ColorPreset p)
        {
            foreach (var kv in p.Sections)
            {
                var sec = swatches.Keys.FirstOrDefault(x => x.Name == kv.Key);
                if (sec != null) SetSectionColor(sec, Skin.ForMode(kv.Value), false);
            }
            foreach (var kv in p.Knobs)
                foreach (var sec in swatches.Keys.Concat(new[] { secGenCfg }))
                {
                    var ctl = sec.Controls[kv.Key];
                    if (ctl == null) continue;
                    var c = Skin.ForMode(kv.Value);
                    var k = ctl as Knob; if (k != null) k.Accent = c;
                    var v = ctl as VSlider; if (v != null) v.Accent = c;
                    uiColors["knob." + kv.Key] = c;
                    ctl.Invalidate();
                }
            SaveUiColors();
            Appearance.Preset = p.Name;
            Appearance.Save();
            if (themeForm != null) themeForm.SetAccent(secMaster.Accent);
            RepaintAll();
        }

        /// <summary>Modo claro u oscuro: cambia los colores base y vuelve a aplicar el preset adaptado.</summary>
        void SetLightMode(bool light)
        {
            if (light == Skin.Light) return;
            Color oldDim = Theme.Dim, oldText = Theme.Text;
            Skin.SetMode(light);
            foreach (var f in AllForms())
            {
                f.BackColor = Theme.Back; f.ForeColor = Theme.Text;
                Recolor(f, oldDim, oldText);
            }
            var p = Appearance.AllPresets().FirstOrDefault(x => x.Name == Appearance.Preset) ?? Appearance.Multicolor();
            ApplyPreset(p);
            Appearance.Save();
        }

        static void Recolor(Control parent, Color oldDim, Color oldText)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is Section) c.BackColor = Theme.Back;
                var l = c as Label;
                if (l != null)
                {
                    if (l.ForeColor == oldDim) l.ForeColor = Theme.Dim;
                    else if (l.ForeColor == oldText) l.ForeColor = Theme.Text;
                }
                Recolor(c, oldDim, oldText);
            }
        }

        void SetLanguage(string code)
        {
            L.Set(code);
            Appearance.Save();
        }

        void OnLanguageChanged()
        {
            UpdateStatus();
            UpdateEqBandsUi();
            subUi.UpdateTitle(P.Sub);
            gravesUi.UpdateTitle(P.Graves);
            RepaintAll();
        }
    }
}
