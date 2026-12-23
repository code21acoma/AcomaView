using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using AcomaView.Core.Models;
using AcomaView.Core.Services;
using AcomaView.Views;

namespace AcomaView.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private const string ImageFileFilter =
        "Obrázky|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tiff|Všechny soubory|*.*";

    private readonly IMetadataReader _metadataReader;
    private readonly IImageEditor _imageEditor;
    private readonly ISettingsStore _settingsStore;
    private readonly IEbookService _ebookService;
    private readonly IDjvuService _djvuService;
    private readonly IFileSystemBrowser _fileSystemBrowser;
    private readonly IImageLoader _imageLoader;

    public ThumbnailGridViewModel ThumbnailGrid { get; }
    public ImageDetailViewModel ImageDetail { get; }

    [ObservableProperty]
    private bool _isFullScreen;

    [ObservableProperty]
    private double? _selectionAspectRatio;

    [ObservableProperty]
    private string _selectionSizeText = string.Empty;

    public bool IsRatioFree => SelectionAspectRatio is null;
    public bool IsRatio1x1 => IsRatio(1.0);
    public bool IsRatio4x3 => IsRatio(4.0 / 3.0);
    public bool IsRatio3x2 => IsRatio(3.0 / 2.0);
    public bool IsRatio16x9 => IsRatio(16.0 / 9.0);
    public bool IsRatio9x16 => IsRatio(9.0 / 16.0);
    public bool IsRatio5x4 => IsRatio(5.0 / 4.0);

    private bool IsRatio(double value) => SelectionAspectRatio is { } r && Math.Abs(r - value) < 0.0001;

    partial void OnSelectionAspectRatioChanged(double? value)
    {
        OnPropertyChanged(nameof(IsRatioFree));
        OnPropertyChanged(nameof(IsRatio1x1));
        OnPropertyChanged(nameof(IsRatio4x3));
        OnPropertyChanged(nameof(IsRatio3x2));
        OnPropertyChanged(nameof(IsRatio16x9));
        OnPropertyChanged(nameof(IsRatio9x16));
        OnPropertyChanged(nameof(IsRatio5x4));
    }

    public string WindowTitle =>
        ThumbnailGrid.SelectedImage is { } selected ? $"{selected.FileName} — AcomaView" : "AcomaView";

    public event EventHandler? ZoomFitRequested;
    public event EventHandler<string>? ToastRequested;

    private string? _lastShownImagePath;

    public MainViewModel(ThumbnailGridViewModel thumbnailGrid, ImageDetailViewModel imageDetail, IMetadataReader metadataReader, IImageEditor imageEditor, ISettingsStore settingsStore, IEbookService ebookService, IDjvuService djvuService, IFileSystemBrowser fileSystemBrowser, IImageLoader imageLoader)
    {
        ThumbnailGrid = thumbnailGrid;
        ImageDetail = imageDetail;
        _metadataReader = metadataReader;
        _imageEditor = imageEditor;
        _settingsStore = settingsStore;
        _ebookService = ebookService;
        _djvuService = djvuService;
        _fileSystemBrowser = fileSystemBrowser;
        _imageLoader = imageLoader;

        ThumbnailGrid.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName != nameof(ThumbnailGridViewModel.SelectedImage))
                return;

            OnPropertyChanged(nameof(WindowTitle));

            if (ThumbnailGrid.SelectedImage is { } selected)
            {
                if (!string.Equals(selected.FullPath, _lastShownImagePath, StringComparison.OrdinalIgnoreCase))
                {
                    _lastShownImagePath = selected.FullPath;
                    await ImageDetail.ShowAsync(selected.FullPath);
                    ZoomFit();

                    if (ReferenceEquals(selected, ThumbnailGrid.SelectedImage))
                        PrefetchNeighbors();
                }
                else
                {
                    // Po dotažení výpisu složky na pozadí se sousedé teprve objeví.
                    PrefetchNeighbors();
                }
            }
            else
            {
                _lastShownImagePath = null;
                ImageDetail.Clear();
            }
        };
    }

    public void OpenFile(string path) => ThumbnailGrid.OpenFile(path);

    private void PrefetchNeighbors()
    {
        var count = ThumbnailGrid.Images.Count;
        if (count < 2)
            return;

        var index = ThumbnailGrid.SelectedIndex;
        ImageDetail.Prefetch(
            ThumbnailGrid.Images[(index - 1 + count) % count].FullPath,
            ThumbnailGrid.Images[(index + 1) % count].FullPath);
    }

    [RelayCommand]
    private void BrowseFile()
    {
        var dialog = new OpenFileDialog { Filter = ImageFileFilter };
        if (dialog.ShowDialog() == true)
            OpenFile(dialog.FileName);
    }

    [RelayCommand]
    private void OpenEbook()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "E-knihy a DjVu|*.epub;*.fb2;*.mobi;*.prc;*.azw;*.pdb;*.djvu;*.djv|Všechny soubory|*.*"
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            if (_djvuService.IsSupported(dialog.FileName))
            {
                var book = _djvuService.Open(dialog.FileName);
                var djvuWindow = new DjvuReaderWindow(book) { Owner = Application.Current.MainWindow };
                djvuWindow.Show();
                WindowActivation.BringToFront(djvuWindow);
                return;
            }

            var document = _ebookService.Open(dialog.FileName);
            var window = new EbookReaderWindow(document) { Owner = Application.Current.MainWindow };
            window.Show();
            WindowActivation.BringToFront(window);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Soubor se nepodařilo otevřít: {ex.Message}", "Chyba", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private void ShowBatchConvertDialog()
    {
        var dialog = new BatchConvertDialog(_fileSystemBrowser, _imageLoader, _imageEditor, _settingsStore)
        {
            Owner = Application.Current.MainWindow
        };
        dialog.Show();
    }

    [RelayCommand]
    private void Save()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;
        if (ThumbnailGrid.SelectedImage is not { } selected)
            return;

        try
        {
            SaveToFile(image, selected.FullPath);
            ToastRequested?.Invoke(this, $"Obrázek byl uložen: {selected.FileName}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"Soubor se nepodařilo uložit: {ex.Message}", "Chyba", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private void SaveFileAs()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new SaveFileDialog
        {
            Filter = "PNG|*.png|JPEG|*.jpg|Bitmap|*.bmp|GIF|*.gif|TIFF|*.tiff",
            FileName = ThumbnailGrid.SelectedImage?.FileName
        };
        if (dialog.ShowDialog() != true)
            return;

        SaveToFile(image, dialog.FileName!);
    }

    private static void SaveToFile(BitmapSource image, string path)
    {
        BitmapEncoder encoder = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" or ".jfif" => new JpegBitmapEncoder(),
            ".bmp" => new BmpBitmapEncoder(),
            ".gif" => new GifBitmapEncoder(),
            ".tiff" or ".tif" => new TiffBitmapEncoder(),
            _ => new PngBitmapEncoder()
        };
        encoder.Frames.Add(BitmapFrame.Create(image));

        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    [RelayCommand]
    private void CopyImage()
    {
        if (ImageDetail.CurrentImage is { } image)
            Clipboard.SetImage(image);
    }

    [RelayCommand]
    private void PasteImage()
    {
        if (!Clipboard.ContainsImage())
            return;

        var image = Clipboard.GetImage();
        if (image is null)
            return;

        image.Freeze();
        ImageDetail.ShowCropped(image);
        ZoomFit();
    }

    [RelayCommand]
    private void ShowInfo()
    {
        if (ThumbnailGrid.SelectedImage is not { } selected)
            return;

        var rows = new List<InfoRow>
        {
            new("Soubor", selected.FileName),
            new("Typ souboru", selected.FileTypeText),
            new("Komprese", selected.CompressionText),
            new("Rozlišení", ImageDetail.ResolutionText),
            new("Velikost", selected.FileSizeText),
            new("Změněno", selected.ModifiedText)
        };

        var window = new InfoListWindow(
            $"Informace — {selected.FileName}",
            rows,
            "Zobrazit EXIF...",
            () => ShowExif(selected));

        window.Owner = Application.Current.MainWindow;
        window.Show();
    }

    private void ShowExif(ImageItemViewModel selected)
    {
        var exifRows = _metadataReader.ReadAll(selected.FullPath)
            .Select(kv => new InfoRow(kv.Key, kv.Value))
            .OrderBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (exifRows.Count == 0)
            exifRows.Add(new InfoRow("—", "Žádná EXIF data nejsou k dispozici"));

        var window = new InfoListWindow($"EXIF — {selected.FileName}", exifRows);
        window.Owner = Application.Current.MainWindow;
        window.Show();
    }

    [RelayCommand]
    private void DeleteFile()
    {
        if (ThumbnailGrid.SelectedImage is not { } selected)
            return;

        var result = MessageBox.Show(
            $"Opravdu chcete trvale smazat soubor \"{selected.FileName}\"?",
            "Smazat obrázek",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (result != MessageBoxResult.Yes)
            return;

        try
        {
            File.Delete(selected.FullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"Soubor se nepodařilo smazat: {ex.Message}", "Chyba", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        ThumbnailGrid.RemoveCurrent();
    }

    [RelayCommand]
    private void ZoomIn() => ImageDetail.ZoomIn();

    [RelayCommand]
    private void ZoomOut() => ImageDetail.ZoomOut();

    [RelayCommand]
    private void ZoomFit() => ZoomFitRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ZoomActualSize() => ImageDetail.SetZoom(1.0);

    [RelayCommand]
    private void PreviousImage() => ThumbnailGrid.SelectPrevious();

    [RelayCommand]
    private void NextImage() => ThumbnailGrid.SelectNext();

    [RelayCommand]
    private void ToggleFullScreen() => IsFullScreen = !IsFullScreen;

    [RelayCommand]
    private void Undo() => ImageDetail.Undo();

    [RelayCommand]
    private void Redo() => ImageDetail.Redo();

    [RelayCommand]
    private void SetSelectionAspectRatio(string? ratioText)
    {
        SelectionAspectRatio = ratioText switch
        {
            "1:1" => 1.0,
            "4:3" => 4.0 / 3.0,
            "3:2" => 3.0 / 2.0,
            "16:9" => 16.0 / 9.0,
            "9:16" => 9.0 / 16.0,
            "5:4" => 5.0 / 4.0,
            _ => null
        };
    }

    public void RotateImage(bool clockwise) => ApplyEdit(img => _imageEditor.Rotate90(img, clockwise));

    [RelayCommand]
    private void RotateRight() => RotateImage(clockwise: true);

    [RelayCommand]
    private void RotateLeft() => RotateImage(clockwise: false);

    [RelayCommand]
    private void ShowRotateDialog()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var settings = _settingsStore.Load();
        var dialog = new RotateDialog(image, _imageEditor, ImageDetail, settings.LastRotateDegrees, settings.LastRotateCropToMaxRect)
        {
            Owner = Application.Current.MainWindow
        };
        if (dialog.ShowDialog() == true)
        {
            settings.LastRotateDegrees = dialog.Degrees;
            settings.LastRotateCropToMaxRect = dialog.CropToMaxRect;
            _settingsStore.Save(settings);

            ApplyEdit(img =>
            {
                var rotated = _imageEditor.Rotate(img, dialog.Degrees);
                if (!dialog.CropToMaxRect)
                    return rotated;

                var rect = _imageEditor.ComputeMaxCropAfterRotate(img.PixelWidth, img.PixelHeight, dialog.Degrees);
                return _imageEditor.Crop(rotated, rect);
            });
        }
    }

    [RelayCommand]
    private void ShowResizeDialog()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new DimensionsDialog(
            "Změnit velikost", "Nová šířka (px):", "Nová výška (px):",
            image, _imageEditor, ImageDetail, DimensionsDialogMode.Resize)
        {
            Owner = Application.Current.MainWindow
        };

        if (dialog.ShowDialog() == true)
            ApplyEdit(img => _imageEditor.Resize(img, dialog.ResultWidth, dialog.ResultHeight));
    }

    [RelayCommand]
    private void ShowCanvasSizeDialog()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new DimensionsDialog(
            "Velikost plátna", "Nová šířka plátna (px):", "Nová výška plátna (px):",
            image, _imageEditor, ImageDetail, DimensionsDialogMode.CanvasSize)
        {
            Owner = Application.Current.MainWindow
        };

        if (dialog.ShowDialog() == true)
            ApplyEdit(img => _imageEditor.ChangeCanvasSize(img, dialog.ResultWidth, dialog.ResultHeight, Colors.White));
    }

    [RelayCommand]
    private void ConvertToGrayscale()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new SimplePreviewDialog("Převést na stupně šedi", image, _imageEditor.ToGrayscale, ImageDetail)
        {
            Owner = Application.Current.MainWindow
        };

        if (dialog.ShowDialog() == true)
            ApplyEdit(_ => dialog.Result);
    }

    [RelayCommand]
    private void InvertColors()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new SimplePreviewDialog("Negativ", image, _imageEditor.Invert, ImageDetail)
        {
            Owner = Application.Current.MainWindow
        };

        if (dialog.ShowDialog() == true)
            ApplyEdit(_ => dialog.Result);
    }

    [RelayCommand]
    private void ShowColorAdjustmentDialog()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new ColorAdjustmentDialog(image, _imageEditor) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() == true && dialog.Result is { } adjustment)
            ApplyEdit(img => _imageEditor.AdjustColors(img, adjustment));
    }

    [RelayCommand]
    private void Sharpen()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new SharpenDialog(image, _imageEditor) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() == true)
            ApplyEdit(img => _imageEditor.Sharpen(img, dialog.Amount));
    }

    [RelayCommand]
    private void ShowCurvesDialog()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new CurvesDialog(image, _imageEditor) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() == true)
            ApplyEdit(img => _imageEditor.ApplyCurve(img, dialog.ControlPoints));
    }

    [RelayCommand]
    private void ShowHistogramDialog()
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var dialog = new HistogramDialog(image, _imageEditor) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() == true && dialog.Result is { } levels)
            ApplyEdit(img => _imageEditor.ApplyLevels(img, levels));
    }

    private void ApplyEdit(Func<BitmapSource, BitmapSource> transform)
    {
        if (ImageDetail.CurrentImage is not { } image)
            return;

        var result = transform(image);
        ImageDetail.ShowCropped(result);
        ZoomFit();
    }

    [RelayCommand]
    private void Exit() => Application.Current.Shutdown();
}
