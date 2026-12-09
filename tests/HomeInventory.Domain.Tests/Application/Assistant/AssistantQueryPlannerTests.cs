using HomeInventory.Application.Assistant;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantQueryPlannerTests
{
    [Theory]
    [InlineData("¿Dónde está el taladro?", "taladro")]
    [InlineData("donde esta la leche", "leche")]
    [InlineData("¿Cuánta leche queda?", "leche")]
    [InlineData("  ¡Necesito papel higiénico!  ", "papel higiénico")]
    [InlineData("¿Dónde dejé las llaves del auto?", "llaves auto")]
    [InlineData("cinta 3M", "cinta 3M")]
    [InlineData("el   papel", "papel")]
    [InlineData("hola", "")]
    [InlineData("¿Dónde está?", "")]
    [InlineData("   ", "")]
    [InlineData("", "")]
    public void ExtractQuery_RemovesQuestionWordsAndPunctuation(
        string text,
        string expected)
    {
        var query = AssistantQueryPlanner.ExtractQuery(text);

        Assert.Equal(expected, query);
    }

    [Theory]
    [InlineData("¿Dónde está el taladro?", AssistantIntent.FindItem)]
    [InlineData("¿Cuánta leche queda?", AssistantIntent.CheckStock)]
    [InlineData("stock de arroz", AssistantIntent.CheckStock)]
    [InlineData("¿Hay café?", AssistantIntent.CheckStock)]
    [InlineData("¿Tenés arroz?", AssistantIntent.CheckStock)]
    [InlineData("¿CUÁNTO QUEDA?", AssistantIntent.CheckStock)]
    [InlineData("taladro", AssistantIntent.FindItem)]
    [InlineData("", AssistantIntent.FindItem)]
    public void DetectIntent_UsesStockMarkers(
        string text,
        AssistantIntent expected)
    {
        var intent = AssistantQueryPlanner.DetectIntent(text);

        Assert.Equal(expected, intent);
    }
}
