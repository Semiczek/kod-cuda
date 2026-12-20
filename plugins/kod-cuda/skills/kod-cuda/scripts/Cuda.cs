using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace KodCUDA {
    internal static unsafe class Cuda {
        const string Library = "nvcuda.dll";
        [DllImport(Library)] static extern int cuInit(uint flags);
        [DllImport(Library)] static extern int cuDriverGetVersion(out int version);
        [DllImport(Library)] static extern int cuDeviceGet(out int device, int ordinal);
        [DllImport(Library, CharSet = CharSet.Ansi, ExactSpelling = true)]
        static extern int cuDeviceGetName(StringBuilder name, int length, int device);
        [DllImport(Library)] static extern int cuCtxCreate_v2(out IntPtr ctx, uint flags, int device);
        [DllImport(Library)] static extern int cuCtxDestroy_v2(IntPtr ctx);
        [DllImport(Library)] static extern int cuModuleLoadData(out IntPtr module, byte[] text);
        [DllImport(Library, CharSet = CharSet.Ansi, ExactSpelling = true)]
        static extern int cuModuleGetFunction(out IntPtr function, IntPtr module, string name);
        [DllImport(Library)] static extern int cuMemAlloc_v2(out ulong ptr, UIntPtr bytes);
        [DllImport(Library)] static extern int cuMemcpyHtoD_v2(ulong device, void* host, UIntPtr bytes);
        [DllImport(Library)] static extern int cuMemcpyDtoH_v2(void* host, ulong device, UIntPtr bytes);
        [DllImport(Library)] static extern int cuLaunchKernel(IntPtr fn, uint gx, uint gy, uint gz,
            uint bx, uint by, uint bz, uint sm, IntPtr stream, void** args, IntPtr extra);
        [DllImport(Library)] static extern int cuCtxSynchronize();
        [DllImport(Library)] static extern int cuGetErrorName(int rc, out IntPtr name);

        static void Check(int rc, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) {
            if (rc == 0) return;
            IntPtr name;
            string message = cuGetErrorName(rc,out name) == 0 ? Marshal.PtrToStringAnsi(name) : rc.ToString();
            throw new InvalidOperationException("CUDA " + message + Program.Text(" (Cuda.cs, řádek ", " (Cuda.cs, line ") + line + ")");
        }
        static ulong Copy(uint[] data) {
            UIntPtr bytes = new UIntPtr(checked((uint)data.Length * 4));
            ulong ptr;
            Check(cuMemAlloc_v2(out ptr, bytes));
            fixed (uint* host = data) Check(cuMemcpyHtoD_v2(ptr, host, bytes));
            return ptr;
        }
        public static uint[] Run(uint[] vectors, int count, uint cutoff, out string deviceName) {
            if (count < 1 || count > 65535 || vectors.Length != 34 * count)
                throw new ArgumentException(Program.Text("Neplatná velikost vstupu CUDA.", "Invalid CUDA input size."));
            Check(cuInit(0));
            int version, device;
            Check(cuDriverGetVersion(out version));
            Check(cuDeviceGet(out device, 0));
            var name = new StringBuilder(160);
            Check(cuDeviceGetName(name, name.Capacity, device));
            deviceName = name + " · CUDA " + (version / 1000) + "." + (version % 1000 / 10);

            IntPtr ctx;
            Check(cuCtxCreate_v2(out ctx, 4, device)); // CU_CTX_SCHED_BLOCKING_SYNC
            try {
                IntPtr module, kernel;
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("pairs.ptx"))
                using (var reader = new StreamReader(stream, Encoding.ASCII)) {
                    Check(cuModuleLoadData(out module, Encoding.ASCII.GetBytes(reader.ReadToEnd() + "\0")));
                }
                Check(cuModuleGetFunction(out kernel, module, "pairs"));
                var results = new uint[count * 4];
                ulong source = Copy(vectors), destination = Copy(results);
                uint n = (uint)count, row = 0;
                void** args = stackalloc void*[5];
                args[0] = &source; args[1] = &destination; args[2] = &n;
                args[3] = &row; args[4] = &cutoff;
                uint rows = n;
                while (rows > 0 && vectors[rows - 1] == n) --rows;
                for (row = 0; row < rows; row += 256) {
                    Check(cuLaunchKernel(kernel, (n + 127) / 128, Math.Min(256u, rows - row), 1,
                        128, 1, 1, 0, IntPtr.Zero, args, IntPtr.Zero));
                    Check(cuCtxSynchronize());
                }
                fixed (uint* host = results)
                    Check(cuMemcpyDtoH_v2(host, destination, new UIntPtr((uint)results.Length * 4)));
                return results;
            } finally {
                // All buffers and the module belong to this short-lived, private context.
                Check(cuCtxDestroy_v2(ctx));
            }
        }
    }
}
