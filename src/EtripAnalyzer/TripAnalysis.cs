namespace EtripAnalyzer;

/// <summary>
/// Works out what the export leaves out, by comparing each trip with the one before it:
/// odometer gaps (driving that was never logged as a trip) and battery-based energy estimates
/// for trips the car reported 0 Wh or nothing for.
/// </summary>
public static class TripAnalysis
{
    /// <summary>Odometer differences up to this size are rounding, not missing trips.</summary>
    public const double MinGapKm = 0.5;
    /// <summary>Used when the data has too few clean trips to calibrate from.</summary>
    public const double FallbackKWhPerFullBattery = 50;

    public sealed record Calibration(double KWhPerFullBattery, int Samples, bool IsFallback);

    public static Calibration Annotate(List<Trip> trips)
    {
        var byVin = trips.GroupBy(t => t.Vin).Select(g => g.OrderBy(t => t.StartUtc).ToList()).ToList();

        // Pass 1: link each trip to the previous one and find odometer gaps.
        foreach (var list in byVin)
        {
            Trip? prev = null;
            foreach (var t in list)
            {
                t.PrevBatteryLevel = prev?.BatteryLevel;
                t.PrevEndMileage = prev?.EndMileage;
                t.GapKmBefore = prev?.EndMileage is { } pe && t.StartMileage is { } s && s - pe > MinGapKm ? Math.Round(s - pe, 1) : 0;
                t.EstimatedEnergyWh = null;
                t.GapEstimatedWh = null;
                prev = t;
            }
        }

        // Calibrate kWh per 100 % from trips that have reported energy, no gap before them and a clear battery drop.
        double wh = 0, pct = 0;
        int samples = 0;
        foreach (var t in trips)
        {
            if (t.EnergyReported && !t.HasGap && t.DistanceKm >= 10 && BatteryDrop(t) is >= 3 and var d)
            {
                wh += t.EnergyWh!.Value;
                pct += d;
                samples++;
            }
        }
        var cal = samples >= 10
            ? new Calibration(wh / pct * 100 / 1000, samples, false)
            : new Calibration(FallbackKWhPerFullBattery, samples, true);

        // Pass 2: estimate energy from the battery drop over the whole segment (gap + trip), split by distance.
        double whPerPercent = cal.KWhPerFullBattery * 1000 / 100;
        foreach (var t in trips)
        {
            if (BatteryDrop(t) is not { } drop || drop < 1) continue; // charged in between, or no change to measure
            double segmentKm = t.EndMileage is { } e && t.PrevEndMileage is { } pe ? e - pe : t.DistanceKm + t.GapKmBefore;
            if (segmentKm <= 0) continue;
            double segmentWh = drop * whPerPercent;
            double kmPerKWh = segmentKm / (segmentWh / 1000);
            if (kmPerKWh is < 1 or > 15) continue; // implausible: most likely charged part-way or parked for days
            double whPerKm = segmentWh / segmentKm;
            t.EstimatedEnergyWh = whPerKm * t.DistanceKm;
            if (t.HasGap) t.GapEstimatedWh = whPerKm * t.GapKmBefore;
        }
        return cal;
    }

    static int? BatteryDrop(Trip t) => t.PrevBatteryLevel is { } p && t.BatteryLevel is { } c ? p - c : null;
}
