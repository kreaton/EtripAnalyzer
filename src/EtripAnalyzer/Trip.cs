namespace EtripAnalyzer;

/// <summary>One trip from a MyPeugeot / Stellantis ".myp.json" export, as stored in SQLite.</summary>
public sealed class Trip
{
    public required string Vin { get; init; }
    public long IdPims { get; init; }

    public DateTime StartUtc { get; init; }
    public DateTime? EndUtc { get; init; }

    public double DistanceKm { get; init; }
    public int TravelTimeSeconds { get; init; }

    /// <summary>Electric energy used on the trip, in Wh ("otherEnergyConsumption"). Null when the car did not report it.</summary>
    public double? EnergyWh { get; init; }
    /// <summary>Battery state of charge at the end of the trip, in %.</summary>
    public int? BatteryLevel { get; init; }
    /// <summary>Remaining electric range at the end of the trip, in km.</summary>
    public int? AutonomyKm { get; init; }
    public int? EnergyType { get; init; }

    public double? StartMileage { get; init; }
    public double? EndMileage { get; init; }

    public double? StartLat { get; init; }
    public double? StartLon { get; init; }
    public double? EndLat { get; init; }
    public double? EndLon { get; init; }

    public string StartAddress { get; init; } = "";
    public string StartCity { get; init; } = "";
    /// <summary>Street name and house number ("street" and "streetNumber" in the export), e.g. "Søndergade 13".</summary>
    public string StartStreet { get; init; } = "";
    public string EndStreet { get; init; } = "";
    public string EndAddress { get; init; } = "";
    public string EndCity { get; init; } = "";

    public string Category { get; init; } = "";
    public string Source { get; init; } = "";
    public double? PriceElectric { get; init; }
    public string RawJson { get; init; } = "";

    // ---- Derived values used by the UI ----

    public DateTime StartLocal => StartUtc.ToLocalTime();
    public DateTime? EndLocal => EndUtc?.ToLocalTime();
    public TimeSpan Duration => TimeSpan.FromSeconds(TravelTimeSeconds);
    public string DurationText => TripStats.FormatDuration(Duration);
    public double? OdometerKm => EndMileage is { } e && StartMileage is { } s ? e - s : null;
    public string MapUrl => StartLat is { } a && StartLon is { } b && EndLat is { } c && EndLon is { } d
        ? FormattableString.Invariant($"https://www.openstreetmap.org/directions?route={a}%2C{b}%3B{c}%2C{d}")
        : "";
    public double? EnergyKWh => EnergyWh / 1000.0;

    /// <summary>
    /// True when the trip has a usable energy figure. The car sometimes reports 0 Wh for trips of many km,
    /// which is missing data, not free driving, so 0 counts as unreported.
    /// </summary>
    public bool EnergyReported => EnergyWh is > 0 && DistanceKm > 0;

    /// <summary>Kilometres driven per kWh. Null for trips with no usable energy figure.</summary>
    public double? KmPerKWh => EnergyReported ? DistanceKm / (EnergyWh!.Value / 1000.0) : null;
    public double? AvgSpeedKmh => TravelTimeSeconds > 0 ? DistanceKm / (TravelTimeSeconds / 3600.0) : null;

    // ---- Filled in by TripAnalysis after loading (they depend on the previous trip) ----

    /// <summary>Battery % at the end of the previous trip, i.e. at the start of this one if it was not charged in between.</summary>
    public int? PrevBatteryLevel { get; set; }
    public double? PrevEndMileage { get; set; }
    /// <summary>Kilometres on the odometer between the previous trip's end and this trip's start: driving the car never logged as a trip.</summary>
    public double GapKmBefore { get; set; }
    /// <summary>Energy for this trip estimated from the battery % drop. Set only when the drop is usable.</summary>
    public double? EstimatedEnergyWh { get; set; }
    /// <summary>Estimated energy of the unrecorded driving before this trip.</summary>
    public double? GapEstimatedWh { get; set; }

