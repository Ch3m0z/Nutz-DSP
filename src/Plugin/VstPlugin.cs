using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

[assembly: System.Reflection.AssemblyTitle("Nutz DSP Core")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]

namespace Nutz
{
    /// <summary>
    /// Implementación del ABI de VST 2.4 (efecto estéreo, sin editor) para que Equalizer APO
    /// cargue el procesador dentro del motor de audio de Windows (audiodg.exe).
    ///
    /// El hilo de tiempo real del motor de audio no puede entrar al runtime de .NET, así que
    /// processReplacing es una pequeña función en código máquina x64 o x86 (generada en memoria):
    /// copia la entrada a la salida (respaldo), despierta un hilo de procesado .NET con prioridad
    /// "Pro Audio" y espera a que termine. Ninguna excepción puede escapar hacia código nativo.
    /// </summary>
    public static unsafe class VstPlugin
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate IntPtr DispatcherProc(IntPtr effect, int opcode, int index, IntPtr value, IntPtr ptr, float opt);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void SetParameterProc(IntPtr effect, int index, float value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate float GetParameterProc(IntPtr effect, int index);

        static readonly DispatcherProc dispatcher = Dispatcher;
        static readonly SetParameterProc setParameter = SetParameter;
        static readonly GetParameterProc getParameter = GetParameter;

        // Distribución de la estructura AEffect de VST 2.4 según el tamaño de puntero
        // (x64: 192 bytes, dispatcher en 8, object en 96, processReplacing en 120;
        //  x86: 144 bytes, dispatcher en 4, object en 64, processReplacing en 80).
        static readonly int Ptr = IntPtr.Size;
        static int Align(int o) { return (o + Ptr - 1) / Ptr * Ptr; }
        static readonly int ODispatcher = Ptr, OProcess = 2 * Ptr, OSetParam = 3 * Ptr, OGetParam = 4 * Ptr,
            ONumPrograms = 5 * Ptr, ONumParams = 5 * Ptr + 4, ONumInputs = 5 * Ptr + 8, ONumOutputs = 5 * Ptr + 12, OFlags = 5 * Ptr + 16,
            OResvd1 = Align(5 * Ptr + 20), OInitialDelay = OResvd1 + 2 * Ptr, OIoRatio = OInitialDelay + 12,
            OObject = Align(OInitialDelay + 16), OUniqueId = OObject + 2 * Ptr, OVersion = OObject + 2 * Ptr + 4,
            OProcessReplacing = Align(OObject + 2 * Ptr + 8), EffectSize = OProcessReplacing + 2 * Ptr + 56;
        const int kEffectMagic = 0x56737450; // 'VstP'
        const int effFlagsCanReplacing = 1 << 4;
        const int effOpen = 0, effClose = 1, effSetSampleRate = 10, effSetBlockSize = 11, effMainsChanged = 12,
                  effGetPlugCategory = 35, effGetEffectName = 45, effGetVendorString = 47, effGetProductString = 48,
                  effGetVendorVersion = 49, effCanDo = 51, effGetVstVersion = 58, effStartProcess = 71, effStopProcess = 72;

        /// <summary>Punto de entrada llamado por VSTPluginMain (shim).</summary>
        public static IntPtr Create(IntPtr audioMaster)
        {
            try
            {
                var inst = new Instance();
                byte* e = (byte*)Marshal.AllocHGlobal(EffectSize);
                for (int i = 0; i < EffectSize; i++) e[i] = 0;
                *(int*)(e + 0) = kEffectMagic;
                *(IntPtr*)(e + ODispatcher) = Marshal.GetFunctionPointerForDelegate(dispatcher);
                *(IntPtr*)(e + OProcess) = inst.NativeProcess;   // process (obsoleto)
                *(IntPtr*)(e + OSetParam) = Marshal.GetFunctionPointerForDelegate(setParameter);
                *(IntPtr*)(e + OGetParam) = Marshal.GetFunctionPointerForDelegate(getParameter);
                *(int*)(e + ONumPrograms) = 1;
                *(int*)(e + ONumParams) = 0;
                *(int*)(e + ONumInputs) = 2;
                *(int*)(e + ONumOutputs) = 2;
                *(int*)(e + OFlags) = effFlagsCanReplacing;
                *(float*)(e + OIoRatio) = 1f;
                *(IntPtr*)(e + OObject) = GCHandle.ToIntPtr(GCHandle.Alloc(inst));
                *(int*)(e + OUniqueId) = 0x4F634273; // 'OcBs'
                *(int*)(e + OVersion) = 2000;
                *(IntPtr*)(e + OProcessReplacing) = inst.NativeProcess;
                SharedState.Log("Plugin creado (CLR " + Environment.Version + ", " + (Ptr == 8 ? "64" : "32") + " bits)");
                return (IntPtr)e;
            }
            catch (Exception ex) { SharedState.Log("Error al crear: " + ex); return IntPtr.Zero; }
        }

        static Instance Get(IntPtr effect)
        {
            IntPtr h = *(IntPtr*)((byte*)effect + OObject);
            return h == IntPtr.Zero ? null : (Instance)GCHandle.FromIntPtr(h).Target;
        }

        static IntPtr Dispatcher(IntPtr effect, int opcode, int index, IntPtr value, IntPtr ptr, float opt)
        {
            try
            {
                switch (opcode)
                {
                    case effOpen: return IntPtr.Zero;
                    case effClose:
                        {
                            IntPtr h = *(IntPtr*)((byte*)effect + OObject);
                            *(IntPtr*)((byte*)effect + OObject) = IntPtr.Zero;
                            if (h != IntPtr.Zero)
                            {
                                var gh = GCHandle.FromIntPtr(h);
                                ((Instance)gh.Target).Dispose();
                                gh.Free();
                            }
                            Marshal.FreeHGlobal(effect);
                            return (IntPtr)1;
                        }
                    case effSetSampleRate:
                        { var inst = Get(effect); if (inst != null) inst.SetSampleRate(opt); return IntPtr.Zero; }
                    case effSetBlockSize:
                    case effMainsChanged:
                    case effStartProcess:
                    case effStopProcess:
                        return IntPtr.Zero;
                    case effGetPlugCategory: return (IntPtr)1;
                    case effGetEffectName: WriteString(ptr, "Nutz DSP", 32); return (IntPtr)1;
                    case effGetProductString: WriteString(ptr, "Nutz DSP", 64); return (IntPtr)1;
                    case effGetVendorString: WriteString(ptr, "Nutz DSP", 64); return (IntPtr)1;
                    case effGetVendorVersion: return (IntPtr)2000;
                    case effGetVstVersion: return (IntPtr)2400;
                    case effCanDo: return IntPtr.Zero;
                    default: return IntPtr.Zero;
                }
            }
            catch (Exception ex) { SharedState.Log("Error en dispatcher op=" + opcode + ": " + ex.Message); return IntPtr.Zero; }
        }

        static void WriteString(IntPtr dst, string s, int max)
        {
            if (dst == IntPtr.Zero) return;
            byte[] b = Encoding.ASCII.GetBytes(s);
            int n = Math.Min(b.Length, max - 1);
            Marshal.Copy(b, 0, dst, n);
            Marshal.WriteByte(dst, n, 0);
        }

        static void SetParameter(IntPtr effect, int index, float value) { }
        static float GetParameter(IntPtr effect, int index) { return 0; }
    }

