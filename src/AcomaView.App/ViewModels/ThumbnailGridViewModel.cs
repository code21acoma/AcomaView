using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using AcomaView.Core.Models;
using AcomaView.Core.Services;

namespace AcomaView.ViewModels;

public partial class ThumbnailGridViewModel : ObservableObject
{
    private readonly IFileSystemBrowser _fileSystemBrowser;

    public ObservableCollection<ImageItemViewModel> Images { get; } = new();

    [ObservableProperty]
    private string? _currentFolder;

    [ObservableProperty]
    private int _selectedIndex = -1;

    public ImageItemViewModel? SelectedImage =>
        SelectedIndex >= 0 && SelectedIndex < Images.Count ? Images[SelectedIndex] : null;

    public string CountText =>
        Images.Count == 0 ? string.Empty : $"{SelectedIndex + 1} / {Images.Count}";

    public ThumbnailGridViewModel(IFileSystemBrowser fileSystemBrowser)
    {
        _fileSystemBrowser = fileSystemBrowser;
    }

    public void OpenFile(string filePath)
    {
        var folder = Path.GetDirectoryName(filePath);
        if (folder is null)
            return;

        CurrentFolder = folder;
        Images.Clear();

        // Zobrazit požadovaný soubor okamžitě - zbytek složky (a náhledy) se dotáhne na pozadí,
        // jinak by u velkých adresářů čekání na výpis + spuštění stovek náhledů zdrželo i tu jednu fotku, co chce uživatel vidět hned.
        var info = new FileInfo(filePath);
        var initialFile = new ImageFile
        {
            FullPath = info.FullName,
            FileName = info.Name,
            SizeBytes = info.Exists ? info.Length : 0,
            LastModifiedUtc = info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue
        };

        var initialItem = new ImageItemViewModel(initialFile);
        Images.Add(initialItem);
        SelectedIndex = 0;

        _ = LoadFolderInBackgroundAsync(folder, filePath);
    }

    private async Task LoadFolderInBackgroundAsync(string folder, string initialFilePath)
    {
        var files = await Task.Run(() => _fileSystemBrowser.EnumerateImages(folder).ToList());

        var previousIndex = SelectedIndex;
        Images.Clear();

        foreach (var file in files)
            Images.Add(new ImageItemViewModel(file));

        var index = -1;
        for (var i = 0; i < Images.Count; i++)
        {
            if (string.Equals(Images[i].FullPath, initialFilePath, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        var newIndex = index >= 0 ? index : (Images.Count > 0 ? 0 : -1);
        if (newIndex == previousIndex)
        {
            OnPropertyChanged(nameof(SelectedImage));
            OnPropertyChanged(nameof(CountText));
        }
        else
        {
            SelectedIndex = newIndex;
        }
    }

    public void SelectNext()
    {
        if (Images.Count == 0)
            return;

        SelectedIndex = (SelectedIndex + 1) % Images.Count;
    }

    public void SelectPrevious()
    {
        if (Images.Count == 0)
            return;

        SelectedIndex = SelectedIndex <= 0 ? Images.Count - 1 : SelectedIndex - 1;
    }

    public void RemoveCurrent()
    {
        if (SelectedIndex < 0 || SelectedIndex >= Images.Count)
            return;

        var removeIndex = SelectedIndex;
        Images.RemoveAt(removeIndex);

        var newIndex = Images.Count == 0 ? -1 : Math.Min(removeIndex, Images.Count - 1);
        if (newIndex == SelectedIndex)
        {
            OnPropertyChanged(nameof(SelectedImage));
            OnPropertyChanged(nameof(CountText));
        }
        else
        {
            SelectedIndex = newIndex;
        }
    }

    partial void OnSelectedIndexChanged(int value)
    {
        OnPropertyChanged(nameof(SelectedImage));
        OnPropertyChanged(nameof(CountText));
    }
}
