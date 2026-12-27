using static EtripAnalyzer.Tests.TestTrips;

namespace EtripAnalyzer.Tests;

public class TripAnalysisTests
{
    private static readonly DateTime Start = LocalToUtc(2026, 3, 2, 8);

    [Fact]
    public void Missing_energy_is_estimated_from_the_battery_drop()
    {
        var second = Trip(Start.AddHours(2), km: 50, battery: 60, from: 1000, to: 1050);
        var calibration = TripAnalysis.Annotate([second, Trip(Start, battery: 80, to: 1000)]);   // the order does not matter

        Assert.True(calibration.IsFallback);
        Assert.Equal(80, second.PrevBatteryLevel);
        Assert.False(second.HasGap);
        Assert.Equal(10_000, second.EstimatedEnergyWh!.Value, 6);     // 20 % of 50 kWh
    }

    [Fact]
    public void Driving_that_was_never_logged_gets_its_share_of_the_energy()
    {
        var second = Trip(Start.AddHours(2), km: 40, battery: 60, from: 1010, to: 1050);
        TripAnalysis.Annotate([Trip(Start, battery: 80, to: 1000), second]);

        Assert.Equal(10, second.GapKmBefore);
        Assert.Equal(8_000, second.EstimatedEnergyWh!.Value, 6);
        Assert.Equal(2_000, second.GapEstimatedWh!.Value, 6);
    }

    [Fact]
    public void Rounding_of_the_odometer_is_not_a_gap()
    {
        var second = Trip(Start.AddHours(2), from: 1000.5, to: 1010);
        TripAnalysis.Annotate([Trip(Start, to: 1000), second]);
        Assert.False(second.HasGap);
    }

    [Theory]
    [InlineData(95)]     // charged in between
    [InlineData(80)]     // no change to measure
    [InlineData(79)]     // 100 km on 1 %: not possible
    public void There_is_no_estimate_when_the_drop_says_nothing(int battery)
    {
        var second = Trip(Start.AddHours(2), km: 100, battery: battery, from: 1000, to: 1100);
        TripAnalysis.Annotate([Trip(Start, battery: 80, to: 1000), second]);
        Assert.Null(second.EstimatedEnergyWh);
    }

    [Fact]
    public void Ten_clean_trips_calibrate_the_battery_size()
    {
        var trips = Enumerable.Range(0, 11).Select(i =>
            Trip(Start.AddHours(i), km: 20, wh: 4000, battery: 100 - 10 * i, from: 20 * i, to: 20 * (i + 1))).ToList();
        var calibration = TripAnalysis.Annotate(trips);

        Assert.False(calibration.IsFallback);
        Assert.Equal(10, calibration.Samples);
        Assert.Equal(40, calibration.KWhPerFullBattery, 6);           // 4 kWh for every 10 %
    }

    [Fact]
    public void Two_cars_are_not_mixed_up()
    {
        var other = Trip(Start.AddHours(1), battery: 50, from: 500, to: 510, vin: "OTHER");
        TripAnalysis.Annotate([Trip(Start, battery: 80, to: 100), other]);
        Assert.Null(other.PrevBatteryLevel);
        Assert.False(other.HasGap);
    }
}
