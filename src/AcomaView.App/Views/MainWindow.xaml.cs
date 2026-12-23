using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AcomaView.Core.Services;
using AcomaView.ViewModels;

namespace AcomaView.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ISettingsStore _settingsStore;
    private readonly IImageLoader _imageLoader;
    private double _zoomBeforeFullScreen = 1.0;
    private WindowState _windowStateBeforeFullScreen = WindowState.Maximized;
    private ResizeMode _resizeModeBeforeFullScreen = ResizeMode.CanResize;
    private Rect _boundsBeforeFullScreen;
    private Point? _selectionStart;
    private Point? _panStart;
    private double _panStartHorizontalOffset;
    private double _panStartVerticalOffset;
    private DispatcherTimer? _toastTimer;
    private bool _quickInfoVisible;

    public MainWindow(MainViewModel viewModel, ISettingsStore settingsStore, IImageLoader imageLoader)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _settingsStore = settingsStore;
        _imageLoader = imageLoader;
        DataContext = viewModel;

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.ZoomFitRequested += (_, _) => RequestFit();
        _viewModel.ToastRequested += (_, message) => ShowToast(message);
        _viewModel.ImageDetail.PropertyChanged += OnImageDetailPropertyChanged;

        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsFullScreen))
            return;

        if (_viewModel.IsFullScreen)
        {
            _zoomBeforeFullScreen = _viewModel.ImageDetail.ZoomFactor;
            _windowStateBeforeFullScreen = WindowState;
            _resizeModeBeforeFullScreen = ResizeMode;
            _boundsBeforeFullScreen = new Rect(Left, Top, Width, Height);

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            WindowState = WindowState.Normal;

            var bounds = MonitorHelper.GetCurrentMonitorBoundsInDips(this);
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width;
            Height = bounds.Height;

            Background = Brushes.Black;
            RequestFit();
        }
        else
        {
            Topmost = false;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = _resizeModeBeforeFullScreen;

            if (_windowStateBeforeFullScreen == WindowState.Normal)
            {
                Left = _boundsBeforeFullScreen.Left;
                Top = _boundsBeforeFullScreen.Top;
                Width = _boundsBeforeFullScreen.Width;
                Height = _boundsBeforeFullScreen.Height;
            }

            WindowState = _windowStateBeforeFullScreen;
            Background = SystemColors.ControlBrush;
            _viewModel.ImageDetail.SetZoom(_zoomBeforeFullScreen);
        }
    }

    private void OnImageDetailPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ImageDetailViewModel.CurrentImage))
            return;

        ClearSelection();
        RequestFit();
        UpdateQuickInfoOverlay();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control)
        {
            CropToSelection();
            e.Handled = true;
        }
        else if (e.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control)
        {
            ShowPreciseSelectionDialog();
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            ShowSlideshowSettings();
            e.Handled = true;
        }
        else if (e.Key == Key.F)
        {
            _viewModel.ImageDetail.SetZoom(1.0);
            e.Handled = true;
        }
        else if (e.Key is Key.Add or Key.OemPlus)
        {
            ZoomAtCursor(_viewModel.ImageDetail.ZoomIn);
            e.Handled = true;
        }
        else if (e.Key is Key.Subtract or Key.OemMinus)
        {
            ZoomAtCursor(_viewModel.ImageDetail.ZoomOut);
            e.Handled = true;
        }
        else if (e.Key == Key.Multiply)
        {
            RequestFit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (SelectionRectangle.Visibility == Visibility.Visible)
                ClearSelection();
            else if (_viewModel.IsFullScreen)
                _viewModel.IsFullScreen = false;
            else
                Close();
            e.Handled = true;
        }
        else if (e.Key == Key.R)
        {
            _viewModel.RotateImage(clockwise: true);
            e.Handled = true;
        }
        else if (e.Key == Key.L)
        {
            _viewModel.RotateImage(clockwise: false);
            e.Handled = true;
        }
        else if (e.Key == Key.I && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _viewModel.ShowInfoCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.I)
        {
            _quickInfoVisible = !_quickInfoVisible;
            QuickInfoBorder.Visibility = _quickInfoVisible ? Visibility.Visible : Visibility.Collapsed;
            if (_quickInfoVisible)
                UpdateQuickInfoOverlay();
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            PreviewScrollViewer.LineUp();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            PreviewScrollViewer.LineDown();
            e.Handled = true;
        }
    }

    private void UpdateQuickInfoOverlay()
    {
        if (!_quickInfoVisible)
            return;

        if (_viewModel.ThumbnailGrid.SelectedImage is not { } selected)
        {
            QuickInfoBorder.Visibility = Visibility.Collapsed;
            return;
        }

        QuickInfoText.Text = $"{selected.FileName} [{_viewModel.ThumbnailGrid.SelectedIndex + 1}/{_viewModel.ThumbnailGrid.Images.Count}]";
    }

    public void OpenFile(string path) => _viewModel.OpenFile(path);

    private void RequestFit() =>
        Dispatcher.BeginInvoke(new Action(FitImageToViewport), DispatcherPriority.Loaded);

    private void ShowToast(string message)
    {
        ToastBorder.BeginAnimation(OpacityProperty, null);
        ToastText.Text = message;
        ToastBorder.Opacity = 1;
        ToastBorder.Visibility = Visibility.Visible;

        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer!.Stop();

            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.4));
            fadeOut.Completed += (_, _) => ToastBorder.Visibility = Visibility.Collapsed;
            ToastBorder.BeginAnimation(OpacityProperty, fadeOut);
        };
        _toastTimer.Start();
    }

    private void FitImageToViewport()
    {
        var image = _viewModel.ImageDetail.CurrentImage;
        if (image is null || PreviewScrollViewer.ActualWidth <= 0 || PreviewScrollViewer.ActualHeight <= 0)
            return;

        var scaleX = PreviewScrollViewer.ActualWidth / image.PixelWidth;
        var scaleY = PreviewScrollViewer.ActualHeight / image.PixelHeight;
        var scale = Math.Min(scaleX, scaleY);

        // V normálním okně menší obrázek nikdy nezvětšovat nad 100 % - jen zmenšit, pokud je
        // větší než okno. Ve fullscreen (po ENTER) zůstává původní chování (fit i se zvětšením).
        if (!_viewModel.IsFullScreen)
            scale = Math.Min(scale, 1.0);

        _viewModel.ImageDetail.SetZoom(scale);
    }

    private void PreviewScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_viewModel.ImageDetail.CurrentImage is null)
            return;

        e.Handled = true;
        ZoomAtCursor(e.Delta > 0 ? _viewModel.ImageDetail.ZoomIn : _viewModel.ImageDetail.ZoomOut);
    }

    private void ZoomAtCursor(Action zoomAction)
    {
        if (_viewModel.ImageDetail.CurrentImage is null)
            return;

        var oldZoom = _viewModel.ImageDetail.ZoomFactor;
        var viewportPoint = Mouse.GetPosition(PreviewScrollViewer);
        var contentPoint = Mouse.GetPosition(ImageHost);

        zoomAction();

        var newZoom = _viewModel.ImageDetail.ZoomFactor;
        if (Math.Abs(newZoom - oldZoom) < double.Epsilon)
            return;

        var scale = newZoom / oldZoom;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            PreviewScrollViewer.ScrollToHorizontalOffset(contentPoint.X * scale - viewportPoint.X);
            PreviewScrollViewer.ScrollToVerticalOffset(contentPoint.Y * scale - viewportPoint.Y);
        }), DispatcherPriority.Loaded);
    }

    private void ImageHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.ImageDetail.CurrentImage is null)
            return;

        _selectionStart = e.GetPosition(ImageHost);
        SelectionRectangle.Visibility = Visibility.Visible;
        SetHandlesVisibility(Visibility.Visible);
        Canvas.SetLeft(SelectionRectangle, _selectionStart.Value.X);
        Canvas.SetTop(SelectionRectangle, _selectionStart.Value.Y);
        SelectionRectangle.Width = 0;
        SelectionRectangle.Height = 0;
        UpdateSelectionHandles();
        ImageHost.CaptureMouse();
    }

    private void ImageHost_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.ImageDetail.CurrentImage is null)
            return;

        _panStart = e.GetPosition(PreviewScrollViewer);
        _panStartHorizontalOffset = PreviewScrollViewer.HorizontalOffset;
        _panStartVerticalOffset = PreviewScrollViewer.VerticalOffset;
        ImageHost.CaptureMouse();
        ImageHost.Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void ImageHost_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        _panStart = null;
        ImageHost.Cursor = Cursors.Arrow;
        ImageHost.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void ImageHost_MouseMove(object sender, MouseEventArgs e)
    {
        if (_panStart is { } panStart)
        {
            if (e.RightButton != MouseButtonState.Pressed)
            {
                _panStart = null;
                ImageHost.Cursor = Cursors.Arrow;
                ImageHost.ReleaseMouseCapture();
                return;
            }

            var panCurrent = e.GetPosition(PreviewScrollViewer);
            PreviewScrollViewer.ScrollToHorizontalOffset(_panStartHorizontalOffset - (panCurrent.X - panStart.X));
            PreviewScrollViewer.ScrollToVerticalOffset(_panStartVerticalOffset - (panCurrent.Y - panStart.Y));
            return;
        }

        if (_selectionStart is not { } start || e.LeftButton != MouseButtonState.Pressed)
            return;

        var current = e.GetPosition(ImageHost);
        var x = Math.Clamp(current.X, 0, ImageHost.ActualWidth);
        var y = Math.Clamp(current.Y, 0, ImageHost.ActualHeight);

        double left, top, width, height;
        if (_viewModel.SelectionAspectRatio is { } ratio)
        {
            (left, top, width, height) = ApplyAspectRatio(start.X, start.Y, x, y, ratio);
        }
        else
        {
            left = Math.Min(start.X, x);
            top = Math.Min(start.Y, y);
            width = Math.Abs(x - start.X);
            height = Math.Abs(y - start.Y);
        }

        Canvas.SetLeft(SelectionRectangle, left);
        Canvas.SetTop(SelectionRectangle, top);
        SelectionRectangle.Width = width;
        SelectionRectangle.Height = height;
        UpdateSelectionHandles();
    }

    private static (double Left, double Top, double Width, double Height) ApplyAspectRatio(
        double anchorX, double anchorY, double pointX, double pointY, double ratio)
    {
        var rawWidth = Math.Abs(pointX - anchorX);
        var rawHeight = Math.Abs(pointY - anchorY);

        double width, height;
        if (rawHeight <= 0 || rawWidth / ratio >= rawHeight)
        {
            width = rawWidth;
            height = width / ratio;
        }
        else
        {
            height = rawHeight;
            width = height * ratio;
        }

        var left = pointX >= anchorX ? anchorX : anchorX - width;
        var top = pointY >= anchorY ? anchorY : anchorY - height;
        return (left, top, width, height);
    }

    private void ImageHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _selectionStart = null;
        ImageHost.ReleaseMouseCapture();
    }

    private void SelectionHandle_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is not Thumb thumb || thumb.Tag is not string tag)
            return;

        var left = Canvas.GetLeft(SelectionRectangle);
        var top = Canvas.GetTop(SelectionRectangle);
        var width = SelectionRectangle.Width;
        var height = SelectionRectangle.Height;

        var dx = e.HorizontalChange;
        var dy = e.VerticalChange;
        var ratio = _viewModel.SelectionAspectRatio;

        if (ratio is { } r && TryGetCornerAnchor(tag, left, top, width, height, out var anchorX, out var anchorY, out var pointX, out var pointY))
        {
            pointX += dx;
            pointY += dy;
            (left, top, width, height) = ApplyAspectRatio(anchorX, anchorY, pointX, pointY, r);
        }
        else
        {
            switch (tag)
            {
                case "TopLeft":
                    left += dx; width -= dx;
                    top += dy; height -= dy;
                    break;
                case "Top":
                    top += dy; height -= dy;
                    break;
                case "TopRight":
                    top += dy; height -= dy;
                    width += dx;
                    break;
                case "Right":
                    width += dx;
                    break;
                case "BottomRight":
                    width += dx; height += dy;
                    break;
                case "Bottom":
                    height += dy;
                    break;
                case "BottomLeft":
                    left += dx; width -= dx;
                    height += dy;
                    break;
                case "Left":
                    left += dx; width -= dx;
                    break;
            }
        }

        const double minSize = 4;
        left = Math.Clamp(left, 0, ImageHost.ActualWidth - minSize);
        top = Math.Clamp(top, 0, ImageHost.ActualHeight - minSize);
        width = Math.Clamp(width, minSize, ImageHost.ActualWidth - left);
        height = Math.Clamp(height, minSize, ImageHost.ActualHeight - top);

        Canvas.SetLeft(SelectionRectangle, left);
        Canvas.SetTop(SelectionRectangle, top);
        SelectionRectangle.Width = width;
        SelectionRectangle.Height = height;

        UpdateSelectionHandles();
        e.Handled = true;
    }

    private static bool TryGetCornerAnchor(string tag, double left, double top, double width, double height,
        out double anchorX, out double anchorY, out double pointX, out double pointY)
    {
        switch (tag)
        {
            case "TopLeft":
                anchorX = left + width; anchorY = top + height;
                pointX = left; pointY = top;
                return true;
            case "TopRight":
                anchorX = left; anchorY = top + height;
                pointX = left + width; pointY = top;
                return true;
            case "BottomRight":
                anchorX = left; anchorY = top;
                pointX = left + width; pointY = top + height;
                return true;
            case "BottomLeft":
                anchorX = left + width; anchorY = top;
                pointX = left; pointY = top + height;
                return true;
            default:
                anchorX = anchorY = pointX = pointY = 0;
                return false;
        }
    }

    private void UpdateSelectionHandles()
    {
        var left = Canvas.GetLeft(SelectionRectangle);
        var top = Canvas.GetTop(SelectionRectangle);
        var width = SelectionRectangle.Width;
        var height = SelectionRectangle.Height;
        var right = left + width;
        var bottom = top + height;
        var midX = left + width / 2;
        var midY = top + height / 2;

        PositionHandle(HandleTopLeft, left, top);
        PositionHandle(HandleTop, midX, top);
        PositionHandle(HandleTopRight, right, top);
        PositionHandle(HandleRight, right, midY);
        PositionHandle(HandleBottomRight, right, bottom);
        PositionHandle(HandleBottom, midX, bottom);
        PositionHandle(HandleBottomLeft, left, bottom);
        PositionHandle(HandleLeft, left, midY);

        var zoom = _viewModel.ImageDetail.ZoomFactor;
        var pixelWidth = (int)Math.Round(width / zoom);
        var pixelHeight = (int)Math.Round(height / zoom);
        _viewModel.SelectionSizeText = $"Výběr: {pixelWidth} × {pixelHeight} px";
    }

    private static void PositionHandle(FrameworkElement handle, double x, double y)
    {
        Canvas.SetLeft(handle, x - handle.Width / 2);
        Canvas.SetTop(handle, y - handle.Height / 2);
    }

    private void SetHandlesVisibility(Visibility visibility)
    {
        HandleTopLeft.Visibility = visibility;
        HandleTop.Visibility = visibility;
        HandleTopRight.Visibility = visibility;
        HandleRight.Visibility = visibility;
        HandleBottomRight.Visibility = visibility;
        HandleBottom.Visibility = visibility;
        HandleBottomLeft.Visibility = visibility;
        HandleLeft.Visibility = visibility;
    }

    private void ClearSelection()
    {
        _selectionStart = null;
        SelectionRectangle.Visibility = Visibility.Collapsed;
        SelectionRectangle.Width = 0;
        SelectionRectangle.Height = 0;
        SetHandlesVisibility(Visibility.Collapsed);
        _viewModel.SelectionSizeText = string.Empty;
    }

    private void PreciseSelection_Click(object sender, RoutedEventArgs e) => ShowPreciseSelectionDialog();

    private void Slideshow_Click(object sender, RoutedEventArgs e) => ShowSlideshowSettings();

    private void ShowSlideshowSettings()
    {
        if (_viewModel.ThumbnailGrid.Images.Count == 0)
            return;

        var settings = _settingsStore.Load();
        var dialog = new SlideshowSettingsDialog(settings) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        settings.SlideshowDurationSeconds = dialog.DurationSeconds;
        settings.SlideshowTransition = dialog.Transition;
        settings.SlideshowDynamicZoom = dialog.DynamicZoom;
        settings.SlideshowDynamicZoomStrength = dialog.DynamicZoomStrength;
        settings.SlideshowStopAtLast = dialog.StopAtLast;
        _settingsStore.Save(settings);

        var paths = _viewModel.ThumbnailGrid.Images.Select(i => i.FullPath).ToList();
        var startIndex = Math.Max(_viewModel.ThumbnailGrid.SelectedIndex, 0);

        var slideshow = new SlideshowWindow(paths, startIndex, dialog.DurationSeconds, dialog.Transition, dialog.DynamicZoom, dialog.DynamicZoomStrength, dialog.StopAtLast, _imageLoader)
        {
            Owner = this
        };
        slideshow.ShowDialog();
    }

    private void ShowPreciseSelectionDialog()
    {
        if (_viewModel.ImageDetail.CurrentImage is not { } image)
            return;

        var settings = _settingsStore.Load();
        int defaultX, defaultY, defaultWidth, defaultHeight;

        if (SelectionRectangle.Visibility == Visibility.Visible)
        {
            var zoom = _viewModel.ImageDetail.ZoomFactor;
            defaultX = (int)Math.Round(Canvas.GetLeft(SelectionRectangle) / zoom);
            defaultY = (int)Math.Round(Canvas.GetTop(SelectionRectangle) / zoom);
            defaultWidth = (int)Math.Round(SelectionRectangle.Width / zoom);
            defaultHeight = (int)Math.Round(SelectionRectangle.Height / zoom);
        }
        else
        {
            defaultX = settings.LastSelectionX ?? 0;
            defaultY = settings.LastSelectionY ?? 0;
            defaultWidth = settings.LastSelectionWidth ?? image.PixelWidth;
            defaultHeight = settings.LastSelectionHeight ?? image.PixelHeight;
        }

        var dialog = new PreciseSelectionDialog(image.PixelWidth, image.PixelHeight, defaultX, defaultY, defaultWidth, defaultHeight)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true)
            return;

        SetSelectionFromImageRect(dialog.ResultX, dialog.ResultY, dialog.ResultWidth, dialog.ResultHeight);

        settings.LastSelectionX = dialog.ResultX;
        settings.LastSelectionY = dialog.ResultY;
        settings.LastSelectionWidth = dialog.ResultWidth;
        settings.LastSelectionHeight = dialog.ResultHeight;
        _settingsStore.Save(settings);
    }

    private void SetSelectionFromImageRect(int x, int y, int width, int height)
    {
        var zoom = _viewModel.ImageDetail.ZoomFactor;

        SelectionRectangle.Visibility = Visibility.Visible;
        SetHandlesVisibility(Visibility.Visible);
        Canvas.SetLeft(SelectionRectangle, x * zoom);
        Canvas.SetTop(SelectionRectangle, y * zoom);
        SelectionRectangle.Width = width * zoom;
        SelectionRectangle.Height = height * zoom;
        UpdateSelectionHandles();
    }

    private void CropToSelection()
    {
        if (_viewModel.ImageDetail.CurrentImage is not { } image)
            return;
        if (SelectionRectangle.Visibility != Visibility.Visible)
            return;
        if (SelectionRectangle.Width < 2 || SelectionRectangle.Height < 2)
            return;

        var zoom = _viewModel.ImageDetail.ZoomFactor;
        var left = Canvas.GetLeft(SelectionRectangle);
        var top = Canvas.GetTop(SelectionRectangle);

        var x = (int)Math.Round(left / zoom);
        var y = (int)Math.Round(top / zoom);
        var width = (int)Math.Round(SelectionRectangle.Width / zoom);
        var height = (int)Math.Round(SelectionRectangle.Height / zoom);

        x = Math.Clamp(x, 0, image.PixelWidth - 1);
        y = Math.Clamp(y, 0, image.PixelHeight - 1);
        width = Math.Clamp(width, 1, image.PixelWidth - x);
        height = Math.Clamp(height, 1, image.PixelHeight - y);

        var cropped = new CroppedBitmap(image, new Int32Rect(x, y, width, height));
        cropped.Freeze();

        ClearSelection();
        _viewModel.ImageDetail.ShowCropped(cropped);
        RequestFit();
    }
}
