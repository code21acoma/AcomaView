using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AcomaView.Core.Models;
using AcomaView.Core.Services;

namespace AcomaView.Views;

public partial class SlideshowWindow : Window
{
    private const double KenBurnsBaseScaleDelta = 0.12;
    private const double KenBurnsBasePan = 26;
    private const double TransitionSeconds = 0.7;

    private readonly IImageLoader _imageLoader;
    private readonly IReadOnlyList<string> _imagePaths;
    private readonly double _durationSeconds;
    private readonly SlideshowTransitionType _transition;
    private readonly bool _dynamicZoom;
    private readonly double _dynamicZoomStrength;
    private readonly bool _stopAtLast;
    private readonly DispatcherTimer _timer;
    private readonly Layer[] _layers;

    private int _currentIndex;
    private int _frontIndex;
    private bool _panDirection;

    private sealed record Layer(
        Grid Container, Image Image,
        ScaleTransform ContainerScale, TranslateTransform Slide,
        ScaleTransform ImageScale, TranslateTransform Pan);

    public SlideshowWindow(
        IReadOnlyList<string> imagePaths,
        int startIndex,
        double durationSeconds,
        SlideshowTransitionType transition,
        bool dynamicZoom,
        double dynamicZoomStrength,
        bool stopAtLast,
        IImageLoader imageLoader)
    {
        InitializeComponent();

        _imagePaths = imagePaths;
        _durationSeconds = durationSeconds;
        _transition = transition;
        _dynamicZoom = dynamicZoom;
        _dynamicZoomStrength = dynamicZoomStrength;
        _stopAtLast = stopAtLast;
        _imageLoader = imageLoader;
        _currentIndex = startIndex >= 0 && startIndex < imagePaths.Count ? startIndex : 0;

        _layers =
        [
            new Layer(ContainerA, ImageA, ContainerScaleA, SlideTranslateA, ScaleA, PanA),
            new Layer(ContainerB, ImageB, ContainerScaleB, SlideTranslateB, ScaleB, PanB)
        ];

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(durationSeconds) };
        _timer.Tick += async (_, _) => await AdvanceAsync();

        var bounds = MonitorHelper.GetCurrentMonitorBoundsInDips(this);
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;

