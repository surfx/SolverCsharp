using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using System.Diagnostics;
using System.Globalization;
using SolverCsharp.code.logic;
using SolverCsharp.code.models;
using SolverCsharp.code.parser;
using SolverCsharp.code.ui;
using Avalonia;

namespace SolverCsharp
{
    class Program
    {
        private static CancellationTokenSource _cts = new();

        private static int _exitCode = 0;
        private static volatile bool _shuttingDown = false;

        [STAThread]
        public static void Main(string[] args)
        {
            Console.CancelKeyPress += (s, e) => {
                Console.WriteLine("\n[AVISO] Interrupcao detectada (CTRL+C). Pausando solver e salvando estado...");
                _cts.Cancel();
                e.Cancel = true; 
            };

            AppDomain.CurrentDomain.UnhandledException += (s, e) => {
                // Durante o encerramento o Avalonia/DBus cancela o Dispatcher e lança TaskCanceledException numa thread do pool; não é erro real
                if (_shuttingDown && e.ExceptionObject is OperationCanceledException) Environment.Exit(_exitCode);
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
                    bool stopOnSat = args.Contains("--stop-on-sat");
                    if (args.Contains("--no-logs")) Logger.IsSilenced = true;
                    var positionalArgs = args.Where(a => !a.StartsWith("--")).ToList();
                    if (positionalArgs.Count >= 2) RunCliMode(positionalArgs[0], positionalArgs[1], stopOnSat, args.Contains("--no-tree")).Wait();
                } else {
                    RunGuiMode(args);
                }
            } catch (Exception ex) { 
                if (!(ex is OperationCanceledException || ex.InnerException is OperationCanceledException))
                {
                    Logger.Error("FATAL", ex);
                    _exitCode = 1;
                }
            }
            finally { 
                _shuttingDown = true;
                Logger.Shutdown(); 
                Environment.Exit(_exitCode);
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
            string checkpointsDir = Path.Combine(outputDir, "checkpoints");
            
            try {
                if (!Directory.Exists(logsDir)) Directory.CreateDirectory(logsDir);
                if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
                if (!Directory.Exists(checkpointsDir)) Directory.CreateDirectory(checkpointsDir);
            } catch (Exception ex) {
                Console.WriteLine($"ERRO ao criar diretorios: {ex.Message}");
                return;
            }
            
            string fileName = Path.GetFileNameWithoutExtension(inputFile);
            string checkpointFile = Path.Combine(checkpointsDir, fileName + ".ckpt");
            string csvPath = Path.Combine(dataDir, "results.csv");

            // VERIFICAÇÃO DE DUPLICIDADE NO CSV ANTES DE PROCESSAR
            if (File.Exists(csvPath))
            {
                try {
                    var lines = File.ReadAllLines(csvPath);
                    if (lines.Any(l => l.StartsWith(fileName + ";"))) {
                        Console.WriteLine($"[SKIPPED] Instancia '{fileName}' ja consta no CSV. Pulando processamento.");
                        return;
                    }
                } catch {}
            }
            
            FormulaFactory.Clear();
            var erros = new List<string>();
            var formulas = Parser.ParseMulti(File.ReadAllText(inputFile), erros);
            if (erros.Count > 0) {
                Console.WriteLine($"ERRO: Entrada invalida em {inputFile}: {string.Join("; ", erros)}");
                _exitCode = 1;
                return;
            }
            var solver = new TableauSolver();
            
            var result = await solver.SolveAsync(formulas, stopOnSat, _cts.Token, fileName, checkpointFile);
            
            if (_cts.Token.IsCancellationRequested) {
                Console.WriteLine($"[INFO] Solver pausado. Checkpoint salvo em: {checkpointFile}");
                return;
            }

            // Salvar LOG
            string logFile = Path.Combine(logsDir, fileName + ".log");
            File.WriteAllText(logFile, result.GenerateReport());
            Console.WriteLine("LOG_FILE: " + Path.GetFullPath(logFile));

            // Gravar no CSV
            bool writeHeader = !File.Exists(csvPath);
            var gpu = GpuMonitor.GetMetrics();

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
