using SolverCsharp.code.models;
using SolverCsharp.code.parser;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System;

namespace SolverCsharp.code.logic
{
    public class TableauSolver
    {
        private int _formulaCounter = 0;
        private int _bifurcations = 0;
        private int _maxReachedDepth = 0;
        private int _totalNodes = 0;
        private int _linearApplied = 0;
        private int _eliminationApplied = 0;
        private const int CheckpointVersion = 3;

        private Stopwatch _stopwatch = new();
        private Stopwatch _throttle = new();
        private ConcurrentDictionary<FormulaKey, TableauFormula> _formulaCache = new();
        private TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly SemaphoreSlim _signal = new(0);
        private volatile bool _earlyStopped = false;
        private Exception? _workerFailure;

        // Dicionário para rastrear todos os jobs ativos (na fila ou sendo processados)
        // Isso é crucial para o checkpoint não perder ramos em processamento.
        private ConcurrentDictionary<BranchJob, byte> _activeJobs = new();

        public event System.Action<int>? OnProgress;

        public TableauSolver()
        {
            Logger.Info("TableauSolver: Instanciado.");
        }

        // Chave sem alocação: os pais (no máximo 2) entram ordenados; 0 significa ausente (as fórmulas são numeradas a partir de 1)
        private readonly record struct FormulaKey(FormulaAssinada Assinada, string Rule, int Parent1, int Parent2);

        private TableauFormula GetOrAddFormula(FormulaAssinada assinada, string rule, List<int>? parents = null, int? number = null)
        {
            int p1 = 0, p2 = 0;
            if (parents != null && parents.Count > 0) {
                p1 = parents.Min();
                p2 = parents.Count > 1 ? parents.Max() : 0;
            }

            return _formulaCache.GetOrAdd(new FormulaKey(assinada, rule, p1, p2), k => {
                return new TableauFormula(number ?? Interlocked.Increment(ref _formulaCounter), assinada, rule, parents);
            });
        }

        private class BranchJob
        {
            public TableauNode Node { get; set; }
            public List<TableauFormula> LocalFormulas { get; set; } 
            public Queue<TableauFormula> Agenda { get; set; }
            // Todas as fórmulas assinadas do caminho (raiz até este ramo); permite achar a contradição e as premissas menores em O(1)
            public Dictionary<FormulaAssinada, TableauFormula> PathMap { get; set; } 
            public int Depth { get; set; }

            public BranchJob(TableauNode node, List<TableauFormula> local, Queue<TableauFormula> agenda, Dictionary<FormulaAssinada, TableauFormula> pathMap, int depth)
            {
                Node = node; LocalFormulas = local; Agenda = agenda; PathMap = pathMap; Depth = depth;
            }
        }

        private void PushJob(ConcurrentStack<BranchJob> stack, BranchJob job)
        {
            _activeJobs.TryAdd(job, 0);
            stack.Push(job);
            _signal.Release();
        }

