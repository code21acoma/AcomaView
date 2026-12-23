using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcomaView.Core.Services;

namespace AcomaView.Views;

public partial class SharpenDialog : Window
{
    private const int PreviewMaxDimension = 800;

    private readonly IImageEditor _imageEditor;
    private readonly BitmapSource _previewSourceImage;
    private bool _initialized;

    public double Amount { get; private set; }

    public SharpenDialog(BitmapSource originalImage, IImageEditor imageEditor)
    {
        _imageEditor = imageEditor;
        _previewSourceImage = CreateDownscaled(originalImage, PreviewMaxDimension);

        InitializeComponent();
        _initialized = true;

        OriginalImageControl.Source = _previewSourceImage;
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

    private void RefreshPreview()
    {
        if (!_initialized)
            return;

        PreviewImageControl.Source = _imageEditor.Sharpen(_previewSourceImage, AmountSlider.Value);
    }

    private void AmountSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => RefreshPreview();

    private void AmountMinus_Click(object sender, RoutedEventArgs e) =>
        AmountSlider.Value = Math.Clamp(AmountSlider.Value - 0.1, AmountSlider.Minimum, AmountSlider.Maximum);

    private void AmountPlus_Click(object sender, RoutedEventArgs e) =>
        AmountSlider.Value = Math.Clamp(AmountSlider.Value + 0.1, AmountSlider.Minimum, AmountSlider.Maximum);

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Amount = AmountSlider.Value;
        DialogResult = true;
    }
}