    public bool HasGap => GapKmBefore > 0;
    /// <summary>True when the trip has no reported energy and the app uses the battery-based estimate instead.</summary>
    public bool IsEstimated => !EnergyReported && EstimatedEnergyWh is not null;
    /// <summary>Reported energy if there is any, otherwise the estimate.</summary>
    public double? EffectiveEnergyWh => EnergyReported ? EnergyWh : EstimatedEnergyWh;
    public double? EffectiveKWh => EffectiveEnergyWh / 1000.0;
    public double? EffectiveKmPerKWh => EffectiveEnergyWh is > 0 && DistanceKm > 0 ? DistanceKm / (EffectiveEnergyWh.Value / 1000.0) : null;
    public double? EstimatedKWh => EstimatedEnergyWh / 1000.0;
    public double? GapEstimatedKWh => GapEstimatedWh / 1000.0;

    public string EnergyText => FormatMaybeEstimated(EffectiveKWh, "N2");
    public string KmPerKWhText => FormatMaybeEstimated(EffectiveKmPerKWh, "N2");
    public string GapText => HasGap ? GapKmBefore.ToString("N1", System.Globalization.CultureInfo.CurrentCulture) : "";

    public string EnergyDetailText =>
        EnergyReported ? $"{EffectiveKWh!.Value.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)} kWh"
        : IsEstimated ? $"~{EffectiveKWh!.Value.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)} kWh (estimated)"
        : EnergyWh is 0 ? "not reported (car sent 0 Wh)" : "not reported";
    public string KmPerKWhDetailText => EffectiveKmPerKWh is null ? "–" : $"{KmPerKWhText} km/kWh";

    string FormatMaybeEstimated(double? v, string format) =>
        v is not { } x ? "–" : (IsEstimated ? "~" : "") + x.ToString(format, System.Globalization.CultureInfo.CurrentCulture);

    // ---- Data errors: trips whose own figures cannot be trusted ----

    /// <summary>Reported km/kWh outside this range is not physically plausible for the car (mostly 1–2 km hops where Wh rounding dominates).</summary>
    public const double MinPlausibleKmPerKWh = 1.5, MaxPlausibleKmPerKWh = 12;

    IReadOnlyList<string>? _issues;
    public IReadOnlyList<string> Issues => _issues ??= FindIssues();
    public bool HasIssues => Issues.Count > 0;
    public string IssuesText => string.Join("\n", Issues);

    List<string> FindIssues()
    {
        var list = new List<string>();
        var c = System.Globalization.CultureInfo.CurrentCulture;
        if (!EnergyReported)
            list.Add(EnergyWh is 0 ? "No energy reported (the car sent 0 Wh)" : "No energy reported");
        else if (KmPerKWh is { } k && k is < MinPlausibleKmPerKWh or > MaxPlausibleKmPerKWh)
            list.Add($"Implausible energy figure: {EnergyWh!.Value.ToString("N0", c)} Wh for {DistanceKm.ToString("N1", c)} km = {k.ToString("N1", c)} km/kWh");
        if (StartLat is null && string.IsNullOrWhiteSpace(StartAddress) || EndLat is null && string.IsNullOrWhiteSpace(EndAddress))
            list.Add("No position (no address or GPS coordinates)");
        if (BatteryLevel is null)
            list.Add("No battery level");
        if (DistanceKm <= 0)
            list.Add("No distance");
        return list;
    }

    /// <summary>"Street, City" for the start; whichever part exists, else the full address, else coordinates.</summary>
    public string From => Describe(StartStreet, StartCity, StartAddress, StartLat, StartLon);
    public string To => Describe(EndStreet, EndCity, EndAddress, EndLat, EndLon);

    static string Describe(string street, string city, string address, double? lat, double? lon)
    {
        var parts = new[] { street, city }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToArray();
        if (parts.Length > 0) return string.Join(", ", parts);
        if (!string.IsNullOrWhiteSpace(address)) return address.Trim();
        return lat is { } la && lon is { } lo ? FormattableString.Invariant($"{la:0.0000}, {lo:0.0000}") : "–";
    }
}
