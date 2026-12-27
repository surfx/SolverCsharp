using System;

namespace SolverCsharp.code.logic
{
    public class MemoriaEsgotadaException : Exception
    {
        public const int ExitCode = 75;

        public string? CheckpointPath { get; }

        public MemoriaEsgotadaException(string? checkpointPath)
            : base("Memória quase esgotada; execução interrompida com checkpoint salvo.")
        {
            CheckpointPath = checkpointPath;
        }

    }
}
