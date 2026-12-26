using System.Windows;
using System.Windows.Media;

namespace UvrNative.App;

public sealed class WaveformControl : FrameworkElement
{
    private float[] _peaks = Array.Empty<float>();

    public Brush BarBrush { get; set; } = Brushes.DeepSkyBlue;

    public void SetPeaks(float[] peaks)
    {
        _peaks = peaks;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0)
            return;

        if (_peaks.Length == 0)
        {
            dc.PushOpacity(0.25);
            dc.DrawRoundedRectangle(BarBrush, null, new Rect(0, Math.Max(0, h / 2.0 - 1), w, 2), 1, 1);
            dc.Pop();
            return;
        }

        var peaks = _peaks;
        var n = peaks.Length;
        var gap = Math.Max(1.0, w / (n * 3.2));
        var barW = Math.Max(1.0, (w - gap * (n - 1)) / n);

        for (var i = 0; i < n; i++)
        {
            var barH = Math.Max(2.0, peaks[i] * h);
            var x = i * (barW + gap);
            var y = (h - barH) / 2.0;
            dc.DrawRoundedRectangle(BarBrush, null, new Rect(x, y, barW, barH), barW / 2, barW / 2);
        }
    }

}

