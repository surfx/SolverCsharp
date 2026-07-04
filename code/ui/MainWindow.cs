using Gtk;
using Cairo;
using SolverGemini.code.logic;
using SolverGemini.code.parser;
using SolverGemini.code.models;
using System.Threading;
using System.Threading.Tasks;
using System;
using System.IO;
using System.Collections.Generic;

namespace SolverGemini.code.ui
{
    public class MainWindow : Window
    {
        private TextView _inputTextView;
        private DrawingArea _drawingArea;
        private TableauSolver.SolverResult? _lastResult;
        private TableauRenderer _renderer;
        private readonly object _drawLock = new object();
        private ImageSurface? _cachedSurface;
        
        // Panning e Zoom
        private double _panX = 0;
        private double _panY = 0;
        private double _zoomScale = 1.0;
        private bool _isDragging = false;
        private double _lastMouseX = 0;
        private double _lastMouseY = 0;

        // UI Components
        private Button _btnOpen;
        private Button _btnApply;
        private Button _btnSave;
        private Button _btnCancel;
        private ProgressBar _progressBar;
        private Label _statusLabel;
        private Scale _zoomSlider;
        private Button _btnCenter;
        private CheckButton _chkStopOnSat;
        private CheckButton _chkNoLogs;
        private ScrolledWindow _drawingScrolled;
        
        private CancellationTokenSource? _cts;

        public MainWindow() : base("SolverGemini - Tableaux KE")
        {
            Logger.Info("Iniciando SolverGemini...");
            SetDefaultSize(1000, 900);
            SetPosition(WindowPosition.Center);
            DeleteEvent += (o, e) => Application.Quit();

            Box mainVBox = new Box(Orientation.Vertical, 5);
            mainVBox.BorderWidth = 10;

            Paned vPaned = new Paned(Orientation.Vertical);

            // Área superior: Entrada de Fórmulas
            Box inputVBox = new Box(Orientation.Vertical, 2);
            Label inputLabel = new Label("Insira as fórmulas (uma por linha):");
            inputLabel.Xalign = 0;
            inputVBox.PackStart(inputLabel, false, false, 2);

            _inputTextView = new TextView();
            _inputTextView.WrapMode = WrapMode.Word;
            ScrolledWindow inputScrolled = new ScrolledWindow();
            inputScrolled.Add(_inputTextView);
            inputScrolled.MinContentHeight = 300; 
            inputVBox.PackStart(inputScrolled, true, true, 0);
            
            vPaned.Pack1(inputVBox, true, false);

            // Área inferior: Árvore
            Box drawingVBox = new Box(Orientation.Vertical, 2);
            _drawingArea = new DrawingArea();
            _drawingArea.Drawn += OnDrawingAreaDrawn;
            _drawingArea.Events |= Gdk.EventMask.ButtonPressMask | Gdk.EventMask.ButtonReleaseMask | Gdk.EventMask.PointerMotionMask | Gdk.EventMask.ScrollMask;
            _drawingArea.ButtonPressEvent += OnDrawingAreaButtonPress;
            _drawingArea.ButtonReleaseEvent += OnDrawingAreaButtonRelease;
            _drawingArea.MotionNotifyEvent += OnDrawingAreaMotionNotify;
            _drawingArea.ScrollEvent += OnDrawingAreaScroll;
            
            _drawingScrolled = new ScrolledWindow();
            _drawingScrolled.Add(_drawingArea);
            _drawingScrolled.MinContentHeight = 200;
            drawingVBox.PackStart(_drawingScrolled, true, true, 0);

            vPaned.Pack2(drawingVBox, true, true);
            mainVBox.PackStart(vPaned, true, true, 0);

            // Progress Area
            _statusLabel = new Label("Pronto");
            _statusLabel.Xalign = 0;
            mainVBox.PackStart(_statusLabel, false, false, 2);

            // Control Box (SAT Checkbox + Zoom Slider)
            Box controlBox = new Box(Orientation.Horizontal, 10);
            
            _chkStopOnSat = new CheckButton("Stop-on-SAT");
            _chkStopOnSat.TooltipText = "Para a execução assim que encontrar o primeiro ramo consistente (aberto).";
            controlBox.PackStart(_chkStopOnSat, false, false, 5);

            _chkNoLogs = new CheckButton("No logs");
            _chkNoLogs.Active = true; 
            _chkNoLogs.TooltipText = "Desativa logs massivos de diagnóstico para performance máxima.";
            controlBox.PackStart(_chkNoLogs, false, false, 5);

            controlBox.PackStart(new Label("Zoom:"), false, false, 5);
            _zoomSlider = new Scale(Orientation.Horizontal, 0.01, 2.0, 0.01);
            _zoomSlider.Value = 1.0;
            _zoomSlider.ValueChanged += OnZoomSliderChanged;
            controlBox.PackStart(_zoomSlider, true, true, 5);

            _btnCenter = new Button("Centralizar");
            _btnCenter.TooltipText = "Reseta o zoom para 100% e centraliza a árvore no topo.";
            _btnCenter.Clicked += (s, e) => ResetView();
            controlBox.PackStart(_btnCenter, false, false, 5);
            
            mainVBox.PackStart(controlBox, false, false, 2);

            _progressBar = new ProgressBar();
            mainVBox.PackStart(_progressBar, false, false, 2);

            // Buttons Area
            Box buttonBox = new Box(Orientation.Horizontal, 5);
            
            _btnOpen = new Button("...");
            _btnOpen.TooltipText = "Abrir arquivo de fórmulas";
            _btnOpen.Clicked += OnBtnOpenClicked;
            
            _btnApply = new Button("Aplicar Regras");
            _btnApply.Clicked += OnBtnApplyClicked;
            
            _btnSave = new Button("Salvar Árvore");
            _btnSave.Sensitive = false;
            _btnSave.Clicked += OnBtnSaveClicked;

            _btnCancel = new Button("Cancelar");
            _btnCancel.Sensitive = false;
            _btnCancel.Clicked += OnBtnCancelClicked;

            buttonBox.PackStart(_btnOpen, false, false, 2);
            buttonBox.PackStart(_btnApply, true, true, 2);
            buttonBox.PackStart(_btnCancel, true, true, 2);
            buttonBox.PackStart(_btnSave, true, true, 2);
            
            mainVBox.PackStart(buttonBox, false, false, 5);

            Add(mainVBox);
            _renderer = new TableauRenderer();
            ShowAll();
            vPaned.Position = 300;
        }

