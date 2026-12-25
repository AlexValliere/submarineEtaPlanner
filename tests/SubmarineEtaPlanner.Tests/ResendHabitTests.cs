using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.IncomeProjectionTestData;

namespace SubmarineEtaPlanner.Tests;

public sealed class ResendHabitTests
{
    private static readonly TimeSpan Voyage24 = TimeSpan.FromHours(24);

    [Fact]
    public void AWaitIsTheTimeBetweenTwoReturnsWithoutTheVoyage()
    {
        var waits = Read([Fc(1, Boat(1, Enumerable.Repeat(4d, 20)))]);
        Assert.Equal(20, waits.Length);
        Assert.All(waits, wait => Assert.Equal(TimeSpan.FromHours(4), wait.Length));
        var habit = ResendHabit.Of(waits, Now)!;
        Assert.Equal((240, 20, 0, 4), (habit.Minutes, habit.Returns, habit.Breaks, habit.Weeks));
    }

    [Fact]
    public void NightsArePartOfTheAverageBecauseSubmarinesWaitThroughThem()
        => Assert.Equal(360, ResendHabit.Of(Read([Fc(1, Boat(1, Enumerable.Range(0, 20).Select(index => index % 2 == 0 ? 1d : 11d)))]), Now)!.Minutes);

    [Fact]
    public void AHolidayIsLeftOutAndCounted()
    {
        var habit = ResendHabit.Of(Read([Fc(1, Boat(1, [.. Enumerable.Repeat(2d, 12), 240, 2, 2, 2, 2, 2, 2]))]), Now)!;
        Assert.Equal((120, 16, 1), (habit.Minutes, habit.Returns, habit.Breaks));
        Assert.EndsWith("1 return after a long break is left out.", habit.Evidence);
    }

    /// <summary>The same days are skipped every week. That is no holiday, and leaving it out would make a wrong setting look right.</summary>
    [Theory]
    [InlineData("Saturday,Sunday", 22, 62)]
    [InlineData("Monday,Tuesday,Wednesday,Thursday,Friday", 22, 11.6)]
    [InlineData("Tuesday,Thursday", 46, 38)]
    [InlineData("Saturday", 22, 146)]
    public void LongWaitsThatComeBackEveryWeekCount(string days, double voyage, double hours)
    {
        var fleet = Visited(1, 4, voyage, day => days.Split(',').Contains(day.DayOfWeek.ToString()));
        var habit = ResendHabit.Of(ResendWait.Read([fleet], Catalog(_ => TimeSpan.FromHours(voyage)), Catalog(), Now), Now)!;
        Assert.InRange(habit.Average.TotalHours, hours - .8, hours + .8);
        Assert.Equal(0, habit.Breaks);
    }

    [Theory]
    [InlineData(14, 8, 4)]
    [InlineData(7, 25, 4)]
    [InlineData(5, 3, 4)]
    public void AHolidayOfAllSubmarinesIsOneBreak(int length, int daysAgo, int breaks)
    {
        var fleet = Visited(1, 4, 22, day => (Now - day).TotalDays is var ago && (ago < daysAgo || ago > daysAgo + length));
        var habit = ResendHabit.Of(ResendWait.Read([fleet], Catalog(_ => TimeSpan.FromHours(22)), Catalog(), Now), Now)!;
        Assert.Equal((120, breaks), (habit.Minutes, habit.Breaks));
    }

    [Fact]
    public void TheThirdLongWaitInSixteenWeeksIsAHabit()
    {
        int Breaks(params int[] trips) => ResendHabit.Of(ResendWait.Read(
            [Visited(1, 1, 22, day => !trips.Any(trip => (Now - day).TotalDays is var ago && ago > trip && ago < trip + 5))],
            Catalog(_ => TimeSpan.FromHours(22)), Catalog(), Now), Now)!.Breaks;
        Assert.Equal(1, Breaks(10));
        Assert.Equal(1, Breaks(10, 40));
        Assert.Equal(0, Breaks(10, 40, 100));
    }

