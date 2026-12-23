using System.Windows;
using System.Windows.Controls;
using AcomaView.Core.Models;
using AcomaView.Core.Settings;

namespace AcomaView.Views;

public partial class SlideshowSettingsDialog : Window
{
    public double DurationSeconds { get; private set; }
    public SlideshowTransitionType Transition { get; private set; }
    public bool DynamicZoom { get; private set; }
    public double DynamicZoomStrength { get; private set; }
    public bool StopAtLast { get; private set; }

    public SlideshowSettingsDialog(AppSettings settings)
    {
        InitializeComponent();

        DurationSlider.Value = settings.SlideshowDurationSeconds;
        DynamicZoomCheck.IsChecked = settings.SlideshowDynamicZoom;
        StrengthSlider.Value = settings.SlideshowDynamicZoomStrength;
        StopAtLastCheck.IsChecked = settings.SlideshowStopAtLast;

        foreach (ComboBoxItem item in TransitionCombo.Items)
        {
            if ((string)item.Tag == settings.SlideshowTransition.ToString())
            {
                TransitionCombo.SelectedItem = item;
                break;
            }
        }

        TransitionCombo.SelectedItem ??= TransitionCombo.Items[1];
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        DurationSeconds = DurationSlider.Value;
        DynamicZoom = DynamicZoomCheck.IsChecked == true;
        DynamicZoomStrength = StrengthSlider.Value;
        StopAtLast = StopAtLastCheck.IsChecked == true;

        var tag = (string)((ComboBoxItem)TransitionCombo.SelectedItem).Tag;
        Transition = Enum.Parse<SlideshowTransitionType>(tag);

        DialogResult = true;
    }
}
