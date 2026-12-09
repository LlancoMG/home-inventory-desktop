using HomeInventory.Application.Assistant;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantTextLoadPlannerTests
{
    [Theory]
    [InlineData("Guardá leche en la heladera", "leche", "heladera")]
    [InlineData("agregar arroz a la alacena", "arroz", "alacena")]
    [InlineData("Quiero guardar pan en el estante 2", "pan", "estante 2")]
    [InlineData("cargá detergente", "detergente", null)]
    [InlineData("sumá dos cajas al depósito", "caja", "depósito")]
    public void TryParse_LoadRequest_ExtractsNameAndDestination(
        string text,
        string expected_name,
        string? expected_destination)
    {
        var parsed = AssistantTextLoadPlanner.TryParse(text, out var request);

        Assert.True(parsed);
        Assert.Equal(expected_name, request!.Name);
        Assert.Equal(expected_destination, request.DestinationQuery);
    }

    [Theory]
    [InlineData("agregá 2 leches", "leche", 2, UnitOfMeasure.Unit, null)]
    [InlineData("Agrega 2 Leches en la heladera", "Leche", 2, UnitOfMeasure.Unit, "heladera")]
    [InlineData("guardá tres huevos", "huevo", 3, UnitOfMeasure.Unit, null)]
    [InlineData("sumá 4 limones a la heladera", "limón", 4, UnitOfMeasure.Unit, "heladera")]
    [InlineData("cargá 2 panes", "pan", 2, UnitOfMeasure.Unit, null)]
    [InlineData("agregá 2 latas de atún", "lata de atún", 2, UnitOfMeasure.Unit, null)]
    [InlineData("agregá media docena de huevos", "huevo", 6, UnitOfMeasure.Unit, null)]
    [InlineData("agregá 1,5 kg de harina en la alacena", "harina", 1.5, UnitOfMeasure.Kilogram, "alacena")]
    [InlineData("guardá 3 litros de leche", "leche", 3, UnitOfMeasure.Liter, null)]
    [InlineData("agregá 2 paquetes de fideos", "fideos", 2, UnitOfMeasure.Package, null)]
    [InlineData("agregá 1 yogur", "yogur", 1, UnitOfMeasure.Unit, null)]
    public void TryParse_WithLeadingQuantity_ExtractsQuantityUnitAndSingularName(
        string text,
        string expected_name,
        double expected_quantity,
        UnitOfMeasure expected_unit,
        string? expected_destination)
    {
        var parsed = AssistantTextLoadPlanner.TryParse(text, out var request);

        Assert.True(parsed);
        Assert.Equal(expected_name, request!.Name);
        Assert.Equal((decimal)expected_quantity, request.Quantity);
        Assert.Equal(expected_unit, request.Unit);
        Assert.Equal(expected_destination, request.DestinationQuery);
    }

    [Theory]
    [InlineData("guardá leche en la heladera")]
    [InlineData("agregá una leche")]
    [InlineData("agregá 2")]
    public void TryParse_WithoutQuantity_LeavesQuantityEmpty(string text)
    {
        var parsed = AssistantTextLoadPlanner.TryParse(text, out var request);

        if (parsed)
        {
            Assert.Null(request!.Quantity);
            Assert.False(request.HasQuantity);
        }
    }

    [Theory]
    [InlineData("¿Dónde está la leche?")]
    [InlineData("¿Cuánto queda de arroz?")]
    [InlineData("cargar foto")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParse_NonLoadText_ReturnsFalse(string? text)
    {
        Assert.False(AssistantTextLoadPlanner.TryParse(text, out _));
    }

    [Fact]
    public void TryParseCommandArgument_ParsesBodyWithoutVerb()
    {
        var parsed = AssistantTextLoadPlanner.TryParseCommandArgument(
            "leche en la heladera",
            out var request);

        Assert.True(parsed);
        Assert.Equal("leche", request!.Name);
        Assert.Equal("heladera", request.DestinationQuery);
    }

    [Theory]
    [InlineData("¿Qué puedo cocinar con lo que hay?")]
    [InlineData("sugerencias de comidas")]
    [InlineData("recomendame una comida")]
    public void IsMealRequest_MealQuestion_ReturnsTrue(string text)
    {
        Assert.True(AssistantMealPlanner.IsMealRequest(text));
    }

    [Theory]
    [InlineData("¿Cuánta comida queda?")]
    [InlineData("¿Dónde está la leche?")]
    [InlineData("")]
    public void IsMealRequest_OtherText_ReturnsFalse(string text)
    {
        Assert.False(AssistantMealPlanner.IsMealRequest(text));
    }
}
