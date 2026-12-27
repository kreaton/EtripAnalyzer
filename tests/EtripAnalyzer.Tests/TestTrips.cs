using System.Globalization;

namespace EtripAnalyzer.Tests;

internal static class TestTrips
{
    /// <summary>Numbers and dates are shown in the user's culture; the tests need a fixed one.</summary>
    public static void UseInvariantCulture() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public static DateTime LocalToUtc(int year, int month, int day, int hour = 12) =>
        new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Local).ToUniversalTime();

    public static Trip Trip(DateTime startUtc, double km = 10, double? wh = null, int? battery = null,
        double? from = null, double? to = null, string vin = "VIN", int seconds = 0, long id = 0) => new()
    {
        Vin = vin, IdPims = id, StartUtc = startUtc, DistanceKm = km, EnergyWh = wh, BatteryLevel = battery,
        StartMileage = from, EndMileage = to, TravelTimeSeconds = seconds, StartCity = "A", EndCity = "B",
        StartAddress = "A", EndAddress = "B",
    };
}
