using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StangaNetLib.Core.Common;
using StangaNetLib.Recurrence.Abstractions;
using StangaNetLib.Recurrence.Extensions;
using StangaNetLib.Recurrence.Implementations;
using StangaNetLib.Recurrence.Models;
using StangaNetLib.Recurrence.Settings;

namespace StangaNetLib.Recurrence.Tests;

public class RecurrenceEdgeCaseTests
{
    // Fixed past window: every due date is before "today", so the horizon never truncates it.
    private static readonly DateOnly Jan1 = new(2024, 1, 1);

    private static (IRecurrenceMaterializer Materializer, IRecurrenceRuleStore Rules, IOccurrenceStore Occurrences)
        CreateSut(int horizonDays = 60)
    {
        var services = new ServiceCollection();
        services.AddStangaNetLibRecurrenceInMemory();
        services.Configure<RecurrenceSettings>(s => s.HorizonDays = horizonDays);
        var sp = services.BuildServiceProvider();
        return (
            sp.GetRequiredService<IRecurrenceMaterializer>(),
            sp.GetRequiredService<IRecurrenceRuleStore>(),
            sp.GetRequiredService<IOccurrenceStore>());
    }

    private static async Task<IReadOnlyList<DateOnly>> MaterializeDatesAsync(RecurrenceRule rule)
    {
        var (materializer, rules, occurrences) = CreateSut();
        await rules.SaveAsync(rule);
        (await materializer.MaterializeAsync()).IsSuccess.Should().BeTrue();
        var list = await occurrences.ListInRangeAsync(DateOnly.MinValue, DateOnly.MaxValue, rule.Id);
        return list.Select(o => o.DueDate).ToList();
    }

