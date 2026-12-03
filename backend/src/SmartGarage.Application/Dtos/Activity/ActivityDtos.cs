namespace SmartGarage.Application.Dtos.Activity;

/// <summary>The kinds of activity a feed can contain.</summary>
public static class ActivityKinds
{
    public const string Registration = "Registration";
    public const string Booking = "Booking";
    public const string StatusChange = "StatusChange";
    public const string Payment = "Payment";
    public const string Review = "Review";
    public const string Vehicle = "Vehicle";
}

/// <summary>One thing that happened, in words a person reads in a feed.</summary>
public sealed class ActivityItemResponse
{
    public DateTime AtUtc { get; init; }

    /// <summary>One of <see cref="ActivityKinds"/>.</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>Who did it, or "Sistem" for the scheduled jobs.</summary>
    public string ActorName { get; init; } = string.Empty;

    public string Text { get; init; } = string.Empty;

    /// <summary>Set when the activity concerns an appointment, so the client can open it.</summary>
    public int? AppointmentId { get; init; }
}

/// <summary>What the administrator sees about one user account besides its details.</summary>
public sealed class UserOverviewResponse
{
    public int UserId { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? LastLoginAtUtc { get; init; }

    public int VehicleCount { get; init; }

    public int AppointmentCount { get; init; }

    public int ActiveAppointmentCount { get; init; }

    public int CompletedAppointmentCount { get; init; }

    public int PaymentCount { get; init; }

    /// <summary>Charged by Stripe, less refunds Stripe confirmed.</summary>
    public decimal TotalPaid { get; init; }

    public int ReviewCount { get; init; }

    public IReadOnlyList<ActivityItemResponse> RecentActivity { get; init; } = [];
}

/// <summary>An appointment as it appears in a mechanic's list of work.</summary>
public sealed class AssignedWorkResponse
{
    public int AppointmentId { get; init; }

    public string AppointmentNumber { get; init; } = string.Empty;

    public DateTime ScheduledStartUtc { get; init; }

    public DateTime ScheduledEndUtc { get; init; }

    public string Status { get; init; } = string.Empty;

    public string CustomerFullName { get; init; } = string.Empty;

    public string VehicleDisplay { get; init; } = string.Empty;
}

/// <summary>A mechanic's assigned work and what they did recently.</summary>
public sealed class EmployeeOverviewResponse
{
    public int EmployeeId { get; init; }

    public DateTime? LastLoginAtUtc { get; init; }

    /// <summary>Every appointment ever assigned, whatever happened to it.</summary>
    public int AssignedTotal { get; init; }

    /// <summary>Assigned and not yet completed or cancelled.</summary>
    public int AssignedOpen { get; init; }

    public int CompletedJobs { get; init; }

    public IReadOnlyList<AssignedWorkResponse> UpcomingWork { get; init; } = [];

    public IReadOnlyList<ActivityItemResponse> RecentActivity { get; init; } = [];
}
