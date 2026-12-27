using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using SolverCsharp.code.logic;
using SolverCsharp.code.parser;
using SolverCsharp.code.models;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SolverCsharp.code.ui
{
    public partial class MainWindow : Window
    {
        private TableauRenderer _renderer;
        
        private CancellationTokenSource? _cts;
        private volatile int _currentBifs = 0;
        private string _tempDirPath;
        
        private Bitmap? _treeBitmap;
        private double _panX = 0;
        private double _panY = 0;
        private double _zoomScale = 1.0;
        private bool _isDragging = false;
        private Avalonia.Point _lastMousePos;
        private DispatcherTimer _timer;

        private ScaleTransform _scaleTransform;
        private TranslateTransform _translateTransform;
        private Border _drawPanel;

        public MainWindow()
        {
            InitializeComponent();
            
            _drawPanel = this.Get<Border>("DrawPanel");
            
            _scaleTransform = new ScaleTransform();
            _translateTransform = new TranslateTransform();
            var transformGroup = new TransformGroup();
            transformGroup.Children.Add(_scaleTransform);
            transformGroup.Children.Add(_translateTransform);
            TreeImage.RenderTransform = transformGroup;
            
            InvokeAux.Initialize();
            Logger.Info("MainWindow: Montando interface estável...");
            
            _tempDirPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tmp_imagens");
            PrepareTempDir();

            _renderer = new TableauRenderer();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (s, e) => {
                if (_cts != null) {
                    ProgressBar.IsIndeterminate = true;
                    StatusLabel.Text = $"Processando... {_currentBifs} bifurcações";
                }
            };
            _timer.Start();
        }

        private void Window_Closed(object? sender, EventArgs e)
        {
            CleanupTempDir();
        }

        private void DrawingArea_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _isDragging = true;
                _lastMousePos = e.GetPosition(this);
                e.Handled = true;
            }
        }

        private void DrawingArea_PointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            _isDragging = false;
        }

        private void DrawingArea_PointerMoved(object? sender, PointerEventArgs e)
        {
            if (_isDragging)
            {
                var currentPos = e.GetPosition(this);
                _panX += currentPos.X - _lastMousePos.X;
                _panY += currentPos.Y - _lastMousePos.Y;
                _lastMousePos = currentPos;
                
                _translateTransform.X = _panX;
                _translateTransform.Y = _panY;
            }
        }

        private void DrawingArea_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
        {
            double zoomFactor = e.Delta.Y > 0 ? 1.1 : (1 / 1.1);
            double newZoom = Math.Clamp(_zoomScale * zoomFactor, 0.01, 20.0);
            
            if (Math.Abs(newZoom - _zoomScale) > 0.001) {
                var currentPos = e.GetPosition(_drawPanel);
                
                double relX = currentPos.X - _panX;
                double relY = currentPos.Y - _panY;
                
                double newRelX = relX * (newZoom / _zoomScale);
                double newRelY = relY * (newZoom / _zoomScale);
                
                _panX += relX - newRelX;
                _panY += relY - newRelY;
                
                _zoomScale = newZoom;
                ZoomSlider.Value = _zoomScale;
                
                _scaleTransform.ScaleX = _zoomScale;
                _scaleTransform.ScaleY = _zoomScale;
                _translateTransform.X = _panX;
                _translateTransform.Y = _panY;
            }
            e.Handled = true;
        }

        private void ZoomSlider_ValueChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (_scaleTransform != null && _drawPanel != null) {
                double newZoom = ZoomSlider.Value;
                if (Math.Abs(newZoom - _zoomScale) > 0.001) {
                    var center = new Avalonia.Point(_drawPanel.Bounds.Width / 2, _drawPanel.Bounds.Height / 2);
                    
                    double relX = center.X - _panX;
                    double relY = center.Y - _panY;
                    
                    double newRelX = relX * (newZoom / _zoomScale);
                    double newRelY = relY * (newZoom / _zoomScale);
                    
                    _panX += relX - newRelX;
                    _panY += relY - newRelY;
                    
                    _zoomScale = newZoom;
                    _scaleTransform.ScaleX = _zoomScale;
                    _scaleTransform.ScaleY = _zoomScale;
                    
                    if (_translateTransform != null) {
                        _translateTransform.X = _panX;
                        _translateTransform.Y = _panY;
                    }
                }
            }
        }

        private void BtnCenter_Click(object? sender, RoutedEventArgs e)
        {
            ResetView();
        }

        private void ResetView()
        {
            _zoomScale = 1.0; 
            if (ZoomSlider != null) ZoomSlider.Value = 1.0;
            
            if (_treeBitmap != null && _drawPanel != null) {
                // center horizontally, 10px from top
                _panX = (_drawPanel.Bounds.Width - _treeBitmap.Size.Width) / 2.0;
                _panY = 10;
            } else {
                _panX = 0; 
                _panY = 10;
            }

            if (_translateTransform != null) {
                _translateTransform.X = _panX;
                _translateTransform.Y = _panY;
            }
            if (_scaleTransform != null) {
                _scaleTransform.ScaleX = _zoomScale;
                _scaleTransform.ScaleY = _zoomScale;
            }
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
            BtnApply.IsEnabled = !proc; 
            BtnOpen.IsEnabled = !proc;
            BtnCancel.IsEnabled = proc; 
            InputTextBox.IsEnabled = !proc;
            BtnSave.IsEnabled = !proc && (_treeBitmap != null);
        }

        private void BtnCancel_Click(object? sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
        }

        private async void BtnApply_Click(object? sender, RoutedEventArgs e)
        {
            Logger.Info("MainWindow: OnBtnApplyClicked iniciado.");
            string text = InputTextBox.Text ?? "";
            FormulaFactory.Clear();
            var erros = new System.Collections.Generic.List<string>();
            var formulas = Parser.ParseMulti(text, erros);
            if (erros.Count > 0) {
                StatusLabel.Text = $"Entrada inválida. {erros[0]}" + (erros.Count > 1 ? $" (+{erros.Count - 1})" : "");
                return;
            }
            if (formulas.Count == 0) {
                StatusLabel.Text = "Nenhuma fórmula informada.";
                return;
            }

            SetUiState(true); _currentBifs = 0;
            StatusLabel.Text = "Provando...";
            _cts = new CancellationTokenSource();
            
            TreeImage.Source = null;
            _treeBitmap?.Dispose();
            _treeBitmap = null;
            ResetView();
            
            var solver = new TableauSolver();
            solver.OnProgress += (bifs) => { _currentBifs = bifs; };

            try 
            {
                var result = await solver.SolveAsync(formulas, ChkStopOnSat.IsChecked ?? false, _cts.Token, "Interface Visual").ConfigureAwait(false);
                
                if (_cts != null && _cts.Token.IsCancellationRequested) {
                    await Dispatcher.UIThread.InvokeAsync(() => {
                        StatusLabel.Text = "Prova Cancelada.";
                        ProgressBar.IsIndeterminate = false;
                        ProgressBar.Value = 0;
                        SetUiState(false);
                        _cts = null;
                    });
                    return;
                }

                Logger.Info(result.GenerateReport());

                if (result.Root != null) {
                    Logger.Info("MainWindow: Iniciando renderização em background...");
                    string tempFile = System.IO.Path.Combine(_tempDirPath, $"tree_{DateTime.Now.Ticks}.png");
                    
                    _renderer.CalculateLayout(result.Root, result.TotalNodes > 200);
                    
                    // Aumentamos a margem de segurança para garantir que rótulos longos não sejam cortados (+600px na largura)
                    double wImg = _renderer.MaxX - _renderer.MinX + 600;
                    double hImg = _renderer.MaxY - _renderer.MinY + 200;

                    // We will render it directly using Avalonia DrawingContext on the UI Thread
                    await Dispatcher.UIThread.InvokeAsync(() => {
                        _renderer.RenderToPng(result.Root, wImg, hImg, tempFile);
                        Logger.Info("MainWindow: Imagem gerada. Sincronizando com a UI...");
                        
                        if (File.Exists(tempFile)) {
                            var oldPix = _treeBitmap;
                            _treeBitmap = new Bitmap(tempFile);
                            try { File.Delete(tempFile); } catch {}
                            TreeImage.Source = _treeBitmap;
                            oldPix?.Dispose(); 
                            ResetView();
                        }
                    });
                }

                await Dispatcher.UIThread.InvokeAsync(() => {
                    StatusLabel.Text = $"Concluído em {result.TimeSpentMs}ms | Ramos: {result.OpenBranches}/{result.ClosedBranches}";
                    ProgressBar.IsIndeterminate = false;
                    ProgressBar.Value = 1; 
                    SetUiState(false); 
                    _cts = null;
                });
            }
            catch (Exception ex) {
                Logger.Error("Erro no Apply", ex);
                await Dispatcher.UIThread.InvokeAsync(() => { 
                    StatusLabel.Text = "Erro: " + ex.Message; 
                    ProgressBar.IsIndeterminate = false;
                    SetUiState(false); 
                    _cts = null; 
                });
            }
        }

        private async void BtnOpen_Click(object? sender, RoutedEventArgs e) {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                Title = "Abrir",
                AllowMultiple = false
            });
            if (files.Count >= 1) {
                using var stream = await files[0].OpenReadAsync();
                using var reader = new StreamReader(stream);
                InputTextBox.Text = await reader.ReadToEndAsync();
            }
        }

        private async void BtnSave_Click(object? sender, RoutedEventArgs e) {
            if (_treeBitmap == null) return;
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;
            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
                Title = "Salvar",
                DefaultExtension = "png",
                FileTypeChoices = new[] { new FilePickerFileType("PNG Images") { Patterns = new[] { "*.png" } } }
            });
            
            if (file != null) {
                try {
                    _treeBitmap.Save(file.Path.LocalPath);
                } catch {
                    // Try with stream if local path fails or is unavailable
                    using var stream = await file.OpenWriteAsync();
                    _treeBitmap.Save(stream);
                }
            }
        }
    }
}