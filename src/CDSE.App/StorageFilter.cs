using CommunityToolkit.Mvvm.ComponentModel;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class StorageFilter(string name, ushort? Bag = null, bool Other = false, ItemSource? Source = null, uint? Owner = null, bool Currency = false) : ObservableObject
{
    public string Name => Tr.Text(name);
    public void RefreshLanguage() => OnPropertyChanged(nameof(Label));
    public ushort? Bag { get; } = Bag;
    public bool Other { get; } = Other;
    public ItemSource? Source { get; } = Source;
    public uint? Owner { get; } = Owner;
    public bool Currency { get; } = Currency;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Label))] private int count;
    public string Label => $"{Name} ({Count:N0})";
}
