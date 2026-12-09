using HomeInventory.Application.Assistant;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantItemActionPlannerTests
{
    [Theory]
    [InlineData("Eliminá la leche", "leche")]
    [InlineData("elimina el mueble marrón", "mueble marrón")]
    [InlineData("quiero borrar el taladro", "taladro")]
    [InlineData("sacar caja de herramientas", "caja de herramientas")]
    public void TryParseDelete_RecognizesDeleteRequests(
        string text,
        string expected_query)
    {
        var parsed = AssistantItemActionPlanner.TryParseDelete(text, out var query);

        Assert.True(parsed);
        Assert.Equal(expected_query, query);
    }

    [Theory]
    [InlineData("Mové el taladro a la caja 2", "taladro", "caja 2")]
    [InlineData("mover leche hacia la heladera", "leche", "heladera")]
    [InlineData("trasladá el mueble marrón al estante 2", "mueble marrón", "estante 2")]
    [InlineData("pasar arroz a la alacena", "arroz", "alacena")]
    public void TryParseMove_RecognizesDestination(
        string text,
        string expected_item,
        string expected_destination)
    {
        var parsed = AssistantItemActionPlanner.TryParseMove(text, out var request);

        Assert.True(parsed);
        Assert.NotNull(request);
        Assert.Equal(expected_item, request.ItemQuery);
        Assert.Equal(expected_destination, request.DestinationQuery);
    }

    [Fact]
    public void TryParseMove_WithoutDestination_StillRecognizesItem()
    {
        var parsed = AssistantItemActionPlanner.TryParseMove(
            "mové la leche",
            out var request);

        Assert.True(parsed);
        Assert.NotNull(request);
        Assert.Equal("leche", request.ItemQuery);
        Assert.Null(request.DestinationQuery);
    }

    [Theory]
    [InlineData("¿Dónde está el taladro?")]
    [InlineData("¿Cuánta leche queda?")]
    [InlineData("Guardá leche en la heladera")]
    [InlineData("¿Qué puedo cocinar?")]
    [InlineData("/buscar taladro")]
    [InlineData("")]
    public void ActionPlanners_IgnoreQueriesAndLoads(string text)
    {
        Assert.False(AssistantItemActionPlanner.IsDeleteRequest(text));
        Assert.False(AssistantItemActionPlanner.IsMoveRequest(text));
    }

    [Theory]
    [InlineData("Eliminá la leche", AssistantIntent.DeleteItem)]
    [InlineData("Borrá el arroz", AssistantIntent.DeleteItem)]
    [InlineData("Mové el taladro a la caja 2", AssistantIntent.MoveItem)]
    [InlineData("Trasladá la leche a la heladera", AssistantIntent.MoveItem)]
    [InlineData("/eliminar leche", AssistantIntent.DeleteItem)]
    [InlineData("/mover taladro", AssistantIntent.MoveItem)]
    public void IntentParser_RecognizesItemActions(
        string text,
        AssistantIntent expected)
    {
        var command = AssistantIntentParser.Parse(text);

        Assert.Equal(expected, command.Intent);
    }
}
