using SolverGemini.code.models;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System;

namespace SolverGemini.code.logic
{
    public class TableauSolver
    {
        private int _formulaCounter = 1;
        private int _bifurcations = 0;
        private int _maxReachedDepth = 0;
        private int _totalNodes = 0;
        private int _linearApplied = 0;
        private int _eliminationApplied = 0;
        private int _dumpsCreated = 0;
        private long _totalDumpBytes = 0;

        private Stopwatch _stopwatch = new();
        private Stopwatch _throttle = new();
        private string _dumpPath;
        private ConcurrentBag<TableauFormula> _allDerivedFormulas = new();
        private bool _earlyStopped = false;

        public event Action<int>? OnProgress;

        public TableauSolver()
        {
            _dumpPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dumps");
            try { if (!Directory.Exists(_dumpPath)) Directory.CreateDirectory(_dumpPath); } catch {}
        }

        public class SolverResult
        {
            public TableauNode Root { get; set; } = null!;
            public long TimeSpentMs { get; set; }
            public double PeakMemoryMb { get; set; }
            public int TotalFormulas { get; set; }
            public int TotalBifurcations { get; set; }
            public int LinearRules { get; set; }
            public int EliminationRules { get; set; }
            public int MaxDepth { get; set; }
            public int TotalNodes { get; set; }
            public int ClosedBranches { get; set; }
            public int OpenBranches { get; set; }
            public int DumpsCount { get; set; }
            public double TotalDumpMb { get; set; }
            public bool WasEarlyStopped { get; set; }
            public string Log { get; set; } = "";
            public List<TableauFormula> Derivations { get; set; } = new();
            public SolverResult(TableauNode root) { Root = root; }
        }

        private class BranchJob
        {
            public TableauNode Node { get; set; }
            public List<TableauFormula> LocalFormulas { get; set; } 
            public Queue<TableauFormula> Agenda { get; set; }
            public HashSet<AtomoConector> PathAtoms { get; set; } 
            public HashSet<int> PathAtomIds { get; set; } 
            public int Depth { get; set; }

            public BranchJob(TableauNode node, List<TableauFormula> local, Queue<TableauFormula> agenda, HashSet<AtomoConector> pathAtoms, int depth)
            {
                Node = node; LocalFormulas = local; Agenda = agenda; PathAtoms = pathAtoms; Depth = depth;
                PathAtomIds = new HashSet<int>(pathAtoms.Select(x => x.Id));
            }
        }

