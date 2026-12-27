using System.IO;
using System.Text.Json;

namespace EtripAnalyzer;

/// <summary>
/// Reads the MyPeugeot / Stellantis app export (".myp.json"): an array of vehicles,
/// each <c>{ "vin": "...", "trips": [ { start, end, distance, travelTime, otherEnergyConsumption, ... } ] }</c>.
/// </summary>
public static class MypImporter
{
    public static List<Trip> Read(string path)
    {
        // The file name does not matter (the app writes *.myp, *.myp.json or anything else): only the content is checked.
        using var stream = File.OpenRead(path);
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(stream, new JsonDocumentOptions { AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} is not a MyPeugeot trip export (it is not JSON: {ex.Message})", ex);
        }
        using var _ = doc;
        bool sawTripList = false;

        var trips = new List<Trip>();
        var root = doc.RootElement;
        IEnumerable<JsonElement> vehicles = root.ValueKind == JsonValueKind.Array
            ? root.EnumerateArray()
            : [root];

        foreach (var vehicle in vehicles)
        {
            if (vehicle.ValueKind != JsonValueKind.Object || !vehicle.TryGetProperty("trips", out var list) || list.ValueKind != JsonValueKind.Array)
                continue;
            string vin = Str(vehicle, "vin");
            sawTripList = true;

            foreach (var t in list.EnumerateArray())
            {
                var start = Obj(t, "start");
                var end = Obj(t, "end");
                var startDate = Date(start, "date");
                if (startDate is null) continue; // a trip without a start time is unusable

                long id = Long(t, "idPims") ?? Long(t, "id") ?? startDate.Value.Ticks;

                trips.Add(new Trip
                {
                    Vin = vin,
                    IdPims = id,
                    StartUtc = startDate.Value,
                    EndUtc = Date(end, "date"),
                    DistanceKm = Math.Round(Dbl(t, "distance") ?? 0, 2),
                    TravelTimeSeconds = (int)(Long(t, "travelTime") ?? 0),
                    EnergyWh = Dbl(t, "otherEnergyConsumption"),
                    BatteryLevel = (int?)Long(t, "otherEnergyLevel"),
                    AutonomyKm = (int?)Long(t, "otherEnergyAutonomy"),
                    EnergyType = (int?)Long(t, "otherEnergyType"),
                    StartMileage = Dbl(start, "mileage"),
                    EndMileage = Dbl(end, "mileage"),
                    StartLat = Dbl(start, "latitude"),
                    StartLon = Dbl(start, "longitude"),
                    EndLat = Dbl(end, "latitude"),
                    EndLon = Dbl(end, "longitude"),
                    StartAddress = Str(start, "address").Trim(),
                    StartCity = Str(start, "city"),
                    StartStreet = StreetWithNumber(start),
                    EndStreet = StreetWithNumber(end),
                    EndAddress = Str(end, "address").Trim(),
                    EndCity = Str(end, "city"),
                    Category = Str(t, "categoryLabel"),
                    Source = Str(t, "source"),
                    PriceElectric = Dbl(t, "priceElectric"),
                    RawJson = t.GetRawText(),
                });
            }
        }
        if (!sawTripList)
            throw new InvalidDataException($"{Path.GetFileName(path)} is not a MyPeugeot trip export: it has no \"trips\" list.");
        return trips;
    }

    /// <summary>Start and end "street number" from one trip's raw export JSON (used to fill older databases).</summary>
    public static (string Start, string End) StreetsFromRaw(string rawTrip)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawTrip);
            return (StreetWithNumber(Obj(doc.RootElement, "start")), StreetWithNumber(Obj(doc.RootElement, "end")));
        }
        catch (JsonException) { return ("", ""); }
    }

    /// <summary>Street name followed by the house number, Danish style ("Søndergade 13"); either part may be missing.</summary>
    static string StreetWithNumber(JsonElement? place)
    {
        var street = Str(place, "street").Trim();
        var number = Str(place, "streetNumber").Trim();
        return street.Length == 0 ? "" : number.Length == 0 ? street : $"{street} {number}";
    }

    static JsonElement? Obj(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    static string Str(JsonElement? e, string name) =>
        e is { } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    static double? Dbl(JsonElement? e, string name) =>
        e is { } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    static long? Long(JsonElement? e, string name) =>
        Dbl(e, name) is { } d ? (long)Math.Round(d) : null;

    static DateTime? Date(JsonElement? e, string name) =>
        e is { } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            && DateTime.TryParse(v.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d)
            ? WallClockToUtc(d)
            : null;

    /// <summary>
    /// The export writes times like "2026-12-11T13:14:08.000Z", but despite the "Z" they are the car's local
    /// (Danish) wall-clock time, not UTC: read as UTC every trip came out one hour late in winter and two in summer.
    /// So the digits are taken as local time and converted to real UTC for storage.
    /// </summary>
    public static DateTime WallClockToUtc(DateTime literal) =>
        DateTime.SpecifyKind(literal, DateTimeKind.Local).ToUniversalTime();
}