        private void SetUiState(bool processing)
        {
            _btnApply.Sensitive = !processing;
            _btnOpen.Sensitive = !processing;
            _btnCancel.Sensitive = processing;
            _chkStopOnSat.Sensitive = !processing;
            _chkNoLogs.Sensitive = !processing;
            _btnSave.Sensitive = !processing && _lastResult != null;
            _inputTextView.Sensitive = !processing;
        }

        private void OnDrawingAreaButtonPress(object o, ButtonPressEventArgs args)
        {
            if (args.Event.Button == 1)
            {
                _isDragging = true;
                _lastMouseX = args.Event.X;
                _lastMouseY = args.Event.Y;
                _drawingArea.Window.Cursor = new Gdk.Cursor(Gdk.Display.Default, Gdk.CursorType.Fleur);
            }
        }

        private void OnDrawingAreaButtonRelease(object o, ButtonReleaseEventArgs args)
        {
            if (args.Event.Button == 1)
            {
                _isDragging = false;
                _drawingArea.Window.Cursor = null;
            }
        }

        private void OnDrawingAreaMotionNotify(object o, MotionNotifyEventArgs args)
        {
            if (_isDragging)
            {
                double dx = args.Event.X - _lastMouseX;
                double dy = args.Event.Y - _lastMouseY;
                
                // Arraste intuitivo
                _panX -= dx / _zoomScale;
                _panY -= dy / _zoomScale;
                
                _lastMouseX = args.Event.X;
                _lastMouseY = args.Event.Y;
                _drawingArea.QueueDraw();
            }
        }

        private void OnDrawingAreaScroll(object o, ScrollEventArgs args)
        {
            double zoomFactor = 1.1;
            double oldZoom = _zoomScale;
            if (args.Event.Direction == Gdk.ScrollDirection.Up) _zoomScale *= zoomFactor;
            else if (args.Event.Direction == Gdk.ScrollDirection.Down) _zoomScale /= zoomFactor;
            
            _zoomScale = Math.Clamp(_zoomScale, 0.01, 2.0);
            _zoomSlider.Value = _zoomScale;

            double mouseX = args.Event.X;
            double mouseY = args.Event.Y;
            double centerW = _drawingArea.AllocatedWidth / 2.0;
            double centerH = 40; 

            _panX += (mouseX - centerW) * (1.0 / oldZoom - 1.0 / _zoomScale);
            _panY += (mouseY - centerH) * (1.0 / oldZoom - 1.0 / _zoomScale);

            UpdateCache();
            _drawingArea.QueueDraw();
        }

