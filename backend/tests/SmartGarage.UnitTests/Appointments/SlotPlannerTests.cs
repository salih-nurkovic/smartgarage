using FluentAssertions;
using Microsoft.Extensions.Options;
using SmartGarage.Application.Abstractions;
using SmartGarage.Application.Options;
using SmartGarage.Application.Services;
using SmartGarage.Domain.Scheduling;
using Xunit;

namespace SmartGarage.UnitTests.Appointments;

/// <summary>
/// The slot list and the booking check share one definition of a free slot, so these rules
/// decide both what a customer is offered and what the server accepts.
/// </summary>
public sealed class SlotPlannerTests
{
    // 2026-10-19 is a Monday.
    private static readonly DateTime Monday = new(2026, 10, 19, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Now = Monday.AddDays(-3).AddHours(12);

    private static readonly DayOfWeek[] Weekdays =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday,
    ];

    private static readonly StaffRoster FullDays = Roster(Mechanic(1, 8, 17));

    private readonly SlotPlanner _planner = new(
        null!,
        new FixedClock(Now),
        Options.Create(new BookingOptions { MaxConcurrent = 5, SlotMinutes = 60, MaxDaysAhead = 90 }),
        Options.Create(new BusinessHoursOptions { WorkdayStart = new TimeOnly(8, 0), WorkdayEnd = new TimeOnly(17, 0) }));

    [Fact]
    public void Slots_RunOnTheHour_FromOpeningUntilTheLastOneThatEndsByClosing()
    {
        var slots = _planner.SlotStartsFor(DateOnly.FromDateTime(Monday));

        slots.Should().HaveCount(9);
        slots[0].Should().Be(Monday.AddHours(8));
        slots[^1].Should().Be(Monday.AddHours(16));
    }

    [Theory]
    [InlineData(8, 0, true)]
    [InlineData(16, 0, true)]
    [InlineData(16, 30, false)]
    [InlineData(17, 0, false)]
    [InlineData(7, 0, false)]
    public void OnlyTheOfferedStartsAreAccepted(int hour, int minute, bool expected) =>
        _planner.IsSlotStart(Monday.AddHours(hour).AddMinutes(minute)).Should().Be(expected);

    [Fact]
    public void FifthOverlappingBooking_TakesTheLastPlace_AndASixthIsRefused()
    {
        var start = Monday.AddHours(10);
        var work = _planner.Plan(start, 60, FullDays);

        _planner.Evaluate(start, work, FullDays, Booked(start, start.AddHours(1), count: 4))
            .Should().Be(new SlotState(true, 1, null));

        var full = _planner.Evaluate(start, work, FullDays, Booked(start, start.AddHours(1), count: 5));
        full.IsAvailable.Should().BeFalse();
        full.UnavailableReason.Should().Contain("zauzeta");
    }

    [Fact]
    public void BookingsThatFollowEachOther_HoldOnePlace_NotOnePlaceEach()
    {
        // 10:00-13:00 is asked for. Four cars leave at 11:00 and four others arrive then, so
        // the garage never holds more than four at once and the fifth place is still free.
        var start = Monday.AddHours(10);
        var work = _planner.Plan(start, 180, FullDays);
        List<BookedWindow> booked =
        [
            .. Booked(Monday.AddHours(8), Monday.AddHours(11), count: 4),
            .. Booked(Monday.AddHours(11), Monday.AddHours(13), count: 4),
        ];

        _planner.Evaluate(start, work, FullDays, booked).Should().Be(new SlotState(true, 1, null));
    }

    [Fact]
    public void PeakOccupancy_IsTheBusiestMoment()
    {
        List<BookedWindow> booked =
        [
            new(Monday.AddHours(8), Monday.AddHours(9)),
            new(Monday.AddHours(9), Monday.AddHours(10)),
            new(Monday.AddHours(9), Monday.AddHours(11)),
            new(Monday.AddHours(10), Monday.AddHours(12)),
        ];

        SlotPlanner.PeakOccupancy(Monday.AddHours(8), Monday.AddHours(12), booked).Should().Be(2);
    }

    [Fact]
    public void BookingsThatOnlyTouchTheWindow_DoNotTakeAPlace()
    {
        var start = Monday.AddHours(10);
        var work = _planner.Plan(start, 60, FullDays);
        var before = Booked(start.AddHours(-1), start, count: 5);
        var after = Booked(start.AddHours(1), start.AddHours(2), count: 5);

        _planner.Evaluate(start, work, FullDays, [.. before, .. after]).FreePlaces.Should().Be(5);
    }

