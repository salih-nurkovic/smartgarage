using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartGarage.Application.Abstractions;
using SmartGarage.Application.Dtos.Activity;
using SmartGarage.Domain.Constants;
using SmartGarage.Domain.Entities;
using SmartGarage.Domain.Enums;
using SmartGarage.Domain.Exceptions;

namespace SmartGarage.Application.Services;

public interface IActivityService
{
    /// <summary>The latest activity across the garage, for the dashboard.</summary>
    Task<IReadOnlyList<ActivityItemResponse>> GetRecentAsync(CancellationToken ct);

    Task<UserOverviewResponse> GetUserOverviewAsync(int userId, CancellationToken ct);

    Task<EmployeeOverviewResponse> GetEmployeeOverviewAsync(int employeeId, CancellationToken ct);
}

/// <summary>
/// What users have been doing, read from the records the actions leave behind: accounts,
/// bookings, status changes, payments, reviews and vehicles. Nothing extra is logged for it.
/// <para>
/// Each kind is one bounded query, newest first; the feed is the newest of all of them. The
/// number of queries does not grow with the number of rows.
/// </para>
/// </summary>
public sealed class ActivityService : IActivityService
{
    private const int FeedSize = 10;
    private const string SystemActorName = "Sistem";
    private const string DateTimeFormat = "dd.MM.yyyy. HH:mm";

    private readonly IAppDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public ActivityService(IAppDbContext db, ICurrentUserService currentUser, IDateTimeProvider clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    // Money is shown to administrators only, on the dashboard as everywhere else.
    private bool SeesPayments => _currentUser.IsInRole(Roles.Administrator);

    public async Task<IReadOnlyList<ActivityItemResponse>> GetRecentAsync(CancellationToken ct) =>
        await FeedAsync(userId: null, includePayments: SeesPayments, ct);

    public async Task<UserOverviewResponse> GetUserOverviewAsync(int userId, CancellationToken ct)
    {
        var refunded = _db.Set<Refund>().Where(r => r.Status == RefundStatus.Succeeded);

        var overview = await _db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new
                {
                    UserId = u.Id,
                    u.CreatedAtUtc,
                    u.LastLoginAtUtc,
                    VehicleCount = _db.Set<Vehicle>().Count(v => v.OwnerId == u.Id),
                    AppointmentCount = _db.Set<Appointment>().Count(a => a.CustomerId == u.Id),
                    ActiveAppointmentCount = _db.Set<Appointment>().Count(a =>
                        a.CustomerId == u.Id
                        && a.Status != AppointmentStatus.Completed
                        && a.Status != AppointmentStatus.Cancelled),
                    CompletedAppointmentCount = _db.Set<Appointment>()
                        .Count(a => a.CustomerId == u.Id && a.Status == AppointmentStatus.Completed),
                    PaymentCount = _db.Set<Payment>()
                        .Count(p => p.PayerId == u.Id && p.Status == PaymentStatus.Succeeded),
                    TotalPaid = (_db.Set<Payment>()
                                    .Where(p => p.PayerId == u.Id && p.Status == PaymentStatus.Succeeded)
                                    .Sum(p => (decimal?)p.AmountChargedStripe) ?? 0)
                                - (refunded.Where(r => r.Payment.PayerId == u.Id).Sum(r => (decimal?)r.Amount) ?? 0),
                    ReviewCount = _db.Set<Review>().Count(r => r.AuthorId == u.Id),
                })
                .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Korisnik nije pronađen.");

        return new UserOverviewResponse
        {
            UserId = overview.UserId,
            CreatedAtUtc = overview.CreatedAtUtc,
            LastLoginAtUtc = overview.LastLoginAtUtc,
            VehicleCount = overview.VehicleCount,
            AppointmentCount = overview.AppointmentCount,
            ActiveAppointmentCount = overview.ActiveAppointmentCount,
            CompletedAppointmentCount = overview.CompletedAppointmentCount,
            PaymentCount = overview.PaymentCount,
            TotalPaid = overview.TotalPaid,
            ReviewCount = overview.ReviewCount,
            RecentActivity = await FeedAsync(userId, includePayments: true, ct),
        };
    }

