using System.Text.Json;
using HomeInventory.Application.Assistant;
using HomeInventory.Application.Common;

namespace HomeInventory.Domain.Tests.Application.Assistant;

/// <summary>Horario de los avisos del bot (T-14.16).</summary>
public sealed class AssistantNotificationScheduleTests
{
    private static readonly JsonSerializerOptions json_options = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Default_IsInstantWithSummaryAtNine()
    {
        var schedule = AssistantNotificationSchedule.Default;

        Assert.True(schedule.IsInstant);
        Assert.False(schedule.IsPeriodic);
        Assert.Equal(new TimeOnly(9, 0), schedule.StartTime);
        Assert.Null(schedule.LatestSlot(new DateTime(2026, 12, 11, 10, 0, 0)));
    }

    [Theory]
    [InlineData(AssistantNotificationFrequency.EveryHour, 1)]
    [InlineData(AssistantNotificationFrequency.Every2Hours, 2)]
    [InlineData(AssistantNotificationFrequency.Every3Hours, 3)]
    [InlineData(AssistantNotificationFrequency.Every4Hours, 4)]
    [InlineData(AssistantNotificationFrequency.Every6Hours, 6)]
    [InlineData(AssistantNotificationFrequency.Every8Hours, 8)]
    [InlineData(AssistantNotificationFrequency.Every12Hours, 12)]
    [InlineData(AssistantNotificationFrequency.Daily, 24)]
    public void IntervalHours_MatchesFrequencyAndDividesTheDay(AssistantNotificationFrequency frequency, int hours)
    {
        var schedule = new AssistantNotificationSchedule(frequency, new TimeOnly(8, 0));

        Assert.Equal(hours, schedule.IntervalHours);
        Assert.Equal(0, 24 % hours);
        Assert.True(schedule.IsPeriodic);
    }

    [Theory]
    [InlineData(14, 30, 14, 0, 11)]
    [InlineData(8, 0, 8, 0, 11)]
    [InlineData(7, 59, 2, 0, 11)]
    [InlineData(1, 0, 20, 0, 10)]
    public void LatestSlot_EverySixHoursFromEight_FallsOnTheStartTimeGrid(
        int now_hour, int now_minute, int slot_hour, int slot_minute, int slot_day)
    {
        var schedule = new AssistantNotificationSchedule(AssistantNotificationFrequency.Every6Hours, new TimeOnly(8, 0));

        var slot = schedule.LatestSlot(new DateTime(2026, 12, 11, now_hour, now_minute, 0));

        Assert.Equal(new DateTime(2026, 12, slot_day, slot_hour, slot_minute, 0), slot);
    }

    [Fact]
    public void LatestSlot_DailyBeforeTheTime_IsYesterday()
    {
        var schedule = new AssistantNotificationSchedule(AssistantNotificationFrequency.Daily, new TimeOnly(20, 30));

        Assert.Equal(
            new DateTime(2026, 12, 10, 20, 30, 0),
            schedule.LatestSlot(new DateTime(2026, 12, 11, 19, 0, 0)));
        Assert.Equal(
            new DateTime(2026, 12, 11, 20, 30, 0),
            schedule.LatestSlot(new DateTime(2026, 12, 11, 21, 0, 0)));
    }

    [Fact]
    public void IsSlotDue_OnlyOncePerSlot()
    {
        var schedule = new AssistantNotificationSchedule(AssistantNotificationFrequency.Every4Hours, new TimeOnly(9, 0));
        var now = new DateTime(2026, 12, 11, 14, 10, 0);

        Assert.True(schedule.IsSlotDue(now, null));
        Assert.True(schedule.IsSlotDue(now, new DateTime(2026, 12, 11, 9, 0, 0)));
        Assert.False(schedule.IsSlotDue(now, new DateTime(2026, 12, 11, 13, 0, 0)));
    }

    [Theory]
    [InlineData(AssistantNotificationFrequency.Off)]
    [InlineData(AssistantNotificationFrequency.Instant)]
    public void IsSlotDue_NotPeriodic_IsNeverDue(AssistantNotificationFrequency frequency)
    {
        var schedule = new AssistantNotificationSchedule(frequency, new TimeOnly(0, 0));

        Assert.False(schedule.IsSlotDue(new DateTime(2026, 12, 11, 12, 0, 0), null));
    }

