using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartGarage.Application.Abstractions;
using SmartGarage.Application.Common;
using SmartGarage.Application.Dtos.Appointments;
using SmartGarage.Application.Options;
using SmartGarage.Domain.Constants;
using SmartGarage.Domain.Entities;
using SmartGarage.Domain.Exceptions;

namespace SmartGarage.Application.Services;

public interface IAvailabilityService
{
    Task<IReadOnlyList<SlotResponse>> GetSlotsAsync(SlotSearchRequest request, CancellationToken ct);
}

/// <summary>
/// The slots of one day, each marked free or taken, for the booking screen.
/// <para>
/// It asks <see cref="ISlotPlanner"/> the same questions a booking is checked with, so a slot
/// shown as free here is one the server will accept. The whole day is answered with a fixed
/// number of queries however many slots it has.
/// </para>
/// </summary>
public sealed class AvailabilityService : IAvailabilityService
{
    private readonly IAppDbContext _db;
    private readonly ISlotPlanner _planner;
    private readonly ICurrentUserService _currentUser;
    private readonly BookingOptions _booking;

    public AvailabilityService(
        IAppDbContext db,
        ISlotPlanner planner,
        ICurrentUserService currentUser,
        IOptions<BookingOptions> booking)
    {
        _db = db;
        _planner = planner;
        _currentUser = currentUser;
        _booking = booking.Value;
    }

    public async Task<IReadOnlyList<SlotResponse>> GetSlotsAsync(SlotSearchRequest request, CancellationToken ct)
    {
        var (duration, moving) = request.AppointmentId is { } appointmentId
            ? await GetAppointmentAsync(appointmentId, ct)
            : (await GetDurationAsync(request.ServiceIds, ct), null);

        var roster = await _planner.LoadRosterAsync(ct);

        // Nobody works that day: there is nothing to offer, and no end time to work out.
        if (!roster.WorkingDays.Contains(request.Date.DayOfWeek))
        {
            return [];
        }

        var windows = _planner.SlotStartsFor(request.Date)
            .Select(start => (Start: start, Work: _planner.Plan(start, duration, roster)))
            .ToList();

        if (windows.Count == 0)
        {
            return [];
        }

        var booked = await _planner.LoadBookedAsync(
            windows[0].Start, windows.Max(w => w.Work[^1].EndUtc), moving?.Id, ct);

        return windows
            .Select(window =>
            {
                var state = _planner.Evaluate(window.Start, window.Work, roster, booked, moving?.AssignedEmployeeId);

                return new SlotResponse
                {
                    StartUtc = window.Start,
                    EndUtc = window.Work[^1].EndUtc,
                    IsAvailable = state.IsAvailable,
                    FreePlaces = state.FreePlaces,
                    UnavailableReason = state.UnavailableReason,
                };
            })
            .ToList();
    }

    // Before any service is chosen the screen can still show which hours are open at all, so
    // an empty selection is treated as a job of one slot.
    private async Task<int> GetDurationAsync(IReadOnlyList<int> serviceIds, CancellationToken ct)
    {
        var ids = serviceIds.Distinct().ToList();

        if (ids.Count == 0)
        {
            return _booking.SlotMinutes;
        }

        var durations = await _db.Set<Service>()
            .Where(ServiceAvailability.IsBookable)
            .Where(s => ids.Contains(s.Id))
            .Select(s => s.EstimatedDurationMinutes)
            .ToListAsync(ct);

        return durations.Count == ids.Count
            ? durations.Sum()
            : throw new ValidationException("serviceIds", "Jedna ili više izabranih usluga više nije dostupna.");
    }

    // The length a move is checked with is the booked one, exactly as RescheduleAsync uses it.
    private async Task<(int Duration, MovingAppointment Moving)> GetAppointmentAsync(int id, CancellationToken ct)
    {
        var query = _db.Set<Appointment>().Where(a => a.Id == id);

        if (_currentUser.IsInRole(Roles.Customer))
        {
            var userId = _currentUser.RequireUserId();
            query = query.Where(a => a.CustomerId == userId);
        }

        var appointment = await query
                .Select(a => new
                {
                    a.Id,
                    a.AssignedEmployeeId,
                    Duration = a.Items.Sum(i => i.DurationMinutesSnapshot * i.Quantity),
                })
                .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Rezervacija nije pronađena.");

        return (appointment.Duration, new MovingAppointment(appointment.Id, appointment.AssignedEmployeeId));
    }

    private sealed record MovingAppointment(int Id, int? AssignedEmployeeId);
}
