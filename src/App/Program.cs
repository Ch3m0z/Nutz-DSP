using System;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Nutz DSP")]
[assembly: System.Reflection.AssemblyProduct("Nutz DSP")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]

namespace Nutz
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "NutzDSP_SingleInstance", out created))
            {
                if (!created)
                {
                    Appearance.LoadEarly();
                    MessageBox.Show(L.T("Nutʒ DSP ya está abierto."), "Nutʒ DSP");
                    return;
                }
                Migration.Run();   // OctaBass DSP → Nutʒ DSP (solo actúa la primera vez)
                Appearance.LoadEarly();   // idioma, modo claro/oscuro y estilo antes de crear la ventana
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