        public async Task<SolverResult> SolveAsync(List<FormulaAssinada> initialFormulas, bool stopOnSat = false, CancellationToken externalCt = default, string family = "N/D", string? checkpointPath = null)
        {
            Logger.Info($"Solver: SolveAsync iniciado. Formulas={initialFormulas.Count}, StopOnSat={stopOnSat}");
            
            _formulaCounter = 0; _bifurcations = 0; _maxReachedDepth = 0; _totalNodes = 1;
            _linearApplied = 0; _eliminationApplied = 0;
            _formulaCache = new ConcurrentDictionary<FormulaKey, TableauFormula>();
            _activeJobs.Clear();
            _earlyStopped = false;
            _workerFailure = null;
            _completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            while (_signal.CurrentCount > 0) _signal.Wait(0);
            _stopwatch.Restart(); _throttle.Restart();
            
            TableauNode root = new TableauNode();
            var jobStack = new ConcurrentStack<BranchJob>();

            if (checkpointPath != null && File.Exists(checkpointPath) && LoadCheckpoint(checkpointPath, root, jobStack))
            {
                Logger.Info($"Solver: Checkpoint carregado. Ramos pendentes: {jobStack.Count}");
                foreach(var job in jobStack) _activeJobs.TryAdd(job, 0);
                _signal.Release(jobStack.Count);
            }
            else
            {
                var rootAgenda = new Queue<TableauFormula>();
                var rootLocal = new List<TableauFormula>();
                var rootPath = new Dictionary<FormulaAssinada, TableauFormula>();

                foreach (var f in initialFormulas) {
                    if (rootPath.ContainsKey(f)) continue;
                    var tf = GetOrAddFormula(f, "Premissa");
                    rootPath[f] = tf;
                    root.Formulas.Add(tf); rootLocal.Add(tf); rootAgenda.Enqueue(tf);
                }
                PushJob(jobStack, new BranchJob(root, rootLocal, rootAgenda, rootPath, 0));
            }

            int pendingWork = jobStack.Count; 
            using var internalCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
            
            int workerCount = Math.Clamp(Environment.ProcessorCount, 1, 32); 
            var workers = new Task[workerCount];

            // Timer para salvamento periódico de checkpoint
            var checkpointTimer = Task.Run(async () => {
                while (!internalCts.Token.IsCancellationRequested && Volatile.Read(ref pendingWork) > 0) {
                    try { await Task.Delay(120000, internalCts.Token); } catch (OperationCanceledException) { break; } // Checkpoint a cada 2 min
                    if (checkpointPath != null) SaveCheckpoint(checkpointPath);
                }
            });

            for (int i = 0; i < workerCount; i++)
            {
                // Os workers bloqueiam no semáforo (um permit por job empilhado) em vez de fazer polling com Sleep
                workers[i] = Task.Factory.StartNew(() => {
                    var token = internalCts.Token;
                    while (!token.IsCancellationRequested) {
                        try { _signal.Wait(token); } catch (OperationCanceledException) { break; }

                        if (!jobStack.TryPop(out var job)) {
                            if (Volatile.Read(ref pendingWork) <= 0) break;
                            continue;
                        }

                        try {
                            ProcessJob(job, jobStack, ref pendingWork, stopOnSat, internalCts, token);
                        } catch (OperationCanceledException) {
                            // Job interrompido permanece em _activeJobs e em pendingWork para entrar no checkpoint
                            break;
                        } catch (Exception ex) {
                            Logger.Error("Solver: Erro no Worker", ex);
                            // Um ramo perdido tornaria o veredito inválido: aborta a resolução inteira
                            _workerFailure = ex;
                            _completion.TrySetResult(true);
                            _signal.Release(workerCount);
                            break;
                        }
                        _activeJobs.TryRemove(job, out _);
                        if (Interlocked.Decrement(ref pendingWork) == 0) {
                            _completion.TrySetResult(true);
                            _signal.Release(workerCount);
                        }
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }

            try { await _completion.Task.WaitAsync(externalCt); } 
            catch (OperationCanceledException) { 
                Logger.Info("Solver: Operação pausada/cancelada. Salvando estado final..."); 
                if (checkpointPath != null) SaveCheckpoint(checkpointPath);
                internalCts.Cancel(); 
            } 
            catch (Exception ex) {
                Logger.Error("Solver: Erro inesperado no loop principal", ex);
            }
            
            internalCts.Cancel(); 
            await Task.WhenAll(workers.Append(checkpointTimer));
            if (_workerFailure != null) throw new InvalidOperationException("Falha em worker do solver; veredito inválido.", _workerFailure);
            _stopwatch.Stop();

            int open = 0, closed = 0;
            AnalyzeTree(root, ref open, ref closed);

            if (_completion.Task.IsCompleted && !externalCt.IsCancellationRequested && checkpointPath != null && File.Exists(checkpointPath))
            {
                File.Delete(checkpointPath);
            }

            var derivations = _formulaCache.Values.OrderBy(x => x.Number).ToList();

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
                InputFormulas = initialFormulas.Select(f => f.ToString()).ToList(),
                Log = $"Resultado: {(open > 0 ? "CONSISTENTE" : "INCONSISTENTE")} | Ramos: {open}A/{closed}F | Tempo: {_stopwatch.ElapsedMilliseconds}ms"
            };

            return result;
        }

        private void SaveCheckpoint(string path)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (dir != null && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                using var fs = new FileStream(path + ".tmp", FileMode.Create);
                using var bw = new BinaryWriter(fs);

                bw.Write(CheckpointVersion);
                bw.Write(_formulaCounter);
                bw.Write(_bifurcations);
                bw.Write(_maxReachedDepth);
                bw.Write(_totalNodes);
                bw.Write(_linearApplied);
                bw.Write(_eliminationApplied);

                // Pegar snapshot de todos os jobs ativos (pendentes + em processamento)
                // Sob o mesmo lock da expansão de PB, para nunca ver o pai sem os filhos (ou só um deles)
                List<BranchJob> activeJobs;
                lock (_activeJobs) activeJobs = _activeJobs.Keys.ToList();
                bw.Write(activeJobs.Count);
                
                foreach (var job in activeJobs)
                {
                    // BLOQUEAR O JOB para garantir que as listas não sejam alteradas durante a escrita
                    lock (job)
                    {
                        bw.Write(job.Node.GetPathFromRoot());
                        bw.Write(job.Depth);

                        // Ancestrais já expandidos (imutáveis): necessários para recompor o mapa do caminho ao retomar
                        var ancestors = new List<TableauNode>();
                        for (var anc = job.Node.Parent; anc != null; anc = anc.Parent) ancestors.Insert(0, anc);
                        bw.Write(ancestors.Count);
                        foreach (var anc in ancestors)
                        {
                            var formulas = anc.Formulas.ToList();
                            bw.Write(formulas.Count);
                            foreach (var af in formulas) WriteFormula(bw, af);
                        }

                        bw.Write(job.LocalFormulas.Count);
                        foreach (var lf in job.LocalFormulas) WriteFormula(bw, lf);

                        bw.Write(job.Agenda.Count);
                        foreach (var qf in job.Agenda) WriteFormula(bw, qf);
                    }
                }
                bw.Flush();
                fs.Close();
                if (File.Exists(path)) File.Delete(path);
                File.Move(path + ".tmp", path);
            }
            catch (Exception ex) { Logger.Error("Solver: Erro ao salvar checkpoint", ex); }
        }

        private static void WriteFormula(BinaryWriter bw, TableauFormula f)
        {
            bw.Write(f.Number);
            bw.Write(f.Sign);
            bw.Write(f.Formula.ToString());
            bw.Write(f.RuleApplied ?? "");
            bw.Write(f.UsedFormulas.Count);
            foreach (var u in f.UsedFormulas) bw.Write(u);
        }

        private bool LoadCheckpoint(string path, TableauNode root, ConcurrentStack<BranchJob> stack)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open);
                using var br = new BinaryReader(fs);

