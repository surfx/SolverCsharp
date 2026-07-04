using Gtk;
using Cairo;
using SolverGemini.code.logic;
using SolverGemini.code.parser;
using SolverGemini.code.models;
using System.Threading;
using System.Threading.Tasks;
using System;
using System.IO;
using System.Linq;

namespace SolverGemini.code.ui
{
    public class MainWindow : Window
    {
        private TextView _inputTextView;
        private DrawingArea _drawingArea;
        private TableauRenderer _renderer;
        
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
        
        private CancellationTokenSource? _cts;
        private volatile int _currentBifs = 0;
        private string _tempDirPath;
        
        private Gdk.Pixbuf? _treePixbuf;
        private double _panX = 0;
        private double _panY = 0;
        private double _zoomScale = 1.0;
        private bool _isDragging = false;
        private double _lastMouseX = 0;
        private double _lastMouseY = 0;

        public MainWindow() : base("SolverGemini - Tableaux KE")
        {
            InvokeAux.Initialize();
            Logger.Info("MainWindow: Montando interface estável...");
            
            _tempDirPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tmp_imagens");
            PrepareTempDir();

            SetDefaultSize(1000, 900);
            SetPosition(WindowPosition.Center);
            DeleteEvent += (o, e) => {
                CleanupTempDir();
                Logger.Shutdown();
                Application.Quit();
            };

            Box mainVBox = new Box(Orientation.Vertical, 5) { BorderWidth = 10 };
            Paned vPaned = new Paned(Orientation.Vertical);

            // TOP: INPUT
            Box inputVBox = new Box(Orientation.Vertical, 2);
            Label inputLabel = new Label("Insira as fórmulas (uma por linha):") { Xalign = 0 };
            inputVBox.PackStart(inputLabel, false, false, 2);
            _inputTextView = new TextView { WrapMode = WrapMode.Word };
            ScrolledWindow inputScrolled = new ScrolledWindow();
            inputScrolled.Add(_inputTextView);
            inputScrolled.MinContentHeight = 300; 
            inputVBox.PackStart(inputScrolled, true, true, 0);
            vPaned.Pack1(inputVBox, true, false);

            // BOTTOM: GRAPH (DRAWING AREA)
            _drawingArea = new DrawingArea();
            _drawingArea.Drawn += OnDrawingAreaDrawn;
            _drawingArea.Events |= Gdk.EventMask.ButtonPressMask | Gdk.EventMask.ButtonReleaseMask | Gdk.EventMask.PointerMotionMask | Gdk.EventMask.ScrollMask;
            
            _drawingArea.ButtonPressEvent += (o, a) => { 
                if(a.Event.Button == 1) { 
                    _isDragging = true; 
                    _lastMouseX = a.Event.X; 
                    _lastMouseY = a.Event.Y; 
                } 
            };
            _drawingArea.ButtonReleaseEvent += (o, a) => _isDragging = false;

            _drawingArea.MotionNotifyEvent += (o, a) => { 
                if(_isDragging) { 
                    _panX -= (a.Event.X - _lastMouseX); 
                    _panY -= (a.Event.Y - _lastMouseY); 
                    _lastMouseX = a.Event.X; 
                    _lastMouseY = a.Event.Y; 
                    _drawingArea.QueueDraw(); 
                } 
            };

            _drawingArea.ScrollEvent += (o, a) => { 
                if(a.Event.Direction == Gdk.ScrollDirection.Up) _zoomScale *= 1.1; 
                else _zoomScale /= 1.1; 
                _zoomScale = Math.Clamp(_zoomScale, 0.01, 20.0); 
                _zoomSlider.Value = _zoomScale; 
                _drawingArea.QueueDraw(); 
            };

            ScrolledWindow drawingScrolled = new ScrolledWindow();
            drawingScrolled.Child = _drawingArea;
            vPaned.Pack2(drawingScrolled, true, true);
            mainVBox.PackStart(vPaned, true, true, 0);

            _statusLabel = new Label("Pronto") { Xalign = 0 };
            mainVBox.PackStart(_statusLabel, false, false, 2);

            // CONTROLES
            Box controlBox = new Box(Orientation.Horizontal, 10);
            _chkStopOnSat = new CheckButton("Stop-on-SAT"); controlBox.PackStart(_chkStopOnSat, false, false, 5);
            _chkNoLogs = new CheckButton("No logs"); controlBox.PackStart(_chkNoLogs, false, false, 5);
            controlBox.PackStart(new Label("Zoom:"), false, false, 5);
            _zoomSlider = new Scale(Orientation.Horizontal, 0.05, 5.0, 0.05) { Value = 1.0 };
            _zoomSlider.ValueChanged += (s, e) => { _zoomScale = _zoomSlider.Value; _drawingArea.QueueDraw(); };
            controlBox.PackStart(_zoomSlider, true, true, 5);
            _btnCenter = new Button("Centralizar");
            _btnCenter.Clicked += (s, e) => ResetView();
            controlBox.PackStart(_btnCenter, false, false, 5);
            mainVBox.PackStart(controlBox, false, false, 2);

            _progressBar = new ProgressBar();
            mainVBox.PackStart(_progressBar, false, false, 2);

            // BUTTONS
            Box buttonBox = new Box(Orientation.Horizontal, 5);
            _btnOpen = new Button("..."); _btnOpen.Clicked += OnBtnOpenClicked;
            _btnApply = new Button("Aplicar Regras"); _btnApply.Clicked += OnBtnApplyClicked;
            _btnSave = new Button("Salvar Árvore"); _btnSave.Clicked += OnBtnSaveClicked; _btnSave.Sensitive = false;
            _btnCancel = new Button("Cancelar"); _btnCancel.Clicked += (s, e) => _cts?.Cancel(); _btnCancel.Sensitive = false;
            
            buttonBox.PackStart(_btnOpen, false, false, 2);
            buttonBox.PackStart(_btnApply, true, true, 2);
            buttonBox.PackStart(_btnCancel, true, true, 2);
            buttonBox.PackStart(_btnSave, true, true, 2);
            mainVBox.PackStart(buttonBox, false, false, 5);

            Add(mainVBox); _renderer = new TableauRenderer(); ShowAll(); vPaned.Position = 300;

            GLib.Timeout.Add(250, () => {
                if (_cts != null) {
                    InvokeAux.Access(() => { _progressBar.Pulse(); _statusLabel.Text = $"Processando... {_currentBifs} bifurcações"; });
                }
                return true;
            });
        }

