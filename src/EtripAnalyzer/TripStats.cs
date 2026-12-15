using System.Globalization;

namespace EtripAnalyzer;

/// <summary>Aggregates over a set of trips. Efficiency figures use only trips that report energy, weighted by distance.</summary>
public sealed class TripStats
{
    public int Count { get; private init; }
    public double TotalKm { get; private init; }
    public double TotalKWh { get; private init; }
    /// <summary>Distance driven on trips that report energy (the denominator for efficiency).</summary>
    public double KmWithEnergy { get; private init; }
    public int TripsWithoutEnergy { get; private init; }
    public TimeSpan TotalDuration { get; private init; }
    public DateTime? First { get; private init; }
    public DateTime? Last { get; private init; }
    public int DrivingDays { get; private init; }
    public Trip? Longest { get; private init; }
    public Trip? MostEfficient { get; private init; }
    public Trip? LeastEfficient { get; private init; }
    public double? OdometerStart { get; private init; }
    public double? OdometerEnd { get; private init; }

    /// <summary>Odometer km between trips that were never logged as trips.</summary>
    public double GapKm { get; private init; }
    public int GapCount { get; private init; }
    /// <summary>Trips without reported energy that got a battery-based estimate.</summary>
    public int EstimatedTrips { get; private init; }
    /// <summary>Reported energy plus estimates for unreported trips and for unrecorded (gap) driving.</summary>
    public double KWhInclEstimates { get; private init; }
    /// <summary>Distance that <see cref="KWhInclEstimates"/> covers (trips with reported or estimated energy, plus estimated gaps).</summary>
    public double KmInclEstimates { get; private init; }

    public double OdometerKm => TotalKm + GapKm;
    public bool HasGaps => GapCount > 0;
    public bool HasEstimates => KWhInclEstimates - TotalKWh > 0.001;
    public double EstimatedExtraKWh => KWhInclEstimates - TotalKWh;
    public double? KmPerKWhInclEstimates => KWhInclEstimates > 0 ? KmInclEstimates / KWhInclEstimates : null;

    public string TotalDurationText => FormatDuration(TotalDuration);
    public static string FormatDuration(TimeSpan t) => $"{(int)t.TotalHours}:{t.Minutes:00}";

    public double? KmPerKWh => TotalKWh > 0 ? KmWithEnergy / TotalKWh : null;
    public double? AvgSpeedKmh => TotalDuration.TotalHours > 0 ? TotalKm / TotalDuration.TotalHours : null;
    public double? AvgTripKm => Count > 0 ? TotalKm / Count : null;
    public double? AvgTripMinutes => Count > 0 ? TotalDuration.TotalMinutes / Count : null;
    /// <summary>Calendar days from the first to the last trip, inclusive.</summary>
    public int SpanDays => First is { } f && Last is { } l ? (int)(l.Date - f.Date).TotalDays + 1 : 0;
    public double? KmPerDay => SpanDays > 0 ? TotalKm / SpanDays : null;
    public double? KWhPerDay => SpanDays > 0 ? TotalKWh / SpanDays : null;
    public double? TripsPerDrivingDay => DrivingDays > 0 ? (double)Count / DrivingDays : null;

    /// <summary>Trips shorter than this are left out of best/worst efficiency: short hops are dominated by heating and rounding.</summary>
    public const double MinKmForEfficiencyRanking = 5;