        public async Task<SolverResult> SolveAsync(List<AtomoConector> initialFormulas, bool stopOnSat = false, CancellationToken externalCt = default)
        {
            Logger.Info($"Iniciando SolveAsync com {initialFormulas.Count} fórmulas iniciais. StopOnSat={stopOnSat}");
            _formulaCounter = 1; _bifurcations = 0; _maxReachedDepth = 0; _totalNodes = 1;
            _linearApplied = 0; _eliminationApplied = 0; _dumpsCreated = 0; _totalDumpBytes = 0;
            _allDerivedFormulas = new ConcurrentBag<TableauFormula>();
            _earlyStopped = false;
            _stopwatch.Restart(); _throttle.Restart();
            
            TableauNode root = new TableauNode();
            var rootAgenda = new Queue<TableauFormula>();
            var rootLocal = new List<TableauFormula>();
            var rootPathAtoms = new HashSet<AtomoConector>();

            foreach (var f in initialFormulas) {
                var tf = new TableauFormula(Interlocked.Increment(ref _formulaCounter)-1, f, "Premissa");
                root.Formulas.Add(tf); rootLocal.Add(tf); rootAgenda.Enqueue(tf); _allDerivedFormulas.Add(tf);
                rootPathAtoms.Add(f);
            }

            var jobQueue = new ConcurrentQueue<BranchJob>();
            jobQueue.Enqueue(new BranchJob(root, rootLocal, rootAgenda, rootPathAtoms, 0));
            
            int pendingWork = 1; 
            var completionTcs = new TaskCompletionSource<bool>();
            using var internalCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
            
            int workerCount = Math.Clamp(Environment.ProcessorCount, 1, 32); 
            var workers = new Task[workerCount];

            for (int i = 0; i < workerCount; i++)
            {
                var token = internalCts.Token;
                workers[i] = Task.Run(() => {
                    while (!token.IsCancellationRequested) {
                        if (jobQueue.TryDequeue(out var job)) {
                            try {
                                ProcessJob(job, jobQueue, ref pendingWork, stopOnSat, internalCts, token);
                            } catch (Exception ex) {
                                if (!(ex is OperationCanceledException)) Logger.Error("Erro no Worker", ex);
                            } finally {
                                if (Interlocked.Decrement(ref pendingWork) == 0) completionTcs.TrySetResult(true);
                            }
                        } else {
                            if (Volatile.Read(ref pendingWork) == 0) break;
                            Thread.Sleep(1);
                        }
                    }
                }, token);
            }

            try { await completionTcs.Task; } catch (TaskCanceledException) {}
            
            internalCts.Cancel(); 
            try { await Task.WhenAll(workers); } catch (OperationCanceledException) { }
            
            _stopwatch.Stop();
            Logger.Flush();

            int finalFormulaCount = RenumberTree(root);
            
            var result = new SolverResult(root) {
                TimeSpentMs = _stopwatch.ElapsedMilliseconds,
                PeakMemoryMb = Process.GetCurrentProcess().PeakWorkingSet64 / 1024.0 / 1024.0,
                TotalFormulas = finalFormulaCount,
                TotalBifurcations = _bifurcations,
                LinearRules = _linearApplied,
                EliminationRules = _eliminationApplied,
                MaxDepth = _maxReachedDepth,
                TotalNodes = _totalNodes,
                DumpsCount = _dumpsCreated,
                TotalDumpMb = _totalDumpBytes / 1024.0 / 1024.0,
                WasEarlyStopped = _earlyStopped,
                Derivations = _allDerivedFormulas.OrderBy(x => x.Number).ToList()
            };

            AnalyzeTree(root, result);
            result.Log = GenerateLog(result);
            
            Logger.Info($"Prova finalizada em {result.TimeSpentMs}ms. Ramos: {result.OpenBranches} abertos, {result.ClosedBranches} fechados.");
            // Logger.Info("\n" + result.Log);
            
            return result;
        }

        private int RenumberTree(TableauNode root)
        {
            var oldToNew = new Dictionary<int, int>();
            int nextNumber = 1;

            var stack = new Stack<TableauNode>();
            stack.Push(root);
            var visitedNodes = new List<TableauNode>();

            while (stack.Count > 0)
            {
                var node = stack.Pop();
                if (node == null) continue;
                visitedNodes.Add(node);

                if (node.Formulas != null)
                {
                    foreach (var f in node.Formulas)
                    {
                        if (f == null) continue;
                        oldToNew[f.Number] = nextNumber;
                        f.Number = nextNumber++;
                    }
                }

                if (node.RightChild != null) stack.Push(node.RightChild);
                if (node.LeftChild != null) stack.Push(node.LeftChild);
            }

            foreach (var node in visitedNodes)
            {
                if (node.Formulas != null)
                {
                    foreach (var f in node.Formulas)
                    {
                        if (f == null || f.UsedFormulas == null) continue;
                        for (int i = 0; i < f.UsedFormulas.Count; i++)
                        {
                            if (oldToNew.TryGetValue(f.UsedFormulas[i], out int newNum))
                                f.UsedFormulas[i] = newNum;
                        }
                    }
                }

                if (node.SourceFormulaNumbers != null)
                {
                    for (int i = 0; i < node.SourceFormulaNumbers.Count; i++)
                    {
                        if (oldToNew.TryGetValue(node.SourceFormulaNumbers[i], out int newNum))
                            node.SourceFormulaNumbers[i] = newNum;
                    }
                }

                if (node.ClosedBy != null)
                {
                    for (int i = 0; i < node.ClosedBy.Count; i++)
                    {
                        if (oldToNew.TryGetValue(node.ClosedBy[i], out int newNum))
                            node.ClosedBy[i] = newNum;
                    }
                }
            }

            return nextNumber - 1;
        }

        private IEnumerable<AtomoConector> ExtractAtoms(AtomoConector f)
        {
            if (f.IsAtomo) {
                yield return FormulaFactory.GetAtomo(f.AtomoProp!.Nome, 0);
            } else if (f.IsConector) {
                foreach (var a in ExtractAtoms(f.ConectorProp!.Esquerda)) yield return a;
                foreach (var a in ExtractAtoms(f.ConectorProp!.Direita)) yield return a;
            }
        }

