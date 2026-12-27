using static EtripAnalyzer.Tests.TestTrips;

namespace EtripAnalyzer.Tests;

public class TripStatsTests
{
    public TripStatsTests() => UseInvariantCulture();

    [Fact]
    public void Efficiency_is_weighted_by_distance_and_leaves_out_trips_without_energy()
    {
        var stats = TripStats.Compute(
        [
            Trip(LocalToUtc(2026, 3, 2), km: 60, wh: 10_000, seconds: 3600),
            Trip(LocalToUtc(2026, 3, 2, 15), km: 10, wh: 4_000, seconds: 900),
            Trip(LocalToUtc(2026, 3, 5), km: 30, seconds: 900),
        ]);

        Assert.Equal(3, stats.Count);
        Assert.Equal(100, stats.TotalKm);
        Assert.Equal(14, stats.TotalKWh, 6);
        Assert.Equal(5, stats.KmPerKWh!.Value, 6);        // 70 km on 14 kWh
        Assert.Equal(1, stats.TripsWithoutEnergy);
        Assert.Equal("1:30", stats.TotalDurationText);
        Assert.Equal(2, stats.DrivingDays);
        Assert.Equal(4, stats.SpanDays);
        Assert.Equal(25, stats.KmPerDay);
    }

    [Fact]
    public void Short_hops_do_not_become_the_best_or_worst_trip()
    {
        var good = Trip(LocalToUtc(2026, 3, 2), km: 60, wh: 10_000);
        var bad = Trip(LocalToUtc(2026, 3, 3), km: 10, wh: 4_000);
        var hop = Trip(LocalToUtc(2026, 3, 4), km: 1, wh: 1_000);
        var stats = TripStats.Compute([hop, bad, good]);
        Assert.Same(good, stats.MostEfficient);
        Assert.Same(bad, stats.LeastEfficient);
        Assert.Same(good, stats.Longest);
    }

    [Fact]
    public void Estimates_are_added_but_kept_apart_from_reported_energy()
    {
        var estimated = Trip(LocalToUtc(2026, 3, 2), km: 40);
        estimated.EstimatedEnergyWh = 8_000;
        estimated.GapKmBefore = 10;
        estimated.GapEstimatedWh = 2_000;
        var stats = TripStats.Compute([Trip(LocalToUtc(2026, 3, 1), km: 50, wh: 10_000), estimated]);

        Assert.Equal(10, stats.TotalKWh, 6);
        Assert.Equal(20, stats.KWhInclEstimates, 6);
        Assert.Equal(100, stats.OdometerKm, 6);
        Assert.Equal(5, stats.KmPerKWhInclEstimates!.Value, 6);
        Assert.True(stats.HasEstimates && stats.HasGaps);
    }

    [Fact]
    public void No_trips_give_no_figures()
    {
        var stats = TripStats.Compute([]);
        Assert.Null(stats.KmPerKWh);
        Assert.Null(stats.AvgTripKm);
        Assert.Null(stats.First);
        Assert.Equal(0, stats.SpanDays);
        Assert.Empty(PeriodRow.Build([], GroupPeriod.Month));
    }

    [Fact]
    public void Weeks_start_on_monday_and_belong_to_their_iso_year()
    {
        // Thursday 31 December 2026 and Sunday 3 January 2027 are both in week 53 of 2026
        var row = Assert.Single(PeriodRow.Build(
            [Trip(LocalToUtc(2026, 12, 31)), Trip(LocalToUtc(2027, 1, 3))], GroupPeriod.Week));
        Assert.Equal(new DateTime(2026, 12, 28), row.PeriodStart);
        Assert.StartsWith("Week 53 2026", row.Label);
    }

    [Theory]
    [InlineData(GroupPeriod.Day, 3)]
    [InlineData(GroupPeriod.Month, 2)]
    [InlineData(GroupPeriod.Year, 1)]
    public void Trips_are_grouped_newest_first(GroupPeriod period, int rows)
    {
        var result = PeriodRow.Build(
            [Trip(LocalToUtc(2026, 1, 1), km: 5), Trip(LocalToUtc(2026, 2, 1), km: 10), Trip(LocalToUtc(2026, 2, 2), km: 10)], period);
        Assert.Equal(rows, result.Count);
        Assert.Equal(result.OrderByDescending(r => r.PeriodStart), result);
        Assert.Equal(1, result.Max(r => r.DistanceBar));
    }

    [Fact]
    public void Hidden_faulty_trips_still_count_their_gap()
    {
        var faulty = Trip(LocalToUtc(2026, 3, 2), km: 40);     // no energy
        faulty.GapKmBefore = 7;
        var row = Assert.Single(PeriodRow.Build([faulty], GroupPeriod.Year, hideErrors: true));
        Assert.Equal(0, row.Stats.Count);
        Assert.Equal(7, row.Stats.GapKm);
    }
}