    /// <summary>Una instancia del plugin: stub nativo + hilo de procesado + DSP.</summary>
    sealed unsafe class Instance : IDisposable
    {
        // ---- Win32 ----
        [DllImport("kernel32.dll")] static extern IntPtr CreateEvent(IntPtr attr, bool manualReset, bool initial, IntPtr name);
        [DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr mod, string name);
        [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr addr, IntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr addr, IntPtr size, uint protect, out uint old);
        [DllImport("kernel32.dll")] static extern bool VirtualFree(IntPtr addr, IntPtr size, uint type);
        [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr proc, IntPtr addr, IntPtr size);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristics(string task, ref uint index);

        // Bloque de control compartido con el stub nativo (offsets fijos usados por el código máquina)
        const int CIns = 0, COuts = 8, CFrames = 16, CReq = 24, CDone = 32, CSetEvent = 40, CWait = 48,
                  CTimeout = 56, CResetEvent = 64, CMove = 72, CtrlSize = 128;

        // Versión de 32 bits (x86). processReplacing es cdecl con los argumentos en la pila;
        // las funciones de kernel32 son stdcall (limpian la pila ellas mismas).
        static readonly byte[] StubTemplate32 =
        {
            0x53,                               // push ebx
            0x56,                               // push esi
            0x57,                               // push edi
            0xBB, 0,0,0,0,                      // mov ebx, ctrl          (imm32 en offset 4)
            0x8B, 0x74, 0x24, 0x14,             // mov esi, [esp+20]      ; inputs
            0x8B, 0x7C, 0x24, 0x18,             // mov edi, [esp+24]      ; outputs
            0x8B, 0x44, 0x24, 0x1C,             // mov eax, [esp+28]      ; frames
            0x89, 0x33,                         // mov [ebx], esi
            0x89, 0x7B, 0x08,                   // mov [ebx+8], edi
            0x89, 0x43, 0x10,                   // mov [ebx+16], eax
            0xC1, 0xE0, 0x02,                   // shl eax, 2
            0x50,                               // push eax               ; bytes
            0xFF, 0x36,                         // push [esi]             ; in[0]
            0xFF, 0x37,                         // push [edi]             ; out[0]
            0xFF, 0x53, 0x48,                   // call [ebx+72]          ; RtlMoveMemory
            0x8B, 0x43, 0x10,                   // mov eax, [ebx+16]
            0xC1, 0xE0, 0x02,                   // shl eax, 2
            0x50,                               // push eax
            0xFF, 0x76, 0x04,                   // push [esi+4]           ; in[1]
            0xFF, 0x77, 0x04,                   // push [edi+4]           ; out[1]
            0xFF, 0x53, 0x48,                   // call [ebx+72]          ; RtlMoveMemory
            0xFF, 0x73, 0x20,                   // push [ebx+32]
            0xFF, 0x53, 0x40,                   // call [ebx+64]          ; ResetEvent(done)
            0xFF, 0x73, 0x18,                   // push [ebx+24]
            0xFF, 0x53, 0x28,                   // call [ebx+40]          ; SetEvent(req)
            0xFF, 0x73, 0x38,                   // push [ebx+56]          ; timeout
            0xFF, 0x73, 0x20,                   // push [ebx+32]          ; done
            0xFF, 0x53, 0x30,                   // call [ebx+48]          ; WaitForSingleObject
            0x5F,                               // pop edi
            0x5E,                               // pop esi
            0x5B,                               // pop ebx
            0xC3                                // ret
        };