    [Fact]
    public void TripsOfDifferentLengthsAreStillAHabit()
    {
        // Four, five and six days away. The longest counts too, because the others were at least half as long.
        (int DaysAgo, int Length)[] trips = [(8, 6), (30, 4), (55, 5)];
        var fleet = Visited(1, 1, 22, day => !trips.Any(trip => (Now - day).TotalDays is var ago && ago > trip.DaysAgo && ago < trip.DaysAgo + trip.Length));
        Assert.Equal(0, ResendHabit.Of(ResendWait.Read([fleet], Catalog(_ => TimeSpan.FromHours(22)), Catalog(), Now), Now)!.Breaks);
    }

    [Fact]
    public void ASkippedEveningIsNoBreak()
    {
        var fleet = Visited(1, 1, 22, day => (Now - day).TotalDays is not (> 9 and < 10));
        var habit = ResendHabit.Of(ResendWait.Read([fleet], Catalog(_ => TimeSpan.FromHours(22)), Catalog(), Now), Now)!;
        Assert.Equal(0, habit.Breaks);
        Assert.InRange(habit.Average.TotalHours, 2.8, 3);
    }

    /// <summary>One FC every day and another every third week. Nothing about that changes from one day to the next, so the number may not jump either.</summary>
    [Fact]
    public void ARarelyVisitedFcDoesNotMakeTheNumberJump()
    {
        FcState[] fleets = [Visited(1, 4, 22, _ => true), Visited(2, 4, 22, day => (int)(Now - day).TotalDays % 21 == 5)];
        var catalog = Catalog(_ => TimeSpan.FromHours(22));
        var numbers = Enumerable.Range(0, 42).Select(day => Now.AddDays(-day))
            .Select(at => ResendHabit.Of(ResendWait.Read(fleets, catalog, catalog, at), at)!.Average.TotalHours).ToArray();
        Assert.InRange(numbers.Min(), 20, 32);
        Assert.InRange(numbers.Max() - numbers.Min(), 0, 8);
    }

    /// <summary>Plays the days of a player one by one and compares every number with how long the submarines really waited.</summary>
    /// <param name="worst">How far the number may be from the truth, as a factor. A month has sometimes one free week in it and sometimes two.</param>
    [Theory]
    [InlineData("every day", 22, 1.05)]
    [InlineData("every day", 46, 1.05)]
    [InlineData("weekends", 22, 1.05)]
    [InlineData("weekdays", 22, 1.05)]
    [InlineData("Friday to Sunday", 30, 1.05)]
    [InlineData("four days on, four off", 22, 1.1)]
    [InlineData("every fifth day", 60, 1.05)]
    [InlineData("five days off a month", 22, 1.25)]
    public void EveryDayTheNumberIsCloseToTheTruth(string habit, double voyage, double worst)
    {
        bool Comes(DateTimeOffset day)
        {
            var number = (int)(day - Now.AddYears(-1)).TotalDays;
            return habit switch
            {
                "weekends" => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday,
                "weekdays" => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday),
                "Friday to Sunday" => day.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday or DayOfWeek.Sunday,
                "four days on, four off" => number % 8 < 4,
                "every fifth day" => number % 5 == 0,
                "five days off a month" => day.Day > 5,
                _ => true,
            };
        }
        var catalog = Catalog(_ => TimeSpan.FromHours(voyage));
        var history = Visited(1, 4, voyage, Comes, 300);
        var returns = history.Submarines[0].VoyageHistory;
        var truth = (returns[^1].ReturnAtUtc - returns[0].ReturnAtUtc).TotalHours / (returns.Count - 1) - voyage;

        for (var day = 0; day < 120; day++) Check(history, Now.AddDays(-day), worst, required: true);
        // The first two months of someone who is away once a month look like one or two holidays.
        if (habit == "five days off a month") return;
        // Someone new may see nothing yet, but nothing wrong either. Few weeks are less exact, because they start and end on any day.
        var started = Visited(1, 4, voyage, Comes, 110);
        for (var day = 0; day < 110; day++) Check(started, Now.AddDays(-day), 1.2, required: day < 80);

