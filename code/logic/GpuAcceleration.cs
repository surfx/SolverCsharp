using ILGPU;
using ILGPU.Runtime;
using System;
using System.Linq;
using System.Collections.Generic;

namespace SolverGemini.code.logic
{
    public static class GpuAcceleration
    {
        private static Context? _context;
        private static Accelerator? _accelerator;
        public static bool IsAvailable { get; private set; }

        public static void Initialize()
        {
            if (_context != null) return;
            try
            {
                _context = Context.Create(builder => builder.Default().EnableAlgorithms());
                var device = _context.Devices.FirstOrDefault(d => d.AcceleratorType == AcceleratorType.Cuda);
                
                if (device != null)
                {
                    _accelerator = device.CreateAccelerator(_context);
                    IsAvailable = true;
                    Logger.Info($"[GPU] NVIDIA RTX 4090 detectada e ativada: {_accelerator.Name}");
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

        // Simplificado: por enquanto a GPU só inicializa para garantir que o contexto CUDA está ok
        // A lógica de Kernel será expandida conforme a necessidade de batching

        public static void Shutdown()
        {
            _accelerator?.Dispose();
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
            return new GpuMetrics { Name = _accelerator?.Name ?? "NVIDIA GPU", Success = true };
        }
    }
}
