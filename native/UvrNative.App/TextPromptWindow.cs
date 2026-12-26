using System.Windows;
using System.Windows.Controls;

namespace UvrNative.App;

/// <summary>Small modal prompt used for "install model from URL".</summary>
public sealed class TextPromptWindow : Window
{
    private readonly TextBox _box;

    private TextPromptWindow(string title, string hint, string initial)
    {
        Title = title;
        Width = 560;
        Height = 210;
        MinWidth = 460;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource("WindowBrush");
        FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        SourceInitialized += (_, _) => WindowsEffects.Apply(this);

        var root = new Grid { Margin = new Thickness(22, 18, 22, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var hintText = new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap };
        hintText.SetResourceReference(TextBlock.ForegroundProperty, "Text2Brush");
        hintText.SetResourceReference(StyleProperty, "Meta");
        Grid.SetRow(hintText, 0);
        root.Children.Add(hintText);

        _box = new TextBox
        {
            Text = initial,
            Height = 34,
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(8, 6, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        _box.SetResourceReference(TextBox.BackgroundProperty, "Surface2Brush");
        _box.SetResourceReference(TextBox.ForegroundProperty, "TextBrush");
        _box.SetResourceReference(TextBox.BorderBrushProperty, "LineSoftBrush");
        Grid.SetRow(_box, 1);
        root.Children.Add(_box);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        var ok = new Button { Content = "安装", Width = 96, Height = 32, Margin = new Thickness(0, 0, 8, 0) };
        ok.SetResourceReference(StyleProperty, "PrimaryButton");
        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_box.Text))
            {
                MessageBox.Show(this, "请输入模型链接。", title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            DialogResult = true;
        };
        var cancel = new Button { Content = "取消", Width = 96, Height = 32 };
        cancel.SetResourceReference(StyleProperty, "SubtleButton");
        cancel.Click += (_, _) => DialogResult = false;
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 3);
        root.Children.Add(buttons);

        Content = root;
        Loaded += (_, _) => { _box.Focus(); _box.SelectAll(); };
    }

    public static string? Prompt(Window owner, string title, string hint, string initial = "")
    {
        var window = new TextPromptWindow(title, hint, initial) { Owner = owner };
        return window.ShowDialog() == true ? window._box.Text.Trim() : null;
    }
}
