using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using SolverGemini.code.logic;
using SolverGemini.code.models;
using SolverGemini.code.parser;
using SolverGemini.code.ui;
using Cairo;

namespace SolverGemini
{
    class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            GpuAcceleration.Initialize();
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string dumpPath = System.IO.Path.Combine(baseDir, "dumps");
            
            try {
                if (!Directory.Exists(dumpPath)) Directory.CreateDirectory(dumpPath);
                else {
                    foreach (string file in Directory.GetFiles(dumpPath)) File.Delete(file);
                }
            } catch {}

            if (args.Length >= 2)
            {
                bool stopOnSat = args.Contains("--stop-on-sat");
                bool noLogs = args.Contains("--no-logs");
                
                if (noLogs) Logger.IsSilenced = true;

                var positionalArgs = args.Where(a => !a.StartsWith("--")).ToList();
                
                if (positionalArgs.Count >= 2) {
                    RunCliMode(positionalArgs[0], positionalArgs[1], stopOnSat).Wait();
                } else {
                    Console.WriteLine("Uso: ./run.sh <arquivo_entrada> <pasta_saida> [--stop-on-sat] [--no-logs]");
                }
            }
            else
            {
                RunGuiMode();
            }
        }

        private static void RunGuiMode()
        {
            Gtk.Application.Init();
            new MainWindow();
            Gtk.Application.Run();
        }

        private static async Task RunCliMode(string inputFile, string outputDir, bool stopOnSat)
        {
            Console.WriteLine("\n=== SOLVER GEMINI CLI ===");
            Console.WriteLine("Entrada: " + inputFile);
            Console.WriteLine("Saída:   " + outputDir);
            if (stopOnSat) Console.WriteLine("Modo:    Early Stopping (--stop-on-sat)");
            if (Logger.IsSilenced) Console.WriteLine("Logs:    Desativados (--no-logs)");

            if (!File.Exists(inputFile)) { Console.WriteLine("Erro: Arquivo de entrada não existe."); return; }
            if (!Directory.Exists(outputDir)) Directory.CreateDirectory(outputDir);

            try {
                string[] lines = File.ReadAllLines(inputFile);
                List<AtomoConector> formulas = new List<AtomoConector>();
                foreach (var line in lines)
                {
                    var f = Parser.Parse(line);
                    if (f != null) formulas.Add(f);
                }

                if (formulas.Count == 0) { Console.WriteLine("Erro: Nenhuma formula valida encontrada."); return; }
                Console.WriteLine("Lidas " + formulas.Count + " premissas.");

                var solver = new TableauSolver();
                solver.OnProgress += (bifs) => {
                    Console.Write("\rProcessando: " + bifs + " bifurcacoes...");
                };

                using var cts = new CancellationTokenSource();
                Console.CancelKeyPress += (s, e) => {
                    e.Cancel = true;
                    cts.Cancel();
                    Console.WriteLine("\nCancelamento solicitado...");
                };

                var resultTask = solver.SolveAsync(formulas, stopOnSat, cts.Token);
                var result = await resultTask;
                
                Console.WriteLine("\nProva concluída!");
                Console.WriteLine("Formulas: " + result.TotalFormulas + " | Tempo: " + result.TimeSpentMs + "ms");

                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string logFile = System.IO.Path.Combine(outputDir, "prova_" + timestamp + ".log");
                File.WriteAllText(logFile, result.Log);
                
                Console.WriteLine("Gerando imagem da arvore...");
                var renderer = new TableauRenderer();
                bool compact = result.TotalBifurcations > 500;
                renderer.CalculateLayout(result.Root, compact);

                double w = Math.Clamp(renderer.MaxX - renderer.MinX + 200, 100, TableauRenderer.MaxSurfaceSize);
                double h = Math.Clamp(renderer.MaxY - renderer.MinY + 200, 100, TableauRenderer.MaxSurfaceSize);

                using (var surface = new ImageSurface(Format.Argb32, (int)w, (int)h))
                using (var cr = new Context(surface))
                {
                    double offX = -renderer.MinX + 50;
                    renderer.Render(cr, result.Root, w, offX, 20, 1.0);
                    string imgFile = System.IO.Path.Combine(outputDir, "arvore_" + timestamp + ".png");
                    surface.WriteToPng(imgFile);
                }

                Console.WriteLine("Sucesso! Arquivos salvos em " + outputDir);
            }
            catch (Exception ex) {
                Console.WriteLine("\nErro Fatal: " + ex.Message);
                Console.WriteLine(ex.StackTrace);
            }
        }
    }
}
