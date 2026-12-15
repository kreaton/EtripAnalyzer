using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;

namespace EtripAnalyzer;

/// <summary>SQLite store for imported trips. Re-importing the same or a newer export updates trips by (VIN, idPims).</summary>
public sealed class TripDatabase
{
    public string Path { get; }
    readonly string _connectionString;

    public TripDatabase(string path)
    {
        Path = path;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
        EnsureSchema();
        MigrateWallClockTimes();
        AddStreetColumns();
        FillStreets("StreetsWithNumbers");
    }

    /// <summary>
    /// Databases filled before version 1.1 stored the export's times as if they were UTC. They are local
    /// wall-clock times (see <see cref="MypImporter.WallClockToUtc"/>), so shift the stored values once.
    /// </summary>
    /// <summary>Version 1.3 stores street names on their own; add the columns and fill them from the stored export JSON.</summary>
    void AddStreetColumns()
    {
        using var c = Open();
        var cols = new HashSet<string>();
        using (var q = c.CreateCommand())
        {
            q.CommandText = "PRAGMA table_info(trips)";
            using var r = q.ExecuteReader();
            while (r.Read()) cols.Add(r.GetString(1));
        }
        if (cols.Contains("start_street")) return;

        using var a = c.CreateCommand();
        a.CommandText = "ALTER TABLE trips ADD COLUMN start_street TEXT; ALTER TABLE trips ADD COLUMN end_street TEXT;";
        a.ExecuteNonQuery();
    }

