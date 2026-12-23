using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcomaView.Core.Services;
using AcomaView.ViewModels;

namespace AcomaView.Views;

public partial class RotateDialog : PreviewDialogBase
{
    private readonly IImageEditor _imageEditor;
    private readonly BitmapSource _originalImage;

    public double Degrees { get; private set; }
    public bool CropToMaxRect { get; private set; }

    public RotateDialog(BitmapSource originalImage, IImageEditor imageEditor, ImageDetailViewModel imageDetail, double defaultDegrees, bool defaultCropToMaxRect)
    {
        InitializeComponent();
        _originalImage = originalImage;
        _imageEditor = imageEditor;

        DegreesBox.Text = defaultDegrees.ToString("0.##", CultureInfo.InvariantCulture);
        CropToMaxRectCheck.IsChecked = defaultCropToMaxRect;

        InitializePreview(originalImage, imageDetail, ShowOriginalToggle);
        RefreshPreview();
    }

    protected override BitmapSource ComputePreview()
    {
        var degrees = TryParseDegrees(out var value) ? value : 0;
        var rotated = _imageEditor.Rotate(_originalImage, degrees);

        if (CropToMaxRectCheck.IsChecked != true)
            return rotated;

        var cropRect = _imageEditor.ComputeMaxCropAfterRotate(_originalImage.PixelWidth, _originalImage.PixelHeight, degrees);
        return DrawCropOverlay(rotated, cropRect);
    }

    private static BitmapSource DrawCropOverlay(BitmapSource rotated, Int32Rect rect)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(rotated, new Rect(0, 0, rotated.PixelWidth, rotated.PixelHeight));
            var pen = new Pen(Brushes.Red, Math.Max(2, rotated.PixelWidth / 400.0));
            dc.DrawRectangle(null, pen, new Rect(rect.X, rect.Y, rect.Width, rect.Height));
        }

        var rtb = new RenderTargetBitmap(rotated.PixelWidth, rotated.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    private bool TryParseDegrees(out double degrees)
    {
        var text = DegreesBox.Text.Replace(',', '.').Trim();
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out degrees);
    }

    private void DegreesBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => RefreshPreview();

    private void CropOption_Changed(object sender, RoutedEventArgs e) => RefreshPreview();

    private void DegreesMinus_Click(object sender, RoutedEventArgs e) => StepDegrees(-0.1);

    private void DegreesPlus_Click(object sender, RoutedEventArgs e) => StepDegrees(0.1);

    private void StepDegrees(double delta)
    {
        var degrees = TryParseDegrees(out var value) ? value : 0;
        DegreesBox.Text = (degrees + delta).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseDegrees(out var degrees))
        {
            MessageBox.Show("Zadejte platné číslo.", "Chyba", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Degrees = degrees;
        CropToMaxRect = CropToMaxRectCheck.IsChecked == true;
        DialogResult = true;
    }
}
