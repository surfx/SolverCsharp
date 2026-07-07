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

        private Stopwatch _stopwatch = new();
        private Stopwatch _throttle = new();
        private ConcurrentBag<TableauFormula> _allDerivedFormulas = new();
        private ConcurrentDictionary<(AtomoConector formula, string rule, string parents), TableauFormula> _formulaCache = new();
        private bool _earlyStopped = false;

        public event System.Action<int>? OnProgress;

        public TableauSolver()
        {
            Logger.Info("TableauSolver: Instanciado.");
        }

        private TableauFormula GetOrAddFormula(AtomoConector formula, string rule, List<int>? parents = null)
        {
            var parentsKey = parents == null || parents.Count == 0 
                ? "" 
                : string.Join(",", parents.OrderBy(x => x));
            
            var key = (formula, rule, parentsKey);
            
            return _formulaCache.GetOrAdd(key, k => {
                var tf = new TableauFormula(Interlocked.Increment(ref _formulaCounter), k.formula, k.rule, parents);
                _allDerivedFormulas.Add(tf);
                return tf;
            });
        }
        
        // ... (rest of the class)
        
        public class SolverResult
        {
            public TableauNode? Root { get; set; }
            public string Family { get; set; } = "N/D";
            public long TimeSpentMs { get; set; }
            public double PeakMemoryMb { get; set; }
            public double TotalMemoryMb { get; set; }
            public int TotalFormulas { get; set; }
            public int TotalBifurcations { get; set; }
            public int LinearRules { get; set; }
            public int EliminationRules { get; set; }
            public int MaxDepth { get; set; }
            public int TotalNodes { get; set; }
            public int ClosedBranches { get; set; }
            public int OpenBranches { get; set; }
            public bool WasEarlyStopped { get; set; }
            public string Log { get; set; } = "";
            public List<TableauFormula> Derivations { get; set; } = new();

            public string GenerateReport()
            {
                var sb = new StringBuilder();
                sb.AppendLine("======================================================================");
                sb.AppendLine("                 SOLVER GEMINI - RELATÓRIO TÉCNICO                   ");
                sb.AppendLine("======================================================================");
                sb.AppendLine($"[FAMÍLIA]      {Family}");
                sb.AppendLine($"[TEMPO]        Duração: {TimeSpentMs}ms ({TimeSpentMs} ms)");
                
                double vel = TimeSpentMs > 0 ? (TotalFormulas / (double)TimeSpentMs) * 1000 : TotalFormulas;
                sb.AppendLine($"               Velocidade: {vel:F0} formulas/s");
                
                sb.AppendLine($"[MEMÓRIA]      Uso Total:   {TotalMemoryMb:F2} MB");
                sb.AppendLine($"               Pico de RAM: {PeakMemoryMb:F2} MB");
                
                sb.AppendLine($"[CPU]          Processadores: {Environment.ProcessorCount}");
                sb.AppendLine($"               Tempo de CPU:  {Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds:F2}s");
                
                var gpu = GpuAcceleration.GetGpuMetrics();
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
                sb.AppendLine($"└─ Ramos:            {OpenBranches} abertos, {ClosedBranches} fechados");
                sb.AppendLine("----------------------------------------------------------------------");
                sb.AppendLine("REGRAS APLICADAS:");
                sb.AppendLine($"├─ Total de Fórmulas:    {TotalFormulas}");
                int totalRegras = LinearRules + EliminationRules + TotalBifurcations;
                sb.AppendLine($"├─ Total de Regras:      {totalRegras}");
                sb.AppendLine($"├─ Regras Unárias (Lin): {LinearRules}");
                sb.AppendLine($"├─ Regras Binárias (Eli): {EliminationRules}");
                sb.AppendLine($"└─ Regras de PB:         {TotalBifurcations}");
                sb.AppendLine("----------------------------------------------------------------------");
                sb.AppendLine("PASSOS DA PROVA (DERIVAÇÕES):");

                // Se houver muitas derivações, limitamos para evitar OOM no StringBuilder
                int limit = 50000;
                var derivationsToShow = Derivations.Take(limit).ToList();
                
                foreach (var f in derivationsToShow) {
                    string strForm = f.Formula?.ToString() ?? "???";
                    string baseInfo = $"{f.Number}: {strForm}".PadRight(43);
                    
                    string ruleText = f.RuleApplied ?? "Premissa";
                    if (f.UsedFormulas != null && f.UsedFormulas.Count > 0) {
                        ruleText += $": {string.Join(", ", f.UsedFormulas)}";
                    }
                    
                    sb.AppendLine($"   {baseInfo}[{ruleText}]");
                }

                if (Derivations.Count > limit)
                {
                    sb.AppendLine($"... ({Derivations.Count - limit} derivações omitidas para poupar memória)");
                }

                sb.AppendLine("======================================================================");
                return sb.ToString();
            }
        }

        private class BranchJob
        {
            public TableauNode Node { get; set; }
            public List<TableauFormula> LocalFormulas { get; set; } 
            public Queue<TableauFormula> Agenda { get; set; }
            public HashSet<AtomoConector> PathAtoms { get; set; } 
            public int Depth { get; set; }

            public BranchJob(TableauNode node, List<TableauFormula> local, Queue<TableauFormula> agenda, HashSet<AtomoConector> pathAtoms, int depth)
            {
                Node = node; LocalFormulas = local; Agenda = agenda; PathAtoms = pathAtoms; Depth = depth;
            }
        }

        private ConcurrentQueue<BranchJob> _gpuBatchQueue = new();

        public async Task<SolverResult> SolveAsync(List<AtomoConector> initialFormulas, bool stopOnSat = false, CancellationToken externalCt = default, string family = "N/D")
        {
            Logger.Info($"Solver: SolveAsync iniciado. Formulas={initialFormulas.Count}, StopOnSat={stopOnSat}");
            
            _formulaCounter = 1; _bifurcations = 0; _maxReachedDepth = 0; _totalNodes = 1;
            _linearApplied = 0; _eliminationApplied = 0;
            _allDerivedFormulas = new ConcurrentBag<TableauFormula>();
            _formulaCache = new ConcurrentDictionary<(AtomoConector formula, string rule, string parents), TableauFormula>();
            _earlyStopped = false;
            _gpuBatchQueue.Clear();
            _stopwatch.Restart(); _throttle.Restart();
            
            TableauNode root = new TableauNode();
            var rootAgenda = new Queue<TableauFormula>();
            var rootLocal = new List<TableauFormula>();
            var rootPathAtoms = new HashSet<AtomoConector>();

            foreach (var f in initialFormulas) {
                var tf = GetOrAddFormula(f, "Premissa");
                root.Formulas.Add(tf); rootLocal.Add(tf); rootAgenda.Enqueue(tf);
                rootPathAtoms.Add(f);
            }

            var jobStack = new ConcurrentStack<BranchJob>();
            jobStack.Push(new BranchJob(root, rootLocal, rootAgenda, rootPathAtoms, 0));
            
            int pendingWork = 1; 
            var completionTcs = new TaskCompletionSource<bool>();
            using var internalCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
            
            int workerCount = Math.Clamp(Environment.ProcessorCount, 1, 32); 
            var workers = new Task[workerCount + 1];

            // GPU Watchdog Thread
            workers[workerCount] = Task.Run(() => {
                var token = internalCts.Token;
                var batchList = new List<BranchJob>();
                while (!token.IsCancellationRequested && Volatile.Read(ref pendingWork) > 0)
                {
                    while (_gpuBatchQueue.TryDequeue(out var j)) batchList.Add(j);
                    
                    if (batchList.Count >= 64 || (batchList.Count > 0 && Volatile.Read(ref pendingWork) < 100))
                    {
                        var paths = new int[batchList.Count][];
                        for (int i = 0; i < batchList.Count; i++) {
                            // Convert path to ints (ID and -ID for negated)
                            paths[i] = batchList[i].PathAtoms.Select(a => a.IsNegado ? -a.Id : a.Id).ToArray();
                        }
                        
                        var results = GpuAcceleration.BatchCheckConflicts(paths);
                        for (int i = 0; i < results.Length; i++) {
                            if (results[i] == 1) {
                                batchList[i].Node.IsClosed = true;
                                // In GPU mode, we don't have the exact negated formula references right away, we just close the node.
                                batchList[i].Node.RuleApplied += " [GPU Closed]";
                            }
                        }
                        batchList.Clear();
                    }
                    else
                    {
                        if (Volatile.Read(ref pendingWork) > 0) Thread.Sleep(2); // Wait for batch to fill
                    }
                }
            });

            for (int i = 0; i < workerCount; i++)
            {
                workers[i] = Task.Run(() => {
                    var token = internalCts.Token;
                    while (!token.IsCancellationRequested) {
                        if (jobStack.TryPop(out var job)) {
                            try {
                                ProcessJob(job, jobStack, ref pendingWork, stopOnSat, internalCts, token);
                            } catch (Exception ex) {
                                if (!(ex is OperationCanceledException)) Logger.Error("Solver: Erro no Worker", ex);
                            } finally {
                                if (Interlocked.Decrement(ref pendingWork) == 0) completionTcs.TrySetResult(true);
                            }
                        } else {
                            if (Volatile.Read(ref pendingWork) == 0) break;
                            Thread.Sleep(1);
                        }
                    }
                });
            }

            try { await completionTcs.Task.WaitAsync(externalCt); } catch (OperationCanceledException) { Logger.Info("Solver: Operação cancelada externamente."); internalCts.Cancel(); } catch {}
            
            internalCts.Cancel(); 
            _stopwatch.Stop();

            int open = 0, closed = 0;
            AnalyzeTree(root, ref open, ref closed);

            var derivations = _allDerivedFormulas.OrderBy(x => x.Number).ToList();

            var result = new SolverResult {
                Root = root,
                Family = family,
                TimeSpentMs = _stopwatch.ElapsedMilliseconds,
                PeakMemoryMb = Process.GetCurrentProcess().PeakWorkingSet64 / 1024.0 / 1024.0,
                TotalMemoryMb = Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0,
                TotalFormulas = derivations.Count,
                TotalBifurcations = _bifurcations,
                LinearRules = _linearApplied,
                EliminationRules = _eliminationApplied,
                MaxDepth = _maxReachedDepth,
                TotalNodes = _totalNodes,
                OpenBranches = open,
                ClosedBranches = closed,
                WasEarlyStopped = _earlyStopped,
                Derivations = derivations,
                Log = $"Resultado: {(open > 0 ? "CONSISTENTE" : "INCONSISTENTE")} | Ramos: {open}A/{closed}F | Tempo: {_stopwatch.ElapsedMilliseconds}ms"
            };

            Logger.Info("Solver: SolveAsync concluído e resultado montado.");
            return result;
        }

        private void ProcessJob(BranchJob job, ConcurrentStack<BranchJob> stack, ref int pendingWork, bool stopOnSat, CancellationTokenSource cts, CancellationToken token)
        {
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            
            if (job.Depth > _maxReachedDepth) { lock(this) { if (job.Depth > _maxReachedDepth) _maxReachedDepth = job.Depth; } }
            if (job.Depth > 1500) return;

            var pathList = GetAllFormulasInPath(job.Node, job.LocalFormulas).ToList();

            while (job.Agenda.Count > 0)
            {
                if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                var current = job.Agenda.Dequeue();

                var negAtom = FormulaFactory.Negate(current.Formula);
                if (job.PathAtoms.Contains(negAtom)) {
                    var negFormula = pathList.FirstOrDefault(x => x.Formula == negAtom);
                    job.Node.IsClosed = true;
                    if (negFormula != null) job.Node.ClosedBy = new List<int> { current.Number, negFormula.Number };
                    return;
                }

                var linear = GetLinear(current.Formula);
                foreach (var der in linear) {
                    if (!job.PathAtoms.Contains(der)) {
                        Interlocked.Increment(ref _linearApplied);
                        var tf = GetOrAddFormula(der, "Linear", new List<int> { current.Number });
                        job.Node.Formulas.Add(tf); job.LocalFormulas.Add(tf); job.Agenda.Enqueue(tf);
                        job.PathAtoms.Add(der);
                        pathList.Add(tf);
                        
                        var derNegAtom = FormulaFactory.Negate(der);
                        if (job.PathAtoms.Contains(derNegAtom)) {
                            var negFormula2 = pathList.FirstOrDefault(x => x.Formula == derNegAtom);
                            job.Node.IsClosed = true; 
                            if (negFormula2 != null) job.Node.ClosedBy = new List<int> { tf.Number, negFormula2.Number };
                            return; 
                        }
                    }
                }

                for (int i = 0; i < pathList.Count; i++) {
                    var der = GetBinary(current.Formula, pathList[i].Formula) ?? GetBinary(pathList[i].Formula, current.Formula);
                    if (der != null && !job.PathAtoms.Contains(der)) {
                        Interlocked.Increment(ref _eliminationApplied);
                        var tf = GetOrAddFormula(der, "Eliminação", new List<int> { current.Number, pathList[i].Number });
                        job.Node.Formulas.Add(tf); job.LocalFormulas.Add(tf); job.Agenda.Enqueue(tf);
                        job.PathAtoms.Add(der);
                        pathList.Add(tf);
                        
                        var derNegAtom2 = FormulaFactory.Negate(der);
                        if (job.PathAtoms.Contains(derNegAtom2)) { 
                            var negFormula3 = pathList.FirstOrDefault(x => x.Formula == derNegAtom2);
                            job.Node.IsClosed = true;
                            if (negFormula3 != null) job.Node.ClosedBy = new List<int> { tf.Number, negFormula3.Number };
                            return; 
                        }
                    }
                }
            }

            if (!job.Node.IsClosed)
            {
                // If branch is exceptionally deep, queue it for a parallel GPU contradiction scan
                if (GpuAcceleration.IsAvailable && job.Depth > 200 && job.PathAtoms.Count > 100) {
                    _gpuBatchQueue.Enqueue(job);
                }

                AtomoConector? atom = null;
                // Heurística simples: ordenar fórmulas por complexidade (número de átomos)
                // para encontrar átomos que "simplificam" a árvore mais rápido
                var candidateFormulas = pathList
                    .Where(f => f.Formula.IsConector)
                    .OrderBy(f => CountAtoms(f.Formula))
                    .ToList();

                foreach (var f in candidateFormulas) {
                    foreach (var a in ExtractAtoms(f.Formula)) {
                        if (!job.PathAtoms.Contains(a) && !job.PathAtoms.Contains(FormulaFactory.Negate(a))) { 
                            atom = a; break; 
                        }
                    }
                    if (atom != null) break;
                }

                if (atom != null) {
                    Interlocked.Increment(ref _bifurcations);
                    Interlocked.Add(ref _totalNodes, 2);

                    if (_throttle.ElapsedMilliseconds > 300) {
                        lock(_throttle) {
                            if (_throttle.ElapsedMilliseconds > 300) {
                                _throttle.Restart(); OnProgress?.Invoke(_bifurcations);
                            }
                        }
                    }

                    if (token.IsCancellationRequested) throw new OperationCanceledException(token);

                    job.Node.LeftChild = new TableauNode(job.Node) { RuleApplied = "PB" };
                    job.Node.RightChild = new TableauNode(job.Node) { RuleApplied = "PB" };
                    
                    var splitFormula = pathList.FirstOrDefault(x => ExtractAtoms(x.Formula).Contains(atom));
                    if (splitFormula != null) {
                        job.Node.LeftChild.SourceFormulaNumbers.Add(splitFormula.Number);
                        job.Node.RightChild.SourceFormulaNumbers.Add(splitFormula.Number);
                    }

                    Interlocked.Add(ref pendingWork, 2); 

                    var usedIds = splitFormula != null ? new List<int> { splitFormula.Number } : new List<int>();

                    var lTf = GetOrAddFormula(atom, "PB", usedIds);
                    job.Node.LeftChild.Formulas.Add(lTf);
                    var leftPath = new HashSet<AtomoConector>(job.PathAtoms) { atom };
                    stack.Push(new BranchJob(job.Node.LeftChild, new List<TableauFormula> { lTf }, new Queue<TableauFormula>(new[] { lTf }), leftPath, job.Depth + 1));

                    var neg = FormulaFactory.Negate(atom);
                    var rTf = GetOrAddFormula(neg, "PB", usedIds);
                    job.Node.RightChild.Formulas.Add(rTf);
                    var rightPath = new HashSet<AtomoConector>(job.PathAtoms) { neg };
                    stack.Push(new BranchJob(job.Node.RightChild, new List<TableauFormula> { rTf }, new Queue<TableauFormula>(new[] { rTf }), rightPath, job.Depth + 1));
                } else if (stopOnSat) {
                    _earlyStopped = true;
                    Volatile.Write(ref pendingWork, 1); 
                    cts.Cancel(); 
                }
            }
        }

        private int CountAtoms(AtomoConector f)
        {
            if (f.IsAtomo) return 1;
            if (f.IsConector) return CountAtoms(f.ConectorProp!.Esquerda) + CountAtoms(f.ConectorProp.Direita);
            return 0;
        }

        private IEnumerable<AtomoConector> ExtractAtoms(AtomoConector f)
        {
            if (f.IsAtomo) yield return FormulaFactory.GetAtomo(f.AtomoProp!.Nome, 0);
            else if (f.IsConector) {
                foreach (var a in ExtractAtoms(f.ConectorProp!.Esquerda)) yield return a;
                foreach (var a in ExtractAtoms(f.ConectorProp!.Direita)) yield return a;
            }
        }

        private IEnumerable<TableauFormula> GetAllFormulasInPath(TableauNode node, List<TableauFormula> local)
        {
            foreach(var f in local) yield return f;
            var cur = node.Parent;
            while (cur != null) { foreach(var tf in cur.Formulas) yield return tf; cur = cur.Parent; }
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

        private void AnalyzeTree(TableauNode node, ref int open, ref int closed)
        {
            var s = new Stack<TableauNode>(); s.Push(node);
            while (s.Count > 0) {
                var n = s.Pop();
                if (n.IsClosed) { closed++; continue; }
                if (n.LeftChild == null && n.RightChild == null) { open++; }
                else { 
                    if (n.RightChild != null) s.Push(n.RightChild); 
                    if (n.LeftChild != null) s.Push(n.LeftChild); 
                }
            }
        }
    }
}
