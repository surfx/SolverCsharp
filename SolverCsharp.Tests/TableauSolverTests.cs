using SolverCsharp.code.logic;
using SolverCsharp.code.models;
using SolverCsharp.code.parser;
using Xunit;

namespace SolverCsharp.Tests
{
    public class TableauSolverTests
    {
        private static readonly string[] Atoms = { "A", "B", "C", "D" };

        private abstract record Expr
        {
            public abstract bool Eval(int valuation);
            public abstract string Render();
        }

        private record Var(int Index) : Expr
        {
            public override bool Eval(int valuation) => (valuation >> this.Index & 1) == 1;
            public override string Render() => Atoms[this.Index];
        }

        private record Not(Expr Inner) : Expr
        {
            public override bool Eval(int valuation) => !this.Inner.Eval(valuation);
            public override string Render() => $"¬{this.Inner.Render()}";
        }

        private record Bin(string Op, Expr Left, Expr Right) : Expr
        {
            public override bool Eval(int valuation)
            {
                bool l = this.Left.Eval(valuation), r = this.Right.Eval(valuation);
                return this.Op switch {
                    "˄" => l && r,
                    "˅" => l || r,
                    "→" => !l || r,
                    _ => l == r
                };
            }

            public override string Render() => $"({this.Left.Render()} {this.Op} {this.Right.Render()})";
        }

        private static Expr Random(Random rnd, int depth)
        {
            if (depth == 0 || rnd.Next(4) == 0) return new Var(rnd.Next(Atoms.Length));
            if (rnd.Next(5) == 0) return new Not(Random(rnd, depth - 1));
            string op = new[] { "˄", "˅", "→", "↔" }[rnd.Next(4)];
            return new Bin(op, Random(rnd, depth - 1), Random(rnd, depth - 1));
        }

        private static async Task<bool> IsConsistentBySolver(string input)
        {
            FormulaFactory.Clear();
            var result = await new TableauSolver().SolveAsync(Parser.ParseMulti(input));
            return result.OpenBranches > 0;
        }

        [Fact]
        public async Task Solver_agrees_with_truth_table_on_random_signed_sets()
        {
            Logger.IsSilenced = true;
            var rnd = new Random(12345);

            for (int caso = 0; caso < 300; caso++) {
                var premises = Enumerable.Range(0, rnd.Next(1, 5))
                    .Select(_ => (Sign: rnd.Next(2) == 0, Expr: Random(rnd, 3)))
                    .ToList();

                string input = string.Join("\n", premises.Select(p => $"{(p.Sign ? "T" : "F")} {p.Expr.Render()}"));
                bool expected = Enumerable.Range(0, 1 << Atoms.Length)
                    .Any(v => premises.All(p => p.Expr.Eval(v) == p.Sign));

                Assert.True(expected == await IsConsistentBySolver(input), $"Divergência no caso {caso}:\n{input}\nEsperado consistente={expected}");
            }
        }

        [Theory]
        [InlineData("T A ˅ B\nT A → C\nT B → C\nF C", false)]
        [InlineData("T A ˅ B\nF A ˄ B\nT (A ˅ B) → C", true)]
        [InlineData("F ((A → B) → A) → A", false)]
        public async Task Solver_gives_expected_verdict(string input, bool consistent)
        {
            Logger.IsSilenced = true;
            Assert.Equal(consistent, await IsConsistentBySolver(input));
        }

        [Theory]
        [InlineData("A_1 ˅ B_2\n¬A_1\n¬B_2")]
        [InlineData("A_1 ˅ B_2\n¬A_1")]
        [InlineData("(P ˅ Q) ˄ (¬P ˅ Q) ˄ (P ˅ ¬Q) ˄ (¬P ˅ ¬Q)")]
        public async Task LowMemoryMode_KeepsSameVerdictAndCounters(string input)
        {
            Logger.IsSilenced = true;
            FormulaFactory.Clear();
            var normal = await new TableauSolver().SolveAsync(Parser.ParseMulti(input));
            FormulaFactory.Clear();
            var lowMemory = await new TableauSolver().SolveAsync(Parser.ParseMulti(input), lowMemory: true);

            Assert.Equal(normal.OpenBranches, lowMemory.OpenBranches);
            Assert.Equal(normal.ClosedBranches, lowMemory.ClosedBranches);
            Assert.Equal(normal.TotalNodes, lowMemory.TotalNodes);
            Assert.Equal(normal.TotalBifurcations, lowMemory.TotalBifurcations);
            Assert.Null(lowMemory.Root);
        }
    }
}
