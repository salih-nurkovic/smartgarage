using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartGarage.Application.Abstractions;
using SmartGarage.Application.Options;
using SmartGarage.Domain.Entities;
using SmartGarage.Domain.Enums;
using SmartGarage.Domain.Scheduling;

namespace SmartGarage.Application.Services;

public sealed record BookedWindow(DateTime StartUtc, DateTime EndUtc);

public sealed record SlotState(bool IsAvailable, int FreePlaces, string? UnavailableReason);

public sealed record ShiftHours(TimeOnly Start, TimeOnly End);

/// <summary>One mechanic's weekly shifts; a day that is missing is a day off.</summary>
public sealed record MechanicRoster(int EmployeeId, IReadOnlyDictionary<DayOfWeek, ShiftHours> Shifts)
{
    /// <summary>True when every stretch of the job falls inside this mechanic's shift that day.</summary>
    public bool Covers(IEnumerable<WorkSegment> work) =>
        work.All(segment =>
            Shifts.TryGetValue(segment.StartUtc.DayOfWeek, out var shift)
            && shift.Start <= TimeOnly.FromDateTime(segment.StartUtc)
            && TimeOnly.FromDateTime(segment.EndUtc) <= shift.End);
}

/// <summary>The mechanics who can be given work, and the days on which any of them works.</summary>
public sealed record StaffRoster(IReadOnlyList<MechanicRoster> Mechanics)
{
    public IReadOnlySet<DayOfWeek> WorkingDays { get; } =
        Mechanics.SelectMany(m => m.Shifts.Keys).ToHashSet();

    public MechanicRoster? Find(int employeeId) => Mechanics.FirstOrDefault(m => m.EmployeeId == employeeId);

    /// <summary>The same roster with one mechanic's week replaced, to test a schedule before it is saved.</summary>
    public StaffRoster With(MechanicRoster mechanic) =>
        new([.. Mechanics.Where(m => m.EmployeeId != mechanic.EmployeeId), mechanic]);
}

/// <summary>
/// The one definition of when the garage can take a vehicle.
/// <para>
/// The slot list a customer is shown and the check a booking must pass both come from here,
/// so what is offered is exactly what will be accepted. Availability is decided on the
/// server; a client that sent a time of its own choosing is checked just the same.
/// </para>
/// <para>
/// Working hours are kept in UTC and shown as they are - the garage's clock. A time is
/// offered only when at least one available mechanic is on shift for every hour of the job,
/// and when fewer than <see cref="BookingOptions.MaxConcurrent"/> vehicles are in the garage
/// at the busiest moment of it.
/// </para>
/// </summary>
public interface ISlotPlanner
{
    IReadOnlyList<DateTime> SlotStartsFor(DateOnly day);

    bool IsSlotStart(DateTime startUtc);

    /// <summary>The shifts of every active mechanic who takes new work.</summary>
    Task<StaffRoster> LoadRosterAsync(CancellationToken ct);

    Task<IReadOnlyList<BookedWindow>> LoadBookedAsync(
        DateTime fromUtc,
        DateTime toUtc,
        int? exceptAppointmentId,
        CancellationToken ct);

    /// <summary>
    /// The stretches of work a job of this length takes from this start, through the garage's
    /// hours on the days someone works. Empty when nobody works on any day.
    /// </summary>
    IReadOnlyList<WorkSegment> Plan(DateTime startUtc, int durationMinutes, StaffRoster roster);

    /// <summary>The working stretches of a window that is already booked.</summary>
    IReadOnlyList<WorkSegment> WorkWithin(DateTime startUtc, DateTime endUtc, StaffRoster roster);

    /// <summary>
    /// Whether a job planned as <paramref name="work"/> can be taken. When the appointment
    /// already has a mechanic, <paramref name="assignedEmployeeId"/> must be the one on shift.
    /// </summary>
    SlotState Evaluate(
        DateTime startUtc,
        IReadOnlyList<WorkSegment> work,
        StaffRoster roster,
        IReadOnlyList<BookedWindow> booked,
        int? assignedEmployeeId = null);
}

public sealed class SlotPlanner : ISlotPlanner
{
    private readonly IAppDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly BookingOptions _booking;
    private readonly BusinessHoursOptions _hours;

    public SlotPlanner(
        IAppDbContext db,
        IDateTimeProvider clock,
        IOptions<BookingOptions> booking,
        IOptions<BusinessHoursOptions> hours)
    {
        _db = db;
        _clock = clock;
        _booking = booking.Value;
        _hours = hours.Value;
    }

    // A slot may start only if it also fits before closing time, which is what makes the last
    // bookable hour 16:00 for a garage that closes at 17:00.
    public IReadOnlyList<DateTime> SlotStartsFor(DateOnly day)
    {
        var starts = new List<DateTime>();
        var slot = TimeSpan.FromMinutes(_booking.SlotMinutes);
        var closes = day.ToDateTime(_hours.WorkdayEnd, DateTimeKind.Utc);

        for (var start = day.ToDateTime(_hours.WorkdayStart, DateTimeKind.Utc); start + slot <= closes; start += slot)
        {
            starts.Add(start);
        }

        return starts;
    }