        Loaded += async (_, _) => await ShowFirstAsync();
        Closed += (_, _) => _timer.Stop();
    }

    private async Task ShowFirstAsync()
    {
        var layer = _layers[_frontIndex];
        layer.Image.Source = await LoadAsync(_imagePaths[_currentIndex]);
        ApplyKenBurns(layer);
        layer.Container.Opacity = 1;

        _timer.Start();
    }

    private async Task AdvanceAsync()
    {
        if (_stopAtLast && _currentIndex >= _imagePaths.Count - 1)
        {
            _timer.Stop();
            return;
        }

        _currentIndex = (_currentIndex + 1) % _imagePaths.Count;
        await TransitionToAsync(_currentIndex);
    }

    private async Task TransitionToAsync(int index)
    {
        var bitmap = await LoadAsync(_imagePaths[index]);
        if (bitmap is null)
            return;

        var incoming = _layers[1 - _frontIndex];
        var outgoing = _layers[_frontIndex];

        incoming.Image.Source = bitmap;
        ApplyKenBurns(incoming);

        ResetContainerTransform(incoming);
        ResetContainerTransform(outgoing);
        Panel.SetZIndex(incoming.Container, 1);
        Panel.SetZIndex(outgoing.Container, 0);

        switch (_transition)
        {
            case SlideshowTransitionType.Fade:
                incoming.Container.Opacity = 0;
                Animate(incoming.Container, UIElement.OpacityProperty, 0, 1, TransitionSeconds);
                Animate(outgoing.Container, UIElement.OpacityProperty, 1, 0, TransitionSeconds);
                break;

            case SlideshowTransitionType.Slide:
                incoming.Container.Opacity = 1;
                incoming.Slide.X = RootGrid.ActualWidth;
                Animate(incoming.Slide, TranslateTransform.XProperty, RootGrid.ActualWidth, 0, TransitionSeconds);
                Animate(outgoing.Slide, TranslateTransform.XProperty, 0, -RootGrid.ActualWidth, TransitionSeconds);
                break;

            case SlideshowTransitionType.SlideVertical:
                incoming.Container.Opacity = 1;
                incoming.Slide.Y = RootGrid.ActualHeight;
                Animate(incoming.Slide, TranslateTransform.YProperty, RootGrid.ActualHeight, 0, TransitionSeconds);
                Animate(outgoing.Slide, TranslateTransform.YProperty, 0, -RootGrid.ActualHeight, TransitionSeconds);
                break;

            case SlideshowTransitionType.ZoomFade:
                incoming.Container.Opacity = 0;
                incoming.ContainerScale.ScaleX = 1.08;
                incoming.ContainerScale.ScaleY = 1.08;
                Animate(incoming.Container, UIElement.OpacityProperty, 0, 1, TransitionSeconds);
                Animate(incoming.ContainerScale, ScaleTransform.ScaleXProperty, 1.08, 1.0, TransitionSeconds);
                Animate(incoming.ContainerScale, ScaleTransform.ScaleYProperty, 1.08, 1.0, TransitionSeconds);
                Animate(outgoing.Container, UIElement.OpacityProperty, 1, 0, TransitionSeconds);
                break;

            default:
                incoming.Container.Opacity = 1;
                outgoing.Container.Opacity = 0;
                break;
        }

        _frontIndex = 1 - _frontIndex;
    }

    private static void ResetContainerTransform(Layer layer)
    {
        layer.Slide.BeginAnimation(TranslateTransform.XProperty, null);
        layer.Slide.BeginAnimation(TranslateTransform.YProperty, null);
        layer.ContainerScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        layer.ContainerScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        layer.Slide.X = 0;
        layer.Slide.Y = 0;
        layer.ContainerScale.ScaleX = 1;
        layer.ContainerScale.ScaleY = 1;
    }

    private void ApplyKenBurns(Layer layer)
    {
        layer.ImageScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        layer.ImageScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        layer.Pan.BeginAnimation(TranslateTransform.XProperty, null);
        layer.Pan.BeginAnimation(TranslateTransform.YProperty, null);

        if (!_dynamicZoom)
        {
            layer.ImageScale.ScaleX = 1;
            layer.ImageScale.ScaleY = 1;
            layer.Pan.X = 0;
            layer.Pan.Y = 0;
            return;
        }

        _panDirection = !_panDirection;
        var maxPan = KenBurnsBasePan * _dynamicZoomStrength;
        var panX = _panDirection ? maxPan : -maxPan;
        var panY = _panDirection ? -maxPan * 0.6 : maxPan * 0.6;
        var maxScale = 1.0 + KenBurnsBaseScaleDelta * _dynamicZoomStrength;
        var duration = _durationSeconds + 1.2;

        layer.ImageScale.ScaleX = 1.0;
        layer.ImageScale.ScaleY = 1.0;
        layer.Pan.X = panX;
        layer.Pan.Y = panY;

        var ease = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
        Animate(layer.ImageScale, ScaleTransform.ScaleXProperty, 1.0, maxScale, duration, ease);
        Animate(layer.ImageScale, ScaleTransform.ScaleYProperty, 1.0, maxScale, duration, ease);
        Animate(layer.Pan, TranslateTransform.XProperty, panX, 0, duration, ease);
        Animate(layer.Pan, TranslateTransform.YProperty, panY, 0, duration, ease);
    }

    private async Task<BitmapSource?> LoadAsync(string path)
    {
        try
        {
            return await _imageLoader.LoadAsync(path, decodePixelWidth: 1920);
        }
        catch
        {
            return null;
        }
    }

    private static void Animate(IAnimatable target, DependencyProperty property, double from, double to, double seconds, IEasingFunction? ease = null)
    {
        var animation = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { EasingFunction = ease };
        target.BeginAnimation(property, animation);
    }

    private async void Window_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.Right:
                _timer.Stop();
                _currentIndex = (_currentIndex + 1) % _imagePaths.Count;
                await TransitionToAsync(_currentIndex);
                _timer.Start();
                break;
            case Key.Left:
                _timer.Stop();
                _currentIndex = (_currentIndex - 1 + _imagePaths.Count) % _imagePaths.Count;
                await TransitionToAsync(_currentIndex);
                _timer.Start();
                break;
            case Key.Space:
                if (_timer.IsEnabled)
                    _timer.Stop();
                else
                    _timer.Start();
                break;
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => Close();
}
