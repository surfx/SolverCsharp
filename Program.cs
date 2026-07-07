using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using System.Diagnostics;
using System.Globalization;
using SolverGemini.code.logic;
using SolverGemini.code.parser;
using SolverGemini.code.ui;
using Avalonia;

namespace SolverGemini
{
    class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => {
                Logger.Error("EXCECAO NAO TRATADA", (Exception)e.ExceptionObject);
                Logger.Shutdown();
            };

            TaskScheduler.UnobservedTaskException += (s, e) => {
                Logger.Error("EXCECAO DE TASK NAO OBSERVADA", e.Exception);
                e.SetObserved();
            };

            try {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string dumpPath = Path.Combine(baseDir, "dumps");
                if (!Directory.Exists(dumpPath)) Directory.CreateDirectory(dumpPath);

                if (args.Length >= 2) {
                    GpuAcceleration.Initialize();
                    bool stopOnSat = args.Contains("--stop-on-sat");
                    if (args.Contains("--no-logs")) Logger.IsSilenced = true;
                    var positionalArgs = args.Where(a => !a.StartsWith("--")).ToList();
                    if (positionalArgs.Count >= 2) RunCliMode(positionalArgs[0], positionalArgs[1], stopOnSat, args.Contains("--no-tree")).Wait();
                } else {
                    RunGuiMode(args);
                }
            } catch (Exception ex) { Logger.Error("FATAL", ex); }
            finally { 
                Logger.Shutdown(); 
                GpuAcceleration.Shutdown(); 
                Environment.Exit(0);
            }
        }

        private static void RunGuiMode(string[] args) {
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();

        private static async Task RunCliMode(string inputFile, string outputDir, bool stopOnSat, bool noTree) {
            Console.WriteLine("=== CLI MODE ===");
            if (!File.Exists(inputFile)) {
                Console.WriteLine($"ERRO: Arquivo de entrada nao encontrado: {inputFile}");
                return;
            }
            
            string logsDir = Path.Combine(outputDir, "logs");
            string dataDir = Path.Combine(outputDir, "data");
            
            try {
                if (!Directory.Exists(logsDir)) Directory.CreateDirectory(logsDir);
                if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
            } catch (Exception ex) {
                Console.WriteLine($"ERRO ao criar diretorios: {ex.Message}");
                return;
            }
            
            string fileName = Path.GetFileNameWithoutExtension(inputFile);
            var formulas = Parser.ParseMulti(File.ReadAllText(inputFile));
            var solver = new TableauSolver();
            var result = await solver.SolveAsync(formulas, stopOnSat, default, fileName);
            
            string logFile = Path.Combine(logsDir, fileName + ".log");
            File.WriteAllText(logFile, result.GenerateReport());
            Console.WriteLine("LOG_FILE: " + Path.GetFullPath(logFile));

            string csvPath = Path.Combine(dataDir, "results.csv");
            bool writeHeader = !File.Exists(csvPath);
            Console.WriteLine("CSV_FILE: " + Path.GetFullPath(csvPath));
            
            var gpu = GpuAcceleration.GetGpuMetrics();

            try {
                using (var sw = new StreamWriter(csvPath, append: true))
                {
                    if (writeHeader)
                    {
                        sw.WriteLine("Instancia;Resultado;TempoMs;RAM_Pico_MB;RAM_Total_MB;CPU_Threads;CPU_Tempo_S;GPU_Modelo;GPU_VRAM_Total_MB;GPU_VRAM_Uso_MB;GPU_Carga;Nos_Totais;Altura_Maxima;Bifurcacoes_PB;Ramos_Abertos;Ramos_Fechados;Total_Formulas;Regras_Unarias;Regras_Binarias;Regras_PB");
                    }

                    string estado = result.OpenBranches > 0 ? "CONSISTENTE" : "INCONSISTENTE";
                    string line = string.Join(";", 
                        fileName,
                        estado,
                        result.TimeSpentMs,
                        result.PeakMemoryMb.ToString("F2", CultureInfo.InvariantCulture),
                        result.TotalMemoryMb.ToString("F2", CultureInfo.InvariantCulture),
                        Environment.ProcessorCount,
                        Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture),
                        gpu.Success ? gpu.Name : "N/D",
                        gpu.Success ? gpu.TotalMemoryMb.ToString("F2", CultureInfo.InvariantCulture) : "0",
                        gpu.Success ? gpu.UsedMemoryMb.ToString("F2", CultureInfo.InvariantCulture) : "0",
                        gpu.Success ? gpu.Utilization.ToString("F2", CultureInfo.InvariantCulture) : "0",
                        result.TotalNodes,
                        result.MaxDepth,
                        result.TotalBifurcations,
                        result.OpenBranches,
                        result.ClosedBranches,
                        result.TotalFormulas,
                        result.LinearRules,
                        result.EliminationRules,
                        result.TotalBifurcations
                    );
                    sw.WriteLine(line);
                    sw.Flush();
                }
            } catch (Exception ex) {
                Console.WriteLine($"ERRO ao gravar CSV: {ex.Message}");
            }
        }
    }
}