    public bool IsSlotStart(DateTime startUtc) =>
        SlotStartsFor(DateOnly.FromDateTime(startUtc)).Contains(startUtc);

    public async Task<StaffRoster> LoadRosterAsync(CancellationToken ct)
    {
        var shifts = await _db.Set<EmployeeSchedule>()
            .Where(s => s.IsWorkingDay
                        && s.EmployeeProfile.IsAvailableForAssignment
                        && s.EmployeeProfile.User.IsActive)
            .Select(s => new { s.EmployeeProfileId, s.DayOfWeek, s.StartTime, s.EndTime })
            .ToListAsync(ct);

        return new StaffRoster(shifts
            .GroupBy(s => s.EmployeeProfileId)
            .Select(g => new MechanicRoster(
                g.Key,
                g.ToDictionary(s => s.DayOfWeek, s => new ShiftHours(s.StartTime, s.EndTime))))
            .ToList());
    }

    public async Task<IReadOnlyList<BookedWindow>> LoadBookedAsync(
        DateTime fromUtc,
        DateTime toUtc,
        int? exceptAppointmentId,
        CancellationToken ct) =>
        await _db.Set<Appointment>()
            .Where(a => a.Status != AppointmentStatus.Completed
                        && a.Status != AppointmentStatus.Cancelled
                        && a.Id != exceptAppointmentId
                        && a.ScheduledStartUtc < toUtc
                        && fromUtc < a.ScheduledEndUtc)
            .Select(a => new BookedWindow(a.ScheduledStartUtc, a.ScheduledEndUtc))
            .ToListAsync(ct);

    public IReadOnlyList<WorkSegment> Plan(DateTime startUtc, int durationMinutes, StaffRoster roster) =>
        roster.WorkingDays.Count == 0
            ? []
            : WorkingTimeCalculator.GetSegments(
                startUtc, durationMinutes, _hours.WorkdayStart, _hours.WorkdayEnd, roster.WorkingDays.Contains);

    public IReadOnlyList<WorkSegment> WorkWithin(DateTime startUtc, DateTime endUtc, StaffRoster roster) =>
        WorkingTimeCalculator.GetSegmentsWithin(
            startUtc, endUtc, _hours.WorkdayStart, _hours.WorkdayEnd, roster.WorkingDays.Contains);

    public SlotState Evaluate(
        DateTime startUtc,
        IReadOnlyList<WorkSegment> work,
        StaffRoster roster,
        IReadOnlyList<BookedWindow> booked,
        int? assignedEmployeeId = null)
    {
        var now = _clock.UtcNow;

        if (startUtc <= now)
        {
            return Unavailable("Izabrani termin je već prošao.");
        }

        if (startUtc > now.AddDays(_booking.MaxDaysAhead))
        {
            return Unavailable($"Rezervacije se primaju najviše {_booking.MaxDaysAhead} dana unaprijed.");
        }

        if (work.Count == 0 || !roster.WorkingDays.Contains(startUtc.DayOfWeek))
        {
            return Unavailable("Servis ne radi izabranog dana.");
        }

        if (assignedEmployeeId is { } employeeId)
        {
            if (roster.Find(employeeId)?.Covers(work) != true)
            {
                return Unavailable(
                    "Mehaničar dodijeljen ovoj rezervaciji ne radi u cijelom trajanju posla u izabranom terminu.");
            }
        }
        else if (!roster.Mechanics.Any(m => m.Covers(work)))
        {
            return Unavailable("U izabranom terminu nijedan mehaničar ne radi u cijelom trajanju posla.");
        }

        var free = _booking.MaxConcurrent - PeakOccupancy(startUtc, work[^1].EndUtc, booked);

        return free > 0
            ? new SlotState(true, free, null)
            : Unavailable("Sva mjesta u ovom terminu su zauzeta. Izaberite drugi termin.");
    }

    /// <summary>
    /// The most vehicles in the garage at any one moment of the window. Two bookings that
    /// follow each other hold one place, not two.
    /// </summary>
    public static int PeakOccupancy(DateTime startUtc, DateTime endUtc, IReadOnlyList<BookedWindow> booked)
    {
        var overlapping = booked.Where(b => b.StartUtc < endUtc && startUtc < b.EndUtc).ToList();

        // The count only rises where a booking begins, so the peak is at the start of the
        // window or at the start of one of the bookings inside it.
        return overlapping
            .Select(b => b.StartUtc > startUtc ? b.StartUtc : startUtc)
            .Append(startUtc)
            .Select(moment => overlapping.Count(b => b.StartUtc <= moment && moment < b.EndUtc))
            .DefaultIfEmpty(0)
            .Max();
    }

    private static SlotState Unavailable(string reason) => new(false, 0, reason);
}