        void Check(FcState fleet, DateTimeOffset at, double factor, bool required)
        {
            if (ResendHabit.Of(ResendWait.Read([fleet], catalog, catalog, at), at) is { } found)
                Assert.InRange(found.Average.TotalHours, truth / factor - .5, truth * factor + .5);
            else Assert.False(required, $"Nothing to say {(Now - at).TotalDays} days ago.");
        }
    }

    [Fact]
    public void AfterNewPartsAWeekendPlayerSeesNothingWrong()
    {
        var fleet = Visited(1, 4, 22, day => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        var changed = fleet with { Submarines = [.. fleet.Submarines.Select(sub => sub with { VoyageHistory =
            [.. sub.VoyageHistory.Select(voyage => voyage.ReturnAtUtc < Now.AddDays(-14) ? voyage with { Surveillance = 99 } : voyage)] })] };
        var waits = ResendWait.Read([changed], Catalog(_ => TimeSpan.FromHours(22)), Catalog(), Now);
        Assert.True(waits.Length > ResendHabit.MinimumReturns);
        Assert.Null(ResendHabit.Of(waits, Now));
    }

    [Fact]
    public void ComingBackAfterMonthsAwayIsANewStart()
    {
        // Monday to Thursday, and back on a Monday after four months off. The days off since then may be a habit again, and the page has to wait until it shows.
        var catalog = Catalog(_ => TimeSpan.FromHours(22));
        var fleet = Visited(1, 4, 22, day => day.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Thursday && (Now - day).TotalDays is < 43 or > 163, 300);
        for (var day = 0; day < 40; day++)
        {
            var at = Now.AddDays(-day);
            if (ResendHabit.Of(ResendWait.Read([fleet], catalog, catalog, at), at) is { } found) Assert.InRange(found.Average.TotalHours, 15, 32);
            else Assert.InRange(42 - day, 0, 20);
        }
        // Someone who plays every day does not have to wait for it.
        var daily = Visited(1, 4, 22, day => (Now - day).TotalDays is < 12 or > 132, 300);
        Assert.Equal(120, ResendHabit.Of(ResendWait.Read([daily], catalog, catalog, Now), Now)!.Minutes);
    }

    [Fact]
    public void AVisitOnceAMonthDoesNotComeAndGoAsABreak()
    {
        FcState[] fleets = [Visited(1, 4, 22, _ => true, 300), Visited(2, 4, 22, day => day.Day == 1, 300)];
        var catalog = Catalog(_ => TimeSpan.FromHours(22));
        var numbers = Enumerable.Range(0, 100).Select(day => Now.AddDays(-day))
            .Select(at => ResendHabit.Of(ResendWait.Read(fleets, catalog, catalog, at), at)!.Average.TotalHours).ToArray();
        Assert.InRange(numbers.Min(), 15, 30);
        Assert.InRange(numbers.Max(), 15, 30);
    }

    [Fact]
    public void AnFcThatNeedsTwelveWeeksWeighsAsMuchAsItSails()
    {
        // Every 30 hours for a month, and every 60 hours for three. The first makes two voyages while the other makes one.
        var waits = Read([Fc(1, Boat(1, Enumerable.Repeat(6d, 60))), Fc(2, Boat(2, Enumerable.Repeat(86d, 19)))]);
        var habit = ResendHabit.Of(waits, Now)!;
        var expected = (6d / 30 + 86d / 110) / (1d / 30 + 1d / 110);
        Assert.InRange(habit.Average.TotalHours, expected - 1.5, expected + 1.5);
        Assert.Equal((4, 12), (habit.FewestWeeks, habit.Weeks));
        Assert.Contains("in the last 4 weeks, or 12 for FCs you visit less often:", habit.Evidence);
    }

    [Fact]
    public void AnFcWithOneLongWaitDoesNotMoveTheNumber()
    {
        var waits = Read([Fc(1, Boat(1, Enumerable.Repeat(3d, 25))), Fc(2, Boat(2, [200]))]);
        var habit = ResendHabit.Of(waits, Now)!;
        Assert.Equal((180, 1), (habit.Minutes, habit.Breaks));
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, true)]
    public void ItNeedsTenReturns(int count, bool known)
        => Assert.Equal(known, ResendHabit.Of(Read([Fc(1, Boat(1, Enumerable.Repeat(4d, count)))]), Now) is not null);

    [Fact]
    public void OneWeekendIsNotAHabit()
    {
        var boats = Enumerable.Range(1, 6).Select(id => Boat(id, [5, 5, 5])).ToArray();
        var waits = Read([Fc(1, boats)]);
        Assert.Equal(18, waits.Length);
        Assert.Null(ResendHabit.Of(waits, Now));
    }

    [Fact]
    public void TenReturnsHaveToBeLeftWithoutTheBreaks()
        => Assert.Null(ResendHabit.Of(Read([Fc(1, Boat(1, [2, 2, 2, 2, 240, 2, 2, 2, 2, 2]))]), Now));

    [Fact]
    public void ItLooksFurtherBackOnlyWhenTheLastFourWeeksSayTooLittle()
    {
        // Twelve recent waits of two hours, and older ones of ten.
        double[] often = [.. Enumerable.Repeat(10d, 12), .. Enumerable.Repeat(2d, 26)];
        var recent = ResendHabit.Of(Read([Fc(1, Boat(1, often))]), Now)!;
        Assert.Equal((120, 4), (recent.Minutes, recent.Weeks));

        var rare = ResendHabit.Of(Read([Fc(1, Boat(1, Enumerable.Repeat(100d, 12)))]), Now)!;
        Assert.Equal((6000, 12), (rare.Minutes, rare.Weeks));
    }

    [Fact]
    public void ReturnsOlderThanTwelveWeeksOrFromTheFutureDoNotCount()
    {
        var boat = Boat(1, Enumerable.Repeat(4d, 12));
        Assert.Empty(ResendWait.Read([Fc(1, boat)], Catalog(), Catalog(), Now.AddDays(120)));
        Assert.Empty(ResendWait.Read([Fc(1, boat)], Catalog(), Catalog(), Now.AddDays(-120)));
    }

    [Fact]
    public void VoyagesMadeWithOtherPartsAreSkipped()
    {
        var boat = Boat(1, Enumerable.Repeat(4d, 20));
        var changed = boat with { VoyageHistory = boat.VoyageHistory.Select((voyage, index) => index < 8 ? voyage with { Surveillance = 99 } : voyage).ToArray() };
        // The first voyage has none before it, so seven of the eight would have had a wait.
        Assert.Equal(13, Read([Fc(1, changed)]).Length);
    }

    [Fact]
    public void TheBuildIsTheOneAtTheRankOfTheVoyage()
    {
        var boat = Boat(1, Enumerable.Repeat(4d, 12));
        var ranked = boat with { Rank = 101, VoyageHistory = boat.VoyageHistory.Select((voyage, index) => voyage with { Rank = index < 6 ? 99 : 100 }).ToArray() };
        var catalog = Catalog();
        Assert.Equal(12, ResendWait.Read([Fc(1, ranked)], catalog, catalog, Now).Length);
        Assert.Equal([99, 100], catalog.BuildCalls.Keys.Select(key => key.Rank).Order());
        Assert.All(catalog.BuildCalls.Values, calls => Assert.Equal(1, calls));
    }

    [Fact]
    public void ASubmarineWhoseVoyagesDoNotFitBetweenItsReturnsSaysNothing()
    {
        // Faster parts with the same stats: the voyages took 14 hours, not the 24 that today's parts need.
        var other = Boat(2, [.. Enumerable.Repeat(-8d, 10), 4, 4, 4]);
        Assert.Empty(Read([Fc(1, other)]));
        Assert.Equal(12, Read([Fc(1, Boat(1, Enumerable.Repeat(4d, 12)), other)]).Length);
        // The clocks may differ by a few minutes. That is no wait, not a wrong voyage.
        var atOnce = Read([Fc(1, Boat(3, Enumerable.Repeat(-.05, 12)))]);
        Assert.Equal(12, atOnce.Length);
        Assert.All(atOnce, wait => Assert.Equal(TimeSpan.Zero, wait.Length));
    }

    [Fact]
    public void AVoyageWithoutAKnownLengthIsSkipped()
        => Assert.Empty(ResendWait.Read([Fc(1, Boat(1, Enumerable.Repeat(4d, 12)))], Catalog(_ => TimeSpan.Zero), Catalog(), Now));

    [Fact]
    public void StopsAreTimedInTheOrderTheyAreSailed()
    {
        var catalog = Catalog(route => route.SequenceEqual([1u, 2u]) ? Voyage24 : TimeSpan.FromHours(30));
        var boat = Boat(1, Enumerable.Repeat(4d, 12));
        var recorded = boat with { VoyageHistory = boat.VoyageHistory.Select(voyage => voyage with { SectorIds = [2, 1] }).ToArray() };
        catalog.OneOrderOnly = true;
        var waits = ResendWait.Read([Fc(1, recorded)], catalog, catalog, Now);
        Assert.Equal(12, waits.Length);
        Assert.All(waits, wait => Assert.Equal(TimeSpan.FromHours(4), wait.Length));
    }

    [Fact]
    public void FarmersWithTheirOwnDelayAndHiddenFcsAreNotComparedWithTheSetting()
    {
        FcState[] fleets = [Fc(2, Boat(3, Enumerable.Repeat(6d, 25))), Fc(1, Boat(1, Enumerable.Repeat(2d, 25)), Boat(2, Enumerable.Repeat(20d, 25))), Fc(3, Boat(4, Enumerable.Repeat(30d, 25)))];
        var waits = Read(fleets);
        var preferences = new Dictionary<string, FcPreferences>
        {
            ["01"] = new() { Submarines = { [2] = new() { CollectionDelayMinutes = 1200 } } },
            ["03"] = new() { Hidden = true },
        };
        var rhythm = ResendRhythm.Of(fleets, waits, preferences, 90, Now);
        Assert.Equal(240, rhythm.All!.Habit.Minutes);
        Assert.Equal([("FC 1", 120), ("FC 2", 360)], rhythm.All.Fleets.Select(fleet => (fleet.Fleet.FreeCompanyTag, fleet.Habit.Minutes)));
        Assert.Equal(240, rhythm.Farming!.Habit.Minutes);
        Assert.Null(rhythm.Leveling);
        Assert.True(rhythm.LeavesOutOwn);

        preferences["01"].Submarines.Clear();
        Assert.False(ResendRhythm.Of(fleets, waits, preferences, 90, Now).LeavesOutOwn);
    }

    [Fact]
    public void ADelayFromFarmingDoesNotHideHowLongALevelingSubmarineWaits()
    {
        // Leveling dates count the setting, whatever was saved for the submarine as a farmer.
        FcState[] fleets = [Fc(1, Boat(1, Enumerable.Repeat(12d, 25)))];
        var preferences = new Dictionary<string, FcPreferences> { ["01"] = new() { Submarines = { [1] = new() { CollectionDelayMinutes = 720 } } } };
        Assert.Null(ResendRhythm.Of(fleets, Read(fleets), preferences, 90, Now).All);
        var raised = ResendRhythm.Of(fleets, Read(fleets), preferences, 130, Now);
        Assert.Equal((720, 720, false), (raised.All!.Habit.Minutes, raised.Leveling!.Habit.Minutes, raised.LeavesOutOwn));
        preferences["01"].TargetRankOverride = 90;
        Assert.Null(ResendRhythm.Of(fleets, Read(fleets), preferences, 130, Now).Leveling);
    }

    [Fact]
    public void EachPageSpeaksAboutItsOwnSubmarines()
    {
        // The one that levels is sent after two hours, as the setting says. Four farmers wait twelve.
        FcState[] fleets = [Fc(1, At(80, Boat(1, Enumerable.Repeat(2d, 25)) with { Rank = 80 })),
            Fc(2, [.. Enumerable.Range(2, 4).Select(id => Boat(id, Enumerable.Repeat(12d, 25)))])];
        var rhythm = ResendRhythm.Of(fleets, Read(fleets), new Dictionary<string, FcPreferences>(), 90, Now);
        Assert.Null(rhythm.Leveling!.Hint("Dates count", "Your leveling submarines", 120));
        Assert.Equal("The forecast counts 2h before each resend. Your farmers usually wait 12h.", rhythm.Farming!.Hint("The forecast counts", "Your farmers", 120));
        // One number would be wrong for both, so Settings offers each.
        Assert.Equal([("Leveling submarines usually wait 2h.", null), ("Farmers usually wait 12h.", (int?)720)], rhythm.Lines(120).Select(line => (line.Text, line.Use)));
        Assert.Equal([120, null], rhythm.Lines(720).Select(line => line.Use));
    }

    [Fact]
    public void VoyagesFromBeforeTheTargetRankSayNothingAboutAFarmer()
    {
        var leveled = Boat(1, [.. Enumerable.Repeat(18d, 20), .. Enumerable.Repeat(2d, 12)]);
        leveled = leveled with { VoyageHistory = [.. leveled.VoyageHistory.Select((voyage, index) => index <= 20 ? voyage with { Rank = 89 } : voyage)] };
        FcState[] fleets = [Fc(1, leveled)];
        var preferences = new Dictionary<string, FcPreferences>();
        var rhythm = ResendRhythm.Of(fleets, Read(fleets), preferences, 90, Now);
        Assert.Equal((120, 12), (rhythm.Farming!.Habit.Minutes, rhythm.Farming.Habit.Returns));
        Assert.Equal(120, rhythm.All!.Habit.Minutes);

        // A role chosen by hand holds at any rank.
        preferences["01"] = Prefs((1, SubmarineAssignment.Farming));
        Assert.True(ResendRhythm.Of(fleets, Read(fleets), preferences, 90, Now).Farming!.Habit.Returns > 12);
    }

    [Fact]
    public void ANewFcIsJudgedForBothRolesAtOnce()
    {
        // One free weekend is a break for leveling submarines on short voyages, but not for farmers on long ones.
        var catalog = new ProjectionCatalog { Duration = _ => TimeSpan.FromHours(22), BuildDuration = (route, _) => TimeSpan.FromHours(route.Count == 3 ? 46 : 22) };
        bool Comes(DateTimeOffset day) => (Now - day).TotalDays is not (> 5 and < 7);
        var leveling = Visited(1, 2, 22, Comes, 20).Submarines.Select(sub => At(80, sub) with { Rank = 80 });
        var farming = Visited(1, 2, 46, Comes, 21).Submarines.Select(sub => sub with { SubmarineId = sub.SubmarineId + 5,
            VoyageHistory = [.. sub.VoyageHistory.Select(voyage => voyage with { SubmarineId = sub.SubmarineId + 5, SectorIds = [1, 2, 3] })] });
        FcState[] fleets = [Fc(1, [.. leveling, .. farming])];
        var rhythm = ResendRhythm.Of(fleets, ResendWait.Read(fleets, catalog, catalog, Now), new Dictionary<string, FcPreferences>(), 90, Now);
        Assert.Equal((null, null, null), (rhythm.All, rhythm.Leveling, rhythm.Farming));
        Assert.NotNull(ResendHabit.Of(ResendWait.Read([Fc(1, [.. farming])], catalog, catalog, Now), Now));
    }

    [Fact]
    public void SettingsAgreesWithTheOtherPagesWhileOneRoleIsNew()
    {
        // Four farmers wait four hours. Two submarines level since six days, too short to say something about them.
        FcState[] fleets = [Fc(1, [.. Enumerable.Range(1, 4).Select(id => Boat(id, Enumerable.Repeat(4d, 25)))]),
            Fc(2, [.. Enumerable.Range(5, 4).Select(id => At(20, Boat(id, Enumerable.Repeat(12d, 4))) with { Rank = 20 })])];
        var rhythm = ResendRhythm.Of(fleets, Read(fleets), new Dictionary<string, FcPreferences>(), 90, Now);
        Assert.Null(rhythm.Leveling);
        Assert.True(rhythm.All!.Habit.IsFarFrom(rhythm.Farming!.Habit.Minutes));
        Assert.Equal(("Farmers usually wait 4h.", (int?)240), Assert.Single(rhythm.Lines(120)) is var (text, use, _) ? (text, use) : default);
        Assert.Null(Assert.Single(rhythm.Lines(240)).Use);
        Assert.Equal("Leveling submarines usually wait 4h.", Assert.Single((rhythm with { Leveling = rhythm.Farming, Farming = null }).Lines(120)).Text);
    }

    [Fact]
    public void PausedSubmarinesDoNotCount()
    {
        FcState[] fleets = [Fc(1, Boat(1, Enumerable.Repeat(2d, 25))), Fc(2, Boat(2, Enumerable.Repeat(100d, 20)))];
        var paused = new SubmarinePreferences { Assignment = SubmarineAssignment.Paused, CollectionDelayMinutes = 60 };
        var rhythm = ResendRhythm.Of(fleets, Read(fleets), new Dictionary<string, FcPreferences> { ["02"] = new() { Submarines = { [2] = paused } } }, 90, Now);
        Assert.Equal((120, false), (rhythm.All!.Habit.Minutes, rhythm.LeavesOutOwn));
        Assert.Single(rhythm.All.Fleets);
    }

    [Fact]
    public void VeryDifferentFcsAreNotHiddenBehindOneAverage()
    {
        FcState[] fleets = [Fc(1, Boat(1, Enumerable.Repeat(2d, 25))), Fc(2, Boat(2, Enumerable.Repeat(26d, 20)))];
        var rhythm = ResendRhythm.Of(fleets, Read(fleets), new Dictionary<string, FcPreferences>(), 90, Now);
        Assert.Equal("You usually resend after 10h, from 2h to 26h depending on the FC.", Assert.Single(rhythm.Lines(120)).Text);
        Assert.Equal(("That matches your average. FCs take from 2h to 26h.", (int?)null), Assert.Single(rhythm.Lines(600)) is var (text, use, _) ? (text, use) : default);
        Assert.Equal("The forecast counts 2h before each resend. Your farmers wait from 2h to 26h, depending on the FC.",
            rhythm.Farming!.Hint("The forecast counts", "Your farmers", 120));

        FcState[] alike = [Fc(1, Boat(1, Enumerable.Repeat(2d, 25))), Fc(2, Boat(2, Enumerable.Repeat(4d, 25)))];
        Assert.Equal("You usually resend after 3h.", Assert.Single(ResendRhythm.Of(alike, Read(alike), new Dictionary<string, FcPreferences>(), 90, Now).Lines(120)).Text);
        Assert.Empty(ResendRhythm.Unknown.Lines(120));

        FcState[] atOnce = [Fc(1, Boat(1, Enumerable.Repeat(0d, 25))), Fc(2, Boat(2, Enumerable.Repeat(12d, 25)))];
        Assert.Contains(", from 0h to 12h depending on the FC.", Assert.Single(ResendRhythm.Of(atOnce, Read(atOnce), new Dictionary<string, FcPreferences>(), 90, Now).Lines(600)).Text);
        Assert.Equal(("Use 0h", "Use 6h 30m"), (SettingsText.Use(0), SettingsText.Use(390)));
    }

    [Theory]
    [InlineData(14, 0)]
    [InlineData(15, 30)]
    [InlineData(130, 120)]
    [InlineData(380, 390)]
    public void ItIsRoundedToHalfHours(int average, int minutes) => Assert.Equal(minutes, Habit(average).Minutes);

    [Theory]
    [InlineData(390, 120, "You usually resend after 6h 30m.", 390)]
    [InlineData(390, 390, "That matches how long you usually take.", null)]
    [InlineData(390, 405, "That matches how long you usually take.", null)]
    [InlineData(390, 420, "You usually resend after 6h 30m.", 390)]
    [InlineData(0, 120, "You usually resend at once.", 0)]
    [InlineData(0, 0, "That matches how long you usually take.", null)]
    public void TheSettingSaysWhatYouReallyDo(int usual, int current, string text, int? use)
    {
        var (said, offered, _) = Assert.Single(new ResendRhythm(Group(usual), null, null, false).Lines(current));
        Assert.Equal((text, use), (said, offered));
    }

    [Theory]
    [InlineData(390, 120, "Dates count 2h before each resend. Your farmers usually wait 6h 30m.")]
    [InlineData(0, 120, "Dates count 2h before each resend. Your farmers are usually sent again at once.")]
    [InlineData(240, 0, "Dates count no wait before each resend. Your farmers usually wait 4h.")]
    [InlineData(30, 0, null)]
    [InlineData(60, 0, "Dates count no wait before each resend. Your farmers usually wait 1h.")]
    [InlineData(150, 120, null)]
    [InlineData(600, 480, null)]
    [InlineData(660, 480, "Dates count 8h before each resend. Your farmers usually wait 11h.")]
    public void OtherPagesOnlyMentionAValueThatIsFarOff(int usual, int current, string? text)
        => Assert.Equal(text, Group(usual).Hint("Dates count", "Your farmers", current));

    [Fact]
    public void TheMeasuredWaitMakesTheForecastSailAsOftenAsTheFleetDid()
    {
        // Two and ten hours in turn, so a voyage every 30 hours.
        var fleet = Fc(1, Boat(1, Enumerable.Range(0, 20).Select(index => index % 2 == 0 ? 2d : 10d)));
        var habit = ResendHabit.Of(Read([fleet]), Now)!;
        var catalog = Catalog();
        var forecast = IncomeProjectionCalculator.Calculate([fleet], new Dictionary<string, FcPreferences>(),
            Settings with { CollectionDelayMinutes = habit.Minutes }, catalog, catalog, Now);
        Assert.Equal(100_000m * 24 / 30, Math.Round(forecast.FreeCompanies[0].Totals.GilPerDay!.Value, 6));
    }

    private static ResendHabit Habit(int minutes) => new(TimeSpan.FromMinutes(minutes), 40, 0, 4, 4);
    private static ResendGroup Group(int minutes) => new(Habit(minutes), []);
    private static ResendWait[] Read(IReadOnlyList<FcState> fleets) => ResendWait.Read(fleets, Catalog(), Catalog(), Now);
    private static ProjectionCatalog Catalog(Func<IReadOnlyList<uint>, TimeSpan>? duration = null) => new() { Duration = duration ?? (_ => Voyage24) };

    private static SubmarineState At(int rank, SubmarineState submarine)
        => submarine with { VoyageHistory = [.. submarine.VoyageHistory.Select(voyage => voyage with { Rank = rank })] };

    /// <summary>A submarine on voyages of 24 hours. The last wait ended an hour ago.</summary>
    private static SubmarineState Boat(long id, IEnumerable<double> waits)
    {
        var history = new List<VoyageObservation> { Voyage(id, Now.AddHours(-1), 100_000) };
        foreach (var wait in waits.Reverse()) history.Insert(0, Voyage(id, history[0].ReturnAtUtc - Voyage24 - TimeSpan.FromHours(wait), 100_000));
        return Sub(id, 0) with { VoyageHistory = history };
    }

    /// <summary>An FC whose player comes at noon on some days, and collects and sends whatever is back.</summary>
    private static FcState Visited(byte id, int submarines, double voyage, Func<DateTimeOffset, bool> comes, int days = 150)
        => Fc(id, [.. Enumerable.Range(1, submarines).Select(number =>
        {
            var history = new List<VoyageObservation>();
            for (var day = days; day >= 0; day--)
            {
                var visit = Now.AddDays(-day).AddMinutes(number * 2 - 30);
                if (comes(visit) && (history.Count == 0 || visit >= history[^1].ReturnAtUtc.AddHours(voyage))) history.Add(Voyage(id * 10 + number, visit, 100_000));
            }
            return Sub(id * 10 + number, 0) with { VoyageHistory = history };
        })]);
}
