using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using AcomaView.Core.Models;
using AcomaView.Core.Services;
using AcomaView.Core.Settings;
using Microsoft.Win32;

namespace AcomaView.Views;

public partial class BatchConvertDialog : Window
{
    private readonly IFileSystemBrowser _fileSystemBrowser;
    private readonly IImageLoader _imageLoader;
    private readonly IImageEditor _imageEditor;
    private readonly ISettingsStore _settingsStore;

    private CancellationTokenSource? _cancellationTokenSource;
    private bool _isRunning;

    public BatchConvertDialog(IFileSystemBrowser fileSystemBrowser, IImageLoader imageLoader, IImageEditor imageEditor, ISettingsStore settingsStore)
    {
        InitializeComponent();
        _fileSystemBrowser = fileSystemBrowser;
        _imageLoader = imageLoader;
        _imageEditor = imageEditor;
        _settingsStore = settingsStore;

        var settings = _settingsStore.Load();
        SourceFolderBox.Text = settings.LastBatchConvertSourceFolder ?? string.Empty;
        OutputFolderBox.Text = settings.LastBatchConvertOutputFolder ?? string.Empty;
        TargetDimensionBox.Text = settings.LastBatchConvertTargetDimension.ToString();
        JpegQualitySlider.Value = settings.LastBatchConvertJpegQuality;
        SelectComboItem(FormatCombo, settings.LastBatchConvertFormat);
        SelectComboItem(TiffCompressionCombo, settings.LastBatchConvertTiffCompression);
        if (string.Equals(settings.LastBatchConvertDimensionMode, "Width", StringComparison.OrdinalIgnoreCase))
            WidthModeRadio.IsChecked = true;
        UpdateFormatOptionsVisibility();
        UpdateDimensionLabel();
    }

    private static void SelectComboItem(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem { } comboItem && string.Equals(comboItem.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = comboItem;
                return;
            }
        }

