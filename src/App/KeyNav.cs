using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace Nutz
{
    /// <summary>
    /// Control con el teclado en la ventana principal:
    ///   Tab / Shift+Tab  cambia de sección
    ///   ← / →            se mueve entre los controles de la sección (botones, perillas, deslizadores)
    ///   ↑ / ↓            ajusta el valor del control seleccionado (Shift = pasos de 5)
    ///   Enter / Espacio  pulsa el botón seleccionado (en una perilla, Enter abre la caja para escribir el valor)
    ///   Esc              oculta el marco de selección
    /// </summary>
    public partial class MainForm
    {
        Section navSec;
        Control navCtl;
        bool navShown;
        readonly Dictionary<Section, Control> navLast = new Dictionary<Section, Control>();

        Section[] NavSections
        {
            get { return new[] { secGen, secVoice, secMaster, subUi.Sec, gravesUi.Sec, secEq, secGraph }; }
        }

        static bool Navigable(Control c)
        {
            return c.Visible && c.Enabled && (c is NeonButton || c is Knob || c is VSlider || c is EqSlider || c is HSlider);
        }

        /// <summary>Controles de la sección en orden: primero los de la barra del título, luego el cuerpo de izquierda a derecha.</summary>
        static List<Control> NavControls(Section s)
        {
            var all = s.Controls.Cast<Control>().Where(Navigable).ToList();
            var header = all.Where(c => c.Top < 36).OrderBy(c => c.Left);
            var body = all.Where(c => c.Top >= 36).OrderBy(c => c.Left).ThenBy(c => c.Top);
            return header.Concat(body).ToList();
        }

        void InitKeyNav()
        {
            // un clic con el ratón también mueve la selección a ese control
            foreach (var s in NavSections)
                foreach (Control c in s.Controls)
                    if (c is NeonButton || c is Knob || c is VSlider || c is EqSlider || c is HSlider)
                    {
                        var sec = s; var ctl = c;
                        c.MouseDown += (o, e) => SetNav(sec, ctl, navShown);
                    }
        }

        void SetNav(Section s, Control c, bool show)
        {
            if (navSec != null && navSec != s) { navSec.Highlight = null; navSec.Invalidate(true); }
            navSec = s; navCtl = c; navShown = show;
            if (s != null)
            {
                if (c != null) navLast[s] = c;
                s.Highlight = show ? c : null;
                s.Invalidate(true);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // mientras se escribe un valor en una caja de texto, el teclado es de la caja
            if (ActiveControl is TextBoxBase) return base.ProcessCmdKey(ref msg, keyData);
            if ((keyData & (Keys.Control | Keys.Alt)) != 0) return base.ProcessCmdKey(ref msg, keyData);
            bool shift = (keyData & Keys.Shift) != 0;
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Tab: MoveSection(shift ? -1 : 1); return true;
                case Keys.Left: MoveControl(-1); return true;
                case Keys.Right: MoveControl(1); return true;
                case Keys.Up: Adjust(1, shift); return true;
                case Keys.Down: Adjust(-1, shift); return true;
                case Keys.Enter:
                case Keys.Space: PressSelected(); return true;
                case Keys.Escape:
                    if (navSec != null) SetNav(navSec, navCtl, false);
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Asegura que hay una selección válida y visible; devuelve false si se acaba de crear.</summary>
        bool EnsureNav()
        {
            if (navSec != null && navCtl != null && Navigable(navCtl) && navCtl.Parent == navSec)
            {
                if (!navShown) { SetNav(navSec, navCtl, true); return false; }
                return true;
            }
            var secs = NavSections;
            int start = navSec == null ? 0 : Math.Max(0, Array.IndexOf(secs, navSec));
            for (int k = 0; k < secs.Length; k++)
            {
                var s = secs[(start + k) % secs.Length];
                var list = NavControls(s);
                if (list.Count == 0) continue;
                SetNav(s, list[0], true);
                return false;
            }
            return false;
        }

        void MoveSection(int dir)
        {
            var secs = NavSections;
            int cur = navSec == null ? (dir > 0 ? -1 : 0) : Array.IndexOf(secs, navSec);
            for (int k = 1; k <= secs.Length; k++)
            {
                var s = secs[((cur + dir * k) % secs.Length + secs.Length) % secs.Length];
                var list = NavControls(s);
                if (list.Count == 0) continue;            // p. ej. la sección de bajos inactiva
                Control last;
                var c = navLast.TryGetValue(s, out last) && list.Contains(last) ? last : list[0];
                SetNav(s, c, true);
                return;
            }
        }

        void MoveControl(int dir)
        {
            if (!EnsureNav()) return;
            var list = NavControls(navSec);
            if (list.Count == 0) return;
            int i = list.IndexOf(navCtl);
            i = i < 0 ? 0 : ((i + dir) % list.Count + list.Count) % list.Count;
            SetNav(navSec, list[i], true);
        }

        void Adjust(int dir, bool big)
        {
            if (!EnsureNav()) return;
            int mult = big ? 5 : 1;
            var k = navCtl as Knob;
            if (k != null) { k.Value = k.Value + dir * k.Step * mult; return; }
            var v = navCtl as VSlider;
            if (v != null) { v.Value = v.Value + dir * (v.WheelStep > 0 ? v.WheelStep : v.Step) * mult; return; }
            var q = navCtl as EqSlider;
            if (q != null) { q.Value = q.Value + dir * 0.5f * mult; return; }
            var h = navCtl as HSlider;
            if (h != null) { h.Value = h.Value + dir * h.WheelStep * mult; return; }
        }

        void PressSelected()
        {
            if (!EnsureNav()) return;
            var b = navCtl as NeonButton;
            if (b != null) { b.Press(); return; }
            var k = navCtl as Knob;
            if (k != null) k.BeginEntry();
        }
    }
}
