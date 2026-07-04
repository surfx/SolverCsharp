using System;
using System.IO;
using System.Text;

namespace SolverGemini.code.logic
{
    public static class Logger
    {
        private static StreamWriter? _writer;
        private static readonly object _lock = new object();
        public static bool IsSilenced { get; set; } = false;

        static Logger()
        {
            try {
                // Força o caminho absoluto para garantir que o usuário encontre os logs
                string logsDir = "/mnt/disco_d/projetos/csharp/SolverGemini/logs";
                if (!Directory.Exists(logsDir)) Directory.CreateDirectory(logsDir);
                
                string logPath = Path.Combine(logsDir, "debug_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
                
                // FileShare.ReadWrite permite que o usuário abra o arquivo enquanto o programa escreve
                var stream = new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                _writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
                
                Info("==================================================");
                Info("LOG INICIALIZADO EM: " + logPath);
                Info("==================================================");
            } catch (Exception ex) {
                Console.WriteLine("FALHA AO INICIALIZAR LOGGER: " + ex.Message);
            }
        }

        public static void Info(string msg) => Log("INFO", msg);
        public static void Warning(string msg) => Log("WARN", msg);
        public static void Error(string msg, Exception? ex = null) => Log("ERROR", msg + (ex != null ? "\n" + ex.ToString() : ""));

        private static void Log(string level, string message)
        {
            if (IsSilenced && level == "INFO") return;
            
            string entry = $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {message}";
            
            lock (_lock) 
            {
                if (_writer != null)
                {
                    _writer.WriteLine(entry);
                    _writer.Flush(); // Garantia extra de escrita imediata
                }
                // No Linux, as vezes o buffer do SO segura. Forçamos o flush do Stream subjacente
                _writer?.BaseStream.Flush();
            }
            
            // Em modo diagnóstico, escrevemos no console também para visibilidade imediata
            Console.WriteLine(entry);
        }

        public static void Flush() 
        { 
            lock(_lock) 
            {
                _writer?.Flush(); 
                _writer?.BaseStream.Flush();
            }
        }
        
        public static void Shutdown() 
        { 
            lock(_lock) 
            { 
                Info("Encerrando Logger...");
                _writer?.Dispose(); 
                _writer = null; 
            } 
        }
    }
}
