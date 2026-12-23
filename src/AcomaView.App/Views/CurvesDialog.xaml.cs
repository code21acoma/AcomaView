using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AcomaView.Core.Services;

namespace AcomaView.Views;

public partial class CurvesDialog : Window
{
    private const int PreviewMaxDimension = 800;
    private const double CanvasSize = 280;
    private const double PointRadius = 5;

    private readonly IImageEditor _imageEditor;
    private readonly BitmapSource _previewSourceImage;
    private readonly List<Point> _controlPoints = [new Point(0, 0), new Point(255, 255)];

    private int _draggedIndex = -1;
    private bool _initialized;

    public IReadOnlyList<Point> ControlPoints => _controlPoints;

    public CurvesDialog(BitmapSource originalImage, IImageEditor imageEditor)
    {
        _imageEditor = imageEditor;
        _previewSourceImage = CreateDownscaled(originalImage, PreviewMaxDimension);

        InitializeComponent();
        _initialized = true;

        OriginalImageControl.Source = _previewSourceImage;
        RedrawCurve();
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

    private static Point ToCanvas(Point imagePoint) =>
        new(imagePoint.X / 255.0 * CanvasSize, CanvasSize - imagePoint.Y / 255.0 * CanvasSize);

    private static Point ToImage(Point canvasPoint) => new(
        Math.Clamp(canvasPoint.X / CanvasSize * 255.0, 0, 255),
        Math.Clamp((CanvasSize - canvasPoint.Y) / CanvasSize * 255.0, 0, 255));

    private void RedrawCurve()
    {
        var lut = _imageEditor.BuildCurveLut(_controlPoints);
        var polylinePoints = new PointCollection();
        for (var x = 0; x <= 255; x += 2)
            polylinePoints.Add(ToCanvas(new Point(x, lut[x])));
        polylinePoints.Add(ToCanvas(new Point(255, lut[255])));
        CurvePolyline.Points = polylinePoints;

        var toRemove = CurveCanvas.Children.OfType<Ellipse>().ToList();
        foreach (var marker in toRemove)
            CurveCanvas.Children.Remove(marker);

        foreach (var p in _controlPoints)
        {
            var canvasPoint = ToCanvas(p);
            var ellipse = new Ellipse
            {
                Width = PointRadius * 2,
                Height = PointRadius * 2,
                Fill = Brushes.White,
                Stroke = Brushes.DodgerBlue,
                StrokeThickness = 2
            };
            Canvas.SetLeft(ellipse, canvasPoint.X - PointRadius);
            Canvas.SetTop(ellipse, canvasPoint.Y - PointRadius);
            CurveCanvas.Children.Add(ellipse);
        }
    }

    private void RefreshPreview()
    {
        if (!_initialized)
            return;

        PreviewImageControl.Source = _imageEditor.ApplyCurve(_previewSourceImage, _controlPoints);
    }

    private int FindNearbyPointIndex(Point canvasPoint)
    {
        for (var i = 0; i < _controlPoints.Count; i++)
        {
            var p = ToCanvas(_controlPoints[i]);
            if ((p - canvasPoint).Length <= PointRadius + 5)
                return i;
        }
        return -1;
    }

    private void CurveCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var canvasPoint = e.GetPosition(CurveCanvas);
        var index = FindNearbyPointIndex(canvasPoint);

        if (index < 0)
        {
            var imagePoint = ToImage(canvasPoint);
            _controlPoints.Add(imagePoint);
            _controlPoints.Sort((a, b) => a.X.CompareTo(b.X));
            index = _controlPoints.IndexOf(imagePoint);
            RedrawCurve();
            RefreshPreview();
        }

        _draggedIndex = index;
        CurveCanvas.CaptureMouse();
    }

    private void CurveCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggedIndex < 0 || e.LeftButton != MouseButtonState.Pressed)
            return;

        var imagePoint = ToImage(e.GetPosition(CurveCanvas));
        var isEndpoint = _draggedIndex == 0 || _draggedIndex == _controlPoints.Count - 1;
        var x = isEndpoint ? _controlPoints[_draggedIndex].X : imagePoint.X;

        if (_draggedIndex > 0)
            x = Math.Max(x, _controlPoints[_draggedIndex - 1].X + 1);
        if (_draggedIndex < _controlPoints.Count - 1)
            x = Math.Min(x, _controlPoints[_draggedIndex + 1].X - 1);

        _controlPoints[_draggedIndex] = new Point(x, imagePoint.Y);

        RedrawCurve();
        RefreshPreview();
    }

    private void CurveCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _draggedIndex = -1;
        CurveCanvas.ReleaseMouseCapture();
    }

    private void CurveCanvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var index = FindNearbyPointIndex(e.GetPosition(CurveCanvas));
        if (index > 0 && index < _controlPoints.Count - 1)
        {
            _controlPoints.RemoveAt(index);
            RedrawCurve();
            RefreshPreview();
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _controlPoints.Clear();
        _controlPoints.Add(new Point(0, 0));
        _controlPoints.Add(new Point(255, 255));
        RedrawCurve();
        RefreshPreview();
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
