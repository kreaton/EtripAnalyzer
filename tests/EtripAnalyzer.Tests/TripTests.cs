using static EtripAnalyzer.Tests.TestTrips;

namespace EtripAnalyzer.Tests;

public class TripTests
{
    public TripTests() => UseInvariantCulture();

    private static readonly DateTime Day = LocalToUtc(2026, 3, 2);

    [Fact]
    public void Efficiency_and_speed_come_from_energy_distance_and_time()
    {
        var trip = Trip(Day, km: 30, wh: 5000, seconds: 1800);
        Assert.Equal(6, trip.KmPerKWh!.Value, 6);
        Assert.Equal(60, trip.AvgSpeedKmh!.Value, 6);
        Assert.Equal("0:30", trip.DurationText);
    }

    [Fact]
    public void Zero_energy_counts_as_not_reported()
    {
        var trip = Trip(Day, km: 30, wh: 0);
        Assert.False(trip.EnergyReported);
        Assert.Null(trip.KmPerKWh);
        Assert.Equal("–", trip.EnergyText);
        Assert.Contains("No energy reported (the car sent 0 Wh)", trip.Issues);
    }

    [Fact]
    public void An_estimate_is_marked_and_never_replaces_reported_energy()
    {
        var estimated = Trip(Day, km: 30);
        estimated.EstimatedEnergyWh = 6000;
        Assert.True(estimated.IsEstimated);
        Assert.Equal("~6.00", estimated.EnergyText);

        var reported = Trip(Day, km: 30, wh: 5000);
        reported.EstimatedEnergyWh = 6000;
        Assert.False(reported.IsEstimated);
        Assert.Equal(5000, reported.EffectiveEnergyWh);
    }

    [Theory]
    [InlineData(20, 5000, false)]     // 4 km/kWh
    [InlineData(1, 5000, true)]       // 0.2 km/kWh
    [InlineData(20, 1000, true)]      // 20 km/kWh
    public void Implausible_energy_is_an_issue(double km, double wh, bool issue) =>
        Assert.Equal(issue, Trip(Day, km, wh, battery: 50).HasIssues);

    [Fact]
    public void A_place_is_described_by_the_best_there_is()
    {
        Trip At(string street, string city, string address, double? lat = null, double? lon = null) => new()
            { Vin = "V", StartStreet = street, StartCity = city, StartAddress = address, StartLat = lat, StartLon = lon };

        Assert.Equal("Søndergade 13, Aarhus", At("Søndergade 13", "Aarhus", "x").From);
        Assert.Equal("Aarhus", At(" ", "Aarhus", "x").From);
        Assert.Equal("full address", At("", "", " full address ").From);
        Assert.Equal("55.1235, 12.5000", At("", "", "", 55.12345, 12.5).From);
        Assert.Equal("–", At("", "", "").From);
    }

    [Fact]
    public void The_map_link_needs_both_positions_and_uses_decimal_points()
    {
        var trip = new Trip { Vin = "V", StartLat = 55.5, StartLon = 12.25, EndLat = 56, EndLon = 13.5 };
        Assert.EndsWith("route=55.5%2C12.25%3B56%2C13.5", trip.MapUrl);
        Assert.Equal("", new Trip { Vin = "V", StartLat = 55.5, StartLon = 12.25 }.MapUrl);
    }
}