        // Versión de 64 bits (x64, convención de Windows: rcx, rdx, r8, r9)
        static readonly byte[] StubTemplate =
        {
            0x53,                               // push rbx
            0x56,                               // push rsi
            0x57,                               // push rdi
            0x48, 0x83, 0xEC, 0x20,             // sub rsp, 32
            0x48, 0xBB, 0,0,0,0,0,0,0,0,        // mov rbx, ctrl          (imm64 en offset 9)
            0x48, 0x89, 0x13,                   // mov [rbx], rdx         ; inputs
            0x4C, 0x89, 0x43, 0x08,             // mov [rbx+8], r8        ; outputs
            0x44, 0x89, 0x4B, 0x10,             // mov [rbx+16], r9d      ; frames
            0x48, 0x89, 0xD6,                   // mov rsi, rdx
            0x4C, 0x89, 0xC7,                   // mov rdi, r8
            0x48, 0x8B, 0x0F,                   // mov rcx, [rdi]         ; out[0]
            0x48, 0x8B, 0x16,                   // mov rdx, [rsi]         ; in[0]
            0x44, 0x8B, 0x43, 0x10,             // mov r8d, [rbx+16]
            0x49, 0xC1, 0xE0, 0x02,             // shl r8, 2
            0xFF, 0x53, 0x48,                   // call [rbx+72]          ; RtlMoveMemory
            0x48, 0x8B, 0x4F, 0x08,             // mov rcx, [rdi+8]       ; out[1]
            0x48, 0x8B, 0x56, 0x08,             // mov rdx, [rsi+8]       ; in[1]
            0x44, 0x8B, 0x43, 0x10,             // mov r8d, [rbx+16]
            0x49, 0xC1, 0xE0, 0x02,             // shl r8, 2
            0xFF, 0x53, 0x48,                   // call [rbx+72]          ; RtlMoveMemory
            0x48, 0x8B, 0x4B, 0x20,             // mov rcx, [rbx+32]
            0xFF, 0x53, 0x40,                   // call [rbx+64]          ; ResetEvent(done)
            0x48, 0x8B, 0x4B, 0x18,             // mov rcx, [rbx+24]
            0xFF, 0x53, 0x28,                   // call [rbx+40]          ; SetEvent(req)
            0x48, 0x8B, 0x4B, 0x20,             // mov rcx, [rbx+32]
            0x8B, 0x53, 0x38,                   // mov edx, [rbx+56]
            0xFF, 0x53, 0x30,                   // call [rbx+48]          ; WaitForSingleObject(done, timeout)
            0x48, 0x83, 0xC4, 0x20,             // add rsp, 32
            0x5F,                               // pop rdi
            0x5E,                               // pop rsi
            0x5B,                               // pop rbx
            0xC3                                // ret
        };

