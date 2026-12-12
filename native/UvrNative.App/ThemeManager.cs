using System.Windows;
using System.Windows.Media;

namespace UvrNative.App;

public static class ThemeManager
{
    public static bool IsDark { get; private set; } = true;

    public static void Apply(bool dark, Color accent)
    {
        IsDark = dark;
        if (dark)
            accent = Mix(accent, Colors.White, 0.22);

        var accentText = Luminance(accent) > 0.52 ? Color.FromRgb(0x10, 0x10, 0x10) : Colors.White;
        var accentHover = Luminance(accent) > 0.5 ? Mix(accent, Colors.Black, 0.08) : Mix(accent, Colors.White, 0.10);
        var accentPressed = Luminance(accent) > 0.5 ? Mix(accent, Colors.Black, 0.16) : Mix(accent, Colors.White, 0.18);

        var r = Application.Current.Resources;
        if (dark)
        {
            Set(r, "WindowBrush", "#202020");
            Set(r, "SidebarBrush", "#1c1c1c");
            Set(r, "SurfaceBrush", "#2b2b2b");
            Set(r, "Surface2Brush", "#252525");
            Set(r, "RaisedBrush", "#2f2f2f");
            Set(r, "LineBrush", "#3a3a3a");
            Set(r, "LineSoftBrush", "#343434");
            Set(r, "TextBrush", "#ffffff");
            Set(r, "Text2Brush", "#c9c9c9");
            Set(r, "Text3Brush", "#9c9c9c");
            Set(r, "HoverBrush", "#3a3a3a");
            Set(r, "DisabledBrush", "#383838");
            Set(r, "InstrumentalBrush", "#8fb4ff");
            Set(r, "InstrumentalSoftBrush", "#2a3550");
            Set(r, "DrumsBrush", "#f0a35e");
            Set(r, "BassBrush", "#8fb4ff");
            Set(r, "OtherBrush", "#b7a6ff");
            Set(r, "DangerBrush", "#ff99a4");
        }
        else
        {
            Set(r, "WindowBrush", "#f3f3f3");
            Set(r, "SidebarBrush", "#ffffff");
            Set(r, "SurfaceBrush", "#ffffff");
            Set(r, "Surface2Brush", "#f7f7f7");
            Set(r, "RaisedBrush", "#f5f9ff");
            Set(r, "LineBrush", "#e0e0e0");
            Set(r, "LineSoftBrush", "#e8e8e8");
            Set(r, "TextBrush", "#1a1a1a");
            Set(r, "Text2Brush", "#5c5c5c");
            Set(r, "Text3Brush", "#8a8a8a");
            Set(r, "HoverBrush", "#ececec");
            Set(r, "DisabledBrush", "#e8e8e8");
            Set(r, "InstrumentalBrush", "#4f6fd8");
            Set(r, "InstrumentalSoftBrush", "#e7edfb");
            Set(r, "DrumsBrush", "#b5651d");
            Set(r, "BassBrush", "#4f6fd8");
            Set(r, "OtherBrush", "#6b5ac8");
            Set(r, "DangerBrush", "#c42b1c");
        }

        r["AccentBrush"] = new SolidColorBrush(accent);
        r["AccentHoverBrush"] = new SolidColorBrush(accentHover);
        r["AccentPressedBrush"] = new SolidColorBrush(accentPressed);
        r["AccentTextBrush"] = new SolidColorBrush(accentText);
        r["AccentSoftBrush"] = new SolidColorBrush(WithAlpha(accent, 36));
        r["AccentLineBrush"] = new SolidColorBrush(WithAlpha(accent, 90));
    }

    private static void Set(ResourceDictionary r, string key, string hex)
    {
        r[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static double Luminance(Color c) =>
        0.2126 * c.R / 255.0 + 0.7152 * c.G / 255.0 + 0.0722 * c.B / 255.0;

    private static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }
}
