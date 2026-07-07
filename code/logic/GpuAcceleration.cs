using ILGPU;
using ILGPU.Runtime;
using ILGPU.Runtime.Cuda;
using System;
using System.Linq;
using System.Collections.Generic;

namespace SolverGemini.code.logic
{
    public static class GpuAcceleration
    {
        private static Context? _context;
        public static Accelerator? Accelerator { get; private set; }
        public static bool IsAvailable { get; private set; }
        
        // Kernel Method
        private static Action<Index1D, ArrayView<int>, ArrayView<int>, ArrayView<int>, ArrayView<int>>? _conflictKernel;

        public static void Initialize()
        {
            if (_context != null) return;
            try
            {
                _context = Context.Create(builder => builder.Default().EnableAlgorithms());
                var device = _context.Devices.FirstOrDefault(d => d.AcceleratorType == AcceleratorType.Cuda);
                
                if (device != null)
                {
                    Accelerator = device.CreateAccelerator(_context);
                    IsAvailable = true;
                    
                    // Compile the ILGPU kernel
                    _conflictKernel = Accelerator.LoadAutoGroupedStreamKernel<Index1D, ArrayView<int>, ArrayView<int>, ArrayView<int>, ArrayView<int>>(ConflictCheckerKernel);
                    
                    Logger.Info($"[GPU] NVIDIA CUDA detectada e Kernel compilado: {Accelerator.Name}");
                }
                else
                {
                    IsAvailable = false;
                    Logger.Info("[GPU] Nenhuma GPU NVIDIA compatível encontrada. Usando CPU.");
                }
            }
            catch (Exception ex)
            {
                IsAvailable = false;
                Logger.Warning($"[GPU] Hardware indisponível ou driver antigo: {ex.Message}.");
            }
        }

        // --- ILGPU KERNEL ---
        // Runs on GPU. Checks multiple branches (paths) simultaneously for contradictions.
        // pathsFlat: 1D array containing all formula IDs contiguously.
        // pathOffsets: Starting index for each path in pathsFlat.
        // pathLengths: Number of elements in each path.
        // results: Output array (1 if conflict found, 0 otherwise).
        static void ConflictCheckerKernel(Index1D index, ArrayView<int> pathsFlat, ArrayView<int> pathOffsets, ArrayView<int> pathLengths, ArrayView<int> results)
        {
            int offset = pathOffsets[index];
            int length = pathLengths[index];
            
            results[index] = 0; // default false
            
            // O(N^2) conflict search per branch. Fast on GPU since N is usually small (<1000) and it runs in SIMD across thousands of threads.
            for (int i = 0; i < length; i++)
            {
                int formulaA = pathsFlat[offset + i];
                // In our logic, negations are identified sequentially or by a hash map, but on GPU we pass the pre-calculated Negation pairs.
                // For simplicity, we assume the caller encodes (formula, negated_formula) as (ID, -ID).
                for (int j = i + 1; j < length; j++)
                {
                    int formulaB = pathsFlat[offset + j];
                    if (formulaA == -formulaB) // Conflict!
                    {
                        results[index] = 1;
                        return; // Stop checking this branch
                    }
                }
            }
        }

        // Host method to invoke the kernel
        public static int[] BatchCheckConflicts(int[][] paths)
        {
            if (!IsAvailable || Accelerator == null || _conflictKernel == null || paths.Length == 0)
                return new int[0];

            int numPaths = paths.Length;
            int totalElements = 0;
            
            int[] offsets = new int[numPaths];
            int[] lengths = new int[numPaths];
            
            for (int i = 0; i < numPaths; i++)
            {
                offsets[i] = totalElements;
                lengths[i] = paths[i].Length;
                totalElements += lengths[i];
            }

            int[] flatPaths = new int[totalElements];
            for (int i = 0; i < numPaths; i++)
            {
                Array.Copy(paths[i], 0, flatPaths, offsets[i], lengths[i]);
            }

            using var d_pathsFlat = Accelerator.Allocate1D<int>(flatPaths.Length);
            using var d_offsets = Accelerator.Allocate1D<int>(offsets.Length);
            using var d_lengths = Accelerator.Allocate1D<int>(lengths.Length);
            using var d_results = Accelerator.Allocate1D<int>(numPaths);

            d_pathsFlat.CopyFromCPU(flatPaths);
            d_offsets.CopyFromCPU(offsets);
            d_lengths.CopyFromCPU(lengths);
            d_results.MemSetToZero();

            // Execute on GPU
            _conflictKernel(numPaths, d_pathsFlat.View, d_offsets.View, d_lengths.View, d_results.View);
            Accelerator.Synchronize(); // Wait for completion

            int[] results = new int[numPaths];
            d_results.CopyToCPU(results);
            return results;
        }

        public static void Shutdown()
        {
            Accelerator?.Dispose();
            _context?.Dispose();
        }

        public struct GpuMetrics
        {
            public string Name;
            public double TotalMemoryMb;
            public double UsedMemoryMb;
            public double FreeMemoryMb;
            public double Utilization;
            public bool Success;
        }

        public static GpuMetrics GetGpuMetrics()
        {
            if (!IsAvailable) return new GpuMetrics { Success = false };
            
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("nvidia-smi", "--query-gpu=name,memory.total,memory.used,memory.free,utilization.gpu --format=csv,noheader,nounits")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var process = System.Diagnostics.Process.Start(psi);
                if (process == null) return new GpuMetrics { Success = false };

                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();

                var parts = output.Split(',').Select(p => p.Trim()).ToList();
                if (parts.Count >= 5)
                {
                    return new GpuMetrics
                    {
                        Name = parts[0],
                        TotalMemoryMb = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture),
                        UsedMemoryMb = double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture),
                        FreeMemoryMb = double.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture),
                        Utilization = double.Parse(parts[4], System.Globalization.CultureInfo.InvariantCulture),
                        Success = true
                    };
                }
            }
            catch {}
            return new GpuMetrics { Name = Accelerator?.Name ?? "NVIDIA GPU", Success = true };
        }
    }
}
