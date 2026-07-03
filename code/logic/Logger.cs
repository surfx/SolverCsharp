using System;
using System.IO;
using System.Diagnostics;
using System.Text;

namespace SolverGemini.code.logic
{
    public static class Logger
    {
        private static string LogPath;
        private static object _lock = new object();

        static Logger()
        {
            string logsDir = "/mnt/disco_d/projetos/csharp/SolverGemini/logs";
            try {
                if (!Directory.Exists(logsDir)) Directory.CreateDirectory(logsDir);
                LogPath = Path.Combine(logsDir, $"debug_{DateTime.Now:yyyyMMdd_HHmmss}.log");
                // Inicia o arquivo
                File.WriteAllText(LogPath, $"--- DIAGNÓSTICO {DateTime.Now} ---\n", Encoding.UTF8);
            } catch { LogPath = "debug_fallback.log"; }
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
            lock (_lock)
            {
                try
                {
                    string entry = $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {message}\n";
                    Console.Write(entry);
                    
                    // FORÇA gravação física no HD (WriteThrough) para não perder o log no crash
                    using (var fs = new FileStream(LogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, 4096, FileOptions.WriteThrough))
                    using (var sw = new StreamWriter(fs, Encoding.UTF8))
                    {
                        sw.Write(entry);
                    }
                }
                catch {}
            }
        }
    }
}
