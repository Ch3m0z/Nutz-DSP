using System;
using System.Threading;

namespace Nutz
{
    /// <summary>Biquad en forma directa transpuesta II (doble precisión).</summary>
    public sealed class Biquad
    {
        double b0 = 1, b1, b2, a1, a2;
        double z1, z2;

        public void Reset() { z1 = z2 = 0; }

        public double Process(double x)
        {
            double y = b0 * x + z1;
            z1 = b1 * x - a1 * y + z2;
            z2 = b2 * x - a2 * y;
            return y;
        }

        void Set(double nb0, double nb1, double nb2, double na0, double na1, double na2)
        {
            b0 = nb0 / na0; b1 = nb1 / na0; b2 = nb2 / na0;
            a1 = na1 / na0; a2 = na2 / na0;
        }

        /// <summary>Magnitud |H| a la frecuencia angular w (rad/muestra).</summary>
        public double Magnitude(double w)
        {
            double c1 = Math.Cos(w), s1 = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w);
            double nr = b0 + b1 * c1 + b2 * c2, ni = -(b1 * s1 + b2 * s2);
            double dr = 1 + a1 * c1 + a2 * c2, di = -(a1 * s1 + a2 * s2);
            return Math.Sqrt((nr * nr + ni * ni) / (dr * dr + di * di));
        }

