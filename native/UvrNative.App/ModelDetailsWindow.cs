using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace UvrNative.App;

/// <summary>Model details dialog opened by the Download Center "查看详情" button.</summary>
public sealed class ModelDetailsWindow : Window
{
    public ModelDetailsWindow(ModelRowViewModel row, Window owner)
    {
        Owner = owner;
        Title = "模型详情";
        Width = 660;
        Height = 640;
        MinWidth = 560;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)Application.Current.FindResource("WindowBrush");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        SourceInitialized += (_, _) => WindowsEffects.Apply(this);

        var grid = new Grid { Margin = new Thickness(24, 20, 24, 18) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel();
        var title = new TextBlock { Text = row.Name };
        title.SetResourceReference(StyleProperty, "PageTitle");
        header.Children.Add(title);
        var subtitle = new TextBlock { Text = row.Description, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        subtitle.SetResourceReference(StyleProperty, "Meta");
        header.Children.Add(subtitle);
        grid.Children.Add(header);

        var scroll = new ScrollViewer
        {
            Margin = new Thickness(0, 16, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var content = new StackPanel();
        scroll.Content = content;
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);

        content.Children.Add(InfoRow("模型系列", row.Family));
        content.Children.Add(InfoRow("网络 / 架构", row.Network));
        content.Children.Add(InfoRow("用途", row.UseCaseText));
        content.Children.Add(InfoRow("维护者", row.Author));
        content.Children.Add(InfoRow("许可证", row.License));
        content.Children.Add(InfoRow("原生引擎支持", row.SupportedByNative ? "支持" : "不支持"));
        if (!row.SupportedByNative)
            content.Children.Add(InfoRow("不支持原因", row.UnsupportedReason));
        content.Children.Add(InfoRow("文件名", row.FileName));
        content.Children.Add(InfoRow("状态", row.Status));
        if (!string.IsNullOrWhiteSpace(row.LocalPath))
            content.Children.Add(InfoRow("本地路径", row.LocalPath));
        if (!string.IsNullOrWhiteSpace(row.SourceUrl))
            content.Children.Add(InfoRow("模型来源", row.SourceUrl));
        if (!string.IsNullOrWhiteSpace(row.Url) && !string.Equals(row.Url, row.SourceUrl, StringComparison.OrdinalIgnoreCase))
            content.Children.Add(InfoRow("下载地址", row.Url));

        var detailsHeading = new TextBlock { Text = "说明", Margin = new Thickness(0, 16, 0, 6), FontWeight = FontWeights.SemiBold };
        detailsHeading.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        content.Children.Add(detailsHeading);

        var details = new TextBlock { Text = row.Details, TextWrapping = TextWrapping.Wrap };
        details.SetResourceReference(StyleProperty, "Meta");
        content.Children.Add(details);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
        };
        var link = !string.IsNullOrWhiteSpace(row.SourceUrl) ? row.SourceUrl : row.Url;
        if (Uri.TryCreate(link, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            buttons.Children.Add(MakeButton("打开模型页面", false, () =>
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })));
        }
        buttons.Children.Add(MakeButton("打开模型文件夹", false, () =>
        {
            Directory.CreateDirectory(ModelLocator.DownloadDir);
            Process.Start(new ProcessStartInfo("explorer.exe", ModelLocator.DownloadDir) { UseShellExecute = true });
        }));
        buttons.Children.Add(MakeButton("关闭", true, Close));
        Grid.SetRow(buttons, 2);
        grid.Children.Add(buttons);

        Content = grid;
    }

    private static FrameworkElement InfoRow(string label, string value)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var labelText = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Top };
        labelText.SetResourceReference(StyleProperty, "MetaFaint");
        row.Children.Add(labelText);

        var valueText = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
        valueText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        Grid.SetColumn(valueText, 1);
        row.Children.Add(valueText);
        return row;
    }

    private Button MakeButton(string text, bool primary, Action action)
    {
        var button = new Button
        {
            Content = text,
            Height = 34,
            MinWidth = 108,
            Margin = new Thickness(8, 0, 0, 0),
        };
        button.SetResourceReference(StyleProperty, primary ? "PrimaryButton" : "SubtleButton");
        button.Click += (_, _) => action();
        return button;
    }
}
