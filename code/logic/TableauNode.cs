using SolverCsharp.code.models;
using System.Collections.Generic;

namespace SolverCsharp.code.logic
{
    public class TableauFormula
    {
        public int Number { get; set; }
        public AtomoConector Formula { get; set; }
        public bool Sign { get; set; }
        public FormulaAssinada Assinada => new(this.Sign, this.Formula);
        public string? RuleApplied { get; set; }
        public List<int> UsedFormulas { get; set; } = new();

        public TableauFormula(int number, FormulaAssinada assinada, string? rule = null, List<int>? used = null)
        {
            Number = number;
            Formula = assinada.Formula;
            Sign = assinada.Sinal;
            RuleApplied = rule;
            if (used != null) UsedFormulas = used;
        }

        public string Signed => this.Assinada.ToString();

        public override string ToString() => $"({Number}) {Signed}";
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
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (n.Formulas != null)
                {
                    foreach (var f in n.Formulas) yield return f;
                }
            }
        }

        // Método para encontrar um ancestral pelo ID da fórmula ou estrutura
        // Usado na desserialização para reconstruir referências de Parent e Children
        public static TableauNode? FindNodeInTree(TableauNode current, string path)
        {
            if (string.IsNullOrEmpty(path) || path == "root") return current;
            var parts = path.Split('/');
            var node = current;
            foreach (var part in parts)
            {
                if (part == "L") node = node.LeftChild;
                else if (part == "R") node = node.RightChild;
                if (node == null) break;
            }
            return node;
        }

        public string GetPathFromRoot()
        {
            if (Parent == null) return "root";
            var path = Parent.GetPathFromRoot();
            if (path == "root") path = "";
            else path += "/";
            
            if (Parent.LeftChild == this) return path + "L";
            if (Parent.RightChild == this) return path + "R";
            return path + "?";
        }
    }
}
