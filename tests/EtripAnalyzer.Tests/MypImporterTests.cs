namespace EtripAnalyzer.Tests;

public sealed class MypImporterTests : IDisposable
{
    private readonly TempFolder _temp = new();
    public void Dispose() => _temp.Dispose();

    private List<Trip> Read(string json)
    {
        var file = _temp.File("export.myp");
        File.WriteAllText(file, json);
        return MypImporter.Read(file);
    }

    [Fact]
    public void A_trip_is_read_with_all_its_figures()
    {
        var trip = Assert.Single(Read("""
            [ { "vin": "VR3", "trips": [ {
                "idPims": 42, "distance": 12.3456, "travelTime": 900, "otherEnergyConsumption": 2100.5,
                "otherEnergyLevel": 71, "otherEnergyAutonomy": 210, "categoryLabel": "Work",
                "start": { "date": "2026-06-11T13:14:08.000Z", "mileage": 1000, "latitude": 55.5, "longitude": 12.5,
                           "street": "Søndergade", "streetNumber": "13", "city": "Aarhus", "address": " Søndergade 13 " },
                "end": { "date": "2026-06-11T13:29:08.000Z", "mileage": 1012.3, "street": "Torvet" } }, ] } ]
            """));

        Assert.Equal(("VR3", 42L), (trip.Vin, trip.IdPims));
        Assert.Equal(12.35, trip.DistanceKm);
        Assert.Equal(2100.5, trip.EnergyWh);
        Assert.Equal(71, trip.BatteryLevel);
        Assert.Equal("Søndergade 13", trip.StartStreet);
        Assert.Equal("Søndergade 13", trip.StartAddress);
        Assert.Equal("Torvet", trip.EndStreet);
        Assert.Null(trip.EndLat);
        Assert.Contains("\"idPims\"", trip.RawJson);
    }

    [Theory]
    [InlineData("2026-06-11T13:14:08.000Z")]
    [InlineData("2026-12-11T13:14:08.000Z")]
    public void The_time_is_the_cars_wall_clock_despite_the_z(string date)
    {
        var trip = Assert.Single(Read($$"""{ "vin": "V", "trips": [ { "start": { "date": "{{date}}" } } ] }"""));
        Assert.Equal(new TimeSpan(13, 14, 8), trip.StartLocal.TimeOfDay);
        Assert.Equal(DateTimeKind.Utc, trip.StartUtc.Kind);
    }

    [Fact]
    public void Trips_without_a_start_time_are_skipped_and_other_types_do_not_break_the_import()
    {
        var trip = Assert.Single(Read("""
            [ { "vin": "V", "trips": [
                { "distance": 5 },
                { "id": 7, "distance": "far", "otherEnergyConsumption": null, "start": { "date": "2026-06-11T10:00:00Z" }, "end": null } ] },
              { "vin": "NO TRIPS" } ]
            """));
        Assert.Equal(7, trip.IdPims);
        Assert.Equal(0, trip.DistanceKm);
        Assert.Null(trip.EnergyWh);
        Assert.Null(trip.EndUtc);
    }

    [Theory]
    [InlineData("not json", "not JSON")]
    [InlineData("""{ "vin": "V" }""", "no \"trips\" list")]
    [InlineData("[1, 2]", "no \"trips\" list")]
    public void Another_file_is_refused_with_the_reason(string content, string reason) =>
        Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => Read(content)).Message);
}