        private void ProcessJob(BranchJob job, ConcurrentQueue<BranchJob> queue, ref int pendingWork, bool stopOnSat, CancellationTokenSource cts, CancellationToken token)
        {
            if (job.Depth > _maxReachedDepth) { lock(this) { if (job.Depth > _maxReachedDepth) _maxReachedDepth = job.Depth; } }
            if (job.Depth > 1000) { Logger.Warning($"[DEP] Ramo atingiu nível 1000. Parando derivação neste ramo."); return; }

            var pathList = GetAllFormulasInPath(job.Node, job.LocalFormulas).ToList();

            while (job.Agenda.Count > 0)
            {
                if (token.IsCancellationRequested) return;
                var current = job.Agenda.Dequeue();

                int negId = FormulaFactory.Negate(current.Formula).Id;
                bool hasConflict = job.PathAtoms.Contains(FormulaFactory.Negate(current.Formula));

                if (hasConflict) {
                    job.Node.IsClosed = true;
                    ExistsInPath(job.Node, FormulaFactory.Negate(current.Formula), job.LocalFormulas, out int conflictId);
                    job.Node.ClosedBy = new List<int> { current.Number, conflictId };
                    Logger.Info($"[CONTRADIÇÃO] #{current.Number} ({current.Formula}) conflita com #{conflictId}. Ramo {job.Depth} FECHADO.");
                    return;
                }

                var linear = GetLinear(current.Formula);
                foreach (var der in linear) {
                    if (!job.PathAtoms.Contains(der)) {
                        Interlocked.Increment(ref _linearApplied);
                        AddFormulaToJob(job, der, "Linear", new List<int> { current.Number }, pathList);
                        if (job.Node.IsClosed) return;
                    }
                }

                for (int i = 0; i < pathList.Count; i++)
                {
                    var existing = pathList[i];
                    var der = GetBinary(current.Formula, existing.Formula) ?? GetBinary(existing.Formula, current.Formula);
                    if (der != null && !job.PathAtoms.Contains(der)) {
                        Interlocked.Increment(ref _eliminationApplied);
                        AddFormulaToJob(job, der, "Eliminação", new List<int> { current.Number, existing.Number }, pathList);
                        if (job.Node.IsClosed) return;
                    }
                }
            }

            if (!job.Node.IsClosed)
            {
                AtomoConector? atom = null;
                int pbSourceId = -1;
                
                foreach (var f in pathList) {
                    if (f.Formula.IsConector) {
                        var atomsInFormula = ExtractAtoms(f.Formula);
                        foreach (var a in atomsInFormula) {
                            if (!job.PathAtoms.Contains(a) && !job.PathAtoms.Contains(FormulaFactory.Negate(a))) {
                                atom = a;
                                pbSourceId = f.Number;
                                break;
                            }
                        }
                    }
                    if (atom != null) break;
                }

                if (atom != null) {
                    Logger.Info($"[PB] Bifurcando no átomo {atom} (ID origem: {pbSourceId}) no nível {job.Depth}");
                    Interlocked.Increment(ref _bifurcations);
                    Interlocked.Add(ref _totalNodes, 2);

                    if (_throttle.ElapsedMilliseconds > 250) {
                        lock(_throttle) {
                            if (_throttle.ElapsedMilliseconds > 250) {
                                _throttle.Restart(); OnProgress?.Invoke(_bifurcations);
                            }
                        }
                    }

                    job.Node.LeftChild = new TableauNode(job.Node) { RuleApplied = "PB", SourceFormulaNumbers = new List<int> { pbSourceId } };
                    job.Node.RightChild = new TableauNode(job.Node) { RuleApplied = "PB", SourceFormulaNumbers = new List<int> { pbSourceId } };
                    
                    Interlocked.Add(ref pendingWork, 2); 

                    var lTf = new TableauFormula(Interlocked.Increment(ref _formulaCounter)-1, atom, "PB", new List<int> { pbSourceId });
                    job.Node.LeftChild.Formulas.Add(lTf); _allDerivedFormulas.Add(lTf);
                    var leftPath = new HashSet<AtomoConector>(job.PathAtoms) { atom };
                    queue.Enqueue(new BranchJob(job.Node.LeftChild, new List<TableauFormula> { lTf }, new Queue<TableauFormula>(new[] { lTf }), leftPath, job.Depth + 1));

                    var neg = FormulaFactory.Negate(atom);
                    var rTf = new TableauFormula(Interlocked.Increment(ref _formulaCounter)-1, neg, "PB", new List<int> { pbSourceId });
                    job.Node.RightChild.Formulas.Add(rTf); _allDerivedFormulas.Add(rTf);
                    var rightPath = new HashSet<AtomoConector>(job.PathAtoms) { neg };
                    queue.Enqueue(new BranchJob(job.Node.RightChild, new List<TableauFormula> { rTf }, new Queue<TableauFormula>(new[] { rTf }), rightPath, job.Depth + 1));
                }
                else
                {
                    if (stopOnSat)
                    {
                        Logger.Info($"[SAT] Ramo SATURADO e ABERTO encontrado no nível {job.Depth}. Parando.");
                        _earlyStopped = true;
                        Volatile.Write(ref pendingWork, 1); 
                        cts.Cancel(); 
                    }
                }
            }
        }

