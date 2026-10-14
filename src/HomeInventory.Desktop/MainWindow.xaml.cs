using System.Collections.ObjectModel;
using System.Windows;
using HomeInventory.Application.Spaces;
using HomeInventory.Infrastructure.InMemory;

namespace HomeInventory.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var store = InMemorySpaceStore.CreateDemo(Guid.NewGuid());
        SpaceTree = new ObservableCollection<SpaceTreeItem>(
            new SpaceCatalog(store).BuildTree().Select(CreateTreeItem));
        DataContext = this;
    }

    public ObservableCollection<SpaceTreeItem> SpaceTree { get; }

    private static SpaceTreeItem CreateTreeItem(SpaceTreeNode node) =>
        new(node.Space.Name, node.Children.Select(CreateTreeItem).ToList());
}

public sealed record SpaceTreeItem(string Name, IReadOnlyList<SpaceTreeItem> Children);
