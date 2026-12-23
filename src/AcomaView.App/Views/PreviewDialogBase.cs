using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using AcomaView.ViewModels;

namespace AcomaView.Views;

public abstract class PreviewDialogBase : Window
{
    private BitmapSource? _originalImage;
    private ImageDetailViewModel? _imageDetail;
    private ToggleButton? _showOriginalToggle;
    private bool _restored;

    protected void InitializePreview(BitmapSource originalImage, ImageDetailViewModel imageDetail, ToggleButton showOriginalToggle)
    {
        _originalImage = originalImage;
        _imageDetail = imageDetail;
        _showOriginalToggle = showOriginalToggle;

        showOriginalToggle.Checked += (_, _) => RefreshPreview();
        showOriginalToggle.Unchecked += (_, _) => RefreshPreview();
        Closed += (_, _) => RestoreOriginal();
    }

    protected abstract BitmapSource ComputePreview();

    protected void RefreshPreview()
    {
        if (_imageDetail is null || _originalImage is null)
            return;

        var showOriginal = _showOriginalToggle?.IsChecked == true;
        _imageDetail.SetPreview(showOriginal ? _originalImage : SafeComputePreview());
    }

    private BitmapSource SafeComputePreview()
    {
        try
        {
            return ComputePreview();
        }
        catch
        {
            return _originalImage!;
        }
    }

    private void RestoreOriginal()
    {
        if (_restored || _imageDetail is null || _originalImage is null)
            return;

        _restored = true;
        _imageDetail.SetPreview(_originalImage);
    }
}
