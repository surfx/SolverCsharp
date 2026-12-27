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
        // Contadores em long: instâncias grandes (PHP 11/12) passam de int.MaxValue nós
        private long _bifurcations = 0;
        private int _maxReachedDepth = 0;
        private long _totalNodes = 0;
        private long _linearApplied = 0;
        private long _eliminationApplied = 0;
        private long _openBranches = 0;
        private long _closedBranches = 0;
        private bool _lowMemory = false;
        private const int CheckpointVersion = 4;
        private static readonly TimeSpan CheckpointInterval = TimeSpan.FromMinutes(1);
        // Acima desse uso de RAM (fração do total disponível) o modo normal salva o checkpoint e para, antes de o OOM-killer matar o processo
        private const double MemoryPressureLimit = 0.85;
        private volatile bool _memoryExhausted = false;

        private Stopwatch _stopwatch = new();
        private Stopwatch _throttle = new();
        private readonly object _progressLock = new();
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

            // Modo de pouca memória: sem deduplicação nem cache global; cada derivação é uma fórmula nova e some junto com o ramo
            if (_lowMemory) return new TableauFormula(number ?? NextFormulaNumber(), assinada, rule, parents);

            return _formulaCache.GetOrAdd(new FormulaKey(assinada, rule, p1, p2), k => {
                return new TableauFormula(number ?? NextFormulaNumber(), assinada, rule, parents);
            });
        }

        private int NextFormulaNumber()
        {
            int number = Interlocked.Increment(ref _formulaCounter);
            if (number <= 0) throw new OverflowException("Numeração de fórmulas excedeu int.MaxValue.");
            return number;
        }

        private class BranchJob
        {
            public TableauNode Node { get; set; }
            public List<TableauFormula> LocalFormulas { get; set; } 
            public Queue<TableauFormula> Agenda { get; set; }
            // Todas as fórmulas assinadas do caminho (raiz até este ramo); permite achar a contradição e as premissas menores em O(1)
            public Dictionary<FormulaAssinada, TableauFormula> PathMap { get; set; } 
            public int Depth { get; set; }
            // Marcado na expansão de PB; a poda zera os filhos do nó, então ele não serve para saber se o job gerou ramos
            public bool Split { get; set; }

            public BranchJob(TableauNode node, List<TableauFormula> local, Queue<TableauFormula> agenda, Dictionary<FormulaAssinada, TableauFormula> pathMap, int depth)
            {
                Node = node; LocalFormulas = local; Agenda = agenda; PathMap = pathMap; Depth = depth;
            }
        }

        // Remove o job e contabiliza a folha na mesma seção crítica do snapshot do checkpoint (nunca contado duas vezes ao retomar)
        private void FinishJob(BranchJob job)
        {
            bool leaf = !job.Split;
            lock (_activeJobs) {
                _activeJobs.TryRemove(job, out _);
                if (!leaf) return;
                if (job.Node.IsClosed) _closedBranches++; else _openBranches++;
            }
            if (_lowMemory) PruneLeaf(job.Node);
        }

        // Solta do pai a folha concluída e, em cascata, os pais que ficaram sem filhos vivos, para o GC liberar o ramo
        private static void PruneLeaf(TableauNode leaf)
        {
            var cur = leaf;
            while (cur.Parent != null) {
                var parent = cur.Parent;
                lock (parent) {
                    if (parent.LeftChild == cur) parent.LeftChild = null;
                    else if (parent.RightChild == cur) parent.RightChild = null;
                    if (parent.LeftChild != null || parent.RightChild != null) return;
                }
                cur = parent;
            }
        }

        private void PushJob(ConcurrentStack<BranchJob> stack, BranchJob job)
        {
            _activeJobs.TryAdd(job, 0);
            stack.Push(job);
            _signal.Release();
        }

        public async Task<SolverResult> SolveAsync(List<FormulaAssinada> initialFormulas, bool stopOnSat = false, CancellationToken externalCt = default, string family = "N/D", string? checkpointPath = null, bool lowMemory = false)
        {
            Logger.Info($"Solver: SolveAsync iniciado. Formulas={initialFormulas.Count}, StopOnSat={stopOnSat}, LowMemory={lowMemory}");

            _lowMemory = lowMemory;
            _formulaCounter = 0; _bifurcations = 0; _maxReachedDepth = 0; _totalNodes = 1;
            _linearApplied = 0; _eliminationApplied = 0; _openBranches = 0; _closedBranches = 0;
            _formulaCache = new ConcurrentDictionary<FormulaKey, TableauFormula>();
            _activeJobs.Clear();
            _earlyStopped = false;
            _memoryExhausted = false;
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

            // Timer para salvamento periódico de checkpoint e vigilância da pressão de memória (checagem a cada 1 s)
            var checkpointTimer = Task.Run(async () => {
                var sinceSave = Stopwatch.StartNew();
                while (!internalCts.Token.IsCancellationRequested && Volatile.Read(ref pendingWork) > 0) {
                    try { await Task.Delay(1000, internalCts.Token); } catch (OperationCanceledException) { break; }
                    // Sem checkpoint (ex.: interface gráfica) não há como retomar, então a vigilância não se aplica
                    if (!_lowMemory && checkpointPath != null && IsMemoryCritical()) {
                        // Os jobs interrompidos continuam em _activeJobs; o checkpoint final é gravado após a parada dos workers
                        _memoryExhausted = true;
                        _completion.TrySetResult(true);
                        internalCts.Cancel();
                        break;
                    }
                    if (checkpointPath == null || sinceSave.Elapsed < CheckpointInterval) continue;
                    SaveCheckpoint(checkpointPath);
                    sinceSave.Restart();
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
                        FinishJob(job);
                        if (Interlocked.Decrement(ref pendingWork) == 0) {
                            _completion.TrySetResult(true);
                            _signal.Release(workerCount);
                        }
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }

            bool pausado = false;
            try { await _completion.Task.WaitAsync(externalCt); } 
            catch (OperationCanceledException) { 
                Logger.Info("Solver: Operação pausada/cancelada. Salvando estado final..."); 
                pausado = true;
            } 
            catch (Exception ex) {
                Logger.Error("Solver: Erro inesperado no loop principal", ex);
                // Sem veredito confiável: trata como falha de worker
                _workerFailure ??= ex;
            }
            
            internalCts.Cancel(); 
            await Task.WhenAll(workers.Append(checkpointTimer));
            _stopwatch.Stop();
            if (_workerFailure != null) throw new InvalidOperationException("Falha em worker do solver; veredito inválido.", _workerFailure);

            if (_memoryExhausted) {
                if (checkpointPath != null) SaveCheckpoint(checkpointPath);
                Logger.Info("Solver: Memória quase esgotada; checkpoint salvo e execução interrompida.");
                throw new MemoriaEsgotadaException(checkpointPath);
            }

            // Com os workers parados o snapshot é consistente (contadores e jobs interrompidos permanecem em _activeJobs)
            if (pausado && checkpointPath != null) SaveCheckpoint(checkpointPath);

            long open = 0, closed = 0;
            if (_lowMemory) {
                open = Interlocked.Read(ref _openBranches);
                closed = Interlocked.Read(ref _closedBranches);
            } else {
                AnalyzeTree(root, ref open, ref closed);
            }

            if (_completion.Task.IsCompleted && !externalCt.IsCancellationRequested && checkpointPath != null && File.Exists(checkpointPath))
            {
                File.Delete(checkpointPath);
            }

            var derivations = _lowMemory ? new List<TableauFormula>() : _formulaCache.Values.OrderBy(x => x.Number).ToList();

            using var process = Process.GetCurrentProcess();
            var result = new SolverResult {
                Root = _lowMemory ? null : root,
                LowMemory = _lowMemory,
                Family = family,
                TimeSpentMs = _stopwatch.ElapsedMilliseconds,
                PeakMemoryMb = process.PeakWorkingSet64 / 1024.0 / 1024.0,
                TotalMemoryMb = process.WorkingSet64 / 1024.0 / 1024.0,
                TotalFormulas = _lowMemory ? _formulaCounter : derivations.Count,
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

        private static bool IsMemoryCritical()
        {
            long total = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            if (total <= 0) return false;
            using var process = Process.GetCurrentProcess();
            return process.WorkingSet64 >= total * MemoryPressureLimit;
        }

        private void SaveCheckpoint(string path)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (dir != null && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                using var fs = new FileStream(path + ".tmp", FileMode.Create);
                using var bw = new BinaryWriter(fs);

                // Pegar snapshot de todos os jobs ativos (pendentes + em processamento) e dos contadores
                // Sob o mesmo lock da expansão de PB e do fim de job, para nunca ver o pai sem os filhos nem uma folha já contada
                List<BranchJob> activeJobs;
                long bifurcations, totalNodes, openBranches, closedBranches;
                lock (_activeJobs) {
                    activeJobs = _activeJobs.Keys.ToList();
                    bifurcations = _bifurcations; totalNodes = _totalNodes;
                    openBranches = _openBranches; closedBranches = _closedBranches;
                }

                bw.Write(CheckpointVersion);
                bw.Write(_formulaCounter);
                bw.Write(bifurcations);
                bw.Write(_maxReachedDepth);
                bw.Write(totalNodes);
                bw.Write(Interlocked.Read(ref _linearApplied));
                bw.Write(Interlocked.Read(ref _eliminationApplied));
                bw.Write(openBranches);
                bw.Write(closedBranches);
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
                // Substituição atômica: um kill durante o salvamento nunca deixa o checkpoint anterior corrompido ou ausente
                File.Move(path + ".tmp", path, true);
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
                _bifurcations = br.ReadInt64();
                _maxReachedDepth = br.ReadInt32();
                _totalNodes = br.ReadInt64();
                _linearApplied = br.ReadInt64();
                _eliminationApplied = br.ReadInt64();
                _openBranches = br.ReadInt64();
                _closedBranches = br.ReadInt64();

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
                _linearApplied = 0; _eliminationApplied = 0; _openBranches = 0; _closedBranches = 0;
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

                // Antes de qualquer contador: um job cancelado aqui é reprocessado ao retomar e não pode ser contado duas vezes
                if (token.IsCancellationRequested) throw new OperationCanceledException(token);

                if (_throttle.ElapsedMilliseconds > 300) {
                    lock (_progressLock) {
                        if (_throttle.ElapsedMilliseconds > 300) {
                            _throttle.Restart(); OnProgress?.Invoke((int)Math.Min(Interlocked.Read(ref _bifurcations), int.MaxValue));
                        }
                    }
                }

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
                    job.Split = true;
                    _bifurcations++;
                    _totalNodes += 2;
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

        private void AnalyzeTree(TableauNode node, ref long open, ref long closed)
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
