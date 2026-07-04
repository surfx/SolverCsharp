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
    }
}
