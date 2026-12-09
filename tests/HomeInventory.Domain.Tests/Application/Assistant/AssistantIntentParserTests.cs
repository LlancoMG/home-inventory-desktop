using HomeInventory.Application.Assistant;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantIntentParserTests
{
    [Theory]
    [InlineData("/ayuda", AssistantIntent.Help, "")]
    [InlineData("/start", AssistantIntent.Help, "")]
    [InlineData("/buscar taladro", AssistantIntent.FindItem, "taladro")]
    [InlineData("/stock leche", AssistantIntent.CheckStock, "leche")]
    [InlineData("/cargar", AssistantIntent.LoadFromPhoto, "")]
    [InlineData("/nuevo leche en la heladera", AssistantIntent.AddItem, "leche en la heladera")]
    [InlineData("/agregar pan", AssistantIntent.AddItem, "pan")]
    [InlineData("/comidas", AssistantIntent.SuggestMeals, "")]
    [InlineData("/sugerencias", AssistantIntent.SuggestMeals, "")]
    [InlineData("/cancelar", AssistantIntent.Cancel, "")]
    [InlineData("/AYUDA@MiBot", AssistantIntent.Help, "")]
    [InlineData("/BUSCAR@MiBot martillo", AssistantIntent.FindItem, "martillo")]
    [InlineData("  /buscar   taladro   ", AssistantIntent.FindItem, "taladro")]
    public void Parse_Command_ReturnsClosedIntent(
        string text,
        AssistantIntent expected_intent,
        string expected_argument)
    {
        var command = AssistantIntentParser.Parse(text);

        Assert.True(command.IsCommand);
        Assert.Equal(expected_intent, command.Intent);
        Assert.Equal(expected_argument, command.Argument);
    }

    [Fact]
    public void Parse_UnknownCommand_ReturnsUnknownIntent()
    {
        var command = AssistantIntentParser.Parse("/desconocido");

        Assert.True(command.IsCommand);
        Assert.Equal(AssistantIntent.Unknown, command.Intent);
        Assert.False(command.HasArgument);
    }

    [Fact]
    public void Parse_PlainText_ReturnsUnknownWithoutCommandFlag()
    {
        var command = AssistantIntentParser.Parse("¿Dónde está el taladro?");

        Assert.False(command.IsCommand);
        Assert.Equal(AssistantIntent.Unknown, command.Intent);
        Assert.Equal("¿Dónde está el taladro?", command.Argument);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Parse_EmptyText_ReturnsUnknownWithoutCommandFlag(string? text)
    {
        var command = AssistantIntentParser.Parse(text);

        Assert.False(command.IsCommand);
        Assert.Equal(AssistantIntent.Unknown, command.Intent);
        Assert.Empty(command.Argument);
    }

    [Fact]
    public void Parse_CommandWithArgument_ReportsArgumentPresence()
    {
        var command = AssistantIntentParser.Parse("/buscar leche");

        Assert.True(command.HasArgument);
    }

    [Theory]
    [InlineData("Guardá leche en la heladera", AssistantIntent.AddItem)]
    [InlineData("agregar arroz a la alacena", AssistantIntent.AddItem)]
    [InlineData("¿Qué puedo cocinar con lo que hay?", AssistantIntent.SuggestMeals)]
    [InlineData("sugerencias de comidas", AssistantIntent.SuggestMeals)]
    public void Parse_NaturalLanguage_RecognizesLoadAndMealRequests(
        string text,
        AssistantIntent expected_intent)
    {
        var command = AssistantIntentParser.Parse(text);

        Assert.False(command.IsCommand);
        Assert.Equal(expected_intent, command.Intent);
    }

    [Fact]
    public void Parse_StockQuestion_IsNotConfusedWithMealRequest()
    {
        var command = AssistantIntentParser.Parse("¿Cuánta comida queda?");

        Assert.False(command.IsCommand);
        Assert.Equal(AssistantIntent.Unknown, command.Intent);
    }
}