    [Fact]
    public void ALongBooking_HoldsItsPlaceForEveryHourItSpans()
    {
        var longJob = Booked(Monday.AddHours(8), Monday.AddDays(1).AddHours(12), count: 5);
        var eleven = Monday.AddDays(1).AddHours(11);
        var noon = Monday.AddDays(1).AddHours(12);

        _planner.Evaluate(eleven, _planner.Plan(eleven, 60, FullDays), FullDays, longJob).IsAvailable.Should().BeFalse();
        _planner.Evaluate(noon, _planner.Plan(noon, 60, FullDays), FullDays, longJob).IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void AnAfternoonIsNotOffered_WhenTheOnlyMechanicWorksMornings()
    {
        var mornings = Roster(Mechanic(1, 8, 12));
        var nine = Monday.AddHours(9);
        var two = Monday.AddHours(14);

        _planner.Evaluate(nine, _planner.Plan(nine, 60, mornings), mornings, []).IsAvailable.Should().BeTrue();

        var afternoon = _planner.Evaluate(two, _planner.Plan(two, 60, mornings), mornings, []);
        afternoon.IsAvailable.Should().BeFalse();
        afternoon.UnavailableReason.Should().Contain("nijedan mehaničar");
    }

    [Fact]
    public void AJobThatOutlastsTheShift_IsNotOffered_EvenIfTheShiftCoversItsStart()
    {
        var mornings = Roster(Mechanic(1, 8, 12));
        var ten = Monday.AddHours(10);

        // Three hours from 10:00 runs to 13:00, an hour past the end of the shift.
        _planner.Evaluate(ten, _planner.Plan(ten, 180, mornings), mornings, []).IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void ASlotIsOffered_WhenOneMechanicCoversTheWholeJob_EvenIfAnotherDoesNot()
    {
        var staff = Roster(Mechanic(1, 8, 12), Mechanic(2, 12, 17));
        var two = Monday.AddHours(14);

        _planner.Evaluate(two, _planner.Plan(two, 60, staff), staff, []).IsAvailable.Should().BeTrue();

        // 11:00-13:00 crosses from one shift into the other; neither mechanic is there throughout.
        var eleven = Monday.AddHours(11);
        _planner.Evaluate(eleven, _planner.Plan(eleven, 120, staff), staff, []).IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void MovingAnAssignedAppointment_NeedsItsOwnMechanicOnShift()
    {
        var staff = Roster(Mechanic(1, 8, 12), Mechanic(2, 8, 17));
        var two = Monday.AddHours(14);
        var work = _planner.Plan(two, 60, staff);

        _planner.Evaluate(two, work, staff, [], assignedEmployeeId: 2).IsAvailable.Should().BeTrue();

        var state = _planner.Evaluate(two, work, staff, [], assignedEmployeeId: 1);
        state.IsAvailable.Should().BeFalse();
        state.UnavailableReason.Should().Contain("dodijeljen");
    }

    [Fact]
    public void WithNobodyOnTheRoster_NothingIsPlanned_AndNothingIsOffered()
    {
        var nobody = Roster();
        var ten = Monday.AddHours(10);

        var work = _planner.Plan(ten, 60, nobody);

        work.Should().BeEmpty();
        _planner.Evaluate(ten, work, nobody, []).UnavailableReason.Should().Contain("ne radi");
    }

    [Theory]
    [InlineData(-4, "prošao")]          // Thursday before "now"
    [InlineData(-2, "ne radi")]         // Saturday
    [InlineData(91, "90 dana")]         // past the booking horizon
    public void Refusals_SayWhy(int dayOffset, string reasonFragment)
    {
        var start = Monday.AddDays(dayOffset).AddHours(10);

        var state = _planner.Evaluate(start, [new WorkSegment(start, start.AddHours(1))], FullDays, []);

        state.IsAvailable.Should().BeFalse();
        state.FreePlaces.Should().Be(0);
        state.UnavailableReason.Should().Contain(reasonFragment);
    }

    private static MechanicRoster Mechanic(int id, int fromHour, int toHour) =>
        new(id, Weekdays.ToDictionary(day => day, _ => new ShiftHours(new TimeOnly(fromHour, 0), new TimeOnly(toHour, 0))));

    private static StaffRoster Roster(params MechanicRoster[] mechanics) => new(mechanics);

    private static List<BookedWindow> Booked(DateTime start, DateTime end, int count) =>
        [.. Enumerable.Repeat(new BookedWindow(start, end), count)];

    private sealed class FixedClock(DateTime now) : IDateTimeProvider
    {
        public DateTime UtcNow => now;

        public DateOnly TodayUtc => DateOnly.FromDateTime(now);
    }
}
