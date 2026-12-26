using System.Windows;

namespace UvrNative.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        SettingsStore.Load();
        var dark = WindowsEffects.AppsUseDark();
        var settingsTheme = SettingsStore.GetString("ui_theme", "");
        if (!string.IsNullOrWhiteSpace(settingsTheme))
            dark = !SettingsSchema.IsLightTheme(settingsTheme);
        var theme = Environment.GetEnvironmentVariable("UVR_UI_THEME")?.ToLowerInvariant();
        if (theme == "dark") dark = true;
        else if (theme == "light") dark = false;

        ThemeManager.Apply(dark, WindowsEffects.SystemAccent());
        base.OnStartup(e);
    }
}