        static SharedState shared;
        static int lastOpenTry = Environment.TickCount - 100000;
        static readonly object openLock = new object();

        readonly DspProcessor dsp = new DspProcessor();
        float[] l = new float[4096], r = new float[4096];
        int lastVersion = int.MinValue;
        volatile int rate = 48000;
        volatile bool quit;
        bool loggedFirst, loggedError;

        readonly byte* ctrl;
        readonly IntPtr code, hReq, hDone;
        readonly Thread worker;
        public readonly IntPtr NativeProcess;

        public Instance()
        {
            dsp.SetSampleRate(rate);

            hReq = CreateEvent(IntPtr.Zero, false, false, IntPtr.Zero);
            hDone = CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
            ctrl = (byte*)Marshal.AllocHGlobal(CtrlSize);
            for (int i = 0; i < CtrlSize; i++) ctrl[i] = 0;
            IntPtr k32 = GetModuleHandle("kernel32.dll");
            *(IntPtr*)(ctrl + CReq) = hReq;
            *(IntPtr*)(ctrl + CDone) = hDone;
            *(IntPtr*)(ctrl + CSetEvent) = GetProcAddress(k32, "SetEvent");
            *(IntPtr*)(ctrl + CWait) = GetProcAddress(k32, "WaitForSingleObject");
            *(IntPtr*)(ctrl + CResetEvent) = GetProcAddress(k32, "ResetEvent");
            *(IntPtr*)(ctrl + CMove) = GetProcAddress(k32, "RtlMoveMemory");
            *(int*)(ctrl + CTimeout) = 40;
            for (int o = CSetEvent; o <= CMove; o += 8)
                if (o != CTimeout && *(IntPtr*)(ctrl + o) == IntPtr.Zero) throw new Exception("kernel32: función no encontrada (offset " + o + ")");

            // Stub nativo en memoria ejecutable
            code = VirtualAlloc(IntPtr.Zero, (IntPtr)4096, 0x3000 /*COMMIT|RESERVE*/, 0x04 /*RW*/);
            if (code == IntPtr.Zero) throw new Exception("VirtualAlloc falló");
            byte[] stub;
            long cp = (long)ctrl;
            if (IntPtr.Size == 8)
            {
                stub = (byte[])StubTemplate.Clone();
                for (int i = 0; i < 8; i++) stub[9 + i] = (byte)(cp >> (8 * i));
            }
            else
            {
                stub = (byte[])StubTemplate32.Clone();
                for (int i = 0; i < 4; i++) stub[4 + i] = (byte)(cp >> (8 * i));
            }
            Marshal.Copy(stub, 0, code, stub.Length);
            uint old;
            if (!VirtualProtect(code, (IntPtr)4096, 0x20 /*EXECUTE_READ*/, out old)) throw new Exception("VirtualProtect falló");
            FlushInstructionCache(GetCurrentProcess(), code, (IntPtr)4096);
            NativeProcess = code;

            // Precompilar la ruta de audio antes de que llegue audio real
            float* b = stackalloc float[4 * 64];
            for (int i = 0; i < 256; i++) b[i] = 0;
            Process(b, b + 64, b + 128, b + 192, 64, false);

            worker = new Thread(WorkerLoop) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Nutz DSP" };
            worker.Start();
        }

