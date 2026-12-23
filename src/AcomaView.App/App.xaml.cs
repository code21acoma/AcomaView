using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using AcomaView.ViewModels;
using AcomaView.Views;
using AcomaView.Core.Services;

namespace AcomaView;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        FixWebBrowserRenderingMode();

        var services = new ServiceCollection();
        services.AddSingleton<IFileSystemBrowser, FileSystemBrowser>();
        services.AddSingleton<IImageLoader, ImageLoader>();
        services.AddSingleton<IMetadataReader, MetadataReader>();
        services.AddSingleton<IImageEditor, ImageEditor>();
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<IEbookService, EbookService>();
        services.AddSingleton<IDjvuService, DjvuService>();
        services.AddTransient<ThumbnailGridViewModel>();
        services.AddTransient<ImageDetailViewModel>();
        services.AddTransient<MainViewModel>();
        services.AddTransient<MainWindow>();

        _serviceProvider = services.BuildServiceProvider();

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();

        // Soubor otevřený při startu (argument/přetažení na ikonu) se otevírá AŽ PO zobrazení
        // hlavního okna - jinak by "foreground lock" trik níže (určený pro hlavní okno) sebral
        // fokus zpátky z čerstvě otevřeného okna čtečky.
        Window frontWindow = mainWindow;
        if (e.Args.Length > 0 && File.Exists(e.Args[0]))
        {
            var readerWindow = OpenStartupFile(e.Args[0], mainWindow);
            if (readerWindow is not null)
                frontWindow = readerWindow;
        }

        WindowActivation.BringToFront(frontWindow);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }

    private Window? OpenStartupFile(string path, MainWindow mainWindow)
    {
        var ebookService = _serviceProvider!.GetRequiredService<IEbookService>();
        var djvuService = _serviceProvider!.GetRequiredService<IDjvuService>();

        try
        {
            if (ebookService.IsSupported(path))
            {
                var document = ebookService.Open(path);
                var readerWindow = new EbookReaderWindow(document);
                readerWindow.Show();
                return readerWindow;
            }

            if (djvuService.IsSupported(path))
            {
                var book = djvuService.Open(path);
                var readerWindow = new DjvuReaderWindow(book);
                readerWindow.Show();
                return readerWindow;
            }

            mainWindow.OpenFile(path);
            return null;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Soubor se nepodařilo otevřít: {ex.Message}", "Chyba", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
    }

    private static void FixWebBrowserRenderingMode()
    {
        try
        {
            var exeName = Path.GetFileName(Environment.ProcessPath ?? "AcomaView.exe");
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION");
            key?.SetValue(exeName, 11001, Microsoft.Win32.RegistryValueKind.DWord);
        }
        catch
        {
            // Bez přístupu k registru se čtečka e-knih spokojí se starším (IE7) vykreslováním.
        }
    }
}

