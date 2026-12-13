using System.Collections.ObjectModel;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Spaces;

namespace HomeInventory.Desktop.ViewModels;

public sealed class SpaceNodeViewModel : ObservableObject
{
    private bool _is_expanded = true;
    private bool _is_selected;

    public SpaceNodeViewModel(SpaceTreeItemDto node)
    {
        Id = node.Id;
        ParentId = node.ParentId;
        Type = node.Type;
        Name = node.Name;
        Color = node.Color;
        Children = new ObservableCollection<SpaceNodeViewModel>(
            node.Children.Select(child => new SpaceNodeViewModel(child)));
    }

    public Guid Id { get; }

    public Guid? ParentId { get; }

    public SpaceType Type { get; }

    public string Name { get; }

    public string Color { get; }

    public string TypeLabel => DisplayText.ForSpaceType(Type);

    public string Icon => DisplayText.IconForSpaceType(Type);

    public ObservableCollection<SpaceNodeViewModel> Children { get; }

    public bool IsExpanded
    {
        get => _is_expanded;
        set => SetProperty(ref _is_expanded, value);
    }

    public bool IsSelected
    {
        get => _is_selected;
        set => SetProperty(ref _is_selected, value);
    }

    public bool Matches(string filter_text) =>
        Name.Contains(filter_text, StringComparison.CurrentCultureIgnoreCase);

    public SpaceNodeViewModel? CloneFiltered(Func<SpaceNodeViewModel, bool> predicate)
    {
        var filtered_children = Children
            .Select(child => child.CloneFiltered(predicate))
            .Where(child => child is not null)
            .Select(child => child!)
            .ToList();

        if (!predicate(this) && filtered_children.Count == 0)
        {
            return null;
        }

        var clone = new SpaceNodeViewModel(new SpaceTreeItemDto(
            Id,
            ParentId,
            Type,
            Name,
            Color,
            0,
            []))
        {
            IsExpanded = true
        };

        foreach (var child in filtered_children)
        {
            clone.Children.Add(child);
        }

        return clone;
    }

    public IEnumerable<SpaceNodeViewModel> Flatten()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var descendant in child.Flatten())
            {
                yield return descendant;
            }
        }
    }
}