        private void OnDrawingAreaDrawn(object o, DrawnArgs args)
        {
            var cr = args.Cr;
            var alloc = _drawingArea.Allocation;
            cr.SetSourceRGB(1, 1, 1); cr.Paint();
            
            if (_treePixbuf == null) return;

            cr.Save();
            // Ordem: Translate para o centro -> Aplicar Panning -> Escalonar
            cr.Translate(alloc.Width / 2.0 - _panX, 10 - _panY);
            cr.Scale(_zoomScale, _zoomScale);
            
            // Desenha o pixbuf centralizado horizontalmente no ponto de origem
            Gdk.CairoHelper.SetSourcePixbuf(cr, _treePixbuf, -_treePixbuf.Width / 2.0, 0);
            cr.Paint();
            cr.Restore();
        }

        private void ResetView()
        {
            _zoomScale = 1.0; 
            _zoomSlider.Value = 1.0;
            _panX = 0; 
            _panY = 0;
            _drawingArea.QueueDraw();
        }

        private void PrepareTempDir()
        {
            try {
                if (!Directory.Exists(_tempDirPath)) Directory.CreateDirectory(_tempDirPath);
                else foreach (var file in Directory.GetFiles(_tempDirPath)) File.Delete(file);
            } catch {}
        }

        private void CleanupTempDir() { try { if (Directory.Exists(_tempDirPath)) Directory.Delete(_tempDirPath, true); } catch {} }

