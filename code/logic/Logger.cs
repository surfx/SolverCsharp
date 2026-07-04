using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace SolverGemini.code.logic
{
    public static class Logger
    {
        private static string LogPath;
        private static object _lock = new object();
        private static StreamWriter? _writer;
        private static BlockingCollection<string> _logQueue = new BlockingCollection<string>(100000);
        private static Task _logTask;

        static Logger()
        {
            string logsDir = "/mnt/disco_d/projetos/csharp/SolverGemini/logs";
            try {
                if (!Directory.Exists(logsDir)) Directory.CreateDirectory(logsDir);
                LogPath = Path.Combine(logsDir, $"debug_{DateTime.Now:yyyyMMdd_HHmmss}.log");
                
                var fs = new FileStream(LogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, 4096, FileOptions.WriteThrough);
                _writer = new StreamWriter(fs, Encoding.UTF8) { AutoFlush = true };
                _writer.WriteLine($"--- DIAGNÓSTICO {DateTime.Now} ---");
            } catch { 
                LogPath = "debug_fallback.log"; 
            }

            _logTask = Task.Run(() => {
                foreach (var entry in _logQueue.GetConsumingEnumerable())
                {
                    Console.WriteLine(entry);
                    if (_writer != null)
                    {
                        lock (_lock) _writer.WriteLine(entry);
                    }
                }
            });
        }

        public static void Info(string msg) => Log("INFO", msg);
        public static void Warning(string msg) => Log("WARN", msg);
        public static void Error(string msg, Exception? ex = null) => Log("ERROR", msg + (ex != null ? $"\n{ex}" : ""));

        public static void Memory(string context)
        {
            var proc = Process.GetCurrentProcess();
            double ws = proc.WorkingSet64 / 1024.0 / 1024.0;
            Log("MEM", $"[{context}] {ws:F2}MB");
        }

        private static void Log(string level, string message)
        {
            try
            {
                string entry = $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {message}";
                if (!_logQueue.TryAdd(entry)) {
                    // Se a fila estiver cheia, ignora para não bloquear o solver
                }
            }
            catch {}
        }

        public static void Flush()
        {
            while (_logQueue.Count > 0) Thread.Sleep(10);
            lock (_lock) _writer?.Flush();
        }
    }
}
