using System;
using System.Threading;

namespace OctaBass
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
        readonly Biquad[] st = { new Biquad(), new Biquad(), new Biquad() };
        int count, order = -1;

        public void Set(double fs, double f, int ord, bool highPass)
        {
            if (ord < 1) ord = 1;
            if (ord > 6) ord = 6;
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
    }

    /// <summary>
    /// Pitch shifter de una octava abajo (-12 semitonos) por línea de retardo con dos
    /// lecturas cruzadas (ventana sin²). Ideal para señales de bajo.
    /// </summary>
    public sealed class OctaveDownShifter
    {
        const int Size = 1 << 16, Mask = Size - 1;
        readonly float[] buf = new float[Size];
        int w;
        double phase, grain;

        public void Setup(double fs)
        {
            grain = fs * 0.070; // 70 ms de grano: cubre bien periodos de 20-100 Hz
            Array.Clear(buf, 0, Size);
            phase = 0;
        }

        const int WinSize = 4096;
        static readonly float[] Win = MakeWin();

        static float[] MakeWin()
        {
            var t = new float[WinSize + 1];
            for (int i = 0; i <= WinSize; i++) { double s = Math.Sin(Math.PI * i / WinSize); t[i] = (float)(s * s); }
            return t;
        }

        static double W(double p) { return Win[(int)(p * WinSize)]; }

        double Read(double delay)
        {
            double pos = w - delay + Size;
            int i = (int)pos;
            double fr = pos - i;
            float a = buf[i & Mask], b = buf[(i + 1) & Mask];
            return a + (b - a) * fr;
        }

        public double Process(double x)
        {
            buf[w] = (float)x;
            // Ratio 0.5: el retardo crece 0.5 muestras por muestra -> lectura a media velocidad.
            phase += 0.5 / grain;
            if (phase >= 1) phase -= 1;
            double p2 = phase + 0.5;
            if (p2 >= 1) p2 -= 1;
            double y = Read(phase * grain + 2) * W(phase) + Read(p2 * grain + 2) * W(p2);
            w = (w + 1) & Mask;
            return y;
        }
    }

    /// <summary>Parámetros escritos por la interfaz y leídos por el hilo de audio.</summary>
    public sealed class DspParams
    {
        public float BassLpFreq = 70, BassLpSlope = 24;
        public float BassHpFreq = 12, BassHpSlope = 24;
        public float BassGainDb = 0;
        public bool BassOn = true;
        public float VoiceHpFreq = 40, VoiceHpSlope = 12;
        public float MasterDb = 0;
        public bool Bypass;
        public readonly float[] Eq = new float[32];
        public int Version;

        public void Touch() { Interlocked.Increment(ref Version); }
    }

    public sealed class DspProcessor
    {
        public const int Bands = 32;
        public static readonly double[] BandFreqs = MakeBands();
        const double EqQ = 4.3;      // ~1/3 de octava para 32 bandas en 10 octavas
        const double Makeup = 1.41;  // +3 dB para compensar la pérdida del pitch shifter

        public readonly DspParams P = new DspParams();
        double fs = 48000;
        int applied = -1;

        readonly ButterworthFilter pre = new ButterworthFilter();
        readonly OctaveDownShifter oct = new OctaveDownShifter();
        readonly ButterworthFilter bassLp = new ButterworthFilter(), bassHp = new ButterworthFilter();
        readonly ButterworthFilter voiceL = new ButterworthFilter(), voiceR = new ButterworthFilter();
        readonly Biquad[] eqL = new Biquad[Bands], eqR = new Biquad[Bands];
        readonly bool[] eqOn = new bool[Bands];
        bool bassOn, bassHpOn, bypass;
        double bassGain, master;

        public float InPeak, OutPeak;

        public DspProcessor()
        {
            for (int i = 0; i < Bands; i++) { eqL[i] = new Biquad(); eqR[i] = new Biquad(); }
        }

        static double[] MakeBands()
        {
            var f = new double[Bands];
            for (int i = 0; i < Bands; i++) f[i] = 20 * Math.Pow(1000, i / (double)(Bands - 1));
            return f;
        }

        static int SlopeToOrder(float db) { return Math.Max(1, Math.Min(6, (int)Math.Round(db / 6))); }
        static double DbToLin(double db) { return Math.Pow(10, db / 20); }

        public void SetSampleRate(int rate)
        {
            fs = rate;
            oct.Setup(fs);
            applied = -1;
        }

        void Update()
        {
            applied = P.Version;
            pre.Set(fs, 250, 4, false);
            bassOn = P.BassOn;
            bassLp.Set(fs, P.BassLpFreq, SlopeToOrder(P.BassLpSlope), false);
            bassHpOn = P.BassHpFreq >= 1;
            if (bassHpOn) bassHp.Set(fs, P.BassHpFreq, SlopeToOrder(P.BassHpSlope), true);
            bassGain = DbToLin(P.BassGainDb) * Makeup;
            int vo = SlopeToOrder(P.VoiceHpSlope);
            voiceL.Set(fs, P.VoiceHpFreq, vo, true);
            voiceR.Set(fs, P.VoiceHpFreq, vo, true);
            for (int i = 0; i < Bands; i++)
            {
                double g = P.Eq[i];
                bool on = Math.Abs(g) > 0.05 && BandFreqs[i] < fs * 0.45;
                if (on)
                {
                    if (!eqOn[i]) { eqL[i].Reset(); eqR[i].Reset(); }
                    eqL[i].SetPeak(fs, BandFreqs[i], EqQ, g);
                    eqR[i].SetPeak(fs, BandFreqs[i], EqQ, g);
                }
                eqOn[i] = on;
            }
            master = DbToLin(P.MasterDb);
            bypass = P.Bypass;
        }

        static double SoftClip(double x)
        {
            double a = Math.Abs(x);
            if (a <= 0.8) return x;
            double y = 0.8 + 0.2 * Math.Tanh((a - 0.8) / 0.2);
            return x < 0 ? -y : y;
        }

        /// <summary>Procesa un bloque estéreo en sitio.</summary>
        public void Process(float[] L, float[] R, int n)
        {
            if (applied != P.Version) Update();
            const double dn = 1e-15; // evita números desnormalizados
            float ip = InPeak, op = OutPeak;
            for (int i = 0; i < n; i++)
            {
                double l = L[i], r = R[i];
                double al = Math.Abs(l) > Math.Abs(r) ? Math.Abs(l) : Math.Abs(r);
                if (al > ip) ip = (float)al;
                if (bypass) continue;

                // 1) Señal de bajos: octava abajo -> LPF -> HPF -> ganancia
                double b = 0;
                if (bassOn)
                {
                    b = pre.Process(0.5 * (l + r) + dn);
                    b = oct.Process(b);
                    b = bassLp.Process(b);
                    if (bassHpOn) b = bassHp.Process(b);
                    b *= bassGain;
                }

                // 2) Señal original (voces): solo pasa altos
                double ol = voiceL.Process(l + dn) + b;
                double or = voiceR.Process(r + dn) + b;

                // 3) Ecualizador de 32 bandas sobre la mezcla
                for (int k = 0; k < Bands; k++)
                {
                    if (!eqOn[k]) continue;
                    ol = eqL[k].Process(ol);
                    or = eqR[k].Process(or);
                }

                ol = SoftClip(ol * master);
                or = SoftClip(or * master);
                L[i] = (float)ol; R[i] = (float)or;
                double ao = Math.Abs(ol) > Math.Abs(or) ? Math.Abs(ol) : Math.Abs(or);
                if (ao > op) op = (float)ao;
            }
            InPeak = ip;
            OutPeak = bypass ? ip : op;
        }
    }
}