        private void OnZoomSliderChanged(object? sender, EventArgs e)
        {
            if (Math.Abs(_zoomScale - _zoomSlider.Value) > 0.001)
            {
                _zoomScale = _zoomSlider.Value;
                UpdateCache();
                _drawingArea.QueueDraw();
            }
        }

        private void ResetView()
        {
            _zoomScale = 1.0;
            _zoomSlider.Value = 1.0;
            
            if (_lastResult?.Root != null)
            {
                // PanX e PanY agora representam a coordenada LÓGICA central da árvore
                _panX = (_renderer.MinX + _renderer.MaxX) / 2.0;
                _panY = _renderer.MinY;

                if (_drawingScrolled.Hadjustment != null) _drawingScrolled.Hadjustment.Value = 0;
                if (_drawingScrolled.Vadjustment != null) _drawingScrolled.Vadjustment.Value = 0;
            }
            _drawingArea.QueueDraw();
        }

        private void UpdateCache()
        {
            lock (_drawLock)
            {
                try {
                    _cachedSurface?.Dispose();
                    _cachedSurface = null;
                    if (_lastResult?.Root == null) return;

                    // Se a árvore for MUITO grande, não usamos cache (o modo compacto de bolinhas já é rápido o suficiente)
                    double treeW = _renderer.MaxX - _renderer.MinX;
                    double treeH = _renderer.MaxY - _renderer.MinY;
                    
                    if (treeW > 5000 || treeH > 5000) return; 

                    double margin = 100;
                    double w = (treeW + margin * 2) * _zoomScale;
                    double h = (treeH + margin * 2) * _zoomScale;

                    if (w > 8000 || h > 8000) return; // Segurança contra crash

                    _cachedSurface = new ImageSurface(Format.Argb32, (int)Math.Ceiling(w), (int)Math.Ceiling(h));
                    using (var cr = new Context(_cachedSurface))
                    {
                        double offX = (-_renderer.MinX + margin) * _zoomScale;
                        double offY = margin * _zoomScale;
                        _renderer.Render(cr, _lastResult.Root, w, offX, offY, _zoomScale, null);
                    }
                } catch {
                    _cachedSurface = null;
                }
            }
        }

        private void OnDrawingAreaDrawn(object o, DrawnArgs args)
        {
            lock (_drawLock)
            {
                var cr = args.Cr;
                cr.SetSourceRGB(1, 1, 1);
                cr.Paint();

                if (_lastResult?.Root == null) return;

                var alloc = _drawingArea.Allocation;
                double screenCenterX = alloc.Width / 2.0;
                double screenTopY = 40;

                if (_cachedSurface != null)
                {
                    double margin = 100;
                    // Coordenada lógica do topo-esquerdo do cache
                    double cacheLogicalLeft = _renderer.MinX - margin;
                    double cacheLogicalTop = _renderer.MinY - margin;

                    // Onde esse ponto lógico deve aparecer na tela?
                    double drawX = screenCenterX + (cacheLogicalLeft - _panX) * _zoomScale;
                    double drawY = screenTopY + (cacheLogicalTop - _panY) * _zoomScale;

                    cr.SetSourceSurface(_cachedSurface, (int)drawX, (int)drawY);
                    cr.Paint();
                }
                else
                {
                    // Renderização Direta (Bolinhas)
                    double drawX = screenCenterX - (_panX * _zoomScale);
                    double drawY = screenTopY - (_panY * _zoomScale);
                    _renderer.Render(cr, _lastResult.Root, alloc.Width, drawX, drawY, _zoomScale);
                }
            }
        }

