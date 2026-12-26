using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace UvrNative.App;

public sealed class MixFileRow : INotifyPropertyChanged
{
    private int _weight = 1;

    public MixFileRow(string filePath, int weight = 1)
    {
        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        Folder = Path.GetDirectoryName(filePath) ?? "";
        _weight = Math.Clamp(weight, 1, 10);
    }

    public string FilePath { get; }
    public string FileName { get; }
    public string Folder { get; }
    public IReadOnlyList<int> WeightOptions { get; } = Enumerable.Range(1, 10).ToArray();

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

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
