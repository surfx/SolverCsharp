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
        private int _formulaCounter = 1;
        private int _bifurcations = 0;
        private int _maxReachedDepth = 0;
        private int _totalNodes = 0;
        private int _linearApplied = 0;
        private int _eliminationApplied = 0;
        private const int CheckpointVersion = 2;

        private Stopwatch _stopwatch = new();
        private Stopwatch _throttle = new();
        private ConcurrentBag<TableauFormula> _allDerivedFormulas = new();
        private ConcurrentDictionary<(FormulaAssinada assinada, string rule, string parents), TableauFormula> _formulaCache = new();
        private bool _earlyStopped = false;

        // Dicionário para rastrear todos os jobs ativos (na fila ou sendo processados)
        // Isso é crucial para o checkpoint não perder ramos em processamento.
        private ConcurrentDictionary<BranchJob, byte> _activeJobs = new();

        public event System.Action<int>? OnProgress;

        public TableauSolver()
        {
            Logger.Info("TableauSolver: Instanciado.");
        }

        private TableauFormula GetOrAddFormula(FormulaAssinada assinada, string rule, List<int>? parents = null, int? number = null)
        {
            var parentsKey = parents == null || parents.Count == 0 
                ? "" 
                : string.Join(",", parents.OrderBy(x => x));
            
            var key = (assinada, rule, parentsKey);
            
            return _formulaCache.GetOrAdd(key, k => {
                var tf = new TableauFormula(number ?? Interlocked.Increment(ref _formulaCounter), k.assinada, k.rule, parents);
                _allDerivedFormulas.Add(tf);
                return tf;
            });
        }
        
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
                sb.AppendLine("                 SOLVER CSHARP - RELATÓRIO TÉCNICO                   ");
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

                int limit = 50000;
                var derivationsToShow = Derivations.Take(limit).ToList();
                
                foreach (var f in derivationsToShow) {
                    string strForm = f.Formula != null ? f.Signed : "???";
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
            public HashSet<FormulaAssinada> PathAtoms { get; set; } 
            public int Depth { get; set; }

            public BranchJob(TableauNode node, List<TableauFormula> local, Queue<TableauFormula> agenda, HashSet<FormulaAssinada> pathAtoms, int depth)
            {
                Node = node; LocalFormulas = local; Agenda = agenda; PathAtoms = pathAtoms; Depth = depth;
            }
        }

        private ConcurrentQueue<BranchJob> _gpuBatchQueue = new();

        public async Task<SolverResult> SolveAsync(List<FormulaAssinada> initialFormulas, bool stopOnSat = false, CancellationToken externalCt = default, string family = "N/D", string? checkpointPath = null)
        {
            Logger.Info($"Solver: SolveAsync iniciado. Formulas={initialFormulas.Count}, StopOnSat={stopOnSat}");
            
            _formulaCounter = 1; _bifurcations = 0; _maxReachedDepth = 0; _totalNodes = 1;
            _linearApplied = 0; _eliminationApplied = 0;
            _allDerivedFormulas = new ConcurrentBag<TableauFormula>();
            _formulaCache = new ConcurrentDictionary<(FormulaAssinada assinada, string rule, string parents), TableauFormula>();
            _activeJobs.Clear();
            _earlyStopped = false;
            _gpuBatchQueue.Clear();
            _stopwatch.Restart(); _throttle.Restart();
            
            TableauNode root = new TableauNode();
            var jobStack = new ConcurrentStack<BranchJob>();

            if (checkpointPath != null && File.Exists(checkpointPath) && LoadCheckpoint(checkpointPath, root, jobStack))
            {
                Logger.Info($"Solver: Checkpoint carregado. Ramos pendentes: {jobStack.Count}");
                foreach(var job in jobStack) _activeJobs.TryAdd(job, 0);
            }
            else
            {
                var rootAgenda = new Queue<TableauFormula>();
                var rootLocal = new List<TableauFormula>();
                var rootPathAtoms = new HashSet<FormulaAssinada>();

                foreach (var f in initialFormulas) {
                    if (!rootPathAtoms.Add(f)) continue;
                    var tf = GetOrAddFormula(f, "Premissa");
                    root.Formulas.Add(tf); rootLocal.Add(tf); rootAgenda.Enqueue(tf);
                }
                var rootJob = new BranchJob(root, rootLocal, rootAgenda, rootPathAtoms, 0);
                jobStack.Push(rootJob);
                _activeJobs.TryAdd(rootJob, 0);
            }

            int pendingWork = jobStack.Count; 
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
                            paths[i] = batchList[i].PathAtoms.Select(a => a.Sinal ? a.Formula.Id : -a.Formula.Id).ToArray();
                        }
                        
                        var results = GpuAcceleration.BatchCheckConflicts(paths);
                        for (int i = 0; i < results.Length; i++) {
                            if (results[i] == 1) {
                                batchList[i].Node.IsClosed = true;
                                batchList[i].Node.RuleApplied += " [GPU Closed]";
                            }
                        }
                        batchList.Clear();
                    }
                    else
                    {
                        if (Volatile.Read(ref pendingWork) > 0) Thread.Sleep(2);
                    }
                }
            });

            // Timer para salvamento periódico de checkpoint
            var checkpointTimer = Task.Run(async () => {
                while (!internalCts.Token.IsCancellationRequested && Volatile.Read(ref pendingWork) > 0) {
                    try { await Task.Delay(120000, internalCts.Token); } catch (OperationCanceledException) { break; } // Checkpoint a cada 2 min
                    if (checkpointPath != null) SaveCheckpoint(checkpointPath);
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
                            } catch (OperationCanceledException) {
                                // Job interrompido permanece em _activeJobs e em pendingWork para entrar no checkpoint
                                break;
                            } catch (Exception ex) {
                                Logger.Error("Solver: Erro no Worker", ex);
                            }
                            _activeJobs.TryRemove(job, out _);
                            if (Interlocked.Decrement(ref pendingWork) == 0) completionTcs.TrySetResult(true);
                        } else {
                            if (Volatile.Read(ref pendingWork) == 0) break;
                            Thread.Sleep(1);
                        }
                    }
                });
            }

            try { await completionTcs.Task.WaitAsync(externalCt); } 
            catch (OperationCanceledException) { 
                Logger.Info("Solver: Operação pausada/cancelada. Salvando estado final..."); 
                if (checkpointPath != null) SaveCheckpoint(checkpointPath);
                internalCts.Cancel(); 
            } 
            catch (Exception ex) {
                Logger.Error("Solver: Erro inesperado no loop principal", ex);
            }
            
            internalCts.Cancel(); 
            _stopwatch.Stop();

            int open = 0, closed = 0;
            AnalyzeTree(root, ref open, ref closed);

            if (completionTcs.Task.IsCompleted && !externalCt.IsCancellationRequested && checkpointPath != null && File.Exists(checkpointPath))
            {
                File.Delete(checkpointPath);
            }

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
                var activeJobs = _activeJobs.Keys.ToList();
                bw.Write(activeJobs.Count);
                
                foreach (var job in activeJobs)
                {
                    // BLOQUEAR O JOB para garantir que as listas não sejam alteradas durante a escrita
                    lock (job)
                    {
                        bw.Write(job.Node.GetPathFromRoot());
                        bw.Write(job.Depth);
                        
                        bw.Write(job.LocalFormulas.Count);
                        foreach (var lf in job.LocalFormulas)
                        {
                            bw.Write(lf.Number);
                            bw.Write(lf.Sign);
                            bw.Write(lf.Formula.ToString());
                            bw.Write(lf.RuleApplied ?? "");
                            bw.Write(lf.UsedFormulas.Count);
                            foreach (var u in lf.UsedFormulas) bw.Write(u);
                        }

                        bw.Write(job.Agenda.Count);
                        foreach (var af in job.Agenda)
                        {
                            bw.Write(af.Number);
                            bw.Write(af.Sign);
                            bw.Write(af.Formula.ToString());
                            bw.Write(af.RuleApplied ?? "");
                            bw.Write(af.UsedFormulas.Count);
                            foreach (var u in af.UsedFormulas) bw.Write(u);
                        }
                    }
                }
                bw.Flush();
                fs.Close();
                if (File.Exists(path)) File.Delete(path);
                File.Move(path + ".tmp", path);
            }
            catch (Exception ex) { Logger.Error("Solver: Erro ao salvar checkpoint", ex); }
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

                    var pathAtoms = new HashSet<FormulaAssinada>();
                    foreach(var f in GetAllFormulasInPath(node, local)) pathAtoms.Add(f.Assinada);

                    stack.Push(new BranchJob(node, local, agenda, pathAtoms, depth));
                }
                return !stack.IsEmpty;
            }
            catch (Exception ex) {
                Logger.Error("Solver: Erro ao carregar checkpoint; reiniciando a prova do zero", ex);
                stack.Clear();
                root.Formulas.Clear(); root.LeftChild = null; root.RightChild = null;
                _formulaCounter = 1; _bifurcations = 0; _maxReachedDepth = 0; _totalNodes = 1;
                _linearApplied = 0; _eliminationApplied = 0;
                _allDerivedFormulas = new ConcurrentBag<TableauFormula>();
                _formulaCache = new ConcurrentDictionary<(FormulaAssinada assinada, string rule, string parents), TableauFormula>();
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
                    if (cur.LeftChild == null) cur.LeftChild = new TableauNode(cur);
                    cur = cur.LeftChild;
                } else if (p == "R") {
                    if (cur.RightChild == null) cur.RightChild = new TableauNode(cur);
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
                if (job.Depth > _maxReachedDepth) { lock(this) { if (job.Depth > _maxReachedDepth) _maxReachedDepth = job.Depth; } }

                var pathList = GetAllFormulasInPath(job.Node, job.LocalFormulas).ToList();

                while (job.Agenda.Count > 0)
                {
                    if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                    var current = job.Agenda.Dequeue();

                    if (this.CloseIfContradiction(job, pathList, current)) return;

                    foreach (var der in GetLinear(current.Assinada)) {
                        if (job.PathAtoms.Contains(der)) continue;

                        Interlocked.Increment(ref _linearApplied);
                        var tf = this.AddDerived(job, pathList, der, "Linear", new List<int> { current.Number });
                        if (this.CloseIfContradiction(job, pathList, tf)) return;
                    }

                    for (int i = 0; i < pathList.Count; i++) {
                        var der = GetBinary(current.Assinada, pathList[i].Assinada) ?? GetBinary(pathList[i].Assinada, current.Assinada);
                        if (der == null || job.PathAtoms.Contains(der.Value)) continue;

                        Interlocked.Increment(ref _eliminationApplied);
                        var tf = this.AddDerived(job, pathList, der.Value, "Eliminação", new List<int> { current.Number, pathList[i].Number });
                        if (this.CloseIfContradiction(job, pathList, tf)) return;
                    }
                }

                if (!job.Node.IsClosed)
                {
                    if (GpuAcceleration.IsAvailable && job.Depth > 200 && job.PathAtoms.Count > 100) {
                        _gpuBatchQueue.Enqueue(job);
                    }

                    AtomoConector? atom = null;
                    var candidateFormulas = pathList
                        .Where(f => f.Formula.IsConector)
                        .OrderBy(f => CountAtoms(f.Formula))
                        .ToList();

                    foreach (var f in candidateFormulas) {
                        foreach (var a in ExtractAtoms(f.Formula)) {
                            if (!job.PathAtoms.Contains(new FormulaAssinada(true, a)) && !job.PathAtoms.Contains(new FormulaAssinada(false, a))) { 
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

                        var lTf = GetOrAddFormula(new FormulaAssinada(true, atom), "PB", usedIds);
                        job.Node.LeftChild.Formulas.Add(lTf);
                        var leftPath = new HashSet<FormulaAssinada>(job.PathAtoms) { lTf.Assinada };
                        var leftJob = new BranchJob(job.Node.LeftChild, new List<TableauFormula> { lTf }, new Queue<TableauFormula>(new[] { lTf }), leftPath, job.Depth + 1);
                        _activeJobs.TryAdd(leftJob, 0);
                        stack.Push(leftJob);

                        var rTf = GetOrAddFormula(new FormulaAssinada(false, atom), "PB", usedIds);
                        job.Node.RightChild.Formulas.Add(rTf);
                        var rightPath = new HashSet<FormulaAssinada>(job.PathAtoms) { rTf.Assinada };
                        var rightJob = new BranchJob(job.Node.RightChild, new List<TableauFormula> { rTf }, new Queue<TableauFormula>(new[] { rTf }), rightPath, job.Depth + 1);
                        _activeJobs.TryAdd(rightJob, 0);
                        stack.Push(rightJob);

                        // O job pai já foi expandido (filhos criados): fora do checkpoint para não ser reprocessado e sobrescrever os filhos
                        _activeJobs.TryRemove(job, out _);
                    } else if (stopOnSat) {
                        _earlyStopped = true;
                        Volatile.Write(ref pendingWork, 1); 
                        cts.Cancel(); 
                    }
                }
            }
        }

        private int CountAtoms(AtomoConector f)
        {
            if (f.IsAtomo) return 1;
            if (f.IsNegacao) return CountAtoms(f.ConectorProp!.Esquerda);
            if (f.IsConector) return CountAtoms(f.ConectorProp!.Esquerda) + CountAtoms(f.ConectorProp.Direita!);
            return 0;
        }

        private IEnumerable<AtomoConector> ExtractAtoms(AtomoConector f)
        {
            if (f.IsAtomo) yield return f;
            else if (f.IsConector) {
                foreach (var a in ExtractAtoms(f.ConectorProp!.Esquerda)) yield return a;
                if (f.ConectorProp.Direita == null) yield break;
                foreach (var a in ExtractAtoms(f.ConectorProp.Direita)) yield return a;
            }
        }

        private IEnumerable<TableauFormula> GetAllFormulasInPath(TableauNode node, List<TableauFormula> local)
        {
            foreach(var f in local) yield return f;
            var cur = node.Parent;
            while (cur != null) { foreach(var tf in cur.Formulas) yield return tf; cur = cur.Parent; }
        }

        private bool CloseIfContradiction(BranchJob job, List<TableauFormula> pathList, TableauFormula tf)
        {
            var oposta = tf.Assinada.Oposta;
            if (!job.PathAtoms.Contains(oposta)) return false;

            var outra = pathList.FirstOrDefault(x => x.Assinada == oposta);
            job.Node.IsClosed = true;
            if (outra != null) job.Node.ClosedBy = new List<int> { tf.Number, outra.Number };
            return true;
        }

        private TableauFormula AddDerived(BranchJob job, List<TableauFormula> pathList, FormulaAssinada der, string rule, List<int> parents)
        {
            var tf = GetOrAddFormula(der, rule, parents);
            job.Node.Formulas.Add(tf); job.LocalFormulas.Add(tf); job.Agenda.Enqueue(tf);
            job.PathAtoms.Add(der);
            pathList.Add(tf);
            return tf;
        }

        // Regras lineares (alfa) assinadas: T ¬A → F A, F ¬A → T A, T A˄B → T A, T B, F A˅B → F A, F B, F A→B → T A, F B
        private static List<FormulaAssinada> GetLinear(FormulaAssinada s)
        {
            var res = new List<FormulaAssinada>();
            if (!s.Formula.IsConector) return res;

            var c = s.Formula.ConectorProp!;
            if (c.Simbolo == ESimbolo.NAO) {
                res.Add(new FormulaAssinada(!s.Sinal, c.Esquerda));
            } else if (c.Simbolo == ESimbolo.E && s.Sinal) {
                res.Add(new FormulaAssinada(true, c.Esquerda)); res.Add(new FormulaAssinada(true, c.Direita!));
            } else if (c.Simbolo == ESimbolo.OU && !s.Sinal) {
                res.Add(new FormulaAssinada(false, c.Esquerda)); res.Add(new FormulaAssinada(false, c.Direita!));
            } else if (c.Simbolo == ESimbolo.IMPLICA && !s.Sinal) {
                res.Add(new FormulaAssinada(true, c.Esquerda)); res.Add(new FormulaAssinada(false, c.Direita!));
            }
            return res;
        }

        // Regras de eliminação do KE assinado: fórmula composta s1 + fórmula assinada s2 (premissa menor) => conclusão
        private static FormulaAssinada? GetBinary(FormulaAssinada s1, FormulaAssinada s2)
        {
            if (!s1.Formula.IsBinario) return null;

            var c = s1.Formula.ConectorProp!;
            var esq = c.Esquerda;
            var dir = c.Direita!;

            switch (c.Simbolo) {
                case ESimbolo.OU when s1.Sinal:
                    if (s2 == new FormulaAssinada(false, esq)) return new FormulaAssinada(true, dir);
                    if (s2 == new FormulaAssinada(false, dir)) return new FormulaAssinada(true, esq);
                    return null;
                case ESimbolo.E when !s1.Sinal:
                    if (s2 == new FormulaAssinada(true, esq)) return new FormulaAssinada(false, dir);
                    if (s2 == new FormulaAssinada(true, dir)) return new FormulaAssinada(false, esq);
                    return null;
                case ESimbolo.IMPLICA when s1.Sinal:
                    if (s2 == new FormulaAssinada(true, esq)) return new FormulaAssinada(true, dir);
                    if (s2 == new FormulaAssinada(false, dir)) return new FormulaAssinada(false, esq);
                    return null;
                case ESimbolo.BIIMPLICA:
                    if (s2.Formula == esq) return new FormulaAssinada(s1.Sinal == s2.Sinal, dir);
                    if (s2.Formula == dir) return new FormulaAssinada(s1.Sinal == s2.Sinal, esq);
                    return null;
                default:
                    return null;
            }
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
