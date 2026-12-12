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

        var peaks = _peaks.Length > 0 ? _peaks : Placeholder(72);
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

    private static float[] Placeholder(int count)
    {
        var result = new float[count];
        for (var i = 0; i < count; i++)
        {
            var env = Math.Sin(i / (double)(count - 1) * Math.PI);
            var noise = Math.Abs(Math.Sin(i * 12.9898) * 43758.5453) % 1.0;
            result[i] = (float)(0.16 + env * (0.34 + noise * 0.46));
        }
        return result;
    }
}
