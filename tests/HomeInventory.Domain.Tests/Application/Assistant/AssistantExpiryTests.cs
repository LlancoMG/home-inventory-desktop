using HomeInventory.Application.Assistant;
using HomeInventory.Domain.Items;

namespace HomeInventory.Domain.Tests.Application.Assistant;

public sealed class AssistantExpiryTests
{
    private static readonly DateOnly today = new(2026, 12, 9);

    [Theory]
    [InlineData("¿Qué está por vencer?", null)]
    [InlineData("que cosas estan proximas a vencer", null)]
    [InlineData("¿Qué vence esta semana?", 7)]
    [InlineData("¿Qué se vence en 3 días?", 3)]
    [InlineData("¿Qué se vence en 2 semanas?", 14)]
    [InlineData("¿Qué vence mañana?", 1)]
    [InlineData("¿Qué vence hoy?", 0)]
    [InlineData("¿Qué se vence este mes?", 30)]
    [InlineData("¿Hay algo vencido?", 0)]
    [InlineData("mostrame los vencimientos", null)]
    public void TryParse_ExpiryQuestions_DetectsAndReadsHorizon(string text, int? expected_days)
    {
        var parsed = AssistantExpiryPlanner.TryParse(text, out var days);

        Assert.True(parsed);
        Assert.Equal(expected_days, days);
    }

    [Theory]
    [InlineData("¿Cuándo vence la leche?")]
    [InlineData("¿Dónde está el arroz?")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParse_OtherText_ReturnsFalse(string? text)
    {
        Assert.False(AssistantExpiryPlanner.TryParse(text, out _));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("10", 10)]
    [InlineData("15 días", 15)]
    [InlineData("mes", 30)]
    [InlineData("500", AssistantExpiryPlanner.maximum_days)]
    public void ParseCommandDays_ReadsArgument(string? argument, int? expected)
    {
        Assert.Equal(expected, AssistantExpiryPlanner.ParseCommandDays(argument));
    }

    [Theory]
    [InlineData("/vencimientos", AssistantIntent.ExpiringSoon)]
    [InlineData("/vencidos", AssistantIntent.ExpiringSoon)]
    [InlineData("¿Qué está por vencer?", AssistantIntent.ExpiringSoon)]
    [InlineData("recetas con lo que se vence", AssistantIntent.SuggestMeals)]
    [InlineData("dame recetas priorizando lo que vence", AssistantIntent.SuggestMeals)]
    [InlineData("agregá leche que vence el viernes", AssistantIntent.AddItem)]
    public void IntentParser_RoutesExpiryAndMealPhrases(string text, AssistantIntent expected)
    {
        Assert.Equal(expected, AssistantIntentParser.Parse(text).Intent);
    }

    [Theory]
    [InlineData(-3, "venció hace 3 días")]
    [InlineData(-1, "venció ayer")]
    [InlineData(0, "vence hoy")]
    [InlineData(1, "vence mañana")]
    [InlineData(5, "vence en 5 días")]
    public void DescribeExpiry_UsesRelativeWording(int offset, string expected)
    {
        Assert.Equal(expected, AssistantExpiryHandler.DescribeExpiry(today.AddDays(offset), today));
    }

    [Fact]
    public void BuildReport_SeparatesExpiredAndUpcoming()
    {
        var report = new AssistantExpiryReport(today, 7, [
            new AssistantExpiringLot("Yogur", 2m, UnitOfMeasure.Unit, today.AddDays(-2), "Casa > Cocina > Heladera"),
            new AssistantExpiringLot("Leche", 1m, UnitOfMeasure.Liter, today.AddDays(1), "Casa > Cocina > Heladera"),
            new AssistantExpiringLot("Queso <crema>", 1m, UnitOfMeasure.Unit, today, string.Empty)
        ]);

        var text = AssistantExpiryHandler.BuildReport(report);

        Assert.Contains("Vencimientos de los próximos 7 días", text);
        Assert.Contains("Ya vencidos (1)", text);
        Assert.Contains("<b>Yogur</b> · 2 unidades — venció hace 2 días (07/12/2026)", text);
        Assert.Contains("Por vencer (2)", text);
        Assert.Contains("<b>Leche</b> · 1 L — vence mañana (10/12/2026)", text);
        Assert.Contains("<b>Queso &lt;crema&gt;</b>", text);
        Assert.Contains("Casa › Cocina › Heladera", text);
        Assert.True(
            text.IndexOf("vence hoy", StringComparison.Ordinal) < text.IndexOf("vence mañana", StringComparison.Ordinal));
        Assert.Contains("recetas con lo que vence", text);
    }

    [Fact]
    public void BuildReport_Empty_SaysNothingExpires()
    {
        var text = AssistantExpiryHandler.BuildReport(new AssistantExpiryReport(today, 14, []));

        Assert.StartsWith(AssistantText.icon_success, text);
        Assert.Contains("Nada vence en los próximos 14 días", text);
    }

    [Fact]
    public void BuildReport_ManyLots_ListsLimitAndCountsRest()
    {
        var lots = Enumerable.Range(1, AssistantExpiryHandler.maximum_listed_lots + 3)
            .Select(index => new AssistantExpiringLot(
                $"Artículo {index}",
                1m,
                UnitOfMeasure.Unit,
                today.AddDays(1),
                string.Empty))
            .ToArray();

        var text = AssistantExpiryHandler.BuildReport(new AssistantExpiryReport(today, 7, lots));

        Assert.Contains($"Artículo {AssistantExpiryHandler.maximum_listed_lots}<", text);
        Assert.DoesNotContain($"Artículo {AssistantExpiryHandler.maximum_listed_lots + 1}<", text);
        Assert.Contains("…y 3 lotes más", text);
    }

    [Theory]
    [InlineData("recetas con lo que se vence", true)]
    [InlineData("¿qué cocino para aprovechar lo que caduca?", true)]
    [InlineData("¿qué puedo cocinar?", false)]
    [InlineData(null, false)]
    public void PrioritizesExpiring_DetectsRequest(string? text, bool expected)
    {
        Assert.Equal(expected, AssistantMealPlanner.PrioritizesExpiring(text));
    }
}
