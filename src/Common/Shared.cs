using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace OctaBass
{
    /// <summary>
    /// Bloque de memoria compartida entre la interfaz (OctaBass.exe) y el plugin que corre dentro
    /// del motor de audio de Windows (audiodg.exe). Es un archivo mapeado en memoria, así que
    /// además sirve como almacenamiento persistente de los ajustes.
    /// </summary>
    public sealed unsafe class SharedState : IDisposable
    {
        public const int Size = 4096;
        public const int MagicValue = 0x3153424F; // "OBS1"

        // Desplazamientos (bytes)
        const int OMagic = 0, OVersion = 4;
        const int OLpF = 8, OLpS = 12, OHpF = 16, OHpS = 20, OGain = 24, OBassOn = 28;
        const int OVHpF = 32, OVHpS = 36, OMaster = 40, OBypass = 44, OEq = 48; // 32 floats -> 176
        // v2: generador
        const int OMode = 176, OFine = 180, OGrain = 184, OAlign = 188, ODetect = 192, OStab = 196,
                  OAttack = 200, ORelease = 204, OLayout = 208, LayoutV2 = 2;
        const int OInPeak = 256, OOutPeak = 260, OBeat = 264, ORate = 268, OChannels = 272;

        public static readonly string Dir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OctaBass");
        public static readonly string FilePath = Path.Combine(Dir, "state.bin");

        FileStream fs;
        MemoryMappedFile mmf;
        MemoryMappedViewAccessor view;
        byte* p;

        SharedState() { }

        public static string LastError;

        /// <summary>Registro de diagnóstico (solo eventos puntuales, nunca en cada bloque de audio).</summary>
        public static void Log(string msg)
        {
            try
            {
                string f = Path.Combine(Dir, "plugin.log");
                if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" +
                    System.Diagnostics.Process.GetCurrentProcess().ProcessName + " " + Environment.UserName + "] " + msg + Environment.NewLine);
            }
            catch (Exception) { }
        }

        /// <summary>Abre el estado compartido. create=true (interfaz) crea carpeta, permisos y valores por defecto.</summary>
        public static SharedState Open(bool create)
        {
            if (create)
            {
                Directory.CreateDirectory(Dir);
                try
                {
                    // El motor de audio corre como LOCAL SERVICE: necesita leer y escribir aquí.
                    var sec = Directory.GetAccessControl(Dir);
                    var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
                    sec.AddAccessRule(new FileSystemAccessRule(everyone, FileSystemRights.Modify,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                    Directory.SetAccessControl(Dir, sec);
                }
                catch (Exception) { }
            }
            else if (!File.Exists(FilePath)) return null;

            var s = new SharedState();
            try
            {
                s.fs = new FileStream(FilePath, create ? FileMode.OpenOrCreate : FileMode.Open, FileAccess.ReadWrite,
                                      FileShare.ReadWrite | FileShare.Delete);
                bool fresh = s.fs.Length < Size;
                if (fresh) s.fs.SetLength(Size);
                s.mmf = MemoryMappedFile.CreateFromFile(s.fs, null, Size, MemoryMappedFileAccess.ReadWrite, null,
                                                         HandleInheritability.None, true);
                s.view = s.mmf.CreateViewAccessor(0, Size);
                byte* ptr = null;
                s.view.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);
                s.p = ptr + s.view.PointerOffset;
                if (create && *(int*)(s.p + OMagic) != MagicValue)
                {
                    s.Write(new DspParams());
                    *(int*)(s.p + OMagic) = MagicValue;
                }
                return s;
            }
            catch (Exception ex)
            {
                LastError = ex.GetType().Name + ": " + ex.Message;
                s.Dispose();
                if (create) throw;
                return null;
            }
        }

        public bool Valid { get { return p != null && *(int*)(p + OMagic) == MagicValue; } }
        public int Version { get { return Volatile.Read(ref *(int*)(p + OVersion)); } }

        float F(int o) { return *(float*)(p + o); }
        void F(int o, float v) { *(float*)(p + o) = v; }

        /// <summary>Copia los parámetros del bloque compartido a P.</summary>
        public void Read(DspParams P)
        {
            P.BassLpFreq = F(OLpF); P.BassLpSlope = F(OLpS);
            P.BassHpFreq = F(OHpF); P.BassHpSlope = F(OHpS);
            P.BassGainDb = F(OGain); P.BassOn = *(int*)(p + OBassOn) != 0;
            P.VoiceHpFreq = F(OVHpF); P.VoiceHpSlope = F(OVHpS);
            P.MasterDb = F(OMaster); P.Bypass = *(int*)(p + OBypass) != 0;
            for (int i = 0; i < 32; i++) P.Eq[i] = F(OEq + 4 * i);
            if (*(int*)(p + OLayout) == LayoutV2)
            {
                P.Mode = *(int*)(p + OMode); P.FineSemis = F(OFine); P.GrainMs = F(OGrain);
                P.Align = *(int*)(p + OAlign) != 0; P.DetectHz = F(ODetect); P.Stabilizer = F(OStab);
                P.AttackMs = F(OAttack); P.ReleaseMs = F(ORelease);
            }
            else
            {
                // Estado de la versión 1: valores por defecto del generador
                var d = new DspParams();
                P.Mode = d.Mode; P.FineSemis = d.FineSemis; P.GrainMs = d.GrainMs; P.Align = d.Align;
                P.DetectHz = d.DetectHz; P.Stabilizer = d.Stabilizer; P.AttackMs = d.AttackMs; P.ReleaseMs = d.ReleaseMs;
            }
        }

        /// <summary>Escribe P en el bloque compartido y avisa al plugin (incrementa la versión).</summary>
        public void Write(DspParams P)
        {
            F(OLpF, P.BassLpFreq); F(OLpS, P.BassLpSlope);
            F(OHpF, P.BassHpFreq); F(OHpS, P.BassHpSlope);
            F(OGain, P.BassGainDb); *(int*)(p + OBassOn) = P.BassOn ? 1 : 0;
            F(OVHpF, P.VoiceHpFreq); F(OVHpS, P.VoiceHpSlope);
            F(OMaster, P.MasterDb); *(int*)(p + OBypass) = P.Bypass ? 1 : 0;
            for (int i = 0; i < 32; i++) F(OEq + 4 * i, P.Eq[i]);
            *(int*)(p + OMode) = P.Mode; F(OFine, P.FineSemis); F(OGrain, P.GrainMs);
            *(int*)(p + OAlign) = P.Align ? 1 : 0; F(ODetect, P.DetectHz); F(OStab, P.Stabilizer);
            F(OAttack, P.AttackMs); F(ORelease, P.ReleaseMs);
            *(int*)(p + OLayout) = LayoutV2;
            Interlocked.Increment(ref *(int*)(p + OVersion));
        }

        // ---- Estado que publica el plugin ----

        public void Report(float inPeak, float outPeak, int rate, int channels)
        {
            if (inPeak > F(OInPeak)) F(OInPeak, inPeak);
            if (outPeak > F(OOutPeak)) F(OOutPeak, outPeak);
            *(int*)(p + ORate) = rate;
            *(int*)(p + OChannels) = channels;
            Interlocked.Increment(ref *(int*)(p + OBeat));
        }

        public int Heartbeat { get { return Volatile.Read(ref *(int*)(p + OBeat)); } }
        public int SampleRate { get { return *(int*)(p + ORate); } }

        /// <summary>Lee y pone a cero los picos (para los medidores de la interfaz).</summary>
        public void TakePeaks(out float inPeak, out float outPeak)
        {
            inPeak = F(OInPeak); outPeak = F(OOutPeak);
            F(OInPeak, 0); F(OOutPeak, 0);
        }

        public void Dispose()
        {
            if (view != null)
            {
                if (p != null) { view.SafeMemoryMappedViewHandle.ReleasePointer(); p = null; }
                view.Dispose(); view = null;
            }
            if (mmf != null) { mmf.Dispose(); mmf = null; }
            if (fs != null) { fs.Dispose(); fs = null; }
        }
    }
}