    /// <param name="gapTrips">Trips whose gaps (unrecorded driving before them) count. Defaults to <paramref name="trips"/>;
    /// pass the unfiltered set when faulty trips are hidden, since the driving before them still happened.</param>
    public static TripStats Compute(IReadOnlyCollection<Trip> trips, IReadOnlyCollection<Trip>? gapTrips = null)
    {
        gapTrips ??= trips;
        var withEnergy = trips.Where(t => t.EnergyReported).ToList();
        var ranked = withEnergy.Where(t => t.DistanceKm >= MinKmForEfficiencyRanking).OrderByDescending(t => t.KmPerKWh).ToList();
        var mileages = trips.SelectMany(t => new[] { t.StartMileage, t.EndMileage }).Where(m => m is > 0).Select(m => m!.Value).ToList();

        return new TripStats
        {
            Count = trips.Count,
            TotalKm = trips.Sum(t => t.DistanceKm),
            TotalKWh = withEnergy.Sum(t => t.EnergyWh!.Value) / 1000.0,
            KmWithEnergy = withEnergy.Sum(t => t.DistanceKm),
            TripsWithoutEnergy = trips.Count - withEnergy.Count,
            TotalDuration = TimeSpan.FromSeconds(trips.Sum(t => (double)t.TravelTimeSeconds)),
            First = trips.Count > 0 ? trips.Min(t => t.StartLocal) : null,
            Last = trips.Count > 0 ? trips.Max(t => t.StartLocal) : null,
            DrivingDays = trips.Select(t => t.StartLocal.Date).Distinct().Count(),
            Longest = trips.MaxBy(t => t.DistanceKm),
            MostEfficient = ranked.FirstOrDefault(),
            LeastEfficient = ranked.LastOrDefault(),
            OdometerStart = mileages.Count > 0 ? mileages.Min() : null,
            OdometerEnd = mileages.Count > 0 ? mileages.Max() : null,
            GapKm = gapTrips.Sum(t => t.GapKmBefore),
            GapCount = gapTrips.Count(t => t.HasGap),
            EstimatedTrips = trips.Count(t => t.IsEstimated),
            KWhInclEstimates = (trips.Sum(t => t.EffectiveEnergyWh ?? 0) + gapTrips.Sum(t => t.GapEstimatedWh ?? 0)) / 1000.0,
            KmInclEstimates = trips.Where(t => t.EffectiveEnergyWh is > 0).Sum(t => t.DistanceKm)
                            + gapTrips.Where(t => t.GapEstimatedWh is not null).Sum(t => t.GapKmBefore),
        };
    }
}

public enum GroupPeriod { Day, Week, Month, Year }

/// <summary>One row of the period summary table.</summary>
public sealed class PeriodRow
{
    public required string Label { get; init; }
    public required DateTime PeriodStart { get; init; }
    public required TripStats Stats { get; init; }
    /// <summary>0..1, for the bar drawn behind the km/kWh value.</summary>
    public double EfficiencyBar { get; set; }
    /// <summary>0..1, for the bar drawn behind the distance value.</summary>
    public double DistanceBar { get; set; }

    /// <param name="trips">Trips matching the filters, faulty ones included.</param>
    /// <param name="hideErrors">Leave faulty trips out of the figures but keep their gaps.</param>
    public static List<PeriodRow> Build(IEnumerable<Trip> trips, GroupPeriod period, bool hideErrors = false)
    {
        var rows = trips
            .GroupBy(t => PeriodStartOf(t.StartLocal, period))
            .OrderByDescending(g => g.Key)
            .Select(g => new PeriodRow { Label = LabelOf(g.Key, period), PeriodStart = g.Key, Stats = hideErrors ? TripStats.Compute(g.Where(t => !t.HasIssues).ToList(), g.ToList()) : TripStats.Compute(g.ToList()) })
            .ToList();

        double maxEff = rows.Select(r => r.Stats.KmPerKWh ?? 0).DefaultIfEmpty(0).Max();
        double maxKm = rows.Select(r => r.Stats.TotalKm).DefaultIfEmpty(0).Max();
        foreach (var r in rows)
        {
            r.EfficiencyBar = maxEff > 0 ? (r.Stats.KmPerKWh ?? 0) / maxEff : 0;
            r.DistanceBar = maxKm > 0 ? r.Stats.TotalKm / maxKm : 0;
        }
        return rows;
    }

    static DateTime PeriodStartOf(DateTime d, GroupPeriod p) => p switch
    {
        GroupPeriod.Day => d.Date,
        GroupPeriod.Week => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)), // Monday
        GroupPeriod.Month => new DateTime(d.Year, d.Month, 1),
        _ => new DateTime(d.Year, 1, 1),
    };

    static string LabelOf(DateTime start, GroupPeriod p)
    {
        var c = CultureInfo.CurrentCulture;
        return p switch
        {
            GroupPeriod.Day => start.ToString("ddd d MMM yyyy", c),
            GroupPeriod.Week => $"Week {ISOWeek.GetWeekOfYear(start)} {ISOWeek.GetYear(start)} ({start.ToString("d MMM", c)})",
            GroupPeriod.Month => c.TextInfo.ToTitleCase(start.ToString("MMMM yyyy", c)),
            _ => start.Year.ToString(c),
        };
    }
}