        public void SetLowPass(double fs, double f, double q)
        {
            double w = 2 * Math.PI * f / fs, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
            Set((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al);
        }

        public void SetHighPass(double fs, double f, double q)
        {
            double w = 2 * Math.PI * f / fs, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
            Set((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al);
        }

        /// <summary>Pasa banda RBJ con ganancia 0 dB en el centro (para el visualizador).</summary>
        public void SetBandPass(double fs, double f, double q)
        {
            double w = 2 * Math.PI * f / fs, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
            Set(al, 0, -al, 1 + al, -2 * c, 1 - al);
        }

        public void SetPeak(double fs, double f, double q, double db)
        {
            double A = Math.Pow(10, db / 40), w = 2 * Math.PI * f / fs, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
            Set(1 + al * A, -2 * c, 1 - al * A, 1 + al / A, -2 * c, 1 - al / A);
        }

        public void SetFirstOrderLowPass(double fs, double f)
        {
            double k = Math.Tan(Math.PI * f / fs);
            Set(k, k, 0, k + 1, k - 1, 0);
        }

        public void SetFirstOrderHighPass(double fs, double f)
        {
            double k = Math.Tan(Math.PI * f / fs);
            Set(1, -1, 0, k + 1, k - 1, 0);
        }
    }

    /// <summary>Filtro Butterworth de orden 1..6 (6..36 dB/oct) en cascada de secciones.</summary>
    public sealed class ButterworthFilter
    {
        public const int MaxOrder = 17;   // 17 × 6 = 102 dB/oct (pendiente máxima −100)
        readonly Biquad[] st = MakeStages();
        static Biquad[] MakeStages() { var a = new Biquad[(MaxOrder + 1) / 2]; for (int i = 0; i < a.Length; i++) a[i] = new Biquad(); return a; }
        int count, order = -1;

        public void Set(double fs, double f, int ord, bool highPass)
        {
            if (ord < 1) ord = 1;
            if (ord > MaxOrder) ord = MaxOrder;
            if (f < 1) f = 1;
            if (f > fs * 0.45) f = fs * 0.45;
            int n = 0;
            if (ord % 2 == 1)
            {
                if (highPass) st[n].SetFirstOrderHighPass(fs, f); else st[n].SetFirstOrderLowPass(fs, f);
                n++;
                for (int k = 1; k <= (ord - 1) / 2; k++)
                {
                    double q = 1.0 / (2 * Math.Cos(Math.PI * k / ord));
                    if (highPass) st[n].SetHighPass(fs, f, q); else st[n].SetLowPass(fs, f, q);
                    n++;
                }
            }
            else
            {
                for (int k = 1; k <= ord / 2; k++)
                {
                    double q = 1.0 / (2 * Math.Cos(Math.PI * (2 * k - 1) / (2.0 * ord)));
                    if (highPass) st[n].SetHighPass(fs, f, q); else st[n].SetLowPass(fs, f, q);
                    n++;
                }
            }
            if (ord != order)
            {
                foreach (var s in st) s.Reset();
                order = ord;
            }
            count = n;
        }

        public double Process(double x)
        {
            for (int i = 0; i < count; i++) x = st[i].Process(x);
            return x;
        }

        public double Magnitude(double w)
        {
            double m = 1;
            for (int i = 0; i < count; i++) m *= st[i].Magnitude(w);
            return m;
        }
    }

    /// <summary>
    /// Pitch shifter de dos cabezales con fundido sin². Con la alineación activada, cada cabezal
    /// nuevo arranca en la posición donde su onda coincide con la del cabezal que sale
    /// (máxima correlación), lo que evita las cancelaciones periódicas ("vaivén").
    /// </summary>
    public sealed class PitchShifter
    {
        const int Size = 1 << 16, Mask = Size - 1;
        const int WinSize = 4096;
        static readonly float[] Win = MakeWin();

        readonly float[] buf = new float[Size];
        int w;
        double fs = 48000, L = 3360, ratio = 0.5;
        double d0, d1, a0, a1;
        bool align = true;

        static float[] MakeWin()
        {
            var t = new float[WinSize + 1];
            for (int i = 0; i <= WinSize; i++) { double s = Math.Sin(Math.PI * i / WinSize); t[i] = (float)(s * s); }
            return t;
        }

        static double W(double p) { return Win[(int)(p * WinSize)]; }

        public void Setup(double sampleRate)
        {
            fs = sampleRate;
            Array.Clear(buf, 0, Size);
            L = fs * 0.07;
            a0 = 0; a1 = L / 2;
            d0 = 2; d1 = 2 + L / 2 * (1 - ratio);
        }

        public void Set(double newRatio, double grainMs, bool alignOn)
        {
            ratio = Math.Max(0.25, Math.Min(0.95, newRatio));
            align = alignOn;
            double nL = Math.Max(fs * 0.015, Math.Min(fs * 0.2, fs * grainMs / 1000));
            if (Math.Abs(nL - L) > 1) { a0 = a0 / L * nL; a1 = a1 / L * nL; L = nL; }
        }

        double Read(double delay)
        {
            double pos = w - delay + Size;
            int i = (int)pos;
            double fr = pos - i;
            float a = buf[i & Mask], b = buf[(i + 1) & Mask];
            return a + (b - a) * fr;
        }

        /// <summary>Retardo inicial del nuevo cabezal: el más corto si no hay alineación, o el de mayor correlación.</summary>
        double StartDelay(double otherDelay)
        {
            if (!align) return 2;
            double sc = fs / 48000.0;
            int search = (int)(fs * 0.026);          // periodos hasta ~38 Hz de entrada
            int win = (int)(fs * 0.018);
            int cs = Math.Max(1, (int)(2 * sc)), ws = Math.Max(1, (int)(6 * sc));
            int pO = (int)(w - otherDelay + Size);
            double best = double.MinValue;
            int bestD = 2;
            for (int d = 2; d < 2 + search; d += cs)
            {
                int pN = w - d + Size;
                double c = 0, e = 0;
                for (int j = 0; j < win; j += ws)
                {
                    float xn = buf[(pN - j) & Mask];
                    c += buf[(pO - j) & Mask] * xn;
                    e += xn * xn;
                }
                double score = c / Math.Sqrt(e + 1e-12);
                if (score > best) { best = score; bestD = d; }
            }
            return bestD;
        }

        public double Process(double x)
        {
            buf[w] = (float)x;
            if (a0 >= L) { a0 -= L; d0 = StartDelay(d1); }
            if (a1 >= L) { a1 -= L; d1 = StartDelay(d0); }
            double y = W(a0 / L) * Read(d0) + W(a1 / L) * Read(d1);
            double inc = 1 - ratio;
            d0 = Math.Min(d0 + inc, Size - 8);
            d1 = Math.Min(d1 + inc, Size - 8);
            a0 += 1; a1 += 1;
            w = (w + 1) & Mask;
            return y;
        }
    }

    /// <summary>Divisor de octava (estilo analógico): invierte la señal cada dos ciclos → f/2.</summary>
    public sealed class OctaveDivider
    {
        double prev, sq = 1;
        bool armed;

        public double Process(double x, double env)
        {
            double th = 0.08 * env;
            if (x < -th) armed = true;
            if (armed && prev < 0 && x >= 0) { armed = false; sq = -sq; }
            prev = x;
            return x * sq;
        }
    }

    /// <summary>Sintetizador subarmónico: sigue la frecuencia del bajo y genera una senoidal limpia.</summary>
    public sealed class SubSynth
    {
        double fs = 48000, phase, freq = 50, prev;
        bool armed;
        int count;

        public void Setup(double sampleRate) { fs = sampleRate; phase = 0; count = 0; }

        public double Process(double x, double env, double ratio, double maxHz)
        {
            count++;
            double th = 0.08 * env;
            if (x < -th) armed = true;
            if (armed && prev < 0 && x >= 0)
            {
                armed = false;
                double f = fs / count;
                if (f >= 18 && f <= maxHz * 1.3) freq += (f - freq) * 0.5;
                count = 0;
            }
            prev = x;
            phase += 2 * Math.PI * freq * ratio / fs;
            if (phase > 2 * Math.PI) phase -= 2 * Math.PI;
            return Math.Sin(phase) * env;
        }
    }

    /// <summary>
    /// Limitador de picos estéreo "brickwall" sin distorsión:
    ///  - Anticipación = ATAQUE: la ganancia empieza a bajar antes de que llegue el pico y llega
    ///    exactamente a la necesaria justo en el pico (rampa lineal), así que nunca recorta.
    ///  - RETENCIÓN: mantiene la ganancia al menos un ciclo de la onda más grave, para que no
    ///    suba y baje dentro de cada ciclo del bajo (eso es lo que produce distorsión).
    ///  - LIBERACIÓN: recuperación exponencial al terminar la retención.
    /// </summary>
    public sealed class Limiter
    {
        const int Size = 1 << 15, M = Size - 1;
        readonly double[] dl = new double[Size], dr = new double[Size], box = new double[Size];
        readonly double[] qVal = new double[Size];
        readonly long[] qIdx = new long[Size];
        int w = 1, hold;
        long n, head, tail;
        double r = 1, sum = 1, rel, ceil = 1;
        public double MinGain = 1;

        public Limiter() { Reset(); }

        public void Set(double fs, double ceilDb, double attMs, double relMs, double holdMs)
        {
            ceil = Math.Pow(10, ceilDb / 20);
            rel = 1 - Math.Exp(-1.0 / Math.Max(1, relMs * fs / 1000));
            int nw = Math.Max(1, Math.Min(Size / 4, (int)Math.Round(attMs * fs / 1000)));
            hold = Math.Max(0, Math.Min(Size / 2, (int)Math.Round(holdMs * fs / 1000)));
            if (nw != w) { w = nw; Resum(); }
        }

        void Resum() { sum = 0; for (int i = 1; i <= w; i++) sum += box[(n - i) & M]; }

        public void Reset()
        {
            Array.Clear(dl, 0, Size); Array.Clear(dr, 0, Size);
            for (int i = 0; i < Size; i++) box[i] = 1;
            r = 1; head = tail = 0; Resum();
        }

        public void Process(ref double l, ref double rr)
        {
            double peak = Math.Max(Math.Abs(l), Math.Abs(rr));
            double target = peak > ceil ? ceil / peak : 1;
            // mínimo de la ganancia necesaria en la ventana anticipación + retención
            while (tail > head && qVal[(tail - 1) & M] >= target) tail--;
            qVal[tail & M] = target; qIdx[tail & M] = n; tail++;
            while (qIdx[head & M] <= n - (w + hold + 1)) head++;
            double held = qVal[head & M];
            r = held < r ? held : r + (held - r) * rel;
            // promedio móvil de w muestras = rampa suave que alcanza la ganancia justo en el pico
            if ((n & 0xFFFF) == 0) Resum();   // evita la deriva numérica de la suma
            sum += r - box[(n - w) & M];
            box[n & M] = r;
            double g = sum / w;
            if (g < MinGain) MinGain = g;

            dl[n & M] = l; dr[n & M] = rr;
            long rp = (n - w) & M;
            double ol = dl[rp] * g, or = dr[rp] * g;
            n++;
            // red de seguridad (con la rampa nunca debería actuar)
            if (ol > ceil) ol = ceil; else if (ol < -ceil) ol = -ceil;
            if (or > ceil) or = ceil; else if (or < -ceil) or = -ceil;
            l = ol; rr = or;
        }
    }

    /// <summary>
    /// Parámetros de una sección de bajos (CONTROL DE SUBGRAVES o CONTROL DE GRAVES): tipo de filtro,
    /// pasa banda SWEEP/WIDE o pasa altos + pasa bajos independientes, pendientes, ganancia y ON.
    /// </summary>
    public sealed class BandParams
    {
        public int FilterType = DspParams.FilterBandPass;
        public float Sweep = 41, Wide = 58;          // pasa banda: centro y ancho (Hz)
        public float HpFreq = 12, LpFreq = 70;       // independientes
        public float HpSlope = 24, LpSlope = 24;     // pendiente izquierda / derecha (dB/oct)
        public float GainDb = 0;
        public bool On = true;
        public float MaxHz = 100;                    // frecuencia tope (40–300 Hz)
        public float SlopeMax = 36;                  // pendiente máxima de los deslizadores

        public double Top { get { return float.IsNaN(MaxHz) ? 100 : Math.Max(DspParams.BassMaxMin, Math.Min(DspParams.BassMaxMax, MaxHz)); } }

        /// <summary>Bordes de la banda (0–tope). lo &lt; 1 significa sin pasa altos.</summary>
        public void Edges(out double lo, out double hi)
        {
            double top = Top;
            if (FilterType == DspParams.FilterIndependent)
            {
                hi = Math.Max(20, Math.Min(top, LpFreq));
                lo = Math.Max(0, Math.Min(hi - 2, HpFreq));
                if (lo < 1) lo = 0;
                return;
            }
            double c = Math.Max(0, Math.Min(top, Sweep)), w = Math.Max(2, Math.Min(top, Wide));
            lo = c - w / 2;
            hi = Math.Max(10, Math.Min(top, c + w / 2));
            if (lo < 1) lo = 0;
            if (hi < lo + 2) hi = lo + 2;
        }

        public void CopyFrom(BandParams o)
        {
            FilterType = o.FilterType; Sweep = o.Sweep; Wide = o.Wide; HpFreq = o.HpFreq; LpFreq = o.LpFreq;
            HpSlope = o.HpSlope; LpSlope = o.LpSlope; GainDb = o.GainDb; On = o.On; MaxHz = o.MaxHz; SlopeMax = o.SlopeMax;
        }
    }

    /// <summary>Parámetros escritos por la interfaz y leídos por el hilo de audio.</summary>
    public sealed class DspParams
    {
        public const int ModePitch = 0, ModeDivider = 1, ModeSynth = 2, ModeOriginal = 3;
        public static bool ValidMode(int m) { return m >= 0 && m <= 3; }

        // Secciones de bajos: SUBGRAVES (señal generada) y GRAVES (señal original, modo ORIGINAL)
        public readonly BandParams Sub = new BandParams();
        public readonly BandParams Graves = new BandParams { Sweep = 55, Wide = 90, HpFreq = 20, LpFreq = 100 };
        /// <summary>Sección de bajos en uso: GRAVES en modo ORIGINAL, SUBGRAVES en los demás.</summary>
        public BandParams Active { get { return Mode == ModeOriginal ? Graves : Sub; } }

        // Accesos directos a la sección de subgraves (compatibilidad)
        public float BassSweep { get { return Sub.Sweep; } set { Sub.Sweep = value; } }
        public float BassWide { get { return Sub.Wide; } set { Sub.Wide = value; } }
        public int BassFilterType { get { return Sub.FilterType; } set { Sub.FilterType = value; } }
        public float BassHpFreq { get { return Sub.HpFreq; } set { Sub.HpFreq = value; } }
        public float BassLpFreq { get { return Sub.LpFreq; } set { Sub.LpFreq = value; } }
        public float BassSlopeMax { get { return Sub.SlopeMax; } set { Sub.SlopeMax = value; } }
        public float BassMaxHz { get { return Sub.MaxHz; } set { Sub.MaxHz = value; } }
        public float BassLpSlope { get { return Sub.LpSlope; } set { Sub.LpSlope = value; } }
        public float BassHpSlope { get { return Sub.HpSlope; } set { Sub.HpSlope = value; } }
        public float BassGainDb { get { return Sub.GainDb; } set { Sub.GainDb = value; } }
        public bool BassOn { get { return Sub.On; } set { Sub.On = value; } }
        public float VoiceSlopeMax = 36;               // pendiente máxima del deslizador de voces (36–100 dB/oct)
        public float VoiceMaxHz = 100;                 // frecuencia tope del pasa altos de voces (50–500 Hz)
        // Generador
        public int Mode = ModePitch;
        public float FineSemis = 0;      // -1..+1 semitono sobre -12
        public float GrainMs = 70;       // pitch: largo del grano
        public bool Align = true;        // pitch: alineación de fase
        public float DetectHz = 250;     // límite superior de la banda que se analiza
        public float Stabilizer = 50;    // 0..100 %
        public float AttackMs = 10, ReleaseMs = 150;
        // Voces y salida
        public float VoiceHpFreq = 40, VoiceHpSlope = 12;
        public float MasterDb = 0;
        public bool Bypass;
        public bool EqOn = true;
        public int EqBands = 32;          // número de bandas del ecualizador: 8, 16 o 32
        public float EqMaxDb = 12;        // ganancia máxima de los deslizadores del EQ (±0–100 dB)
        public bool EqWide;               // refuerzo AMPLIO (llega a las bandas vecinas) en lugar de EXACTO
        public bool EqLinked;             // deslizadores LIGADOS (solo afecta a la interfaz)
        public const float EqMaxLimit = 100;
        public bool VizOn;                // la interfaz muestra el visualizador: calcular el espectro
        // Limitador
        public bool LimOn = true;
        public float LimCeilDb = -0.3f, LimAttMs = 5, LimRelMs = 250, LimHoldMs = 50;
        public readonly float[] Eq = new float[32];
        public int Version;

        public void Touch() { Interlocked.Increment(ref Version); }

        public double Ratio { get { return Math.Pow(2, (-12 + FineSemis) / 12.0); } }

        public const int FilterBandPass = 0, FilterIndependent = 1;
        public const float SlopeMaxMin = 36, SlopeMaxMax = 100;
        public const float BassMaxMin = 40, BassMaxMax = 300, VoiceMaxMin = 50, VoiceMaxMax = 500;

        public double BassTop { get { return Sub.Top; } }
        public double VoiceTop { get { return float.IsNaN(VoiceMaxHz) ? 100 : Math.Max(VoiceMaxMin, Math.Min(VoiceMaxMax, VoiceMaxHz)); } }

        /// <summary>Bordes de la banda de SUBGRAVES (0–tope). lo &lt; 1 significa sin pasa altos.</summary>
        public void BandEdges(out double lo, out double hi) { Sub.Edges(out lo, out hi); }
    }

    public sealed class DspProcessor
    {
        public const int Bands = 32;
        public static readonly double[] BandFreqs = MakeBands();
        public const double EqQ = 4.3;      // ~1/3 de octava para 32 bandas en 10 octavas

        /// <summary>Número de bandas válido del ecualizador: 8, 16 o 32.</summary>
        public static int NormBands(int n) { return n == 8 || n == 16 ? n : 32; }

        static readonly double[][] freqsByCount = { MakeFreqs(8), MakeFreqs(16), MakeFreqs(32) };
        static double[] MakeFreqs(int n)
        {
            var f = new double[n];
            for (int i = 0; i < n; i++) f[i] = 20 * Math.Pow(1000, i / (double)(n - 1));
            return f;
        }

        /// <summary>Frecuencias centrales (20 Hz–20 kHz, espaciado logarítmico) para 8, 16 o 32 bandas.</summary>
        public static double[] Freqs(int n) { n = NormBands(n); return freqsByCount[n == 8 ? 0 : n == 16 ? 1 : 2]; }

        /// <summary>Q de cada campana según la separación entre bandas (32 → 1/3 oct, 16 → 2/3, 8 → 1,4 oct).</summary>
        /// <summary>
        /// Q del refuerzo AMPLIO: el ancho a media ganancia llega justo al centro de las bandas vecinas
        /// (el doble de la separación), así la curva es suave sin invadir las bandas de más allá.
        /// </summary>
        public static double QFor(int n, bool wide)
        {
            if (!wide) return QFor(n);
            n = NormBands(n);
            double bw = 2 * Math.Log(1000, 2) / (n - 1), r = Math.Pow(2, bw);
            return Math.Sqrt(r) / (r - 1);
        }

        public static double QFor(int n)
        {
            n = NormBands(n);
            if (n == 32) return EqQ;
            double bw = Math.Log(1000, 2) / (n - 1), r = Math.Pow(2, bw);
            return Math.Sqrt(r) / (r - 1);
        }
        public const double Makeup = 1.41;  // +3 dB
        public static double StabRmsMs = 30, StabSmoothMs = 8;

        public readonly DspParams P = new DspParams();
        double fs = 48000;
        int applied = -1;

        readonly ButterworthFilter preLp = new ButterworthFilter(), preHp = new ButterworthFilter();
        readonly PitchShifter shifter = new PitchShifter();
        readonly OctaveDivider divider = new OctaveDivider();
        readonly SubSynth synth = new SubSynth();
        readonly ButterworthFilter bassLp = new ButterworthFilter(), bassHp = new ButterworthFilter();
        readonly ButterworthFilter voiceL = new ButterworthFilter(), voiceR = new ButterworthFilter();
        readonly Biquad[] eqL = new Biquad[Bands], eqR = new Biquad[Bands];
        readonly bool[] eqOn = new bool[Bands];
        // visualizador: 32 pasa banda de 1/3 de octava sobre la salida (mono)
        readonly Biquad[] viz = new Biquad[Bands];
        readonly bool[] vizUse = new bool[Bands];
        readonly double[] vizAcc = new double[Bands];
        bool vizOn;
        /// <summary>Energía media (x²) de cada banda en el último bloque. Un seno a 0 dBFS da 0,5.</summary>
        public readonly float[] VizLevel = new float[Bands];
        public bool VizActive { get { return vizOn; } }
        int eqCount = 32;
        bool bassOn, bassHpOn, voiceOn, bypass;
        int mode;
        double bassGain, master, ratio = 0.5, detectHz = 250, stabAmount;
        double attCoef, relCoef, smoothCoef;
        double envSrc, msSrc, msGen, rmsCoef, stabGain = 1;

        public float InPeak, OutPeak, PrePeak;
        public float MinGain = 1;
        readonly Limiter limiter = new Limiter();
        bool limOn;

        public DspProcessor()
        {
            for (int i = 0; i < Bands; i++) { eqL[i] = new Biquad(); eqR[i] = new Biquad(); viz[i] = new Biquad(); }
        }

        static double[] MakeBands()
        {
            var f = new double[Bands];
            for (int i = 0; i < Bands; i++) f[i] = 20 * Math.Pow(1000, i / (double)(Bands - 1));
            return f;
        }

        static double EqLimit(DspParams p) { return float.IsNaN(p.EqMaxDb) ? 12 : Math.Max(0, Math.Min(DspParams.EqMaxLimit, p.EqMaxDb)); }

        public static int SlopeToOrder(float db) { return Math.Max(1, Math.Min(ButterworthFilter.MaxOrder, (int)Math.Round(db / 6))); }
        static double DbToLin(double db) { return Math.Pow(10, db / 20); }
        double Coef(double ms) { return 1 - Math.Exp(-1.0 / Math.Max(1, ms * fs / 1000)); }

        public void SetSampleRate(int rate)
        {
            fs = rate;
            shifter.Setup(fs);
            synth.Setup(fs);
            applied = -1;
        }

        static float Clamp(float v, float lo, float hi, float def)
        {
            if (float.IsNaN(v) || v < lo || v > hi) return def; // valores fuera de rango (p. ej. estado antiguo) → por defecto
            return v;
        }

        void Update()
        {
            applied = P.Version;
            var d = new DspParams();
            mode = DspParams.ValidMode(P.Mode) ? P.Mode : 0;
            ratio = Math.Pow(2, (-12 + Clamp(P.FineSemis, -1, 1, 0)) / 12.0);
            detectHz = Clamp(P.DetectHz, 60, 500, d.DetectHz);
            preLp.Set(fs, detectHz, 4, false);
            preHp.Set(fs, 18, 2, true);
            shifter.Set(ratio, Clamp(P.GrainMs, 15, 200, d.GrainMs), P.Align);
            stabAmount = Clamp(P.Stabilizer, 0, 100, d.Stabilizer) / 100.0;
            attCoef = Coef(Clamp(P.AttackMs, 0.5f, 200, d.AttackMs));
            relCoef = Coef(Clamp(P.ReleaseMs, 5, 2000, d.ReleaseMs));
            smoothCoef = Coef(StabSmoothMs);
            rmsCoef = Coef(StabRmsMs);

            // sección de bajos activa: GRAVES (ORIGINAL) o SUBGRAVES (generador)
            var band = mode == DspParams.ModeOriginal ? P.Graves : P.Sub;
            bassOn = band.On;
            double lo, hi;
            band.Edges(out lo, out hi);
            bassLp.Set(fs, hi, SlopeToOrder(band.LpSlope), false);
            bassHpOn = lo >= 1;
            if (bassHpOn) bassHp.Set(fs, lo, SlopeToOrder(band.HpSlope), true);
            bassGain = DbToLin(Clamp(band.GainDb, -40, 40, 0)) * Makeup;

            double vf = Math.Min(P.VoiceTop, P.VoiceHpFreq);
            voiceOn = vf >= 1;
            int vo = SlopeToOrder(P.VoiceHpSlope);
            if (voiceOn) { voiceL.Set(fs, vf, vo, true); voiceR.Set(fs, vf, vo, true); }

            bool vz = P.VizOn;
            if (vz && !vizOn) foreach (var v in viz) v.Reset();
            vizOn = vz;
            double[] vf32 = Freqs(32);
            for (int i = 0; i < Bands; i++)
            {
                vizUse[i] = vf32[i] < fs * 0.45;
                if (vizUse[i]) viz[i].SetBandPass(fs, vf32[i], EqQ);
            }

            int nb = NormBands(P.EqBands);
            double[] bf = Freqs(nb);
            double eqQ = QFor(nb, P.EqWide);
            if (nb != eqCount) { for (int i = 0; i < Bands; i++) { eqL[i].Reset(); eqR[i].Reset(); } eqCount = nb; }
            for (int i = 0; i < Bands; i++)
            {
                double lim = EqLimit(P);
                double g = P.EqOn && i < nb ? Math.Max(-lim, Math.Min(lim, P.Eq[i])) : 0;
                bool on = Math.Abs(g) > 0.05 && i < nb && bf[i] < fs * 0.45;
                if (on)
                {
                    if (!eqOn[i]) { eqL[i].Reset(); eqR[i].Reset(); }
                    eqL[i].SetPeak(fs, bf[i], eqQ, g);
                    eqR[i].SetPeak(fs, bf[i], eqQ, g);
                }
                eqOn[i] = on;
            }
            master = DbToLin(P.MasterDb);
            bypass = P.Bypass;
            if (P.LimOn && !limOn) limiter.Reset();
            limOn = P.LimOn;
            limiter.Set(fs, Clamp(P.LimCeilDb, -24, 0, d.LimCeilDb), Clamp(P.LimAttMs, 0.5f, 20, d.LimAttMs),
                        Clamp(P.LimRelMs, 10, 2000, d.LimRelMs), Clamp(P.LimHoldMs, 0, 200, d.LimHoldMs));
        }

        /// <summary>Saturador suave: lineal hasta 0,8 y aplasta los picos hacia 1,0 (distorsión tipo amplificador).</summary>
        static double SoftClip(double x)
        {
            double a = Math.Abs(x);
            if (a <= 0.8) return x;
            double y = 0.8 + 0.2 * Math.Tanh((a - 0.8) / 0.2);
            return x < 0 ? -y : y;
        }

        double Follow(double env, double x)
        {
            double a = Math.Abs(x);
            return env + (a > env ? attCoef : relCoef) * (a - env);
        }

        /// <summary>Genera la señal subarmónica a partir del bajo original (ya filtrado).</summary>
        double Generate(double src)
        {
            envSrc = Follow(envSrc, src);
            double g;
            switch (mode)
            {
                case DspParams.ModeDivider: g = divider.Process(src, envSrc); break;
                case DspParams.ModeSynth: g = synth.Process(src, envSrc, ratio, detectHz); break;
                default: g = shifter.Process(src); break;
            }
            // Estabilizador: compara la energía (RMS rápida) del bajo generado con la del original
            // y corrige las caídas en tiempo real.
            msSrc += (src * src - msSrc) * rmsCoef;
            msGen += (g * g - msGen) * rmsCoef;
            double target = 1;
            if (stabAmount > 0 && msSrc > 1e-8)
            {
                target = Math.Pow((msSrc + 1e-10) / (msGen + 1e-10), 0.5 * stabAmount);
                if (target > 4) target = 4; else if (target < 0.25) target = 0.25;
            }
            stabGain += (target - stabGain) * smoothCoef;
            return g * stabGain;
        }

        /// <summary>Procesa un bloque estéreo en sitio.</summary>
        public void Process(float[] L, float[] R, int n)
        {
            if (applied != P.Version) Update();
            const double dn = 1e-15; // evita números desnormalizados
            float ip = InPeak, op = OutPeak, pp = PrePeak;
            limiter.MinGain = MinGain;
            for (int i = 0; i < n; i++)
            {
                double l = L[i], r = R[i];
                double al = Math.Abs(l) > Math.Abs(r) ? Math.Abs(l) : Math.Abs(r);
                if (al > ip) ip = (float)al;
                if (bypass) continue;

                // 1) Bajos: banda de análisis -> generador -> LPF -> HPF -> ganancia
                //    (modo ORIGINAL: sin generador, la mezcla mono original va directa a CONTROL DE GRAVES)
                double b = 0;
                if (bassOn)
                {
                    if (mode == DspParams.ModeOriginal) b = 0.5 * (l + r) + dn;
                    else b = Generate(preHp.Process(preLp.Process(0.5 * (l + r) + dn)));
                    b = bassLp.Process(b);
                    if (bassHpOn) b = bassHp.Process(b);
                    b *= bassGain;
                }

                // 2) Señal original (voces): pasa altos opcional
                double ol = (voiceOn ? voiceL.Process(l + dn) : l) + b;
                double or = (voiceOn ? voiceR.Process(r + dn) : r) + b;

                // 3) Ecualizador (8, 16 o 32 bandas) sobre la mezcla
                for (int k = 0; k < Bands; k++)
                {
                    if (!eqOn[k]) continue;
                    ol = eqL[k].Process(ol);
                    or = eqR[k].Process(or);
                }

                // pico antes del master (para el ajuste automático sin clipping)
                double ap = Math.Abs(ol) > Math.Abs(or) ? Math.Abs(ol) : Math.Abs(or);
                if (ap > pp) pp = (float)ap;
                ol *= master;
                or *= master;
                // Limitador encendido: limpio, sin distorsión.
                // Apagado: saturador (como la versión original): toda la potencia, con distorsión.
                if (limOn) limiter.Process(ref ol, ref or);
                else { ol = SoftClip(ol); or = SoftClip(or); }
                L[i] = (float)ol; R[i] = (float)or;
                double ao = Math.Abs(ol) > Math.Abs(or) ? Math.Abs(ol) : Math.Abs(or);
                if (ao > op) op = (float)ao;
            }
            // visualizador: energía por banda de lo que sale (también en BYPASS)
            if (vizOn && n > 0)
            {
                for (int k = 0; k < Bands; k++) vizAcc[k] = 0;
                for (int i = 0; i < n; i++)
                {
                    double mono = 0.5 * (L[i] + R[i]) + dn;
                    for (int k = 0; k < Bands; k++)
                    {
                        if (!vizUse[k]) continue;
                        double y = viz[k].Process(mono);
                        vizAcc[k] += y * y;
                    }
                }
                for (int k = 0; k < Bands; k++) VizLevel[k] = (float)(vizAcc[k] / n);
            }
            InPeak = ip;
            OutPeak = bypass ? ip : op;
            PrePeak = bypass ? ip : pp;
            MinGain = (float)limiter.MinGain;
        }
    }
}