    public async Task<EmployeeOverviewResponse> GetEmployeeOverviewAsync(int employeeId, CancellationToken ct)
    {
        var employee = await _db.Set<EmployeeProfile>()
                .AsNoTracking()
                .Where(e => e.Id == employeeId)
                .Select(e => new
                {
                    e.UserId,
                    e.User.LastLoginAtUtc,
                    AssignedTotal = e.AssignedAppointments.Count,
                    AssignedOpen = e.AssignedAppointments.Count(a =>
                        a.Status != AppointmentStatus.Completed && a.Status != AppointmentStatus.Cancelled),
                    CompletedJobs = e.AssignedAppointments.Count(a => a.Status == AppointmentStatus.Completed),
                })
                .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Zaposlenik nije pronađen.");

        var now = _clock.UtcNow;

        var upcoming = await _db.Set<Appointment>()
            .AsNoTracking()
            .Where(a => a.AssignedEmployeeId == employeeId
                        && a.Status != AppointmentStatus.Completed
                        && a.Status != AppointmentStatus.Cancelled
                        && a.ScheduledEndUtc > now)
            .OrderBy(a => a.ScheduledStartUtc)
            .Take(FeedSize)
            .Select(a => new
            {
                a.Id,
                a.AppointmentNumber,
                a.ScheduledStartUtc,
                a.ScheduledEndUtc,
                a.Status,
                Customer = a.Customer.FirstName + " " + a.Customer.LastName,
                Vehicle = a.Vehicle.Brand.Name + " " + a.Vehicle.Model.Name + " (" + a.Vehicle.RegistrationPlate + ")",
            })
            .ToListAsync(ct);

        return new EmployeeOverviewResponse
        {
            EmployeeId = employeeId,
            LastLoginAtUtc = employee.LastLoginAtUtc,
            AssignedTotal = employee.AssignedTotal,
            AssignedOpen = employee.AssignedOpen,
            CompletedJobs = employee.CompletedJobs,
            UpcomingWork = upcoming
                .Select(a => new AssignedWorkResponse
                {
                    AppointmentId = a.Id,
                    AppointmentNumber = a.AppointmentNumber,
                    ScheduledStartUtc = a.ScheduledStartUtc,
                    ScheduledEndUtc = a.ScheduledEndUtc,
                    Status = StatusLabel(a.Status),
                    CustomerFullName = a.Customer,
                    VehicleDisplay = a.Vehicle,
                })
                .ToList(),

            // A mechanic's own actions are the status changes they made.
            RecentActivity = await FeedAsync(employee.UserId, includePayments: false, ct),
        };
    }