        private bool ExistsInPath(TableauNode node, AtomoConector f, List<TableauFormula> local, out int formulaId)
        {
            formulaId = -1;
            foreach(var tf in local) if (tf.Formula == f) { formulaId = tf.Number; return true; }
            var cur = node.Parent;
            while (cur != null) {
                foreach(var tf in cur.Formulas) if (tf.Formula == f) { formulaId = tf.Number; return true; }
                cur = cur.Parent;
            }
            return false;
        }

        private IEnumerable<TableauFormula> GetAllFormulasInPath(TableauNode node, List<TableauFormula> local)
        {
            foreach(var f in local) yield return f;
            var cur = node.Parent;
            while (cur != null) {
                foreach(var tf in cur.Formulas) yield return tf;
                cur = cur.Parent;
            }
        }

        private void AddFormulaToJob(BranchJob job, AtomoConector f, string rule, List<int> sources, List<TableauFormula> pathList)
        {
            var tf = new TableauFormula(Interlocked.Increment(ref _formulaCounter)-1, f, rule, sources);
            job.Node.Formulas.Add(tf); job.LocalFormulas.Add(tf); job.Agenda.Enqueue(tf); _allDerivedFormulas.Add(tf);
            job.PathAtoms.Add(f);
            job.PathAtomIds.Add(f.Id);
            pathList.Add(tf);

            int negId = FormulaFactory.Negate(f).Id;
            bool hasConflict = job.PathAtoms.Contains(FormulaFactory.Negate(f));

            if (hasConflict) {
                job.Node.IsClosed = true;
                ExistsInPath(job.Node, FormulaFactory.Negate(f), job.LocalFormulas, out int conflictId);
                job.Node.ClosedBy = new List<int> { tf.Number, conflictId };
                Logger.Info($"[CONTRADIÇÃO] #{tf.Number} ({f}) conflita com #{conflictId}. Ramo {job.Depth} FECHADO.");
            }
        }

        private List<AtomoConector> GetLinear(AtomoConector f)
        {
            var res = new List<AtomoConector>();
            if (!f.IsNegado && f.IsConector) {
                if (f.ConectorProp!.Simbolo == ESimbolo.E) { res.Add(f.ConectorProp.Esquerda); res.Add(f.ConectorProp.Direita); }
            } else if (f.IsNegado && f.IsConector) {
                var c = f.ConectorProp!;
                if (c.Simbolo == ESimbolo.OU) { res.Add(FormulaFactory.Negate(c.Esquerda)); res.Add(FormulaFactory.Negate(c.Direita)); }
                if (c.Simbolo == ESimbolo.IMPLICA) { res.Add(c.Esquerda); res.Add(FormulaFactory.Negate(c.Direita)); }
            }
            return res;
        }

