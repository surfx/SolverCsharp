using System.Collections.Generic;
using System;
using System.Linq;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SolverGemini.code.logic;

namespace SolverGemini.code.ui
{
    public class TableauRenderer
    {
        private const double LineHeight = 22;
        private const double BranchPadding = 50;
        private const double CompactBranchPadding = 10;
        private const double CompactNodeRadius = 4;
        private const double CompactLineHeight = 15;
        private const double CompactNodeWidth = 25;

        private bool _isCompact = false;
        public double MinX, MaxX, MinY, MaxY;

        public void CalculateLayout(TableauNode root, bool isCompact)
        {
            if (root == null) return;
            _isCompact = isCompact;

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
                    textW = CompactNodeWidth; 
                }

                if (n.LeftChild == null && n.RightChild == null) n.Width = textW;
                else {
                    double currentBranchPadding = _isCompact ? CompactBranchPadding : BranchPadding;
                    double childrenW = (n.LeftChild?.Width ?? 0) + (n.RightChild?.Width ?? 0) + currentBranchPadding;
                    n.Width = Math.Max(textW, childrenW);
                }
            }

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

        public void RenderToPng(TableauNode root, double width, double height, string path)
        {
            if (root == null) return;
            
            // Limitamos a textura para não exceder limites de GPU ou memória
            int maxDim = 15000;
            int w = (int)Math.Min(width, maxDim);
            int h = (int)Math.Min(height, maxDim);
            
            // Se a árvore for maior que o limite, nós aplicamos uma escala reduzida para encaixá-la por completo
            double scale = 1.0;
            if (width > maxDim || height > maxDim) {
                scale = Math.Min((double)maxDim / width, (double)maxDim / height);
            }
            
            var pixelSize = new PixelSize(w, h);
            var dpi = new Vector(96, 96);
            using var rtb = new RenderTargetBitmap(pixelSize, dpi);
            using (var ctx = rtb.CreateDrawingContext())
            {
                ctx.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                
                // Centralizamos e aplicamos escala caso seja uma árvore muito grande
                double scaledTreeWidth = (MaxX - MinX) * scale;
                double offsetX = -(MinX * scale) + (w - scaledTreeWidth) / 2.0;
                double offsetY = 20 * scale;
                
                var matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY);
                var transform = ctx.PushTransform(matrix);
                
                var stack = new Stack<TableauNode>();
                stack.Push(root);
                while (stack.Count > 0) {
                    var n = stack.Pop();
                    if (n == null) continue;
                    
                    DrawSingleNode(ctx, n);
                    
                    if (n.RightChild != null) stack.Push(n.RightChild);
                    if (n.LeftChild != null) stack.Push(n.LeftChild);
                }
                
                transform.Dispose();
            }
            rtb.Save(path);
        }

        private void DrawSingleNode(DrawingContext cr, TableauNode node)
        {
            if (node == null) return;
            
            var pen = new Pen(Brushes.Gray, 1.0);
            
            if (_isCompact) {
                IBrush brush = Brushes.Gray;
                if (node.IsClosed) brush = Brushes.DarkGreen;
                else if (node.LeftChild == null) brush = Brushes.DarkRed;
                
                double cy = node.PosY + 5;
                int count = Math.Max(1, node.Formulas?.Count ?? 0);
                for (int i = 0; i < count; i++) {
                    cr.DrawEllipse(brush, null, new Point(node.PosX, cy), CompactNodeRadius, CompactNodeRadius);
                    cy += CompactLineHeight;
                }
            } else {
                double cy = node.PosY;
                
                if (node.Formulas != null && node.Formulas.Count > 0) {
                    var validFormulas = node.Formulas.Where(f => f?.Formula != null).ToList();
                    if (validFormulas.Count > 0) {
                        double maxFWidth = validFormulas.Max(f => (f.Formula.ToString()?.Length ?? 0) * 8.5);
                        var typeface = new Typeface("Courier New", FontStyle.Normal, FontWeight.Normal);
                        
                        foreach (var f in validFormulas) {
                            if (f?.Formula == null) continue;
                            string fText = f.Formula.ToString() ?? "";
                            string nText = $"{f.Number}:";
                            
                            double fWidth = fText.Length * 8.5;
                            var formattedFText = new FormattedText(fText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 12, Brushes.Black);
                            cr.DrawText(formattedFText, new Point(node.PosX - (fWidth / 2), cy));
                            
                            double numberColRight = node.PosX - (maxFWidth / 2) - 15;
                            double nWidth = nText.Length * 8.5;
                            var formattedNText = new FormattedText(nText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 12, Brushes.Black);
                            cr.DrawText(formattedNText, new Point(numberColRight - nWidth, cy));
                            
                            cy += LineHeight;
                        }
                    }
                }
            }

            if (node.LeftChild != null && node.RightChild != null) {
                cr.DrawLine(pen, new Point(node.PosX, node.PosY + node.Height), new Point(node.LeftChild.PosX, node.LeftChild.PosY));
                cr.DrawLine(pen, new Point(node.PosX, node.PosY + node.Height), new Point(node.RightChild.PosX, node.RightChild.PosY));

                if (node.LeftChild.RuleApplied == "PB") {
                    string pbLabel = "PB";
                    if (node.LeftChild.SourceFormulaNumbers != null && node.LeftChild.SourceFormulaNumbers.Count > 0)
                        pbLabel += $" ({string.Join(", ", node.LeftChild.SourceFormulaNumbers)})";
                    
                    var typeface = new Typeface("Courier New", FontStyle.Normal, FontWeight.Normal);
                    var formattedText = new FormattedText(pbLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 12, Brushes.DarkBlue);
                    cr.DrawText(formattedText, new Point(node.PosX - (pbLabel.Length * 3.5), node.PosY + node.Height + 10));
                }
            } else {
                var typeface = new Typeface("Courier New", FontStyle.Normal, FontWeight.Normal);
                if (node.IsClosed) {
                    string label = "[X]";
                    if (node.ClosedBy != null && node.ClosedBy.Count >= 2)
                        label += $" ({node.ClosedBy[0]}, {node.ClosedBy[1]})";
                    
                    var formattedText = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 12, Brushes.DarkGreen);
                    cr.DrawText(formattedText, new Point(node.PosX - (label.Length * 4.25), node.PosY + node.Height + 10));
                } else if (node.LeftChild == null) {
                    var formattedText = new FormattedText("[ABERTO]", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 12, Brushes.DarkRed);
                    cr.DrawText(formattedText, new Point(node.PosX - (8 * 4.25), node.PosY + node.Height + 10));
                }
            }
        }
    }
}