    /// <summary>
    /// Fills the street columns from the stored export JSON once per format change (marked by <paramref name="doneKey"/>):
    /// version 1.3 stored the street name alone, 1.4 adds the house number.
    /// </summary>
    void FillStreets(string doneKey)
    {
        if (GetSetting(doneKey) == "1") return;
        using var c = Open();
        using var tx = c.BeginTransaction();
        var rows = new List<(string Vin, long Id, string Raw)>();
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "SELECT vin, id_pims, raw_json FROM trips";
            using var r = q.ExecuteReader();
            while (r.Read()) rows.Add((r.GetString(0), r.GetInt64(1), r.IsDBNull(2) ? "" : r.GetString(2)));
        }
        using (var u = c.CreateCommand())
        {
            u.Transaction = tx;
            u.CommandText = "UPDATE trips SET start_street = $s, end_street = $e WHERE vin = $v AND id_pims = $i";
            var ps = u.Parameters.Add(new SqliteParameter { ParameterName = "$s" });
            var pe = u.Parameters.Add(new SqliteParameter { ParameterName = "$e" });
            var pv = u.Parameters.Add(new SqliteParameter { ParameterName = "$v" });
            var pi = u.Parameters.Add(new SqliteParameter { ParameterName = "$i" });
            foreach (var row in rows)
            {
                var (s, e) = MypImporter.StreetsFromRaw(row.Raw);
                ps.Value = s; pe.Value = e; pv.Value = row.Vin; pi.Value = row.Id;
                u.ExecuteNonQuery();
            }
        }
        using (var k = c.CreateCommand())
        {
            k.Transaction = tx;
            k.CommandText = "INSERT INTO settings (key, value) VALUES ($k, '1') ON CONFLICT(key) DO UPDATE SET value = '1'";
            k.Parameters.AddWithValue("$k", doneKey);
            k.ExecuteNonQuery();
        }
        tx.Commit();
    }

    void MigrateWallClockTimes()
    {
        const string key = "TimesAreWallClock";
        if (GetSetting(key) == "1") return;

        using var c = Open();
        using var tx = c.BeginTransaction();
        var rows = new List<(string Vin, long Id, string Start, string? End)>();
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "SELECT vin, id_pims, start_utc, end_utc FROM trips";
            using var r = q.ExecuteReader();
            while (r.Read()) rows.Add((r.GetString(0), r.GetInt64(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3)));
        }
        using (var u = c.CreateCommand())
        {
            u.Transaction = tx;
            u.CommandText = "UPDATE trips SET start_utc = $s, end_utc = $e WHERE vin = $v AND id_pims = $i";
            var ps = u.Parameters.Add(new SqliteParameter { ParameterName = "$s" });
            var pe = u.Parameters.Add(new SqliteParameter { ParameterName = "$e" });
            var pv = u.Parameters.Add(new SqliteParameter { ParameterName = "$v" });
            var pi = u.Parameters.Add(new SqliteParameter { ParameterName = "$i" });
            foreach (var row in rows)
            {
                ps.Value = Iso(MypImporter.WallClockToUtc(ParseIso(row.Start)));
                pe.Value = row.End is null ? DBNull.Value : Iso(MypImporter.WallClockToUtc(ParseIso(row.End)));
                pv.Value = row.Vin;
                pi.Value = row.Id;
                u.ExecuteNonQuery();
            }
        }
        using (var s = c.CreateCommand())
        {
            s.Transaction = tx;
            s.CommandText = "INSERT INTO settings (key, value) VALUES ($k, '1') ON CONFLICT(key) DO UPDATE SET value = '1'";
            s.Parameters.AddWithValue("$k", key);
            s.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public static string DefaultPath
    {
        get
        {
            // ETRIP_ANALYZER_DB points the app at another database, e.g. a demo copy for screenshots.
            var overridePath = Environment.GetEnvironmentVariable("ETRIP_ANALYZER_DB");
            if (!string.IsNullOrWhiteSpace(overridePath)) return System.IO.Path.GetFullPath(overridePath);

            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var path = System.IO.Path.Combine(docs, "EtripAnalyzer", "trips.db");
            // The app was called "E2008 Trips" at first: carry its database over once (the old copy is left in place).
            var legacy = System.IO.Path.Combine(docs, "E2008Trips", "trips.db");
            if (!File.Exists(path) && File.Exists(legacy))
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                File.Copy(legacy, path);
            }
            return path;
        }
    }

    SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        return c;
    }

    void EnsureSchema()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS trips (
                vin             TEXT    NOT NULL,
                id_pims         INTEGER NOT NULL,
                start_utc       TEXT    NOT NULL,
                end_utc         TEXT,
                distance_km     REAL    NOT NULL,
                travel_time_s   INTEGER NOT NULL,
                energy_wh       REAL,
                battery_level   INTEGER,
                autonomy_km     INTEGER,
                energy_type     INTEGER,
                start_mileage   REAL,
                end_mileage     REAL,
                start_lat       REAL,
                start_lon       REAL,
                end_lat         REAL,
                end_lon         REAL,
                start_address   TEXT,
                start_city      TEXT,
                end_address     TEXT,
                end_city        TEXT,
                category        TEXT,
                source          TEXT,
                price_electric  REAL,
                raw_json        TEXT,
                PRIMARY KEY (vin, id_pims)
            );
            CREATE INDEX IF NOT EXISTS ix_trips_start ON trips(start_utc);
            CREATE TABLE IF NOT EXISTS imports (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                file         TEXT NOT NULL,
                imported_utc TEXT NOT NULL,
                trip_count   INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS settings (
                key   TEXT PRIMARY KEY,
                value TEXT
            );
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>Inserts or updates the trips in one transaction. Returns (new, updated).</summary>
    public (int Added, int Updated) Upsert(IReadOnlyList<Trip> trips, string sourceFile)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();

        var existing = new HashSet<(string, long)>();
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "SELECT vin, id_pims FROM trips";
            using var r = q.ExecuteReader();
            while (r.Read()) existing.Add((r.GetString(0), r.GetInt64(1)));
        }

        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO trips (vin, id_pims, start_utc, end_utc, distance_km, travel_time_s, energy_wh, battery_level,
                autonomy_km, energy_type, start_mileage, end_mileage, start_lat, start_lon, end_lat, end_lon,
                start_address, start_city, end_address, end_city, category, source, price_electric, raw_json, start_street, end_street)
            VALUES ($vin, $id, $start, $end, $dist, $time, $wh, $bat, $aut, $etype, $sm, $em, $slat, $slon, $elat, $elon,
                $saddr, $scity, $eaddr, $ecity, $cat, $src, $price, $raw, $sstreet, $estreet)
            ON CONFLICT (vin, id_pims) DO UPDATE SET
                start_utc=excluded.start_utc, end_utc=excluded.end_utc, distance_km=excluded.distance_km,
                travel_time_s=excluded.travel_time_s, energy_wh=excluded.energy_wh, battery_level=excluded.battery_level,
                autonomy_km=excluded.autonomy_km, energy_type=excluded.energy_type, start_mileage=excluded.start_mileage,
                end_mileage=excluded.end_mileage, start_lat=excluded.start_lat, start_lon=excluded.start_lon,
                end_lat=excluded.end_lat, end_lon=excluded.end_lon, start_address=excluded.start_address,
                start_city=excluded.start_city, end_address=excluded.end_address, end_city=excluded.end_city,
                category=excluded.category, source=excluded.source, price_electric=excluded.price_electric,
                raw_json=excluded.raw_json, start_street=excluded.start_street, end_street=excluded.end_street;
            """;
        string[] names = ["$vin", "$id", "$start", "$end", "$dist", "$time", "$wh", "$bat", "$aut", "$etype", "$sm", "$em",
            "$slat", "$slon", "$elat", "$elon", "$saddr", "$scity", "$eaddr", "$ecity", "$cat", "$src", "$price", "$raw", "$sstreet", "$estreet"];
        var p = names.ToDictionary(n => n, n => cmd.Parameters.Add(new SqliteParameter { ParameterName = n }));

        int added = 0, updated = 0;
        foreach (var t in trips)
        {
            p["$vin"].Value = t.Vin;
            p["$id"].Value = t.IdPims;
            p["$start"].Value = Iso(t.StartUtc);
            p["$end"].Value = t.EndUtc is { } e ? Iso(e) : DBNull.Value;
            p["$dist"].Value = t.DistanceKm;
            p["$time"].Value = t.TravelTimeSeconds;
            p["$wh"].Value = Db(t.EnergyWh);
            p["$bat"].Value = Db(t.BatteryLevel);
            p["$aut"].Value = Db(t.AutonomyKm);
            p["$etype"].Value = Db(t.EnergyType);
            p["$sm"].Value = Db(t.StartMileage);
            p["$em"].Value = Db(t.EndMileage);
            p["$slat"].Value = Db(t.StartLat);
            p["$slon"].Value = Db(t.StartLon);
            p["$elat"].Value = Db(t.EndLat);
            p["$elon"].Value = Db(t.EndLon);
            p["$saddr"].Value = t.StartAddress;
            p["$scity"].Value = t.StartCity;
            p["$eaddr"].Value = t.EndAddress;
            p["$ecity"].Value = t.EndCity;
            p["$cat"].Value = t.Category;
            p["$src"].Value = t.Source;
            p["$price"].Value = Db(t.PriceElectric);
            p["$raw"].Value = t.RawJson;
            p["$sstreet"].Value = t.StartStreet;
            p["$estreet"].Value = t.EndStreet;
            cmd.ExecuteNonQuery();
            if (existing.Contains((t.Vin, t.IdPims))) updated++; else added++;
        }

        using (var log = c.CreateCommand())
        {
            log.Transaction = tx;
            log.CommandText = "INSERT INTO imports (file, imported_utc, trip_count) VALUES ($f, $d, $n)";
            log.Parameters.AddWithValue("$f", sourceFile);
            log.Parameters.AddWithValue("$d", Iso(DateTime.UtcNow));
            log.Parameters.AddWithValue("$n", trips.Count);
            log.ExecuteNonQuery();
        }

        tx.Commit();
        return (added, updated);
    }

    public List<Trip> LoadAll()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT vin, id_pims, start_utc, end_utc, distance_km, travel_time_s, energy_wh, battery_level, autonomy_km,
                   energy_type, start_mileage, end_mileage, start_lat, start_lon, end_lat, end_lon, start_address,
                   start_city, end_address, end_city, category, source, price_electric, raw_json, start_street, end_street
            FROM trips ORDER BY start_utc DESC
            """;
        using var r = cmd.ExecuteReader();
        var list = new List<Trip>();
        while (r.Read())
        {
            list.Add(new Trip
            {
                Vin = r.GetString(0),
                IdPims = r.GetInt64(1),
                StartUtc = ParseIso(r.GetString(2)),
                EndUtc = r.IsDBNull(3) ? null : ParseIso(r.GetString(3)),
                DistanceKm = r.GetDouble(4),
                TravelTimeSeconds = r.GetInt32(5),
                EnergyWh = NDouble(r, 6),
                BatteryLevel = NInt(r, 7),
                AutonomyKm = NInt(r, 8),
                EnergyType = NInt(r, 9),
                StartMileage = NDouble(r, 10),
                EndMileage = NDouble(r, 11),
                StartLat = NDouble(r, 12),
                StartLon = NDouble(r, 13),
                EndLat = NDouble(r, 14),
                EndLon = NDouble(r, 15),
                StartAddress = NStr(r, 16),
                StartCity = NStr(r, 17),
                EndAddress = NStr(r, 18),
                EndCity = NStr(r, 19),
                Category = NStr(r, 20),
                Source = NStr(r, 21),
                PriceElectric = NDouble(r, 22),
                RawJson = NStr(r, 23),
                StartStreet = NStr(r, 24),
                EndStreet = NStr(r, 25),
            });
        }
        return list;
    }

    public string? LastImportFile()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT file FROM imports ORDER BY id DESC LIMIT 1";
        return cmd.ExecuteScalar() as string;
    }

    public string? LastImportInfo()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT file, imported_utc, trip_count FROM imports ORDER BY id DESC LIMIT 1";
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return $"Last import: {System.IO.Path.GetFileName(r.GetString(0))} ({r.GetInt32(2)} trips) on {ParseIso(r.GetString(1)).ToLocalTime():g}";
    }

    public string? GetSetting(string key)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetSetting(string key, string value)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO settings (key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    static object Db<T>(T? v) where T : struct => v.HasValue ? v.Value : DBNull.Value;
    static string Iso(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture);
    static DateTime ParseIso(string s) =>
        DateTime.SpecifyKind(DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal), DateTimeKind.Utc);
    static double? NDouble(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
    static int? NInt(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
    static string NStr(SqliteDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);
}
