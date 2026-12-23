using System.Collections.Generic;
using System.Windows;
using AcomaView.ViewModels;

namespace AcomaView.Views;

public partial class InfoListWindow : Window
{
    public InfoListWindow(string title, IReadOnlyList<InfoRow> rows)
    {
        InitializeComponent();
        Title = title;
        RowsList.ItemsSource = rows;
    }

    public InfoListWindow(string title, IReadOnlyList<InfoRow> rows, string exifButtonLabel, Action onShowExif)
        : this(title, rows)
    {
        ExifButton.Content = exifButtonLabel;
        ExifButton.Visibility = Visibility.Visible;
        ExifButton.Click += (_, _) => onShowExif();
    }
}
