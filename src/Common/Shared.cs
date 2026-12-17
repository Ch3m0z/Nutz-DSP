using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace Nutz
{
    /// <summary>
    /// Bloque de memoria compartida entre la interfaz (NutzDSP.exe) y el plugin que corre dentro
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
                  OAttack = 200, ORelease = 204, OLayout = 208, LayoutV2 = 2, LayoutV3 = 3, LayoutV4 = 4;
        // v3: pasa banda y limitador
        const int OSweep = 212, OWide = 216, OLimOn = 220, OLimCeil = 224, OLimAtt = 228, OLimRel = 232, OLimHold = 236;
        // v4: retención del limitador (antes anticipación) y frecuencias tope de los filtros
        const int OBassMax = 240, OVoiceMax = 244, OEqOff = 248; // EqOff: 0 = EQ encendido
        // v4b: tipo de filtro del bajo, filtros independientes y pendientes máximas
        const int OBassType = 296, OBassHpF2 = 300, OBassLpF2 = 304, OBassSlopeMax = 308, OVoiceSlopeMax = 312, OEqBands = 316;
        // sección CONTROL DE GRAVES (modo ORIGINAL); OGrMark = 1 cuando está guardada
        const int OGrMark = 320, OGrType = 324, OGrSweep = 328, OGrWide = 332, OGrHp = 336, OGrLp = 340,
                  OGrHpS = 344, OGrLpS = 348, OGrGain = 352, OGrOff = 356, OGrMax = 360, OGrSlopeMax = 364;
        // visualizador: VizOn (parámetro) y 32 niveles por banda que publica el plugin
        const int OVizOn = 368, OViz = 400;   // 400..527
        // ganancia máxima del EQ (OEqMaxSet = 1 cuando está guardada; antes era fija en ±12 dB)
        const int OEqMaxSet = 372, OEqMax = 376, OEqWide = 380, OEqLinked = 384;
        // medidor de CPU: carga máxima, suma y cantidad de bloques, bloques que no llegaron a tiempo
        const int OCpuMax = 528, OCpuSum = 532, OCpuCount = 536, OCpuLate = 540;
        const int OInPeak = 256, OOutPeak = 260, OBeat = 264, ORate = 268, OChannels = 272, OPrePeak = 276, OMinGain = 280;

        public static readonly string Dir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NutzDSP");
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
                EnsureDir();
            }
            else if (!File.Exists(FilePath)) return null;
            return OpenFile(create);
        }

        /// <summary>Crea la carpeta compartida con permisos de escritura para el servicio de audio.</summary>
        public static void EnsureDir()
        {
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
        }

        static SharedState OpenFile(bool create)
        {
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
            int layout = *(int*)(p + OLayout);
            P.BassLpSlope = F(OLpS); P.BassHpSlope = F(OHpS);
            if (layout >= LayoutV3)
            {
                P.BassSweep = F(OSweep); P.BassWide = F(OWide);
                P.LimOn = *(int*)(p + OLimOn) != 0; P.LimCeilDb = F(OLimCeil);
                if (layout >= LayoutV4)
                {
                    P.LimAttMs = F(OLimAtt); P.LimRelMs = F(OLimRel); P.LimHoldMs = F(OLimHold);
                    P.BassMaxHz = F(OBassMax); P.VoiceMaxHz = F(OVoiceMax);
                    P.EqOn = *(int*)(p + OEqOff) == 0;
                    P.BassFilterType = *(int*)(p + OBassType) == 1 ? 1 : 0;
                    P.EqBands = DspProcessor.NormBands(*(int*)(p + OEqBands));   // 0 (estado anterior) → 32
                    P.VizOn = *(int*)(p + OVizOn) != 0;
                    if (*(int*)(p + OEqMaxSet) == 1) P.EqMaxDb = Math.Max(0, Math.Min(DspParams.EqMaxLimit, F(OEqMax)));
                    P.EqWide = *(int*)(p + OEqWide) == 1; P.EqLinked = *(int*)(p + OEqLinked) == 1;
                    if (*(int*)(p + OGrMark) == 1)
                    {
                        var g = P.Graves;
                        g.FilterType = *(int*)(p + OGrType) == 1 ? 1 : 0;
                        g.Sweep = F(OGrSweep); g.Wide = F(OGrWide); g.HpFreq = F(OGrHp); g.LpFreq = F(OGrLp);
                        g.HpSlope = F(OGrHpS); g.LpSlope = F(OGrLpS); g.GainDb = F(OGrGain);
                        g.On = *(int*)(p + OGrOff) == 0; g.MaxHz = F(OGrMax);
                        g.SlopeMax = Math.Max(DspParams.SlopeMaxMin, Math.Min(DspParams.SlopeMaxMax, F(OGrSlopeMax)));
                    }
                    float lp2 = F(OBassLpF2);
                    if (lp2 >= 20) { P.BassLpFreq = lp2; P.BassHpFreq = F(OBassHpF2); }
                    else { double lo, hi; P.BandEdges(out lo, out hi); P.BassLpFreq = (float)Math.Max(20, hi); P.BassHpFreq = (float)lo; }
                    P.BassSlopeMax = Math.Max(DspParams.SlopeMaxMin, Math.Min(DspParams.SlopeMaxMax, F(OBassSlopeMax)));
                    P.VoiceSlopeMax = Math.Max(DspParams.SlopeMaxMin, Math.Min(DspParams.SlopeMaxMax, F(OVoiceSlopeMax)));
                }
                // v3: tiempos del limitador anterior → valores por defecto del nuevo limitador
            }
            else
            {
                // Versiones anteriores guardaban pasa bajos/pasa altos: convertir a centro y ancho
                float lp = F(OLpF), hp = F(OHpF);
                if (lp > hp && lp <= 100) { P.BassSweep = (lp + hp) / 2; P.BassWide = lp - hp; }
            }
            P.BassGainDb = F(OGain); P.BassOn = *(int*)(p + OBassOn) != 0;
            P.VoiceHpFreq = F(OVHpF); P.VoiceHpSlope = F(OVHpS);
            P.MasterDb = F(OMaster); P.Bypass = *(int*)(p + OBypass) != 0;
            for (int i = 0; i < 32; i++) P.Eq[i] = F(OEq + 4 * i);
            if (layout >= LayoutV2)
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
            double lo, hi;
            P.BandEdges(out lo, out hi);
            F(OLpF, (float)hi); F(OLpS, P.BassLpSlope);
            F(OHpF, (float)lo); F(OHpS, P.BassHpSlope);
            F(OSweep, P.BassSweep); F(OWide, P.BassWide);
            *(int*)(p + OLimOn) = P.LimOn ? 1 : 0; F(OLimCeil, P.LimCeilDb);
            F(OLimAtt, P.LimAttMs); F(OLimRel, P.LimRelMs); F(OLimHold, P.LimHoldMs);
            F(OBassMax, P.BassMaxHz); F(OVoiceMax, P.VoiceMaxHz);
            *(int*)(p + OEqOff) = P.EqOn ? 0 : 1;
            {
                var g = P.Graves;
                *(int*)(p + OGrType) = g.FilterType; F(OGrSweep, g.Sweep); F(OGrWide, g.Wide); F(OGrHp, g.HpFreq); F(OGrLp, g.LpFreq);
                F(OGrHpS, g.HpSlope); F(OGrLpS, g.LpSlope); F(OGrGain, g.GainDb); *(int*)(p + OGrOff) = g.On ? 0 : 1;
                F(OGrMax, g.MaxHz); F(OGrSlopeMax, g.SlopeMax); *(int*)(p + OGrMark) = 1;
            }
            *(int*)(p + OVizOn) = P.VizOn ? 1 : 0;
            F(OEqMax, P.EqMaxDb); *(int*)(p + OEqMaxSet) = 1;
            *(int*)(p + OEqWide) = P.EqWide ? 1 : 0; *(int*)(p + OEqLinked) = P.EqLinked ? 1 : 0;
            *(int*)(p + OBassType) = P.BassFilterType; *(int*)(p + OEqBands) = DspProcessor.NormBands(P.EqBands); F(OBassHpF2, P.BassHpFreq); F(OBassLpF2, P.BassLpFreq);
            F(OBassSlopeMax, P.BassSlopeMax); F(OVoiceSlopeMax, P.VoiceSlopeMax);
            F(OGain, P.BassGainDb); *(int*)(p + OBassOn) = P.BassOn ? 1 : 0;
            F(OVHpF, P.VoiceHpFreq); F(OVHpS, P.VoiceHpSlope);
            F(OMaster, P.MasterDb); *(int*)(p + OBypass) = P.Bypass ? 1 : 0;
            for (int i = 0; i < 32; i++) F(OEq + 4 * i, P.Eq[i]);
            *(int*)(p + OMode) = P.Mode; F(OFine, P.FineSemis); F(OGrain, P.GrainMs);
            *(int*)(p + OAlign) = P.Align ? 1 : 0; F(ODetect, P.DetectHz); F(OStab, P.Stabilizer);
            F(OAttack, P.AttackMs); F(ORelease, P.ReleaseMs);
            *(int*)(p + OLayout) = LayoutV4;
            Interlocked.Increment(ref *(int*)(p + OVersion));
        }

        // ---- Estado que publica el plugin ----

        public void Report(float inPeak, float outPeak, float prePeak, float minGain, int rate, int channels)
        {
            if (inPeak > F(OInPeak)) F(OInPeak, inPeak);
            if (outPeak > F(OOutPeak)) F(OOutPeak, outPeak);
            if (prePeak > F(OPrePeak)) F(OPrePeak, prePeak);
            float mg = F(OMinGain);
            if (mg <= 0 || minGain < mg) F(OMinGain, minGain);
            *(int*)(p + ORate) = rate;
            *(int*)(p + OChannels) = channels;
            Interlocked.Increment(ref *(int*)(p + OBeat));
        }

        /// <summary>Plugin: publica la energía de las 32 bandas (se guarda el máximo hasta que la interfaz lo lee).</summary>
        public void ReportSpectrum(float[] levels)
        {
            for (int k = 0; k < 32 && k < levels.Length; k++)
                if (levels[k] > F(OViz + 4 * k)) F(OViz + 4 * k, levels[k]);
        }

        /// <summary>Interfaz: toma la energía de las 32 bandas desde la última lectura.</summary>
        public void TakeSpectrum(float[] dst)
        {
            for (int k = 0; k < 32 && k < dst.Length; k++) { dst[k] = F(OViz + 4 * k); F(OViz + 4 * k, 0); }
        }

        /// <summary>Plugin: carga de un bloque (tiempo de procesado / duración del bloque).</summary>
        public void ReportCpu(float load)
        {
            if (load > F(OCpuMax)) F(OCpuMax, load);
            F(OCpuSum, F(OCpuSum) + load);
            *(int*)(p + OCpuCount) += 1;
            if (load >= 1f) *(int*)(p + OCpuLate) += 1;
        }

        /// <summary>Interfaz: carga media y máxima desde la última lectura, y bloques tardíos acumulados.</summary>
        public void TakeCpu(out float avg, out float max, out int late)
        {
            int n = *(int*)(p + OCpuCount);
            avg = n > 0 ? F(OCpuSum) / n : 0; max = F(OCpuMax); late = *(int*)(p + OCpuLate);
            F(OCpuSum, 0); F(OCpuMax, 0); *(int*)(p + OCpuCount) = 0;
        }

        public int Heartbeat { get { return Volatile.Read(ref *(int*)(p + OBeat)); } }
        public int SampleRate { get { return *(int*)(p + ORate); } }

        /// <summary>Lee y pone a cero los picos (para los medidores de la interfaz).</summary>
        public void TakePeaks(out float inPeak, out float outPeak)
        {
            inPeak = F(OInPeak); outPeak = F(OOutPeak);
            F(OInPeak, 0); F(OOutPeak, 0);
        }

        /// <summary>Pico antes del master y reducción máxima del limitador desde la última lectura.</summary>
        public void TakeMasterStats(out float prePeak, out float minGain)
        {
            prePeak = F(OPrePeak); minGain = F(OMinGain);
            if (minGain <= 0) minGain = 1;
            F(OPrePeak, 0); F(OMinGain, 1);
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
