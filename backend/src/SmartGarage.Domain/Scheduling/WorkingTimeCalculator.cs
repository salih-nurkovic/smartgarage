namespace SmartGarage.Domain.Scheduling;

/// <summary>One continuous stretch of work on one day.</summary>
public sealed record WorkSegment(DateTime StartUtc, DateTime EndUtc);

/// <summary>
/// Works out when a job ends, counting only the hours the garage is open.
/// <para>
/// The instructions single out long durations (25 h, 48 h) as a case that must be computed
/// correctly. Adding the minutes to the start time would have a 25-hour job finish in the
/// middle of the night; here the remainder carries over to the next working day instead.
/// </para>
/// <para>
/// The job is returned as the stretches of work it takes on each day, because a mechanic has
/// to be on shift for every one of them, not only when the job starts.
/// </para>
/// </summary>
public static class WorkingTimeCalculator
{
    // A week with no working day at all would otherwise loop forever.
    private const int MaxDaysToSearch = 366;

    public static DateTime GetEnd(
        DateTime startUtc,
        int workMinutes,
        TimeOnly dayStart,
        TimeOnly dayEnd,
        Func<DayOfWeek, bool> isWorkingDay) =>
        GetSegments(startUtc, workMinutes, dayStart, dayEnd, isWorkingDay)[^1].EndUtc;

    public static IReadOnlyList<WorkSegment> GetSegments(
        DateTime startUtc,
        int workMinutes,
        TimeOnly dayStart,
        TimeOnly dayEnd,
        Func<DayOfWeek, bool> isWorkingDay)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workMinutes);
        EnsureDayIsValid(dayStart, dayEnd);

        var segments = new List<WorkSegment>();
        var remaining = TimeSpan.FromMinutes(workMinutes);
        var day = DateOnly.FromDateTime(startUtc);
        var cursor = startUtc;

        for (var searched = 0; searched < MaxDaysToSearch; searched++)
        {
            var opens = day.ToDateTime(dayStart, DateTimeKind.Utc);
            var closes = day.ToDateTime(dayEnd, DateTimeKind.Utc);

            if (isWorkingDay(day.DayOfWeek) && cursor < closes)
            {
                var from = cursor > opens ? cursor : opens;
                var available = closes - from;

                if (remaining <= available)
                {
                    segments.Add(new WorkSegment(from, from + remaining));
                    return segments;
                }

                segments.Add(new WorkSegment(from, closes));
                remaining -= available;
            }

            day = day.AddDays(1);
            cursor = day.ToDateTime(dayStart, DateTimeKind.Utc);
        }

        throw new InvalidOperationException("No working day was found to finish the job in.");
    }

    /// <summary>
    /// The working stretches inside a window that is already booked: the hours of each working
    /// day between its start and its end.
    /// </summary>
    public static IReadOnlyList<WorkSegment> GetSegmentsWithin(
        DateTime startUtc,
        DateTime endUtc,
        TimeOnly dayStart,
        TimeOnly dayEnd,
        Func<DayOfWeek, bool> isWorkingDay)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        EnsureDayIsValid(dayStart, dayEnd);

        var segments = new List<WorkSegment>();

        for (var day = DateOnly.FromDateTime(startUtc); day <= DateOnly.FromDateTime(endUtc); day = day.AddDays(1))
        {
            if (!isWorkingDay(day.DayOfWeek))
            {
                continue;
            }

            var opens = day.ToDateTime(dayStart, DateTimeKind.Utc);
            var closes = day.ToDateTime(dayEnd, DateTimeKind.Utc);
            var from = startUtc > opens ? startUtc : opens;
            var to = endUtc < closes ? endUtc : closes;

            if (from < to)
            {
                segments.Add(new WorkSegment(from, to));
            }
        }

        return segments;
    }

    private static void EnsureDayIsValid(TimeOnly dayStart, TimeOnly dayEnd)
    {
        if (dayEnd <= dayStart)
        {
            throw new ArgumentException("The working day must end after it starts.", nameof(dayEnd));
        }
    }
}
