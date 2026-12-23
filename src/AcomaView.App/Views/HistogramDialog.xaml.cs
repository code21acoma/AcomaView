using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AcomaView.Core.Models;
using AcomaView.Core.Services;

namespace AcomaView.Views;

public partial class HistogramDialog : Window
{
    private const int PreviewMaxDimension = 800;
    private const double ChartWidth = 400;
    private const double ChartHeight = 150;

    private readonly IImageEditor _imageEditor;
    private readonly BitmapSource _previewSourceImage;
    private readonly int[] _histogram;

    private double _blackPoint;
    private double _whitePoint = 255;
    private string? _draggedHandle;
    private bool _initialized;

    public LevelsAdjustment? Result { get; private set; }

    public HistogramDialog(BitmapSource originalImage, IImageEditor imageEditor)
    {
        _imageEditor = imageEditor;
        _previewSourceImage = CreateDownscaled(originalImage, PreviewMaxDimension);
        _histogram = _imageEditor.ComputeHistogram(_previewSourceImage);

        InitializeComponent();
        _initialized = true;

        OriginalImageControl.Source = _previewSourceImage;
        DrawHistogram();
        RefreshPreview();
    }

    private static BitmapSource CreateDownscaled(BitmapSource source, int maxDimension)
    {
        var scale = Math.Min(1.0, maxDimension / (double)Math.Max(source.PixelWidth, source.PixelHeight));
        if (scale >= 1.0)
            return source;

        var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
        scaled.Freeze();
        return scaled;
    }

    private static double XToCanvas(double value) => value / 255.0 * ChartWidth;
    private static double CanvasToX(double canvasX) => Math.Clamp(canvasX / ChartWidth * 255.0, 0, 255);

    private void DrawHistogram()
    {
        HistogramCanvas.Children.Clear();

        var max = Math.Max(1, _histogram.Max());
        var barWidth = ChartWidth / 256.0;

        for (var i = 0; i < 256; i++)
        {
            if (_histogram[i] == 0)
                continue;

            var heightRatio = Math.Log(_histogram[i] + 1) / Math.Log(max + 1);
            var barHeight = heightRatio * ChartHeight;

            var rect = new Rectangle
            {
                Width = Math.Max(barWidth, 1),
                Height = barHeight,
                Fill = Brushes.Gray
            };
            Canvas.SetLeft(rect, i * barWidth);
            Canvas.SetTop(rect, ChartHeight - barHeight);
            HistogramCanvas.Children.Add(rect);
        }

        AddHandle(_blackPoint, Brushes.Black);
        AddHandle(_whitePoint, Brushes.White);
    }

    private void AddHandle(double value, Brush fill)
    {
        var triangle = new Polygon
        {
            Points = [new Point(0, 0), new Point(8, 10), new Point(-8, 10)],
            Fill = fill,
            Stroke = Brushes.DimGray,
            StrokeThickness = 1
        };
        Canvas.SetLeft(triangle, XToCanvas(value));
        Canvas.SetTop(triangle, ChartHeight);
        HistogramCanvas.Children.Add(triangle);
    }

    private void RefreshPreview()
    {
        if (!_initialized)
            return;

        PreviewImageControl.Source = _imageEditor.ApplyLevels(_previewSourceImage, CurrentLevels());
    }

    private LevelsAdjustment CurrentLevels() => new(
        _blackPoint, _whitePoint,
        ExposureSlider.Value, ContrastSlider.Value, HighlightsSlider.Value, ShadowsSlider.Value);

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => RefreshPreview();

    private void HistogramCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var x = e.GetPosition(HistogramCanvas).X;
        var distanceToBlack = Math.Abs(x - XToCanvas(_blackPoint));
        var distanceToWhite = Math.Abs(x - XToCanvas(_whitePoint));

        _draggedHandle = distanceToBlack <= distanceToWhite ? "Black" : "White";
        HistogramCanvas.CaptureMouse();
    }

    private void HistogramCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggedHandle is null || e.LeftButton != MouseButtonState.Pressed)
            return;

        var value = CanvasToX(e.GetPosition(HistogramCanvas).X);

        if (_draggedHandle == "Black")
            _blackPoint = Math.Min(value, _whitePoint - 1);
        else
            _whitePoint = Math.Max(value, _blackPoint + 1);

        DrawHistogram();
        RefreshPreview();
    }

    private void HistogramCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _draggedHandle = null;
        HistogramCanvas.ReleaseMouseCapture();
    }

    private static double Step(Slider slider, double step) => Math.Clamp(slider.Value + step, slider.Minimum, slider.Maximum);

    private void ExposureMinus_Click(object sender, RoutedEventArgs e) => ExposureSlider.Value = Step(ExposureSlider, -0.1);
    private void ExposurePlus_Click(object sender, RoutedEventArgs e) => ExposureSlider.Value = Step(ExposureSlider, 0.1);
    private void ContrastMinus_Click(object sender, RoutedEventArgs e) => ContrastSlider.Value = Step(ContrastSlider, -0.05);
    private void ContrastPlus_Click(object sender, RoutedEventArgs e) => ContrastSlider.Value = Step(ContrastSlider, 0.05);
    private void HighlightsMinus_Click(object sender, RoutedEventArgs e) => HighlightsSlider.Value = Step(HighlightsSlider, -0.05);
    private void HighlightsPlus_Click(object sender, RoutedEventArgs e) => HighlightsSlider.Value = Step(HighlightsSlider, 0.05);
    private void ShadowsMinus_Click(object sender, RoutedEventArgs e) => ShadowsSlider.Value = Step(ShadowsSlider, -0.05);
    private void ShadowsPlus_Click(object sender, RoutedEventArgs e) => ShadowsSlider.Value = Step(ShadowsSlider, 0.05);

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _blackPoint = 0;
        _whitePoint = 255;
        ExposureSlider.Value = 0;
        ContrastSlider.Value = 1;
        HighlightsSlider.Value = 0;
        ShadowsSlider.Value = 0;
        DrawHistogram();
        RefreshPreview();
    }

    private void Auto_Click(object sender, RoutedEventArgs e)
    {
        var min = Array.FindIndex(_histogram, c => c > 0);
        var max = Array.FindLastIndex(_histogram, c => c > 0);
        if (min < 0 || max < 0 || min >= max)
            return;

        _blackPoint = min;
        _whitePoint = max;
        DrawHistogram();
        RefreshPreview();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Result = CurrentLevels();
        DialogResult = true;
    }
}
