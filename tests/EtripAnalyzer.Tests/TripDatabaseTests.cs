using Microsoft.Data.Sqlite;
using static EtripAnalyzer.Tests.TestTrips;

namespace EtripAnalyzer.Tests;

public sealed class TripDatabaseTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private string DbPath => _temp.File(@"data\trips.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();      // or the file stays open
        _temp.Dispose();
    }

    private void Execute(string sql)
    {
        using var c = new SqliteConnection($"Data Source={DbPath}");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void Saved_trips_come_back_newest_first()
    {
        var early = Trip(LocalToUtc(2026, 3, 2), km: 12.5, wh: 2000, battery: 70, from: 100, to: 112.5, seconds: 600, id: 1);
        var late = Trip(LocalToUtc(2026, 3, 3), id: 2);
        var db = new TripDatabase(DbPath);
        Assert.Equal((2, 0), db.Upsert([early, late], @"C:\x\export.myp"));

        var loaded = new TripDatabase(DbPath).LoadAll();
        Assert.Equal([2L, 1L], loaded.Select(t => t.IdPims));
        var trip = loaded[1];
        Assert.Equal(early.StartUtc, trip.StartUtc);
        Assert.Equal((12.5, 2000d, 70, 112.5, 600), (trip.DistanceKm, trip.EnergyWh, trip.BatteryLevel, trip.EndMileage, trip.TravelTimeSeconds));
        Assert.Null(loaded[0].EnergyWh);
        Assert.Null(loaded[0].EndUtc);
        Assert.Equal(@"C:\x\export.myp", db.LastImportFile());
        Assert.StartsWith("Last import: export.myp (2 trips)", db.LastImportInfo());
    }

    [Fact]
    public void Importing_again_updates_instead_of_adding_twice()
    {
        var db = new TripDatabase(DbPath);
        db.Upsert([Trip(LocalToUtc(2026, 3, 2), km: 5, id: 1)], "a");
        Assert.Equal((1, 1), db.Upsert(
            [Trip(LocalToUtc(2026, 3, 2), km: 6, id: 1), Trip(LocalToUtc(2026, 3, 2), id: 1, vin: "OTHER")], "b"));

        var loaded = db.LoadAll();
        Assert.Equal(2, loaded.Count);
        Assert.Equal(6, loaded.Single(t => t.Vin == "VIN").DistanceKm);
    }

    [Fact]
    public void Settings_are_stored_and_replaced()
    {
        var db = new TripDatabase(DbPath);
        Assert.Null(db.GetSetting("x"));
        db.SetSetting("x", "1");
        db.SetSetting("x", "2");
        Assert.Equal("2", db.GetSetting("x"));
    }

    [Fact]
    public void Times_from_before_version_1_1_are_corrected_once()
    {
        new TripDatabase(DbPath).Upsert([Trip(LocalToUtc(2026, 7, 1), id: 1)], "a");
        Execute("UPDATE trips SET start_utc = '2026-07-01T13:14:08Z'; DELETE FROM settings WHERE key = 'TimesAreWallClock'");

        var expected = new TimeSpan(13, 14, 8);
        Assert.Equal(expected, new TripDatabase(DbPath).LoadAll()[0].StartLocal.TimeOfDay);
        Assert.Equal(expected, new TripDatabase(DbPath).LoadAll()[0].StartLocal.TimeOfDay);
    }

    [Fact]
    public void Older_databases_get_their_streets_from_the_stored_export()
    {
        new TripDatabase(DbPath).Upsert([Trip(LocalToUtc(2026, 7, 1), id: 1)], "a");
        Execute("""
            ALTER TABLE trips DROP COLUMN start_street; ALTER TABLE trips DROP COLUMN end_street;
            DELETE FROM settings WHERE key = 'StreetsWithNumbers';
            UPDATE trips SET raw_json = '{ "start": { "street": "Torvet", "streetNumber": "3" }, "end": { "street": "Havnen" } }';
            """);
        SqliteConnection.ClearAllPools();

        var trip = Assert.Single(new TripDatabase(DbPath).LoadAll());
        Assert.Equal(("Torvet 3", "Havnen"), (trip.StartStreet, trip.EndStreet));
    }
}
