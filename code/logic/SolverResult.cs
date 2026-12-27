using SolverCsharp.code.models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace SolverCsharp.code.logic
{
    public class SolverResult
    {
        public TableauNode? Root { get; set; }
        public string Family { get; set; } = "N/D";
        public long TimeSpentMs { get; set; }
        public double PeakMemoryMb { get; set; }
        public double TotalMemoryMb { get; set; }
        public int TotalFormulas { get; set; }
        public long TotalBifurcations { get; set; }
        public long LinearRules { get; set; }
        public long EliminationRules { get; set; }
        public int MaxDepth { get; set; }
        public long TotalNodes { get; set; }
        public long ClosedBranches { get; set; }
        public long OpenBranches { get; set; }
        public bool WasEarlyStopped { get; set; }
        // Modo de pouca memória: sem árvore nem derivações; TotalFormulas conta as fórmulas criadas, sem deduplicação
        public bool LowMemory { get; set; }
        public string Log { get; set; } = "";
        public List<TableauFormula> Derivations { get; set; } = new();
        public List<string> InputFormulas { get; set; } = new();

        // Maior cadeia de justificativas: premissa = 0 e cada derivada = 1 + maior profundidade entre os pais (os pais sempre têm número menor)
        public int MaxDerivationDepth {
            get {
                var depths = new Dictionary<int, int>();
                int max = 0;
                foreach (var f in Derivations.OrderBy(x => x.Number)) {
                    int d = f.UsedFormulas.Count == 0 ? 0 : 1 + f.UsedFormulas.Max(u => depths.GetValueOrDefault(u));
                    depths[f.Number] = d;
                    if (d > max) max = d;
                }
                return max;
            }
        }

        public string GenerateReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("                 SOLVER CSHARP - RELATÓRIO TÉCNICO                   ");
            sb.AppendLine("======================================================================");
            sb.AppendLine($"[FAMÍLIA]      {Family}");
            sb.AppendLine($"[TEMPO]        Duração: {TimeSpentMs}ms ({TimeSpentMs} ms)");

            double vel = TimeSpentMs > 0 ? (TotalFormulas / (double)TimeSpentMs) * 1000 : TotalFormulas;
            sb.AppendLine($"               Velocidade: {vel:F0} formulas/s");

            sb.AppendLine($"[MEMÓRIA]      Uso Total:   {TotalMemoryMb:F2} MB");
            sb.AppendLine($"               Pico de RAM: {PeakMemoryMb:F2} MB");

            sb.AppendLine($"[CPU]          Processadores: {Environment.ProcessorCount}");
            using (var process = Process.GetCurrentProcess()) {
                sb.AppendLine($"               Tempo de CPU:  {process.TotalProcessorTime.TotalSeconds:F2}s");
            }

            var gpu = GpuMonitor.GetMetrics();
            string gpuName = gpu.Success ? gpu.Name : "N/D";
            double vramUsed = gpu.Success ? gpu.UsedMemoryMb : 0;
            double vramTotal = gpu.Success ? gpu.TotalMemoryMb : 0;
            double gpuLoad = gpu.Success ? gpu.Utilization : 0;

            sb.AppendLine($"[GPU]          Modelo: {gpuName}");
            sb.AppendLine($"               VRAM:   {vramUsed}MB / {vramTotal}MB");
            sb.AppendLine($"               Carga:  {gpuLoad}%");

            string estado = OpenBranches > 0 ? "CONSISTENTE" : "INCONSISTENTE";
            sb.AppendLine($"[ESTADO]       Resultado: {estado}");
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("ESTATÍSTICAS DA ÁRVORE:");
            sb.AppendLine($"├─ Nós Totais:       {TotalNodes}");
            sb.AppendLine($"├─ Altura Máxima:    {MaxDepth}");
            sb.AppendLine($"├─ Bifurcações (PB): {TotalBifurcations}");
            sb.AppendLine($"├─ Prof. Derivação:  {(LowMemory ? "n/d" : MaxDerivationDepth.ToString())}");
            sb.AppendLine($"└─ Ramos:            {OpenBranches} abertos, {ClosedBranches} fechados");
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("REGRAS APLICADAS:");
            sb.AppendLine($"├─ Total de Fórmulas:    {TotalFormulas}");
            long totalRegras = LinearRules + EliminationRules + TotalBifurcations;
            sb.AppendLine($"├─ Total de Regras:      {totalRegras}");
            sb.AppendLine($"├─ Regras Unárias (Lin): {LinearRules}");
            sb.AppendLine($"├─ Regras Binárias (Eli): {EliminationRules}");
            sb.AppendLine($"└─ Regras de PB:         {TotalBifurcations}");
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine($"ENTRADA ({InputFormulas.Count} linhas, {InputFormulas.Distinct().Count()} distintas):");
            var vistas = new HashSet<string>();
            foreach (var entrada in InputFormulas) {
                string marca = vistas.Add(entrada) ? "" : "   (duplicada: ignorada)";
                sb.AppendLine($"   {entrada}{marca}");
            }
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("PASSOS DA PROVA (DERIVAÇÕES):");
            if (LowMemory) {
                sb.AppendLine("   (omitidos: execução em modo de pouca memória, sem árvore nem derivações)");
                sb.AppendLine("======================================================================");
                return sb.ToString();
            }

            int limit = 50000;
            int shown = 0;

            void AppendFormula(TableauFormula f, string indent) {
                string strForm = f.Formula != null ? f.Signed : "???";
                string baseInfo = $"{f.Number}: {strForm}".PadRight(43);

                string ruleText = f.RuleApplied ?? "Premissa";
                if (f.UsedFormulas != null && f.UsedFormulas.Count > 0) {
                    ruleText += $": {string.Join(", ", f.UsedFormulas)}";
                }

                sb.AppendLine($"{indent}{baseInfo}[{ruleText}]");
            }

            // Agrupa por ramo (DFS), mantendo a numeração global das fórmulas
            void AppendNode(TableauNode node, int nivel) {
                string indent = new string(' ', 3 + nivel * 2);
                string estado = node.IsClosed
                    ? $"FECHADO{(node.ClosedBy != null ? $" por {string.Join(" x ", node.ClosedBy)}" : "")}"
                    : (node.LeftChild == null ? "ABERTO" : "bifurcado");
                sb.AppendLine($"{indent}Ramo {node.GetPathFromRoot()} [{estado}]");

                foreach (var f in node.Formulas.OrderBy(x => x.Number)) {
                    if (shown++ >= limit) return;
                    AppendFormula(f, indent + "  ");
                }

                if (node.LeftChild != null) AppendNode(node.LeftChild, nivel + 1);
                if (node.RightChild != null) AppendNode(node.RightChild, nivel + 1);
            }

            if (Root != null) {
                AppendNode(Root, 0);
            } else {
                foreach (var f in Derivations.Take(limit)) AppendFormula(f, "   ");
            }

            if (Derivations.Count > limit)
            {
                sb.AppendLine($"... (derivações acima de {limit} omitidas para poupar memória)");
            }

            sb.AppendLine("======================================================================");
            return sb.ToString();
        }
    }
}
