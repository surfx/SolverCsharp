using Cairo;
using SolverGemini.code.logic;
using System.Collections.Generic;
using System;
using System.Linq;

namespace SolverGemini.code.ui
{
    public class TableauRenderer
    {
        private const double LineHeight = 22;
        private const double BranchPadding = 50;
        private const double CompactBranchPadding = 10; // Espaçamento menor para bolinhas
        private const double CompactNodeRadius = 4;
        private const double CompactLineHeight = 15;
        private const double CompactNodeWidth = 25; // Largura fixa para o modo bolinha

        private bool _isCompact = false;
        public double MinX, MaxX, MinY, MaxY;
        public const double MaxSurfaceSize = 15000;

        public void CalculateLayout(TableauNode root, bool isCompact)
        {
            if (root == null) return;
            _isCompact = isCompact;

            // 1. Calcular Larguras
            var stack = new Stack<TableauNode>();
            var output = new Stack<TableauNode>();
            stack.Push(root);
            while (stack.Count > 0) {
                var n = stack.Pop(); output.Push(n);
                if (n.LeftChild != null) stack.Push(n.LeftChild);
                if (n.RightChild != null) stack.Push(n.RightChild);
            }

            while (output.Count > 0) {
                var n = output.Pop();
                double textW = 0;
                if (!_isCompact)
                {
                    if (n.Formulas != null && n.Formulas.Count > 0)
                        textW = n.Formulas.Max(f => (f?.Formula?.ToString()?.Length ?? 0) * 8.5) + 100;
                    else 
                        textW = 120;
                }
                else 
                {
                    textW = CompactNodeWidth; // Apenas a largura da bolinha
                }

                if (n.LeftChild == null && n.RightChild == null) n.Width = textW;
                else {
                    double currentBranchPadding = _isCompact ? CompactBranchPadding : BranchPadding;
                    double childrenW = (n.LeftChild?.Width ?? 0) + (n.RightChild?.Width ?? 0) + currentBranchPadding;
                    n.Width = Math.Max(textW, childrenW);
                }
            }

            // 2. Posicionar Nós
            MinX = 100000; MaxX = -100000; MinY = 0; MaxY = -100000;
            var posStack = new Stack<TableauNode>();
            root.PosX = 0; root.PosY = 20;
            posStack.Push(root);

            while (posStack.Count > 0) {
                var n = posStack.Pop();
                n.Height = _isCompact ? (Math.Max(1, n.Formulas.Count) * CompactLineHeight) : (n.Formulas.Count * LineHeight);
                MinX = Math.Min(MinX, n.PosX - (n.Width/2));
                MaxX = Math.Max(MaxX, n.PosX + (n.Width/2));
                MaxY = Math.Max(MaxY, n.PosY + n.Height + 80);

                if (n.LeftChild != null && n.RightChild != null) {
                    double nextY = n.PosY + n.Height + 40;
                    n.LeftChild.PosY = n.RightChild.PosY = nextY;
                    
                    double currentBranchPadding = _isCompact ? CompactBranchPadding : BranchPadding;
                    double totalChildrenW = n.LeftChild.Width + n.RightChild.Width + currentBranchPadding;
                    
                    n.LeftChild.PosX = n.PosX - (totalChildrenW/2) + (n.LeftChild.Width/2);
                    n.RightChild.PosX = n.PosX + (totalChildrenW/2) - (n.RightChild.Width/2);
                    posStack.Push(n.RightChild);
                    posStack.Push(n.LeftChild);
                }
            }
        }

        public void Render(Context cr, TableauNode root, double surfaceWidth, double offsetX, double offsetY, double zoomScale, Gdk.Rectangle? viewport = null)
        {
            try {
                cr.SetSourceRGB(1, 1, 1); cr.Paint();
                if (root == null) return;

                if (zoomScale <= 0) zoomScale = 0.001;

                cr.Save();
                cr.Translate(offsetX, offsetY);
                cr.Scale(zoomScale, zoomScale);
                cr.SelectFontFace("monospace", FontSlant.Normal, FontWeight.Normal);
                cr.SetFontSize(12);

                var stack = new Stack<TableauNode>();
                stack.Push(root);
                while (stack.Count > 0) {
                    var n = stack.Pop();
                    if (n == null) continue;
                    
                    if (viewport.HasValue) {
                        double sX = (n.PosX * zoomScale) + offsetX;
                        double sY = (n.PosY * zoomScale) + offsetY;
                        if (sX < -1000 || sX > viewport.Value.Width + 1000 || sY < -1000 || sY > viewport.Value.Height + 1000) {
                            if (n.RightChild != null) stack.Push(n.RightChild);
                            if (n.LeftChild != null) stack.Push(n.LeftChild);
                            continue;
                        }
                    }
                    DrawSingleNode(cr, n, zoomScale);
                    if (n.RightChild != null) stack.Push(n.RightChild);
                    if (n.LeftChild != null) stack.Push(n.LeftChild);
                }
                cr.Restore();
            } catch (Exception ex) {
                Logger.Error("ERRO DURANTE RENDERIZACAO CAIRO", ex);
            }
        }

