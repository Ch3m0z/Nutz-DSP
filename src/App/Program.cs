using System;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("OctaBass DSP")]
[assembly: System.Reflection.AssemblyProduct("OctaBass DSP")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]

namespace OctaBass
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "OctaBassDSP_SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("OctaBass DSP ya está abierto.", "OctaBass DSP");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
