using HomeInventory.Application.Assistant;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantTextTests
{
    [Fact]
    public void Escape_ReplacesHtmlSpecialCharacters()
    {
        Assert.Equal(
            "Tom &amp; Jerry &lt;b&gt; &quot;x&quot;",
            AssistantText.Escape("Tom & Jerry <b> \"x\""));
        Assert.Equal(string.Empty, AssistantText.Escape(null));
    }

    [Fact]
    public void Bold_EscapesValue()
    {
        Assert.Equal("<b>a &lt; b</b>", AssistantText.Bold("a < b"));
    }

    [Fact]
    public void Path_UsesReadableSeparatorAndEscapes()
    {
        Assert.Equal(
            "Casa › Cocina › Caja &amp; tapa",
            AssistantText.Path("Casa > Cocina > Caja & tapa"));
    }

    [Theory]
    [InlineData(1, UnitOfMeasure.Unit, "1 unidad")]
    [InlineData(2, UnitOfMeasure.Unit, "2 unidades")]
    [InlineData(1, UnitOfMeasure.Package, "1 paquete")]
    [InlineData(3, UnitOfMeasure.Package, "3 paquetes")]
    [InlineData(1.5, UnitOfMeasure.Liter, "1,5 L")]
    [InlineData(250, UnitOfMeasure.Gram, "250 g")]
    public void Quantity_UsesDecimalCommaAndPlurals(
        double quantity,
        UnitOfMeasure unit,
        string expected)
    {
        Assert.Equal(expected, AssistantText.Quantity((decimal)quantity, unit));
    }

    [Fact]
    public void Count_ChoosesSingularOrPlural()
    {
        Assert.Equal("1 artículo", AssistantText.Count(1, "artículo", "artículos"));
        Assert.Equal("3 artículos", AssistantText.Count(3, "artículo", "artículos"));
    }

    [Fact]
    public void Warning_AddsIconAndEscapes()
    {
        Assert.Equal("⚠️ a &amp; b", AssistantText.Warning("a & b"));
    }

    [Fact]
    public void Cancelled_HasTitleAndDetail()
    {
        var text = AssistantText.Cancelled("No se guardó nada.");

        Assert.StartsWith(AssistantText.icon_cancelled, text);
        Assert.Contains("<b>Operación cancelada</b>", text);
        Assert.EndsWith("No se guardó nada.", text);
    }

    [Fact]
    public void ActionAndOption_SetButtonKind()
    {
        Assert.Equal(AssistantButtonKind.Action, AssistantText.Action("A", "a").Kind);
        Assert.Equal(AssistantButtonKind.Option, AssistantText.Option("B", "b").Kind);
    }

    [Fact]
    public void Option_ShortensLongLabels()
    {
        var label = AssistantText.Option(new string('x', 60), "data").Label;

        Assert.Equal(40, label.Length);
        Assert.EndsWith("…", label);
    }

    [Fact]
    public void ToPlainText_RemovesTagsAndDecodesEntities()
    {
        Assert.Equal(
            "✅ Listo: Casa > Cocina & más \"x\"",
            AssistantText.ToPlainText("✅ <b>Listo</b>: <i>Casa &gt; Cocina &amp; más &quot;x&quot;</i>"));
        Assert.Equal(string.Empty, AssistantText.ToPlainText(string.Empty));
    }
}