        private void DrawSingleNode(Context cr, TableauNode node, double zoomScale)
        {
            if (node == null) return;
            
            if (_isCompact) {
                if (node.IsClosed) cr.SetSourceRGB(0, 0.6, 0);
                else if (node.LeftChild == null) cr.SetSourceRGB(0.8, 0, 0);
                else cr.SetSourceRGB(0.5, 0.5, 0.5);
                
                double cy = node.PosY + 5;
                int count = Math.Max(1, node.Formulas?.Count ?? 0);
                for (int i = 0; i < count; i++) {
                    cr.Arc(node.PosX, cy, CompactNodeRadius, 0, 2 * Math.PI);
                    cr.Fill();
                    cy += CompactLineHeight;
                }
            } else {
                double cy = node.PosY;
                cr.SetSourceRGB(0, 0, 0);
                
                if (node.Formulas == null || node.Formulas.Count == 0) return;

                var validFormulas = node.Formulas.Where(f => f?.Formula != null).ToList();
                if (validFormulas.Count == 0) return;

                double maxFWidth = validFormulas.Max(f => (f.Formula.ToString()?.Length ?? 0) * 8.5);
                
                foreach (var f in validFormulas) {
                    if (f?.Formula == null) continue;
                    string fText = f.Formula.ToString() ?? "";
                    string nText = $"{f.Number}:";
                    
                    double fWidth = fText.Length * 8.5;
                    cr.MoveTo(node.PosX - (fWidth / 2), cy + 15);
                    cr.ShowText(fText);
                    
                    double numberColRight = node.PosX - (maxFWidth / 2) - 15;
                    double nWidth = nText.Length * 8.5;
                    cr.MoveTo(numberColRight - nWidth, cy + 15);
                    cr.ShowText(nText);
                    
                    cy += LineHeight;
                }
            }

            if (node.LeftChild != null && node.RightChild != null) {
                cr.SetSourceRGB(0.3, 0.3, 0.3);
                cr.LineWidth = 1.0 / (zoomScale > 0 ? zoomScale : 1.0);
                cr.MoveTo(node.PosX, node.PosY + node.Height);
                cr.LineTo(node.LeftChild.PosX, node.LeftChild.PosY);
                cr.Stroke();
                cr.MoveTo(node.PosX, node.PosY + node.Height);
                cr.LineTo(node.RightChild.PosX, node.RightChild.PosY);
                cr.Stroke();

                if (node.LeftChild.RuleApplied == "PB") {
                    cr.SetSourceRGB(0.2, 0.2, 0.8);
                    string pbLabel = "PB";
                    if (node.LeftChild.SourceFormulaNumbers != null && node.LeftChild.SourceFormulaNumbers.Count > 0)
                        pbLabel += $" ({string.Join(", ", node.LeftChild.SourceFormulaNumbers)})";
                    
                    cr.MoveTo(node.PosX - (pbLabel.Length * 3.5), node.PosY + node.Height + 25);
                    cr.ShowText(pbLabel);
                }
            } else {
                if (node.IsClosed) {
                    cr.SetSourceRGB(0, 0.6, 0);
                    string label = "[X]";
                    if (node.ClosedBy != null && node.ClosedBy.Count >= 2)
                        label += $" ({node.ClosedBy[0]}, {node.ClosedBy[1]})";
                    
                    cr.MoveTo(node.PosX - (label.Length * 4.25), node.PosY + node.Height + 25);
                    cr.ShowText(label);
                } else if (node.LeftChild == null) {
                    cr.SetSourceRGB(0.8, 0, 0);
                    cr.MoveTo(node.PosX - (8 * 4.25), node.PosY + node.Height + 25);
                    cr.ShowText("[ABERTO]");
                }
            }
        }

        public int CountBifurcations(TableauNode node)
        {
            if (node == null) return 0;
            int count = 0;
            var s = new Stack<TableauNode>(); s.Push(node);
            while (s.Count > 0) {
                var n = s.Pop();
                if (n == null) continue;
                if (n.LeftChild != null) { count++; s.Push(n.LeftChild); }
                if (n.RightChild != null) { s.Push(n.RightChild); }
            }
            return count;
        }
    }
}