    [Fact]
    public async Task Daily_WithInterval_ShouldStepByInterval()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "d3",
            Frequency = RecurrenceFrequency.Daily,
            Interval = 3,
            Start = Jan1,
            End = new DateOnly(2024, 1, 10)
        });

        dates.Should().Equal(Jan1, new DateOnly(2024, 1, 4), new DateOnly(2024, 1, 7), new DateOnly(2024, 1, 10));
    }

    [Fact]
    public async Task Weekly_ShouldKeepStartWeekday()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "w",
            Frequency = RecurrenceFrequency.Weekly,
            Start = new DateOnly(2024, 1, 3), // Wednesday
            End = new DateOnly(2024, 1, 31)
        });

        dates.Should().HaveCount(5);
        dates.Should().OnlyContain(d => d.DayOfWeek == DayOfWeek.Wednesday);
    }

    [Fact]
    public async Task Monthly_DayOfMonthBeforeStartDay_ShouldBeginNextMonth()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "m",
            Frequency = RecurrenceFrequency.Monthly,
            DayOfMonth = 5,
            Start = new DateOnly(2024, 1, 20),
            End = new DateOnly(2024, 4, 30)
        });

        dates.Should().Equal(new DateOnly(2024, 2, 5), new DateOnly(2024, 3, 5), new DateOnly(2024, 4, 5));
    }

    [Fact]
    public async Task Monthly_WithoutDayOfMonth_ShouldUseStartDay()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "m15",
            Frequency = RecurrenceFrequency.Monthly,
            Start = new DateOnly(2024, 1, 15),
            End = new DateOnly(2024, 3, 31)
        });

        dates.Should().Equal(new DateOnly(2024, 1, 15), new DateOnly(2024, 2, 15), new DateOnly(2024, 3, 15));
    }

    [Fact]
    public async Task Monthly_Interval3_ShouldBeQuarterly()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "q",
            Frequency = RecurrenceFrequency.Monthly,
            Interval = 3,
            Start = Jan1,
            End = new DateOnly(2024, 12, 31)
        });

        dates.Should().Equal(Jan1, new DateOnly(2024, 4, 1), new DateOnly(2024, 7, 1), new DateOnly(2024, 10, 1));
    }

    [Fact]
    public async Task Monthly_Day31_InLeapYear_ShouldClampToFeb29()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "leap",
            Frequency = RecurrenceFrequency.Monthly,
            DayOfMonth = 31,
            Start = new DateOnly(2024, 2, 1),
            End = new DateOnly(2024, 2, 29)
        });

        dates.Should().Equal(new DateOnly(2024, 2, 29));
    }

    [Fact]
    public async Task Yearly_Feb29_ShouldClampInNonLeapYears()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "y",
            Frequency = RecurrenceFrequency.Yearly,
            Start = new DateOnly(2024, 2, 29),
            End = new DateOnly(2026, 12, 31)
        });

        dates.Should().Equal(new DateOnly(2024, 2, 29), new DateOnly(2025, 2, 28), new DateOnly(2026, 2, 28));
    }

    [Fact]
    public async Task Yearly_WithInterval2_ShouldSkipYears()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "y2",
            Frequency = RecurrenceFrequency.Yearly,
            Interval = 2,
            Start = new DateOnly(2020, 6, 1),
            End = new DateOnly(2025, 12, 31)
        });

        dates.Should().Equal(new DateOnly(2020, 6, 1), new DateOnly(2022, 6, 1), new DateOnly(2024, 6, 1));
    }

    [Fact]
    public async Task EndEqualToStart_ShouldProduceSingleOccurrence()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "one",
            Frequency = RecurrenceFrequency.Daily,
            Start = Jan1,
            End = Jan1
        });

        dates.Should().Equal(Jan1);
    }

    [Fact]
    public async Task EndBeforeStart_ShouldProduceNothing()
    {
        var dates = await MaterializeDatesAsync(new RecurrenceRule
        {
            Id = "none",
            Frequency = RecurrenceFrequency.Daily,
            Start = new DateOnly(2024, 2, 1),
            End = Jan1
        });

        dates.Should().BeEmpty();
    }

    [Fact]
    public async Task StartBeyondHorizon_ShouldProduceNothing()
    {
        var (materializer, rules, _) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule
        {
            Id = "future",
            Frequency = RecurrenceFrequency.Daily,
            Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30)
        });

        var result = await materializer.MaterializeAsync(horizonDays: 10);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(0);
    }

    [Fact]
    public async Task HorizonZero_ShouldMaterializeOnlyUpToToday()
    {
        var (materializer, rules, occurrences) = CreateSut();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await rules.SaveAsync(new RecurrenceRule
        {
            Id = "h0",
            Frequency = RecurrenceFrequency.Daily,
            Start = today.AddDays(-2)
        });

        var result = await materializer.MaterializeAsync(horizonDays: 0);

        result.Value.Should().BeInRange(2, 3); // tolerate a UTC midnight rollover during the test
        var list = await occurrences.ListInRangeAsync(DateOnly.MinValue, DateOnly.MaxValue, "h0");
        list.Should().OnlyContain(o => o.DueDate <= today.AddDays(1));
    }

    [Fact]
    public async Task NegativeHorizon_ShouldFail()
    {
        var (materializer, _, _) = CreateSut();

        var result = await materializer.MaterializeAsync(horizonDays: -1);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Validation.HorizonDays");
    }

    [Fact]
    public async Task InvalidInterval_ShouldFail()
    {
        var (materializer, rules, _) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule { Id = "bad", Interval = 0, Start = Jan1 });

        var result = await materializer.MaterializeAsync();

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Validation.Interval");
    }

    [Fact]
    public async Task UnknownTimeZone_ShouldFailMaterializeAndGetNext()
    {
        var (materializer, rules, _) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule { Id = "tz", Start = Jan1, TimeZoneId = "Mars/Olympus_Mons" });

        (await materializer.MaterializeAsync()).Error.Code.Should().Be("Validation.TimeZoneId");
        (await materializer.GetNextAsync("tz")).Error.Code.Should().Be("Validation.TimeZoneId");
    }

    [Fact]
    public async Task InactiveRule_ShouldNotMaterialize()
    {
        var (materializer, rules, _) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule { Id = "off", Start = Jan1, End = Jan1, IsActive = false });

        (await materializer.MaterializeAsync()).Value.Should().Be(0);
    }

    [Fact]
    public async Task Materialize_ShouldNotResurrectSkippedOccurrence()
    {
        var (materializer, rules, occurrences) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule { Id = "s", Start = Jan1, End = new DateOnly(2024, 1, 3) });
        await materializer.MaterializeAsync();

        var key = Occurrence.BuildNaturalKey("s", new DateOnly(2024, 1, 2));
        (await materializer.SkipOccurrenceAsync(key)).IsSuccess.Should().BeTrue();
        (await materializer.MaterializeAsync()).Value.Should().Be(0);

        (await occurrences.GetByNaturalKeyAsync(key))!.Status.Should().Be(OccurrenceStatus.Skipped);
    }

    [Fact]
    public async Task Materialize_ShouldCountAcrossMultipleRules()
    {
        var (materializer, rules, _) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule { Id = "a", Start = Jan1, End = new DateOnly(2024, 1, 2) });
        await rules.SaveAsync(new RecurrenceRule { Id = "b", Start = Jan1, End = new DateOnly(2024, 1, 3) });

        (await materializer.MaterializeAsync()).Value.Should().Be(5);
    }

    [Fact]
    public void BuildNaturalKey_ShouldBeDeterministicAndRuleScoped()
    {
        var a1 = Occurrence.BuildNaturalKey("rule-a", Jan1);
        var a2 = Occurrence.BuildNaturalKey("rule-a", Jan1);
        var b = Occurrence.BuildNaturalKey("rule-b", Jan1);
        var aNext = Occurrence.BuildNaturalKey("rule-a", Jan1.AddDays(1));

        a1.Should().Be(a2);
        a1.Should().NotBe(b);
        a1.Should().NotBe(aNext);
    }

    [Fact]
    public async Task GetNext_UnknownRule_ShouldReturnNotFound()
    {
        var (materializer, _, _) = CreateSut();

        var result = await materializer.GetNextAsync("missing");

        result.IsFailure.Should().BeTrue();
        result.Error.Type.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task GetNext_ShouldIgnoreSkippedAndRespectFrom()
    {
        var (materializer, rules, _) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule { Id = "n", Start = Jan1, End = new DateOnly(2024, 1, 5) });
        await materializer.MaterializeAsync();
        await materializer.SkipOccurrenceAsync(Occurrence.BuildNaturalKey("n", new DateOnly(2024, 1, 3)));

        var next = await materializer.GetNextAsync("n", from: new DateOnly(2024, 1, 3));

        next.IsSuccess.Should().BeTrue();
        next.Value!.DueDate.Should().Be(new DateOnly(2024, 1, 4));
    }

    [Fact]
    public async Task GetNext_AfterLastOccurrence_ShouldReturnNull()
    {
        var (materializer, rules, _) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule { Id = "end", Start = Jan1, End = new DateOnly(2024, 1, 2) });
        await materializer.MaterializeAsync();

        var next = await materializer.GetNextAsync("end", from: new DateOnly(2024, 1, 3));

        next.IsSuccess.Should().BeTrue();
        next.Value.Should().BeNull();
    }

    [Fact]
    public async Task GetOccurrencesInRange_FromAfterTo_ShouldFail()
    {
        var (materializer, _, _) = CreateSut();

        var result = await materializer.GetOccurrencesInRangeAsync(new DateOnly(2024, 2, 1), Jan1);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Validation.Range");
    }

    [Fact]
    public async Task GetOccurrencesInRange_ShouldBeInclusiveAndOrdered()
    {
        var (materializer, rules, _) = CreateSut();
        await rules.SaveAsync(new RecurrenceRule { Id = "r", Start = Jan1, End = new DateOnly(2024, 1, 10) });
        await materializer.MaterializeAsync();

        var result = await materializer.GetOccurrencesInRangeAsync(new DateOnly(2024, 1, 3), new DateOnly(2024, 1, 5));

        result.Value!.Select(o => o.DueDate).Should().Equal(
            new DateOnly(2024, 1, 3), new DateOnly(2024, 1, 4), new DateOnly(2024, 1, 5));
    }

    [Fact]
    public async Task SkipOccurrence_Unknown_ShouldReturnNotFound()
    {
        var (materializer, _, _) = CreateSut();

        var result = await materializer.SkipOccurrenceAsync("nope");

        result.IsFailure.Should().BeTrue();
        result.Error.Type.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task DeactivateRule_Unknown_ShouldReturnNotFound()
    {
        var (materializer, _, _) = CreateSut();

        (await materializer.DeactivateRuleAsync("nope")).Error.Type.Should().Be(ErrorType.NotFound);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task BlankIdentifiers_ShouldThrow(string id)
    {
        var (materializer, _, _) = CreateSut();

        await FluentActions.Awaiting(() => materializer.GetNextAsync(id)).Should().ThrowAsync<ArgumentException>();
        await FluentActions.Awaiting(() => materializer.SkipOccurrenceAsync(id)).Should().ThrowAsync<ArgumentException>();
        await FluentActions.Awaiting(() => materializer.DeactivateRuleAsync(id)).Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task InMemoryRuleStore_ListActive_ShouldExcludeInactive()
    {
        var store = new InMemoryRecurrenceRuleStore();
        await store.SaveAsync(new RecurrenceRule { Id = "on", Start = Jan1 });
        await store.SaveAsync(new RecurrenceRule { Id = "off", Start = Jan1, IsActive = false });

        (await store.ListActiveAsync()).Select(r => r.Id).Should().Equal("on");
    }

    [Fact]
    public async Task InMemoryOccurrenceStore_Save_ShouldUpsertByNaturalKey()
    {
        var store = new InMemoryOccurrenceStore();
        var key = Occurrence.BuildNaturalKey("r", Jan1);
        await store.SaveAsync(new Occurrence { Id = key, RuleId = "r", DueDate = Jan1, NaturalKey = key });
        await store.SaveAsync(new Occurrence
        {
            Id = key, RuleId = "r", DueDate = Jan1, NaturalKey = key, Status = OccurrenceStatus.Skipped
        });

        var all = await store.ListInRangeAsync(DateOnly.MinValue, DateOnly.MaxValue);
        all.Should().ContainSingle().Which.Status.Should().Be(OccurrenceStatus.Skipped);
    }

    [Fact]
    public void SettingsValidator_ShouldRejectNegativeHorizon()
    {
        var validator = new RecurrenceSettingsValidator();

        validator.Validate(null, new RecurrenceSettings { HorizonDays = -1 }).Failed.Should().BeTrue();
        validator.Validate(null, new RecurrenceSettings { HorizonDays = 0 }).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Settings_ShouldHaveDocumentedDefaults()
    {
        RecurrenceSettings.SectionName.Should().Be("RecurrenceSettings");
        new RecurrenceSettings().HorizonDays.Should().Be(60);
    }

    [Fact]
    public void ConfigurationOverload_ShouldBindHorizon()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RecurrenceSettings:HorizonDays"] = "15" })
            .Build();

        var services = new ServiceCollection();
        services.AddStangaNetLibRecurrenceInMemory(configuration);
        var sp = services.BuildServiceProvider();

        sp.GetRequiredService<IOptions<RecurrenceSettings>>().Value.HorizonDays.Should().Be(15);
    }

    [Fact]
    public void InvalidConfiguredHorizon_ShouldFailOnResolve()
    {
        var services = new ServiceCollection();
        services.AddStangaNetLibRecurrenceInMemory();
        services.Configure<RecurrenceSettings>(s => s.HorizonDays = -5);
        var sp = services.BuildServiceProvider();

        var act = () => sp.GetRequiredService<IRecurrenceMaterializer>();

        act.Should().Throw<OptionsValidationException>();
    }

    [Fact]
    public void AddStangaNetLibRecurrence_WithoutStores_ShouldRequireHostStores()
    {
        var services = new ServiceCollection();
        services.AddStangaNetLibRecurrence();
        var sp = services.BuildServiceProvider();

        var act = () => sp.GetRequiredService<IRecurrenceMaterializer>();

        act.Should().Throw<InvalidOperationException>();
    }
}
