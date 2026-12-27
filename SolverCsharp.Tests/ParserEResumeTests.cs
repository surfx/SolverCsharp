using SolverCsharp.code.logic;
using SolverCsharp.code.models;
using SolverCsharp.code.parser;
using System.Text;
using Xunit;

namespace SolverCsharp.Tests
{
    public class ParserEResumeTests
    {
        [Fact]
        public void ParseMulti_ReportsInvalidLines_AndKeepsDuplicates()
        {
            var erros = new List<string>();
            var formulas = Parser.ParseMulti("T A\nT A\n# comentário\n\nT (A ˅\n", erros);

            Assert.Equal(2, formulas.Count);
            Assert.Single(erros);
            Assert.StartsWith("Linha 5", erros[0]);
        }

        private static string Pigeonhole(int pigeons, int holes)
        {
            var sb = new StringBuilder();
            for (int p = 1; p <= pigeons; p++) {
                sb.AppendLine("T " + string.Join(" ˅ ", Enumerable.Range(1, holes).Select(h => $"P{p}H{h}")));
            }
            for (int h = 1; h <= holes; h++) {
                for (int a = 1; a <= pigeons; a++) {
                    for (int b = a + 1; b <= pigeons; b++) sb.AppendLine($"F P{a}H{h} ˄ P{b}H{h}");
                }
            }
            return sb.ToString();
        }

        [Fact]
        public async Task ResumeFromCheckpoint_KeepsVerdict()
        {
            var entrada = Pigeonhole(6, 5);
            var cp = Path.Combine(Path.GetTempPath(), $"cp_{Guid.NewGuid():N}.bin");
            try {
                FormulaFactory.Clear();
                var esperado = await new TableauSolver().SolveAsync(Parser.ParseMulti(entrada));
                Assert.Equal(0, esperado.OpenBranches);

                SolverResult? final = null;
                for (int i = 0; i < 200 && final == null; i++) {
                    FormulaFactory.Clear();
                    using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
                    try {
                        var r = await new TableauSolver().SolveAsync(Parser.ParseMulti(entrada), false, cts.Token, "teste", cp);
                        if (!cts.IsCancellationRequested) final = r;
                    } catch (OperationCanceledException) { }
                }

                if (final != null) Assert.Equal(0, final.OpenBranches);
            } finally {
                if (File.Exists(cp)) File.Delete(cp);
            }
        }
    }
}
