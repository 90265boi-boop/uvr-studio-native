using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace UvrNative.App;

public partial class StemRowControl : UserControl
{
    private Brush _color = Brushes.DeepSkyBlue;
    private bool _active;

    public string? FilePath { get; private set; }

    public event EventHandler? PlayRequested;

    public StemRowControl()
    {
        InitializeComponent();
    }

    public void Configure(string title, Geometry icon, Brush color)
    {
        TitleText.Text = title;
        IconPath.Data = icon;
        _color = color;
        Wave.BarBrush = color;
    }

    public void SetVisible(bool visible) =>
        Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    public void SetActive(bool active)
    {
        _active = active;
        var text2 = (Brush)FindResource("Text2Brush");
        var text3 = (Brush)FindResource("Text3Brush");
        var accent = (Brush)FindResource("AccentBrush");
        var accentText = (Brush)FindResource("AccentTextBrush");
        var hover = (Brush)FindResource("HoverBrush");
        var surface2 = (Brush)FindResource("Surface2Brush");
        var lineSoft = (Brush)FindResource("LineSoftBrush");
        var raised = (Brush)FindResource("RaisedBrush");
        var accentLine = (Brush)FindResource("AccentLineBrush");

        Root.Background = active ? raised : surface2;
        Root.BorderBrush = active ? accentLine : lineSoft;
        Root.Opacity = active ? 1 : 0.66;
        IconPath.Stroke = active ? _color : text2;
        PlayButton.Background = active ? accent : hover;
        PlayIcon.Fill = active ? accentText : text3;
        PlayButton.IsEnabled = active && !string.IsNullOrWhiteSpace(FilePath);
    }

    public void SetFilePath(string? path)
    {
        FilePath = path;
        PlayButton.IsEnabled = _active && !string.IsNullOrWhiteSpace(FilePath);
    }

    public void SetTime(string text) => TimeText.Text = text;

    public void SetPeaks(float[] peaks) => Wave.SetPeaks(peaks);

    public void Reset()
    {
        SetFilePath(null);
        SetTime("");
        SetPeaks(Array.Empty<float>());
        SetActive(false);
    }

    private void PlayButton_Click(object sender, RoutedEventArgs e) =>
        PlayRequested?.Invoke(this, EventArgs.Empty);
}