        void WorkerLoop()
        {
            try
            {
                uint idx = 0;
                AvSetMmThreadCharacteristics("Pro Audio", ref idx);
            }
            catch (Exception) { }
            while (true)
            {
                WaitForSingleObject(hReq, 0xFFFFFFFF);
                if (quit) break;
                try
                {
                    float** ins = *(float***)(ctrl + CIns);
                    float** outs = *(float***)(ctrl + COuts);
                    int n = *(int*)(ctrl + CFrames);
                    Process(ins[0], ins[1], outs[0], outs[1], n, true);
                    if (!loggedFirst) { loggedFirst = true; SharedState.Log("Procesando audio: bloques de " + n + " muestras a " + rate + " Hz"); }
                }
                catch (Exception ex)
                {
                    if (!loggedError) { loggedError = true; SharedState.Log("Error de proceso: " + ex); }
                }
                SetEvent(hDone);
            }
        }

        public void SetSampleRate(float fs)
        {
            int r2 = (int)Math.Round(fs);
            if (r2 >= 8000 && r2 <= 768000 && r2 != rate) { rate = r2; lock (dsp) dsp.SetSampleRate(rate); }
        }

        static SharedState Shared()
        {
            if (shared != null) return shared;
            int now = Environment.TickCount;
            if (now - lastOpenTry < 2000) return null;
            lock (openLock)
            {
                if (shared == null && now - lastOpenTry >= 2000)
                {
                    lastOpenTry = now;
                    var s = SharedState.Open(false);
                    if (s != null && s.Valid) shared = s;
                    else
                    {
                        if (s != null) s.Dispose();
                        SharedState.Log("Sin estado compartido: " + (SharedState.LastError ?? "archivo inexistente o inválido"));
                    }
                }
            }
            return shared;
        }

        void Process(float* inL, float* inR, float* outL, float* outR, int n, bool report)
        {
            lock (dsp)
            {
                if (n > l.Length) { l = new float[n]; r = new float[n]; }
                for (int i = 0; i < n; i++) { l[i] = inL[i]; r[i] = inR[i]; }

                var s = Shared();
                if (s != null)
                {
                    int v = s.Version;
                    if (v != lastVersion) { s.Read(dsp.P); dsp.P.Touch(); lastVersion = v; }
                }

                dsp.InPeak = 0; dsp.OutPeak = 0; dsp.PrePeak = 0; dsp.MinGain = 1;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                dsp.Process(l, r, n);
                double secs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / (double)System.Diagnostics.Stopwatch.Frequency;
                for (int i = 0; i < n; i++) { outL[i] = l[i]; outR[i] = r[i]; }
                if (s != null && report)
                {
                    s.Report(dsp.InPeak, dsp.OutPeak, dsp.PrePeak, dsp.MinGain, rate, 2);
                    if (dsp.VizActive) s.ReportSpectrum(dsp.VizLevel);
                    if (n > 0) s.ReportCpu((float)(secs * rate / n));   // carga = tiempo de proceso / duración del bloque
                }
            }
        }

        public void Dispose()
        {
            quit = true;
            SetEvent(hReq);
            if (worker != null) worker.Join(1000);
            CloseHandle(hReq);
            CloseHandle(hDone);
            VirtualFree(code, IntPtr.Zero, 0x8000 /*RELEASE*/);
            Marshal.FreeHGlobal((IntPtr)ctrl);
        }
    }
}
