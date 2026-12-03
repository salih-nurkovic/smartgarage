using System.Linq.Expressions;
using SmartGarage.Domain.Entities;

namespace SmartGarage.Application.Common;

/// <summary>
/// When a service can be offered to a customer. The catalogue, the slot list, a new booking
/// and the recommender all filter by this one rule, so a service hidden in one place cannot
/// still be booked through another.
/// </summary>
public static class ServiceAvailability
{
    public static readonly Expression<Func<Service, bool>> IsBookable =
        s => s.IsActive && s.Category.IsActive;
}
