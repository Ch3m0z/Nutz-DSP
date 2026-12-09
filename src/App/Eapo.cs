using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Nutz
{
    /// <summary>Integración con Equalizer APO: instala el plugin y lo incluye en config.txt.</summary>
    static class Eapo
    {
        const string IncludeLine = "Include: NutzDSP.txt";
        const string IncludeFile = "NutzDSP.txt";

        public static string ConfigDir
        {
            get
            {
                try
                {
                    using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (var k = hk.OpenSubKey(@"SOFTWARE\EqualizerAPO"))
                    {
                        string p = k == null ? null : k.GetValue("ConfigPath") as string;
                        return p != null && Directory.Exists(p) ? p : null;
                    }
                }
                catch (Exception) { return null; }
            }
        }

        public static bool Installed { get { return ConfigDir != null; } }
        static string ConfigTxt { get { return Path.Combine(ConfigDir, "config.txt"); } }

        static bool IsOurLine(string line)
        {
            return line.Trim().Equals(IncludeLine, StringComparison.OrdinalIgnoreCase);
        }

        public static bool Active
        {
            get
            {
                try
                {
                    return Installed && File.Exists(ConfigTxt) && File.Exists(Path.Combine(ConfigDir, IncludeFile)) &&
                           File.ReadAllLines(ConfigTxt).Any(IsOurLine);
                }
                catch (Exception) { return false; }
            }
        }

        /// <summary>
        /// Shim del plugin según la arquitectura de Windows: el motor de audio (y Equalizer APO) es de
        /// 64 bits en Windows de 64 bits y de 32 bits en Windows de 32 bits. Se instala siempre como NutzVST.dll.
        /// </summary>
        static string ShimFile { get { return Environment.Is64BitOperatingSystem ? "NutzVST.dll" : "NutzVST32.dll"; } }

        static string PluginSource { get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "plugin"); } }

        /// <summary>Copia el plugin a la carpeta de Equalizer APO y lo añade a config.txt.</summary>
        public static void Activate()
        {
            string cfg = ConfigDir;
            if (cfg == null) throw new InvalidOperationException("Equalizer APO no está instalado.");
            string vst = Path.Combine(PluginSource, ShimFile), core = Path.Combine(PluginSource, "NutzCore.dll");
            if (!File.Exists(vst) || !File.Exists(core))
                throw new FileNotFoundException("Falta la carpeta 'plugin' junto a NutzDSP.exe (" + ShimFile + " y NutzCore.dll).");

            // Carpeta por versión: un DLL cargado por el motor de audio no se puede sobrescribir.
            string hash = Hash(vst, core);
            string root = Path.Combine(cfg, "NutzDSP");
            string dest = Path.Combine(root, hash);
            if (!File.Exists(Path.Combine(dest, "NutzCore.dll")))
            {
                Directory.CreateDirectory(dest);
                File.Copy(core, Path.Combine(dest, "NutzCore.dll"), true);
                File.Copy(vst, Path.Combine(dest, "NutzVST.dll"), true);
            }

            // Estado compartido con permisos para el servicio de audio
            using (SharedState.Open(true)) { }

            File.WriteAllText(Path.Combine(cfg, IncludeFile),
                "# Nutz DSP - generado automáticamente, no editar\r\n" +
                "VSTPlugin: Library \"" + Path.Combine(dest, "NutzVST.dll") + "\"\r\n", new UTF8Encoding(false));

            var lines = File.Exists(ConfigTxt) ? File.ReadAllLines(ConfigTxt).ToList() : new List<string>();
            if (!lines.Any(IsOurLine))
            {
                lines.Add(IncludeLine);
                File.WriteAllLines(ConfigTxt, lines.ToArray(), new UTF8Encoding(false));
            }

            // Borrar versiones antiguas que ya no estén en uso
            foreach (var d in Directory.GetDirectories(root))
                if (!string.Equals(Path.GetFileName(d), hash, StringComparison.OrdinalIgnoreCase))
                    try { Directory.Delete(d, true); } catch (Exception) { }
        }

        /// <summary>Quita Nutz DSP de config.txt (Equalizer APO lo descarga al instante).</summary>
        public static void Deactivate()
        {
            if (!Installed || !File.Exists(ConfigTxt)) return;
            var lines = File.ReadAllLines(ConfigTxt);
            var kept = lines.Where(l => !IsOurLine(l)).ToArray();
            if (kept.Length != lines.Length) File.WriteAllLines(ConfigTxt, kept, new UTF8Encoding(false));
        }

        /// <summary>¿El plugin instalado es distinto del que viene junto al exe?</summary>
        public static bool NeedsUpdate()
        {
            try
            {
                string vst = Path.Combine(PluginSource, ShimFile), core = Path.Combine(PluginSource, "NutzCore.dll");
                if (!File.Exists(vst) || !File.Exists(core)) return false;
                string inc = File.ReadAllText(Path.Combine(ConfigDir, IncludeFile));
                return inc.IndexOf(Hash(vst, core), StringComparison.OrdinalIgnoreCase) < 0;
            }
            catch (Exception) { return false; }
        }

        static string Hash(params string[] files)
        {
            using (var sha = SHA1.Create())
            {
                var all = files.SelectMany(File.ReadAllBytes).ToArray();
                return BitConverter.ToString(sha.ComputeHash(all)).Replace("-", "").Substring(0, 10).ToLowerInvariant();
            }
        }
    }
}
