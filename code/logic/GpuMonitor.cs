using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace SolverCsharp.code.logic
{
    // Apenas métricas para o relatório: o solver não usa a GPU para provar
    public static class GpuMonitor
    {
        public struct GpuMetrics
        {
            public string Name;
            public double TotalMemoryMb;
            public double UsedMemoryMb;
            public double FreeMemoryMb;
            public double Utilization;
            public bool Success;
        }

        public static GpuMetrics GetMetrics()
        {
            try
            {
                var psi = new ProcessStartInfo("nvidia-smi", "--query-gpu=name,memory.total,memory.used,memory.free,utilization.gpu --format=csv,noheader,nounits")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var process = Process.Start(psi);
                if (process == null) return new GpuMetrics();

                var outputTask = process.StandardOutput.ReadToEndAsync();
                if (!process.WaitForExit(2000)) {
                    process.Kill();
                    return new GpuMetrics();
                }

                var parts = outputTask.Result.Split(',').Select(p => p.Trim()).ToList();
                if (parts.Count < 5) return new GpuMetrics();

                return new GpuMetrics
                {
                    Name = parts[0],
                    TotalMemoryMb = double.Parse(parts[1], CultureInfo.InvariantCulture),
                    UsedMemoryMb = double.Parse(parts[2], CultureInfo.InvariantCulture),
                    FreeMemoryMb = double.Parse(parts[3], CultureInfo.InvariantCulture),
                    Utilization = double.Parse(parts[4], CultureInfo.InvariantCulture),
                    Success = true
                };
            }
            catch (Exception ex)
            {
                Logger.Warning($"[GPU] nvidia-smi indisponível: {ex.Message}");
                return new GpuMetrics();
            }
        }
    }
}