        private void SetUiState(bool proc)
        {
            InvokeAux.Access(() => {
                _btnApply.Sensitive = !proc; _btnOpen.Sensitive = !proc;
                _btnCancel.Sensitive = proc; _inputTextView.Sensitive = !proc;
                _btnSave.Sensitive = !proc && (_treePixbuf != null);
            });
        }

        private async void OnBtnApplyClicked(object? sender, EventArgs e)
        {
            Logger.Info("MainWindow: OnBtnApplyClicked iniciado.");
            string text = _inputTextView.Buffer.Text;
            var formulas = Parser.ParseMulti(text);
            if (formulas.Count == 0) return;

            SetUiState(true); _currentBifs = 0;
            _cts = new CancellationTokenSource();
            
            var solver = new TableauSolver();
            solver.OnProgress += (bifs) => { _currentBifs = bifs; };

            try 
            {
                var result = await solver.SolveAsync(formulas, _chkStopOnSat.Active, _cts.Token, "Interface Visual").ConfigureAwait(false);
                
                if (result.Root != null) {
                    Logger.Info("MainWindow: Iniciando renderização em background...");
                    string tempFile = System.IO.Path.Combine(_tempDirPath, $"tree_{DateTime.Now.Ticks}.png");
                    _renderer.CalculateLayout(result.Root, result.TotalNodes > 200);
                    
                    // Aumentamos o padding horizontal (+200) para evitar cortes
                    double wImg = Math.Clamp(_renderer.MaxX - _renderer.MinX + 200, 100, 15000);
                    double hImg = Math.Clamp(_renderer.MaxY - _renderer.MinY + 100, 100, 15000);

                    using (var surface = new ImageSurface(Format.Argb32, (int)wImg, (int)hImg))
                    {
                        using (var cr = new Context(surface))
                        {
                            cr.SetSourceRGB(1, 1, 1); cr.Paint();
                            // Renderiza a árvore com margem mínima de 100px nas laterais
                            _renderer.Render(cr, result.Root, wImg, -(_renderer.MinX + _renderer.MaxX)/2.0 + wImg/2.0, 5, 1.0);
                        }
                        surface.WriteToPng(tempFile);
                    }

                    Logger.Info("MainWindow: Imagem gerada. Sincronizando com a UI...");

                    await InvokeAux.AccessAsync(() => {
                        if (File.Exists(tempFile)) {
                            // Carregamos a nova imagem antes de descartar a anterior para evitar estado nulo
                            var oldPix = _treePixbuf;
                            _treePixbuf = new Gdk.Pixbuf(tempFile);
                            oldPix?.Dispose(); // Descarte seguro
                            ResetView();
                        }
                    });
                }

                InvokeAux.Access(() => {
                    _statusLabel.Text = $"Concluído em {result.TimeSpentMs}ms | Ramos: {result.OpenBranches}/{result.ClosedBranches}";
                    _progressBar.Fraction = 1.0; SetUiState(false); _cts = null;
                });
            }
            catch (Exception ex) {
                Logger.Error("Erro no Apply", ex);
                InvokeAux.Access(() => { _statusLabel.Text = "Erro: " + ex.Message; SetUiState(false); _cts = null; });
            }
        }

        private void OnBtnOpenClicked(object? s, EventArgs e) {
            var fc = new FileChooserDialog("Abrir", this, FileChooserAction.Open, "Cancelar", ResponseType.Cancel, "Abrir", ResponseType.Accept);
            if (fc.Run() == (int)ResponseType.Accept) _inputTextView.Buffer.Text = File.ReadAllText(fc.Filename);
            fc.Destroy();
        }

        private void OnBtnSaveClicked(object? s, EventArgs e) {
            if (_treePixbuf == null) return;
            var fc = new FileChooserDialog("Salvar", this, FileChooserAction.Save, "Cancelar", ResponseType.Cancel, "Salvar", ResponseType.Accept);
            if (fc.Run() == (int)ResponseType.Accept) _treePixbuf.Save(fc.Filename, "png");
            fc.Destroy();
        }
    }
}