                if (br.ReadInt32() != CheckpointVersion) throw new InvalidDataException("Versão de checkpoint incompatível");

                _formulaCounter = br.ReadInt32();
                _bifurcations = br.ReadInt32();
                _maxReachedDepth = br.ReadInt32();
                _totalNodes = br.ReadInt32();
                _linearApplied = br.ReadInt32();
                _eliminationApplied = br.ReadInt32();

                int jobCount = br.ReadInt32();
                for (int i = 0; i < jobCount; i++)
                {
                    string nodePath = br.ReadString();
                    int depth = br.ReadInt32();
                    
                    var node = ReconstructNodeStructure(root, nodePath);

                    int ancCount = br.ReadInt32();
                    var ancestors = new List<TableauNode>();
                    for (var anc = node.Parent; anc != null; anc = anc.Parent) ancestors.Insert(0, anc);
                    if (ancestors.Count != ancCount) throw new InvalidDataException("Checkpoint inconsistente (ancestrais)");
                    foreach (var anc in ancestors)
                    {
                        int n = br.ReadInt32();
                        for (int j = 0; j < n; j++) {
                            var tf = ReadFormula(br);
                            if (!anc.Formulas.Any(f => f.Number == tf.Number)) anc.Formulas.Add(tf);
                        }
                    }

                    var local = new List<TableauFormula>();
                    int lfCount = br.ReadInt32();
                    for (int j = 0; j < lfCount; j++) {
                        var tf = ReadFormula(br);
                        local.Add(tf);
                        if (!node.Formulas.Any(f => f.Number == tf.Number)) node.Formulas.Add(tf);
                    }

                    var agenda = new Queue<TableauFormula>();
                    int afCount = br.ReadInt32();
                    for (int j = 0; j < afCount; j++) agenda.Enqueue(ReadFormula(br));

                    var pathMap = new Dictionary<FormulaAssinada, TableauFormula>();
                    foreach(var f in GetAllFormulasInPath(node, local)) pathMap.TryAdd(f.Assinada, f);

                    stack.Push(new BranchJob(node, local, agenda, pathMap, depth));
                }
                return !stack.IsEmpty;
            }
            catch (Exception ex) {
                Logger.Error("Solver: Erro ao carregar checkpoint; reiniciando a prova do zero", ex);
                stack.Clear();
                root.Formulas.Clear(); root.LeftChild = null; root.RightChild = null;
                _formulaCounter = 0; _bifurcations = 0; _maxReachedDepth = 0; _totalNodes = 1;
                _linearApplied = 0; _eliminationApplied = 0;
                _formulaCache = new ConcurrentDictionary<FormulaKey, TableauFormula>();
                return false;
            }
        }

        private TableauFormula ReadFormula(BinaryReader br)
        {
            int num = br.ReadInt32();
            bool sinal = br.ReadBoolean();
            string formStr = br.ReadString();
            string rule = br.ReadString();
            int usedCount = br.ReadInt32();
            var used = new List<int>();
            for (int k = 0; k < usedCount; k++) used.Add(br.ReadInt32());

            var formula = Parser.Parse(formStr) ?? throw new Exception("Falha ao reconstruir formula");
            return GetOrAddFormula(new FormulaAssinada(sinal, formula), rule, used, num);
        }

        private TableauNode ReconstructNodeStructure(TableauNode root, string path)
        {
            if (path == "root") return root;
            var parts = path.Split('/');
            var cur = root;
            foreach (var p in parts)
            {
                if (p == "L") {
                    if (cur.LeftChild == null) cur.LeftChild = new TableauNode(cur) { RuleApplied = "PB" };
                    cur = cur.LeftChild;
                } else if (p == "R") {
                    if (cur.RightChild == null) cur.RightChild = new TableauNode(cur) { RuleApplied = "PB" };
                    cur = cur.RightChild;
                }
            }
            return cur;
        }

        private void ProcessJob(BranchJob job, ConcurrentStack<BranchJob> stack, ref int pendingWork, bool stopOnSat, CancellationTokenSource cts, CancellationToken token)
        {
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            
            // LOCK DO JOB para evitar que o salvamento de checkpoint ocorra enquanto o worker modifica as listas
            lock (job)
            {
                UpdateMaxDepth(job.Depth);
                var path = job.PathMap;

                while (job.Agenda.Count > 0)
                {
                    if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                    var current = job.Agenda.Dequeue();

                    if (this.CloseIfContradiction(job, current)) return;

                    foreach (var der in TableauRules.GetLinear(current.Assinada)) {
                        if (path.ContainsKey(der)) continue;

                        Interlocked.Increment(ref _linearApplied);
                        var tf = this.AddDerived(job, der, "Linear", new List<int> { current.Number });
                        if (this.CloseIfContradiction(job, tf)) return;
                    }

                    foreach (var (der, other) in TableauRules.FindEliminations(current, path)) {
                        if (path.ContainsKey(der)) continue;

                        Interlocked.Increment(ref _eliminationApplied);
                        var tf = this.AddDerived(job, der, "Eliminação", new List<int> { current.Number, other });
                        if (this.CloseIfContradiction(job, tf)) return;
                    }
                }

                if (job.Node.IsClosed) return;

                var split = TableauRules.FindSplitTarget(path);
                if (split == null) {
                    if (!stopOnSat) return;
                    _earlyStopped = true;
                    _completion.TrySetResult(true);
                    cts.Cancel();
                    return;
                }

                var (target, source) = split.Value;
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

                var leftNode = new TableauNode(job.Node) { RuleApplied = "PB" };
                var rightNode = new TableauNode(job.Node) { RuleApplied = "PB" };
                leftNode.SourceFormulaNumbers.Add(source.Number);
                rightNode.SourceFormulaNumbers.Add(source.Number);

                Interlocked.Add(ref pendingWork, 2); 

                var usedIds = new List<int> { source.Number };

                var lTf = GetOrAddFormula(new FormulaAssinada(true, target), "PB", usedIds);
                leftNode.Formulas.Add(lTf);
                var leftPath = new Dictionary<FormulaAssinada, TableauFormula>(path) { [lTf.Assinada] = lTf };
                var rTf = GetOrAddFormula(new FormulaAssinada(false, target), "PB", usedIds);
                rightNode.Formulas.Add(rTf);
                // O pai sai do checkpoint, então o filho direito reaproveita o mapa dele sem cópia
                path[rTf.Assinada] = rTf;

                var leftJob = new BranchJob(leftNode, new List<TableauFormula> { lTf }, new Queue<TableauFormula>(new[] { lTf }), leftPath, job.Depth + 1);
                var rightJob = new BranchJob(rightNode, new List<TableauFormula> { rTf }, new Queue<TableauFormula>(new[] { rTf }), path, job.Depth + 1);

                // Troca atômica em relação ao snapshot do checkpoint: os dois filhos entram e o pai sai de uma vez
                lock (_activeJobs) {
                    job.Node.LeftChild = leftNode;
                    job.Node.RightChild = rightNode;
                    _activeJobs.TryAdd(leftJob, 0);
                    _activeJobs.TryAdd(rightJob, 0);
                    _activeJobs.TryRemove(job, out _);
                }
                stack.Push(leftJob);
                stack.Push(rightJob);
                _signal.Release(2);
            }
        }

        private void UpdateMaxDepth(int depth)
        {
            int cur;
            while (depth > (cur = Volatile.Read(ref _maxReachedDepth))) {
                if (Interlocked.CompareExchange(ref _maxReachedDepth, depth, cur) == cur) return;
            }
        }

        private IEnumerable<TableauFormula> GetAllFormulasInPath(TableauNode node, List<TableauFormula> local)
        {
            foreach(var f in local) yield return f;
            var cur = node.Parent;
            while (cur != null) { foreach(var tf in cur.Formulas) yield return tf; cur = cur.Parent; }
        }

        private bool CloseIfContradiction(BranchJob job, TableauFormula tf)
        {
            if (!job.PathMap.TryGetValue(tf.Assinada.Oposta, out var outra)) return false;

            job.Node.IsClosed = true;
            job.Node.ClosedBy = new List<int> { tf.Number, outra.Number };
            return true;
        }

        private TableauFormula AddDerived(BranchJob job, FormulaAssinada der, string rule, List<int> parents)
        {
            var tf = GetOrAddFormula(der, rule, parents);
            job.Node.Formulas.Add(tf); job.LocalFormulas.Add(tf); job.Agenda.Enqueue(tf);
            job.PathMap[der] = tf;
            return tf;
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
