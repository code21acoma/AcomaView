using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcomaView.Core.Models;
using AcomaView.Core.Services;

namespace AcomaView.Views;

public partial class ColorAdjustmentDialog : Window
{
    private const int PreviewMaxDimension = 800;

    private readonly IImageEditor _imageEditor;
    private readonly BitmapSource _previewSourceImage;
    private bool _initialized;

    public ColorAdjustment? Result { get; private set; }

    public ColorAdjustmentDialog(BitmapSource originalImage, IImageEditor imageEditor)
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

        var adjustment = CurrentAdjustment();
        PreviewImageControl.Source = _imageEditor.AdjustColors(_previewSourceImage, adjustment);
    }

    private ColorAdjustment CurrentAdjustment() => new(
        BrightnessSlider.Value,
        ContrastSlider.Value,
        RedSlider.Value,
        GreenSlider.Value,
        BlueSlider.Value,
        GammaSlider.Value);

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => RefreshPreview();

    private static double Step(Slider slider, double step) => Math.Clamp(slider.Value + step, slider.Minimum, slider.Maximum);

    private void BrightnessMinus_Click(object sender, RoutedEventArgs e) => BrightnessSlider.Value = Step(BrightnessSlider, -5);
    private void BrightnessPlus_Click(object sender, RoutedEventArgs e) => BrightnessSlider.Value = Step(BrightnessSlider, 5);
    private void ContrastMinus_Click(object sender, RoutedEventArgs e) => ContrastSlider.Value = Step(ContrastSlider, -0.05);
    private void ContrastPlus_Click(object sender, RoutedEventArgs e) => ContrastSlider.Value = Step(ContrastSlider, 0.05);
    private void RedMinus_Click(object sender, RoutedEventArgs e) => RedSlider.Value = Step(RedSlider, -0.05);
    private void RedPlus_Click(object sender, RoutedEventArgs e) => RedSlider.Value = Step(RedSlider, 0.05);
    private void GreenMinus_Click(object sender, RoutedEventArgs e) => GreenSlider.Value = Step(GreenSlider, -0.05);
    private void GreenPlus_Click(object sender, RoutedEventArgs e) => GreenSlider.Value = Step(GreenSlider, 0.05);
    private void BlueMinus_Click(object sender, RoutedEventArgs e) => BlueSlider.Value = Step(BlueSlider, -0.05);
    private void BluePlus_Click(object sender, RoutedEventArgs e) => BlueSlider.Value = Step(BlueSlider, 0.05);
    private void GammaMinus_Click(object sender, RoutedEventArgs e) => GammaSlider.Value = Step(GammaSlider, -0.05);
    private void GammaPlus_Click(object sender, RoutedEventArgs e) => GammaSlider.Value = Step(GammaSlider, 0.05);

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Result = CurrentAdjustment();
        DialogResult = true;
    }
}
