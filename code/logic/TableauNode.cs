using SolverGemini.code.models;

namespace SolverGemini.code.logic
{
    public class TableauFormula
    {
        public int Number { get; set; }
        public AtomoConector Formula { get; set; }
        public string? RuleApplied { get; set; }
        public List<int> UsedFormulas { get; set; } = new();

        public TableauFormula(int number, AtomoConector formula, string? rule = null, List<int>? used = null)
        {
            Number = number;
            Formula = formula;
            RuleApplied = rule;
            if (used != null) UsedFormulas = used;
        }

        public override string ToString() => $"({Number}) {Formula}";
    }

    public class TableauNode
    {
        public List<TableauFormula> Formulas { get; set; } = new();
        public TableauNode? Parent { get; set; }
        public TableauNode? LeftChild { get; set; }
        public TableauNode? RightChild { get; set; }
        public bool IsClosed { get; set; }
        public List<int>? ClosedBy { get; set; }

        public string? RuleApplied { get; set; }
        public List<int> SourceFormulaNumbers { get; set; } = new();

        // PROPRIEDADES DE LAYOUT
        public double PosX { get; set; }
        public double PosY { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        public TableauNode(TableauNode? parent = null)
        {
            Parent = parent;
        }

        public IEnumerable<TableauFormula> GetAllFormulas()
        {
            var stack = new Stack<TableauNode>();
            var cur = this;
            while (cur != null) { stack.Push(cur); cur = cur.Parent; }
            while (stack.Count > 0) {
                var n = stack.Pop();
                if (n.Formulas != null) {
                    foreach (var f in n.Formulas) yield return f;
                }
            }
        }
    }
}
