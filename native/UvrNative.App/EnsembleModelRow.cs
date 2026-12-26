using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace UvrNative.App;

public sealed record EnsembleSelection(string Name, string FilePath, bool IsInstrumental, int Weight);

public sealed class EnsembleModelRow : INotifyPropertyChanged
{
    public EnsembleModelRow(string name, string filePath, string description, bool isInstrumental,
        bool selected = false, int weight = 1)
    {
        Name = name;
        FilePath = filePath;
        Description = description;
        IsInstrumental = isInstrumental;
        _isSelected = selected;
        _weight = Math.Clamp(weight, 1, 10);
    }

    public string Name { get; }
    public string FilePath { get; }
    public string FileName => Path.GetFileName(FilePath);
    public string Description { get; }
    public bool IsInstrumental { get; }
    public IReadOnlyList<int> WeightOptions { get; } = Enumerable.Range(1, 10).ToArray();

    private bool _isSelected;
    private int _weight;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            Notify();
            Notify(nameof(WeightEnabled));
        }
    }

    public int Weight
    {
        get => _weight;
        set
        {
            var clamped = Math.Clamp(value, 1, 10);
            if (_weight == clamped) return;
            _weight = clamped;
            Notify();
        }
    }

    public bool WeightEnabled => IsSelected;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