        combo.SelectedIndex = 0;
    }

    private void SourceFolderBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(OutputFolderBox.Text) && Directory.Exists(SourceFolderBox.Text))
            OutputFolderBox.Text = Path.Combine(SourceFolderBox.Text, "converted");
    }

    private void BrowseSourceFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Zdrojová složka" };
        if (Directory.Exists(SourceFolderBox.Text))
            dialog.InitialDirectory = SourceFolderBox.Text;

        if (dialog.ShowDialog(this) == true)
            SourceFolderBox.Text = dialog.FolderName;
    }

    private void BrowseOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Cílová složka" };
        if (Directory.Exists(OutputFolderBox.Text))
            dialog.InitialDirectory = OutputFolderBox.Text;

        if (dialog.ShowDialog(this) == true)
            OutputFolderBox.Text = dialog.FolderName;
    }

    private void FormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateFormatOptionsVisibility();

    private void DimensionMode_Checked(object sender, RoutedEventArgs e) => UpdateDimensionLabel();

    private bool IsHeightMode() => HeightModeRadio.IsChecked == true;

    private void UpdateDimensionLabel()
    {
        // Za běhu InitializeComponent() vyvolá nastavení IsChecked="True" v XAML tuto událost
        // dřív, než se přiřadí pole pro ostatní x:Name prvky - v tu chvíli není co aktualizovat.
        if (TargetDimensionLabel is null)
            return;

        TargetDimensionLabel.Text = IsHeightMode()
            ? "Cílová výška (px), šířka se dopočítá podle poměru stran:"
            : "Cílová šířka (px), výška se dopočítá podle poměru stran:";
    }

    private void UpdateFormatOptionsVisibility()
    {
        var format = SelectedFormat();
        JpegQualityPanel.Visibility = format == "Jpeg" ? Visibility.Visible : Visibility.Collapsed;
        TiffCompressionPanel.Visibility = format == "Tiff" ? Visibility.Visible : Visibility.Collapsed;
    }

    private string SelectedFormat() => (FormatCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Jpeg";

    private string SelectedTiffCompression() => (TiffCompressionCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Lzw";

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            _cancellationTokenSource?.Cancel();
            return;
        }

        var sourceFolder = SourceFolderBox.Text.Trim();
        var outputFolder = OutputFolderBox.Text.Trim();

        if (!Directory.Exists(sourceFolder))
        {
            MessageBox.Show("Zadaná zdrojová složka neexistuje.", "Chyba", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(outputFolder))
        {
            MessageBox.Show("Zadejte cílovou složku.", "Chyba", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(TargetDimensionBox.Text, out var targetDimension) || targetDimension <= 0)
        {
            MessageBox.Show("Zadejte platný cílový rozměr v pixelech.", "Chyba", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var heightMode = IsHeightMode();
        var format = SelectedFormat();
        var jpegQuality = (int)Math.Round(JpegQualitySlider.Value);
        var tiffCompression = SelectedTiffCompression();

        SaveSettings(sourceFolder, outputFolder, targetDimension, heightMode, format, jpegQuality, tiffCompression);

        Directory.CreateDirectory(outputFolder);

        var images = _fileSystemBrowser.EnumerateImages(sourceFolder).ToList();
        if (images.Count == 0)
        {
            StatusText.Text = "Ve zvolené složce nebyly nalezeny žádné podporované obrázky.";
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        var token = _cancellationTokenSource.Token;

        _isRunning = true;
        StartButton.Content = "Zrušit";
        ProgressBar.Maximum = images.Count;
        ProgressBar.Value = 0;

        var converted = 0;
        var failed = 0;

        // Více fotek najednou, ale omezeně - každá rozbalená 12Mpx fotka zabere desítky MB.
        using var gate = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount / 2, 1, 4));

        // Soubory se stejným cílem (foto.jpg a foto.png) se zpracují po sobě, ne souběžně.
        async Task ConvertGroupAsync(IGrouping<string, ImageFile> group)
        {
            foreach (var image in group)
            {
                await gate.WaitAsync(token);
                try
                {
                    StatusText.Text = $"Zpracovává se ({converted + failed + 1}/{images.Count}): {image.FileName}";

                    var bitmap = await _imageLoader.LoadAsync(image.FullPath, cancellationToken: token);
                    await Task.Run(() =>
                    {
                        var resized = ResizeToTargetDimension(bitmap, targetDimension, heightMode);
                        SaveConverted(resized, group.Key, format, jpegQuality, tiffCompression);
                    }, token);
                    converted++;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failed++;
                    StatusText.Text = $"Soubor {image.FileName} se nepodařilo zpracovat: {ex.Message}";
                }
                finally
                {
                    gate.Release();
                }

                ProgressBar.Value = converted + failed;
            }
        }

        try
        {
            await Task.WhenAll(images
                .GroupBy(image => BuildDestinationPath(outputFolder, image.FileName, format), StringComparer.OrdinalIgnoreCase)
                .Select(ConvertGroupAsync)
                .ToList());

            StatusText.Text = failed == 0
                ? $"Hotovo. Převedeno souborů: {converted}."
                : $"Hotovo. Převedeno: {converted}, selhalo: {failed}.";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = $"Zrušeno. Převedeno souborů: {converted}.";
        }
        finally
        {
            _isRunning = false;
            StartButton.Content = "Spustit";
            _cancellationTokenSource = null;
        }
    }

    private void SaveSettings(string sourceFolder, string outputFolder, int targetDimension, bool heightMode, string format, int jpegQuality, string tiffCompression)
    {
        var settings = _settingsStore.Load();
        settings.LastBatchConvertSourceFolder = sourceFolder;
        settings.LastBatchConvertOutputFolder = outputFolder;
        settings.LastBatchConvertTargetDimension = targetDimension;
        settings.LastBatchConvertDimensionMode = heightMode ? "Height" : "Width";
        settings.LastBatchConvertFormat = format;
        settings.LastBatchConvertJpegQuality = jpegQuality;
        settings.LastBatchConvertTiffCompression = tiffCompression;
        _settingsStore.Save(settings);
    }

    // "Zmenšení" - cílí jen na zmenšení, ne zvětšení: obrázek, jehož řízený rozměr už je menší
    // nebo roven cílové hodnotě, se ponechá beze změny rozměrů (jen se případně přeuloží do jiného formátu).
    private BitmapSource ResizeToTargetDimension(BitmapSource source, int targetDimension, bool heightMode)
    {
        var currentDimension = heightMode ? source.PixelHeight : source.PixelWidth;
        if (currentDimension <= targetDimension)
            return source;

        var scale = targetDimension / (double)currentDimension;
        var targetWidth = heightMode ? (int)Math.Round(source.PixelWidth * scale) : targetDimension;
        var targetHeight = heightMode ? targetDimension : (int)Math.Round(source.PixelHeight * scale);
        return _imageEditor.Resize(source, Math.Max(targetWidth, 1), Math.Max(targetHeight, 1));
    }

    private static string BuildDestinationPath(string outputFolder, string originalFileName, string format)
    {
        var extension = format switch
        {
            "Jpeg" => ".jpg",
            "Png" => ".png",
            "Bmp" => ".bmp",
            "Gif" => ".gif",
            "Tiff" => ".tiff",
            _ => ".jpg"
        };

        var baseName = Path.GetFileNameWithoutExtension(originalFileName);
        return Path.Combine(outputFolder, baseName + extension);
    }

    private static void SaveConverted(BitmapSource image, string path, string format, int jpegQuality, string tiffCompression)
    {
        BitmapEncoder encoder = format switch
        {
            "Jpeg" => new JpegBitmapEncoder { QualityLevel = Math.Clamp(jpegQuality, 1, 100) },
            "Bmp" => new BmpBitmapEncoder(),
            "Gif" => new GifBitmapEncoder(),
            "Tiff" => new TiffBitmapEncoder { Compression = ParseTiffCompression(tiffCompression) },
            _ => new PngBitmapEncoder()
        };
        encoder.Frames.Add(BitmapFrame.Create(image));

        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static TiffCompressOption ParseTiffCompression(string value) => value switch
    {
        "None" => TiffCompressOption.None,
        "Zip" => TiffCompressOption.Zip,
        _ => TiffCompressOption.Lzw
    };

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        _cancellationTokenSource?.Cancel();
        Close();
    }
}
