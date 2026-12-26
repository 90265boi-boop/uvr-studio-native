using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;

namespace UvrNative.App;

public partial class EnsembleWindow : Window
{
    public ObservableCollection<EnsembleModelRow> Rows { get; } = new();
    public List<EnsembleSelection> SelectedModels { get; private set; } = new();

    public EnsembleWindow(IEnumerable<EnsembleSelection>? initialSelection = null)
    {
        InitializeComponent();
        var selected = (initialSelection ?? Enumerable.Empty<EnsembleSelection>())
            .GroupBy(s => Path.GetFileName(s.FilePath), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var file in ModelLocator.FindAll())
        {
            if (ModelCatalog.IsDemucs(file)) continue;
            var info = ModelCatalog.FindByFileName(file);
            var name = ModelCatalog.DisplayNameForFile(file);
            var instrumental = info != null ? ModelCatalog.IsInstrumental(info.FileName) : ModelCatalog.IsInstrumental(file);
            var description = info?.Description ?? (instrumental
                ? "MDX-Net · 伴奏输出 · 2 音轨"
                : "MDX-Net · 人声输出 · 2 音轨");
            selected.TryGetValue(Path.GetFileName(file), out var existing);
            var row = new EnsembleModelRow(name, file, description, instrumental,
                existing != null, existing?.Weight ?? 1);
            row.PropertyChanged += (_, _) => UpdateCount();
            Rows.Add(row);
        }

        ModelList.ItemsSource = Rows;
        EmptyText.Visibility = Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateCount();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e) => WindowsEffects.Apply(this);

    private void UpdateCount()
    {
        var count = Rows.Count(r => r.IsSelected);
        CountText.Text = $"已选择 {count} 个模型";
        OkButton.IsEnabled = count >= 2;
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.Count(r => r.IsSelected) < 2)
        {
            MessageBox.Show(this, "请至少选择 2 个模型。", "Ensemble", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        SelectedModels = Rows.Where(r => r.IsSelected)
            .Select(r => new EnsembleSelection(r.Name, r.FilePath, r.IsInstrumental, r.Weight))
            .ToList();
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();
}
