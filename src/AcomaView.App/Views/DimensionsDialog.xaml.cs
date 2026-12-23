using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcomaView.Core.Services;
using AcomaView.ViewModels;

namespace AcomaView.Views;

public enum DimensionsDialogMode
{
    Resize,
    CanvasSize
}

public partial class DimensionsDialog : PreviewDialogBase
{
    private readonly IImageEditor _imageEditor;
    private readonly BitmapSource _originalImage;
    private readonly DimensionsDialogMode _mode;

    public int ResultWidth { get; private set; }
    public int ResultHeight { get; private set; }

    public DimensionsDialog(string title, string widthLabel, string heightLabel, BitmapSource originalImage,
        IImageEditor imageEditor, ImageDetailViewModel imageDetail, DimensionsDialogMode mode)
    {
        InitializeComponent();
        Title = title;
        WidthLabel.Text = widthLabel;
        HeightLabel.Text = heightLabel;
        WidthBox.Text = originalImage.PixelWidth.ToString();
        HeightBox.Text = originalImage.PixelHeight.ToString();

        _originalImage = originalImage;
        _imageEditor = imageEditor;
        _mode = mode;

        InitializePreview(originalImage, imageDetail, ShowOriginalToggle);
        RefreshPreview();
    }

    protected override BitmapSource ComputePreview()
    {
        if (!int.TryParse(WidthBox.Text, out var width) || width <= 0 ||
            !int.TryParse(HeightBox.Text, out var height) || height <= 0)
            return _originalImage;

        return _mode == DimensionsDialogMode.Resize
            ? _imageEditor.Resize(_originalImage, width, height)
            : _imageEditor.ChangeCanvasSize(_originalImage, width, height, Colors.White);
    }

    private void Dimension_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => RefreshPreview();

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(WidthBox.Text, out var width) || width <= 0 ||
            !int.TryParse(HeightBox.Text, out var height) || height <= 0)
        {
            MessageBox.Show("Zadejte platná kladná celá čísla.", "Chyba", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ResultWidth = width;
        ResultHeight = height;
        DialogResult = true;
    }
}
