using SmartGarage.Domain.Entities;

namespace SmartGarage.Application.Services;

/// <summary>
/// When a service is due again after it was done. A completed appointment and a service the
/// customer records as done elsewhere both start the interval the same way, from the date and
/// the odometer reading of that one occasion.
/// </summary>
internal static class NextServiceReminder
{
    public static ServiceReminder? For(
        int vehicleId,
        int serviceId,
        int? monthsInterval,
        int? mileageIntervalKm,
        DateTime performedAtUtc,
        int performedAtMileageKm,
        DateTime nowUtc) =>
        monthsInterval is null && mileageIntervalKm is null
            ? null
            : new ServiceReminder
            {
                VehicleId = vehicleId,
                ServiceId = serviceId,
                DueDateUtc = monthsInterval is { } months ? performedAtUtc.AddMonths(months) : null,
                DueMileageKm = mileageIntervalKm is { } km ? performedAtMileageKm + km : null,
                CreatedAtUtc = nowUtc,
            };
}
