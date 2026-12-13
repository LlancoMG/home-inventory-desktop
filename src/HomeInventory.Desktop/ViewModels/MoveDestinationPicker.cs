using System.Collections.ObjectModel;
using System.Globalization;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Presentation;

namespace HomeInventory.Desktop.ViewModels;

/// <summary>
/// Opción de un paso del selector. <see cref="SpaceId"/> nulo significa
/// «dejarlo en el espacio del paso anterior» aunque tenga subespacios.
/// </summary>
public sealed record MoveStepOption(Guid? SpaceId, string Label)
{
    public bool IsStayHere => SpaceId is null;
}

/// <summary>Un nivel del selector: los espacios que hay dentro del elegido antes.</summary>
public sealed class MoveStepViewModel : ObservableObject
{
    private readonly Action<MoveStepViewModel> _on_selected;
    private MoveStepOption? _selected;

    public MoveStepViewModel(
        int depth,
        string label,
        IReadOnlyList<MoveStepOption> options,
        MoveStepOption? selected,
        Action<MoveStepViewModel> on_selected)
    {
        Depth = depth;
        Label = label;
        Options = options;
        _selected = selected;
        _on_selected = on_selected;
    }

    public int Depth { get; }

    public string Label { get; }

    public IReadOnlyList<MoveStepOption> Options { get; }

    public MoveStepOption? Selected
    {
        get => _selected;
        set
        {
            if (SetProperty(ref _selected, value))
            {
                _on_selected(this);
            }
        }
    }
}

/// <summary>
/// Selector de destino «Mover a otro espacio» por niveles, de lo más grande a
/// lo más chico: primero la habitación, después el mueble, el estante y la
/// caja. En cada nivel se puede elegir «Dejar en …» para guardar el artículo
/// en ese espacio aunque tenga subespacios (T-12.11). Con <c>any_label</c> sirve
/// también de filtro: el primer nivel ofrece «Todos los espacios».
/// </summary>
public sealed class MoveDestinationPicker
{
    private readonly string? _any_label;
    private readonly string _stay_label_format;
    private readonly Dictionary<Guid, SpaceTreeItemDto> _nodes = [];
    private IReadOnlyList<SpaceTreeItemDto> _roots = [];

    public MoveDestinationPicker(string? any_label = null, string stay_label_format = "Dejar en «{0}»")
    {
        _any_label = any_label;
        _stay_label_format = stay_label_format;
    }

    public ObservableCollection<MoveStepViewModel> Steps { get; } = [];

    /// <summary>Espacio elegido; nulo si todavía no se eligió ninguno.</summary>
    public Guid? TargetSpaceId { get; private set; }

    /// <summary>Se dispara cuando el usuario cambia el destino en algún paso.</summary>
    public event Action<Guid?>? TargetChanged;

    public void SetTree(IReadOnlyList<SpaceTreeItemDto> tree)
    {
        _nodes.Clear();
        var roots = new List<SpaceTreeItemDto>();

        void Visit(IReadOnlyList<SpaceTreeItemDto> nodes, bool inside_storable)
        {
            foreach (var node in nodes)
            {
                _nodes[node.Id] = node;
                var storable = SpaceOptionsBuilder.IsStorable(node.Type);
                if (storable && !inside_storable)
                {
                    roots.Add(node);
                }

                Visit(node.Children, inside_storable || storable);
            }
        }

        Visit(tree, false);
        _roots = roots;
    }

    /// <summary>Arma los pasos para mostrar el destino indicado (o ninguno).</summary>
    public void Show(Guid? target_space_id)
    {
        Steps.Clear();
        var path = BuildPath(target_space_id);
        TargetSpaceId = path.Count == 0 ? null : path[^1].Id;

        Steps.Add(CreateStep(0, "Espacio", null, _roots, path.Count > 0 ? path[0].Id : null));
        for (var index = 0; index < path.Count; index++)
        {
            var next_id = index + 1 < path.Count ? path[index + 1].Id : (Guid?)null;
            if (!TryAddChildStep(path[index], index + 1, next_id))
            {
                break;
            }
        }
    }

    private bool TryAddChildStep(SpaceTreeItemDto parent, int depth, Guid? selected_child_id)
    {
        var children = parent.Children.Where(child => SpaceOptionsBuilder.IsStorable(child.Type)).ToList();
        if (children.Count == 0)
        {
            return false;
        }

        Steps.Add(CreateStep(depth, $"Dentro de «{parent.Name}»", parent, children, selected_child_id));
        return true;
    }

    private MoveStepViewModel CreateStep(
        int depth,
        string label,
        SpaceTreeItemDto? parent,
        IReadOnlyList<SpaceTreeItemDto> children,
        Guid? selected_child_id)
    {
        var options = new List<MoveStepOption>();
        if (parent is not null)
        {
            options.Add(new MoveStepOption(null, string.Format(CultureInfo.CurrentCulture, _stay_label_format, parent.Name)));
        }
        else if (_any_label is not null)
        {
            options.Add(new MoveStepOption(null, _any_label));
        }

        options.AddRange(children.Select(child =>
            new MoveStepOption(child.Id, $"{child.Name} ({DisplayText.ForSpaceType(child.Type)})")));
        var selected = selected_child_id is Guid child_id
            ? options.FirstOrDefault(option => option.SpaceId == child_id)
            : options.FirstOrDefault(option => option.IsStayHere);
        return new MoveStepViewModel(depth, label, options, selected, OnStepSelected);
    }

    private void OnStepSelected(MoveStepViewModel step)
    {
        var index = Steps.IndexOf(step);
        if (index < 0 || step.Selected is not { } option)
        {
            return;
        }

        while (Steps.Count > index + 1)
        {
            Steps.RemoveAt(Steps.Count - 1);
        }

        if (option.SpaceId is Guid space_id && _nodes.TryGetValue(space_id, out var node))
        {
            TargetSpaceId = space_id;
            TryAddChildStep(node, index + 1, null);
        }
        else
        {
            // «Dejar en …»: el destino es el espacio elegido en el paso anterior.
            TargetSpaceId = index > 0 ? Steps[index - 1].Selected?.SpaceId ?? TargetSpaceId : null;
        }

        TargetChanged?.Invoke(TargetSpaceId);
    }

    private List<SpaceTreeItemDto> BuildPath(Guid? target_space_id)
    {
        var path = new List<SpaceTreeItemDto>();
        var current_id = target_space_id;
        while (current_id is Guid id
            && _nodes.TryGetValue(id, out var node)
            && SpaceOptionsBuilder.IsStorable(node.Type))
        {
            path.Insert(0, node);
            current_id = node.ParentId;
        }

        return path;
    }
}
