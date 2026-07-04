using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using System.Diagnostics;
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
            if (!File.Exists(inputFile)) return;
            if (!Directory.Exists(outputDir)) Directory.CreateDirectory(outputDir);
            
            string fileName = Path.GetFileNameWithoutExtension(inputFile);
            var formulas = Parser.ParseMulti(File.ReadAllText(inputFile));
            var solver = new TableauSolver();
            var result = await solver.SolveAsync(formulas, stopOnSat, default, fileName);
            
            string logFile = Path.Combine(outputDir, fileName + ".log");
            File.WriteAllText(logFile, result.GenerateReport());
            Console.WriteLine("LOG_FILE: " + logFile);
        }
    }
}