    /// <summary>
    /// The newest activity, of everyone or of one user. Each kind is read newest first and
    /// bounded, so the merged feed is exact for its size.
    /// </summary>
    private async Task<IReadOnlyList<ActivityItemResponse>> FeedAsync(
        int? userId,
        bool includePayments,
        CancellationToken ct)
    {
        var items = new List<ActivityItemResponse>();

        var accounts = await _db.Users
            .AsNoTracking()
            .Where(u => userId == null || u.Id == userId)
            .OrderByDescending(u => u.CreatedAtUtc)
            .Take(FeedSize)
            .Select(u => new { u.CreatedAtUtc, Name = u.FirstName + " " + u.LastName })
            .ToListAsync(ct);

        items.AddRange(accounts.Select(u => new ActivityItemResponse
        {
            AtUtc = u.CreatedAtUtc,
            Kind = ActivityKinds.Registration,
            ActorName = u.Name,
            Text = "Otvoren je korisnički nalog.",
        }));

        var bookings = await _db.Set<Appointment>()
            .AsNoTracking()
            .Where(a => userId == null || a.CustomerId == userId)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(FeedSize)
            .Select(a => new
            {
                a.Id,
                a.CreatedAtUtc,
                a.AppointmentNumber,
                a.ScheduledStartUtc,
                Name = a.Customer.FirstName + " " + a.Customer.LastName,
            })
            .ToListAsync(ct);

        items.AddRange(bookings.Select(a => new ActivityItemResponse
        {
            AtUtc = a.CreatedAtUtc,
            Kind = ActivityKinds.Booking,
            ActorName = a.Name,
            Text = $"Zakazan termin {a.AppointmentNumber} za {Format(a.ScheduledStartUtc)}.",
            AppointmentId = a.Id,
        }));

        // The creation of a booking is already in the list above; these are the changes after it.
        var changes = await _db.Set<AppointmentStatusHistory>()
            .AsNoTracking()
            .Where(h => h.FromStatus != null && (userId == null || h.ChangedByUserId == userId))
            .OrderByDescending(h => h.ChangedAtUtc)
            .ThenByDescending(h => h.Id)
            .Take(FeedSize)
            .Select(h => new
            {
                h.AppointmentId,
                h.ChangedAtUtc,
                h.FromStatus,
                h.ToStatus,
                h.Reason,
                h.Appointment.AppointmentNumber,
                Name = h.ChangedByUser == null ? null : h.ChangedByUser.FirstName + " " + h.ChangedByUser.LastName,
            })
            .ToListAsync(ct);

        items.AddRange(changes.Select(h => new ActivityItemResponse
        {
            AtUtc = h.ChangedAtUtc,
            Kind = ActivityKinds.StatusChange,
            ActorName = h.Name ?? SystemActorName,
            Text = h.FromStatus == h.ToStatus
                ? $"{h.AppointmentNumber}: {h.Reason}"
                : $"{h.AppointmentNumber}: {StatusLabel(h.FromStatus!.Value)} → {StatusLabel(h.ToStatus)}"
                  + (string.IsNullOrWhiteSpace(h.Reason) ? "." : $". Razlog: {h.Reason}"),
            AppointmentId = h.AppointmentId,
        }));

        if (includePayments)
        {
            var payments = await _db.Set<Payment>()
                .AsNoTracking()
                .Where(p => p.Status == PaymentStatus.Succeeded && p.PaidAtUtc != null
                            && (userId == null || p.PayerId == userId))
                .OrderByDescending(p => p.PaidAtUtc)
                .Take(FeedSize)
                .Select(p => new
                {
                    p.AppointmentId,
                    PaidAtUtc = p.PaidAtUtc!.Value,
                    p.PaymentNumber,
                    p.AmountChargedStripe,
                    p.Currency,
                    p.Appointment.AppointmentNumber,
                    Name = p.Payer.FirstName + " " + p.Payer.LastName,
                })
                .ToListAsync(ct);

            items.AddRange(payments.Select(p => new ActivityItemResponse
            {
                AtUtc = p.PaidAtUtc,
                Kind = ActivityKinds.Payment,
                ActorName = p.Name,
                Text = $"Plaćeno {p.AmountChargedStripe.ToString("0.00", CultureInfo.InvariantCulture)} {p.Currency} "
                       + $"za {p.AppointmentNumber} ({p.PaymentNumber}).",
                AppointmentId = p.AppointmentId,
            }));
        }

        var reviews = await _db.Set<Review>()
            .AsNoTracking()
            .Where(r => userId == null || r.AuthorId == userId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(FeedSize)
            .Select(r => new
            {
                r.AppointmentId,
                r.CreatedAtUtc,
                r.Rating,
                Service = r.Service.Name,
                Name = r.Author.FirstName + " " + r.Author.LastName,
            })
            .ToListAsync(ct);

        items.AddRange(reviews.Select(r => new ActivityItemResponse
        {
            AtUtc = r.CreatedAtUtc,
            Kind = ActivityKinds.Review,
            ActorName = r.Name,
            Text = $"Ocijenjena usluga „{r.Service}” sa {r.Rating}/5.",
            AppointmentId = r.AppointmentId,
        }));

        var vehicles = await _db.Set<Vehicle>()
            .AsNoTracking()
            .Where(v => userId == null || v.OwnerId == userId)
            .OrderByDescending(v => v.CreatedAtUtc)
            .Take(FeedSize)
            .Select(v => new
            {
                v.CreatedAtUtc,
                Vehicle = v.Brand.Name + " " + v.Model.Name + " (" + v.RegistrationPlate + ")",
                Name = v.Owner.FirstName + " " + v.Owner.LastName,
            })
            .ToListAsync(ct);

        items.AddRange(vehicles.Select(v => new ActivityItemResponse
        {
            AtUtc = v.CreatedAtUtc,
            Kind = ActivityKinds.Vehicle,
            ActorName = v.Name,
            Text = $"Dodano vozilo {v.Vehicle}.",
        }));

        return items.OrderByDescending(i => i.AtUtc).Take(FeedSize).ToList();
    }

    private static string StatusLabel(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Pending => "Na čekanju",
        AppointmentStatus.Confirmed => "Potvrđeno",
        AppointmentStatus.InProgress => "U toku",
        AppointmentStatus.Completed => "Završeno",
        AppointmentStatus.Cancelled => "Otkazano",
        _ => status.ToString(),
    };

    private static string Format(DateTime value) => value.ToString(DateTimeFormat, CultureInfo.InvariantCulture);
}