    [Fact]
    public void Describe_MentionsFrequencyAndTime()
    {
        Assert.Contains("cada 3 h", new AssistantNotificationSchedule(AssistantNotificationFrequency.Every3Hours, new TimeOnly(7, 30)).Describe());
        Assert.Contains("07:30", new AssistantNotificationSchedule(AssistantNotificationFrequency.Every3Hours, new TimeOnly(7, 30)).Describe());
        Assert.Contains("21:00", new AssistantNotificationSchedule(AssistantNotificationFrequency.Daily, new TimeOnly(21, 0)).Describe());
        Assert.Contains("no manda", new AssistantNotificationSchedule(AssistantNotificationFrequency.Off, new TimeOnly(9, 0)).Describe());
    }

    [Fact]
    public void Normalize_UnknownFrequencyOrNull_FallsBackToDefault()
    {
        Assert.Equal(AssistantNotificationSchedule.Default, AssistantNotificationSchedule.Normalize(null));
        Assert.Equal(
            AssistantNotificationSchedule.Default,
            AssistantNotificationSchedule.Normalize(new((AssistantNotificationFrequency)99, new TimeOnly(9, 0))));
        Assert.Equal(
            new TimeOnly(9, 15),
            AssistantNotificationSchedule.Normalize(new(AssistantNotificationFrequency.Daily, new TimeOnly(9, 15, 42))).StartTime);
    }

    [Fact]
    public void DailySummary_IsDue_UsesTheChosenTime()
    {
        var now = new DateTime(2026, 12, 11, 8, 0, 0);

        Assert.False(AssistantDailySummary.IsDue(now, null));
        Assert.True(AssistantDailySummary.IsDue(now, null, new TimeOnly(7, 0)));
        Assert.False(AssistantDailySummary.IsDue(now, DateOnly.FromDateTime(now), new TimeOnly(7, 0)));
    }

    [Fact]
    public void Json_RoundTripsScheduleAndOldFilesGetTheDefault()
    {
        var settings = AssistantAccessSettings.Default with
        {
            NotificationSchedule = new(AssistantNotificationFrequency.Every2Hours, new TimeOnly(6, 30))
        };

        var json = JsonSerializer.Serialize(settings, json_options);
        var restored = JsonSerializer.Deserialize<AssistantAccessSettings>(json, json_options)!;
        var legacy = JsonSerializer.Deserialize<AssistantAccessSettings>(
            """{"enabled":true,"allowGroups":false,"model":"gemini-3.5-flash-lite","chats":[]}""",
            json_options)!;

        Assert.Equal(settings.NotificationSchedule, restored.NotificationSchedule);
        Assert.DoesNotContain("isPeriodic", json);
        Assert.Equal(AssistantNotificationSchedule.Default, legacy.NotificationSchedule);
    }

    [Fact]
    public async Task AccessService_SavesScheduleAndMarksSentSlots()
    {
        var chat = new AssistantChatAccess(100, 200, "Ana", Guid.NewGuid(), false, DateTimeOffset.UnixEpoch);
        var store = new MemoryAccessStore { Settings = AssistantAccessSettings.Default with { Chats = [chat] } };
        var access = new AssistantAccessService(store);
        await access.InitializeAsync();
        var schedule = new AssistantNotificationSchedule(AssistantNotificationFrequency.Every8Hours, new TimeOnly(10, 0));
        var slot = new DateTime(2026, 12, 11, 18, 0, 0);

        var saved = await access.SetNotificationScheduleAsync(schedule);
        var invalid = await access.SetNotificationScheduleAsync(schedule with { Frequency = (AssistantNotificationFrequency)42 });
        await access.MarkScheduledSendAsync(100, slot);

        Assert.True(saved.IsSuccess);
        Assert.True(invalid.IsFailure);
        Assert.Equal(AssistantErrors.InvalidNotificationSchedule, invalid.Error);
        Assert.Equal(schedule, store.Settings.NotificationSchedule);
        Assert.Equal(schedule, access.NotificationSchedule);
        Assert.Equal(slot, store.Settings.Chats.Single().LastScheduledSendAt);
    }

    private sealed class MemoryAccessStore : IAssistantAccessStore
    {
        public AssistantAccessSettings Settings { get; set; } = AssistantAccessSettings.Default;

        public Task<AssistantAccessSettings> LoadAsync(CancellationToken cancellation_token = default) =>
            Task.FromResult(Settings);

        public Task<Result> SaveAsync(AssistantAccessSettings settings, CancellationToken cancellation_token = default)
        {
            Settings = settings;
            return Task.FromResult(Result.Success());
        }
    }
}
