using System.Windows;
using System.Windows.Media.Imaging;
using AcomaView.ViewModels;

namespace AcomaView.Views;

public partial class SimplePreviewDialog : PreviewDialogBase
{
    private readonly BitmapSource _result;

    public BitmapSource Result => _result;

    public SimplePreviewDialog(string title, BitmapSource originalImage, Func<BitmapSource, BitmapSource> transform, ImageDetailViewModel imageDetail)
    {
        InitializeComponent();
        Title = title;
        _result = transform(originalImage);

        InitializePreview(originalImage, imageDetail, ShowOriginalToggle);
        RefreshPreview();
    }

    protected override BitmapSource ComputePreview() => _result;

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
