using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Nutz
{
    /// <summary>
    /// Migra una instalación anterior (OctaBass DSP) al nombre Nutʒ DSP:
    ///  - %APPDATA%\OctaBass (colores y presets .obp)   → %APPDATA%\NutzDSP (presets .nzp)
    ///  - C:\ProgramData\OctaBass\state.bin (ajustes)    → C:\ProgramData\NutzDSP\state.bin
    ///  - Equalizer APO: Include OctaBass.txt + config\OctaBass\ → Include NutzDSP.txt + config\NutzDSP\
    /// Es idempotente: si no queda nada antiguo, no hace nada. Los restos que estén en uso por el
    /// motor de audio se borran en el siguiente arranque.
    /// </summary>
    static class Migration
    {
        const string Old = "OctaBass";

        public static void Run()
        {
            Step(MigrateAppData);
            Step(MigrateState);
            Step(MigrateEapo);
            Step(CleanupOld);
            // el motor de audio suelta el plugin antiguo unos segundos después de cambiar config.txt
            new System.Threading.Thread(() => { System.Threading.Thread.Sleep(6000); Step(CleanupOld); }) { IsBackground = true }.Start();
        }

        static void Step(Action a)
        {
            try { a(); } catch (Exception ex) { SharedState.Log("Migración: " + ex.GetType().Name + ": " + ex.Message); }
        }

        static string AppData(string name)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), name);
        }

        static void MigrateAppData()
        {
            string from = AppData(Old), to = AppData("NutzDSP");
            if (!Directory.Exists(from)) return;
            CopyTree(from, to);
            // presets: .obp → .nzp
            string presets = Path.Combine(to, "Presets");
            if (Directory.Exists(presets))
                foreach (var f in Directory.GetFiles(presets, "*.obp"))
                {
                    string n = Path.ChangeExtension(f, ".nzp");
                    if (!File.Exists(n)) File.Move(f, n); else File.Delete(f);
                }
            Directory.Delete(from, true);
        }

        static void CopyTree(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from))
            {
                string dest = Path.Combine(to, Path.GetFileName(f));
                if (!File.Exists(dest)) File.Copy(f, dest);
            }
            foreach (var d in Directory.GetDirectories(from))
                CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
        }

        static string OldStateDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Old); }
        }

        static void MigrateState()
        {
            string old = Path.Combine(OldStateDir, "state.bin");
            if (!File.Exists(old) || File.Exists(SharedState.FilePath)) return;
            SharedState.EnsureDir();
            // El plugin antiguo puede tenerlo abierto: copiar compartiendo lectura/escritura
            using (var src = new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var dst = new FileStream(SharedState.FilePath, FileMode.CreateNew, FileAccess.Write))
                src.CopyTo(dst);
            SharedState.Log("Migración: ajustes copiados desde " + old);
        }

        static void MigrateEapo()
        {
            string cfg = Eapo.ConfigDir;
            if (cfg == null) return;
            string txt = Path.Combine(cfg, "config.txt"), oldInc = "Include: " + Old + ".txt";
            bool wasActive = false;
            if (File.Exists(txt))
            {
                var lines = File.ReadAllLines(txt);
                var kept = lines.Where(l => !l.Trim().Equals(oldInc, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (kept.Length != lines.Length)
                {
                    wasActive = true;
                    File.WriteAllLines(txt, kept, new UTF8Encoding(false));
                }
            }
            string oldFile = Path.Combine(cfg, Old + ".txt");
            if (File.Exists(oldFile)) File.Delete(oldFile);
            if (wasActive)
            {
                Eapo.Activate();   // instala NutzDSP.txt + config\NutzDSP\ con el plugin nuevo
                SharedState.Log("Migración: integración de Equalizer APO renombrada a NutzDSP");
            }
        }

        /// <summary>Borra la carpeta del plugin y el estado antiguos (si el motor de audio ya los soltó).</summary>
        static void CleanupOld()
        {
            string cfg = Eapo.ConfigDir;
            if (cfg != null)
            {
                string oldPlugin = Path.Combine(cfg, Old);
                if (Directory.Exists(oldPlugin))
                    try { Directory.Delete(oldPlugin, true); } catch (Exception) { }
            }
            if (Directory.Exists(OldStateDir) && File.Exists(SharedState.FilePath))
                try { Directory.Delete(OldStateDir, true); } catch (Exception) { }
        }
    }
}