        private AtomoConector? GetBinary(AtomoConector f1, AtomoConector f2)
        {
            if (f1.IsConector && !f1.IsNegado) {
                var c = f1.ConectorProp!;
                if (c.Simbolo == ESimbolo.OU) {
                    if (f2 == FormulaFactory.Negate(c.Esquerda)) return c.Direita;
                    if (f2 == FormulaFactory.Negate(c.Direita)) return c.Esquerda;
                } else if (c.Simbolo == ESimbolo.IMPLICA) {
                    if (f2 == c.Esquerda) return c.Direita;
                    if (f2 == FormulaFactory.Negate(c.Direita)) return FormulaFactory.Negate(c.Esquerda);
                } else if (c.Simbolo == ESimbolo.BIIMPLICA) {
                    if (f2 == c.Esquerda) return c.Direita;
                    if (f2 == c.Direita) return c.Esquerda;
                    if (f2 == FormulaFactory.Negate(c.Esquerda)) return FormulaFactory.Negate(c.Direita);
                    if (f2 == FormulaFactory.Negate(c.Direita)) return FormulaFactory.Negate(c.Esquerda);
                }
            } else if (f1.IsConector && f1.IsNegado) {
                var c = f1.ConectorProp!;
                if (c.Simbolo == ESimbolo.E) {
                    if (f2 == c.Esquerda) return FormulaFactory.Negate(c.Direita);
                    if (f2 == c.Direita) return FormulaFactory.Negate(c.Esquerda);
                } else if (c.Simbolo == ESimbolo.BIIMPLICA) {
                    if (f2 == c.Esquerda) return FormulaFactory.Negate(c.Direita);
                    if (f2 == FormulaFactory.Negate(c.Direita)) return c.Esquerda;
                    if (f2 == FormulaFactory.Negate(c.Esquerda)) return c.Direita;
                    if (f2 == c.Direita) return FormulaFactory.Negate(c.Esquerda);
                }
            }
            return null;
        }

        private void AnalyzeTree(TableauNode node, SolverResult res)
        {
            int o = 0, c = 0;
            var s = new Stack<TableauNode>(); s.Push(node);
            while (s.Count > 0) {
                var n = s.Pop();
                if (n.IsClosed) { c++; continue; }
                if (n.LeftChild == null && n.RightChild == null) { o++; }
                else { 
                    if (n.RightChild != null) s.Push(n.RightChild); 
                    if (n.LeftChild != null) s.Push(n.LeftChild); 
                }
            }
            res.OpenBranches = o; res.ClosedBranches = c;
        }

        private string GenerateLog(SolverResult res)
        {
            double formulasPerSec = res.TimeSpentMs > 0 ? (res.TotalFormulas / (res.TimeSpentMs / 1000.0)) : res.TotalFormulas;
            var sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("                 SOLVER GEMINI - RELATÓRIO TÉCNICO                   ");
            sb.AppendLine("======================================================================");
            if (res.WasEarlyStopped) sb.AppendLine("[MODO]         PARADA ANTECIPADA (SAT Encontrado)");
            sb.AppendLine($"[TEMPO]        Duração: {res.TimeSpentMs} ms ({formulasPerSec:F0} formulas/s)");
            sb.AppendLine($"[MEMÓRIA]      Pico de RAM: {res.PeakMemoryMb:F2} MB");
            sb.AppendLine($"[ESTADO]       Resultado: {(res.OpenBranches > 0 ? "CONSISTENTE" : "INCONSISTENTE")}");
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("ESTATÍSTICAS DA ÁRVORE:");
            sb.AppendLine($"├─ Nós Totais:       {res.TotalNodes} | Altura Máxima: {res.MaxDepth}");
            sb.AppendLine($"├─ Bifurcações (PB): {res.TotalBifurcations}");
            sb.AppendLine($"└─ Ramos:            {res.OpenBranches} abertos, {res.ClosedBranches} fechados");
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("REGRAS APLICADAS:");
            sb.AppendLine($"├─ Total de Fórmulas:    {res.TotalFormulas}");
            sb.AppendLine($"├─ Regras Lineares:      {res.LinearRules}");
            sb.AppendLine($"└─ Regras de Eliminação: {res.EliminationRules}");
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("PASSOS DA PROVA (DERIVAÇÕES):");
            int limit = 5000;
            var derivations = res.Derivations;
            for(int i = 0; i < Math.Min(derivations.Count, limit); i++)
            {
                var d = derivations[i];
                string sources = d.UsedFormulas.Count > 0 ? $" [{d.RuleApplied}: {string.Join(", ", d.UsedFormulas)}]" : $" [{d.RuleApplied}]";
                sb.AppendLine($"{d.Number.ToString().PadLeft(4)}: {d.Formula.ToString().PadRight(35)} {sources}");
            }
            sb.AppendLine("======================================================================");
            return sb.ToString();
        }
    }
}
