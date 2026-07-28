using CommunityToolkit.Mvvm.ComponentModel;

namespace SCMJF.Telefonia.App.ViewModels;

public sealed partial class NavigationItem(
    string title,
    string glyph,
    PageViewModel page) : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    public PageViewModel Page { get; } = page;
}