        private async void OnBtnApplyClicked(object? sender, EventArgs e)
        {
            var text = _inputTextView.Buffer.Text;
            var formulas = Parser.ParseMulti(text);
            if (formulas.Count == 0) {
                var md = new MessageDialog(this, DialogFlags.Modal, MessageType.Error, ButtonsType.Ok, "Nenhuma formula valida encontrada na entrada.");
                md.Run(); md.Destroy();
                return;
            }

            SetUiState(true);
            _cts = new CancellationTokenSource();
            _panX = 0; _panY = 0; _zoomScale = 1.0; _zoomSlider.Value = 1.0;
            
            Logger.IsSilenced = _chkNoLogs.Active;

            var solver = new TableauSolver();
            solver.OnProgress += (bifs) => {
                Application.Invoke((s, a) => {
                    _progressBar.Pulse();
                    _statusLabel.Text = $"Processando... {bifs} bifurcacoes";
                });
            };

            try 
            {
                var result = await solver.SolveAsync(formulas, _chkStopOnSat.Active, _cts.Token);
                
                lock (_drawLock)
                {
                    _lastResult = result;
                    int totalBifs = _renderer.CountBifurcations(_lastResult.Root);
                    _renderer.CalculateLayout(_lastResult.Root, totalBifs > 200);
                    
                    int drawW = (int)Math.Min(_renderer.MaxX - _renderer.MinX + 100, TableauRenderer.MaxSurfaceSize);
                    int drawH = (int)Math.Min(_renderer.MaxY - _renderer.MinY + 100, TableauRenderer.MaxSurfaceSize);
                    _drawingArea.SetSizeRequest(drawW, drawH);
                }
                
                // Aguarda um ciclo da UI para garantir que a DrawingArea tenha o tamanho correto antes de centralizar
                Application.Invoke((sender_inv, args_inv) => {
                    UpdateCache();
                    ResetView();
                    _drawingArea.QueueDraw();
                });

                _statusLabel.Text = $"Concluido em {_lastResult.TimeSpentMs}ms. Ramos: {_lastResult.OpenBranches}/{_lastResult.ClosedBranches}";
                _progressBar.Fraction = 1.0;
            }
            catch (Exception ex) { _statusLabel.Text = "Erro: " + ex.Message; }
            finally { SetUiState(false); _drawingArea.QueueDraw(); _cts?.Dispose(); _cts = null; }
        }

        private void OnBtnCancelClicked(object? sender, EventArgs e)
        {
            _cts?.Cancel();
        }

        private void OnBtnOpenClicked(object? sender, EventArgs e)
        {
            var fc = new FileChooserDialog("Selecione o arquivo com as formulas", this, FileChooserAction.Open, "Cancelar", ResponseType.Cancel, "Abrir", ResponseType.Accept);
            if (fc.Run() == (int)ResponseType.Accept)
            {
                try { _inputTextView.Buffer.Text = File.ReadAllText(fc.Filename); }
                catch (Exception ex) {
                    var md = new MessageDialog(this, DialogFlags.Modal, MessageType.Error, ButtonsType.Ok, $"Erro ao ler arquivo: {ex.Message}");
                    md.Run(); md.Destroy();
                }
            }
            fc.Destroy();
        }

        private void OnBtnSaveClicked(object? sender, EventArgs e)
        {
            if (_lastResult == null) return;
            var fc = new FileChooserDialog("Selecione a pasta para salvar", this, FileChooserAction.SelectFolder, "Cancelar", ResponseType.Cancel, "Selecionar", ResponseType.Accept);
            if (fc.Run() == (int)ResponseType.Accept)
            {
                string dir = fc.Filename;
                try {
                    string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    string logFile = System.IO.Path.Combine(dir, $"prova_{timestamp}.log");
                    File.WriteAllText(logFile, _lastResult.Log);

                    double w = Math.Clamp(_renderer.MaxX - _renderer.MinX + 200, 100, TableauRenderer.MaxSurfaceSize);
                    double h = Math.Clamp(_renderer.MaxY - _renderer.MinY + 200, 100, TableauRenderer.MaxSurfaceSize);

                    using (var surface = new ImageSurface(Format.Argb32, (int)w, (int)h))
                    using (var cr = new Context(surface))
                    {
                        double offX = -_renderer.MinX + 50;
                        _renderer.Render(cr, _lastResult.Root, w, offX, 20, 1.0);
                        string imgFile = System.IO.Path.Combine(dir, $"arvore_{timestamp}.png");
                        surface.WriteToPng(imgFile);
                    }
                    var md = new MessageDialog(this, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, $"Arvore e log salvos em {dir}");
                    md.Run(); md.Destroy();
                } catch(Exception ex) {
                    var md = new MessageDialog(this, DialogFlags.Modal, MessageType.Error, ButtonsType.Ok, $"Erro ao salvar: {ex.Message}");
                    md.Run(); md.Destroy();
                }
            }
            fc.Destroy();
        }
    }
}
