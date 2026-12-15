using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;

namespace EtripAnalyzer;

public enum RangePreset { AllTime, Last7Days, Last30Days, ThisMonth, LastMonth, ThisYear, Custom }

public sealed class MainViewModel : INotifyPropertyChanged
{
    public static string DownloadsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>The newest MyPeugeot export (*.myp.json) in Downloads or one of its direct subfolders, or null.</summary>
    public static string? FindNewestExport()
    {
        var root = DownloadsFolder;
        if (!Directory.Exists(root)) return null;
        var folders = new[] { root }.Concat(SafeDirs(root));
        return folders
            .SelectMany(d => { try { return Directory.EnumerateFiles(d, "*.myp.json"); } catch (IOException) { return []; } catch (UnauthorizedAccessException) { return []; } })
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();

        static IEnumerable<string> SafeDirs(string d)
        {
            try { return Directory.GetDirectories(d); }
            catch (IOException) { return []; }
            catch (UnauthorizedAccessException) { return []; }
        }
    }

    readonly TripDatabase _db;
    List<Trip> _all = [];
    bool _suppress;

    public MainViewModel(TripDatabase db)
    {
        _db = db;
        if (double.TryParse(db.GetSetting("PricePerKWh"), NumberStyles.Float, CultureInfo.InvariantCulture, out var price))
            _pricePerKWh = price;
        _hideErrors = db.GetSetting("HideErrors") == "1";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }

    // ---- Data ----

    public string DatabasePath => _db.Path;

    TripAnalysis.Calibration _calibration = new(TripAnalysis.FallbackKWhPerFullBattery, 0, true);
    /// <summary>kWh per 100 % battery, worked out from trips that report energy; used for the estimates.</summary>
    public TripAnalysis.Calibration Calibration { get => _calibration; private set => Set(ref _calibration, value); }

    string _status = "";
    public string Status { get => _status; set => Set(ref _status, value); }

    string _vin = "";
    public string Vin { get => _vin; private set => Set(ref _vin, value); }

    IReadOnlyList<Trip> _trips = [];
    public IReadOnlyList<Trip> Trips { get => _trips; private set => Set(ref _trips, value); }

    Trip? _selected;
    public Trip? SelectedTrip
    {
        get => _selected;
        set { if (Set(ref _selected, value)) Raise(nameof(HasSelection)); }
    }
    public bool HasSelection => _selected is not null;

    TripStats _stats = TripStats.Compute([]);
    public TripStats Stats { get => _stats; private set { Set(ref _stats, value); Raise(nameof(EstimatedCost)); } }

    TripStats _allStats = TripStats.Compute([]);
    public TripStats AllStats { get => _allStats; private set => Set(ref _allStats, value); }

    IReadOnlyList<PeriodRow> _monthly = [];
    /// <summary>One row per calendar month in date order, empty months included, for the chart.</summary>
    public IReadOnlyList<PeriodRow> MonthlyRows { get => _monthly; private set => Set(ref _monthly, value); }

    IReadOnlyList<PeriodRow> _periods = [];
    public IReadOnlyList<PeriodRow> Periods { get => _periods; private set => Set(ref _periods, value); }

    // ---- Filters ----

    public IReadOnlyList<KeyValuePair<RangePreset, string>> Presets { get; } =
    [
        new(RangePreset.AllTime, "All time"),
        new(RangePreset.Last7Days, "Last 7 days"),
        new(RangePreset.Last30Days, "Last 30 days"),
        new(RangePreset.ThisMonth, "This month"),
        new(RangePreset.LastMonth, "Last month"),
        new(RangePreset.ThisYear, "This year"),
        new(RangePreset.Custom, "Custom"),
    ];
    public IReadOnlyList<GroupPeriod> GroupPeriods { get; } = Enum.GetValues<GroupPeriod>();

    RangePreset _preset = RangePreset.AllTime;
    public RangePreset Preset
    {
        get => _preset;
        set { if (Set(ref _preset, value) && value != RangePreset.Custom) ApplyPreset(); }
    }

    DateTime? _from;
    public DateTime? FromDate
    {
        get => _from;
        set { if (Set(ref _from, value)) OnCustomRange(); }
    }

    DateTime? _to;
    public DateTime? ToDate
    {
        get => _to;
        set { if (Set(ref _to, value)) OnCustomRange(); }
    }

    string _search = "";
    public string SearchText
    {
        get => _search;
        set { if (Set(ref _search, value)) Refilter(); }
    }

    double _minKm;
    public double MinKm
    {
        get => _minKm;
        set { if (Set(ref _minKm, Math.Max(0, value))) Refilter(); }
    }

    bool _hideErrors;
    /// <summary>Leave trips with data errors (see <see cref="Trip.Issues"/>) out of the list and all statistics.</summary>
    public bool HideErrors
    {
        get => _hideErrors;
        set
        {
            if (!Set(ref _hideErrors, value)) return;
            _db.SetSetting("HideErrors", value ? "1" : "0");
            Refilter();
        }
    }

    /// <summary>Trips matching the filters before faulty ones are hidden.</summary>
    List<Trip> _matching = [];

    int _errorCount;
    /// <summary>Trips with data errors among those matching the other filters.</summary>
    public int ErrorCount { get => _errorCount; private set => Set(ref _errorCount, value); }

    GroupPeriod _groupBy = GroupPeriod.Month;
    public GroupPeriod GroupBy
    {
        get => _groupBy;
        set { if (Set(ref _groupBy, value)) Periods = PeriodRow.Build(_matching, value, HideErrors); }
    }

    double? _pricePerKWh;
    public double? PricePerKWh
    {
        get => _pricePerKWh;
        set
        {
            if (!Set(ref _pricePerKWh, value)) return;
            _db.SetSetting("PricePerKWh", value?.ToString(CultureInfo.InvariantCulture) ?? "");
            Raise(nameof(EstimatedCost));
        }
    }
    public double? EstimatedCost => PricePerKWh * Stats.TotalKWh;

    // ---- Actions ----

    public void Load()
    {
        _all = _db.LoadAll();
        Calibration = TripAnalysis.Annotate(_all);
        Vin = string.Join(", ", _all.Select(t => t.Vin).Where(v => v.Length > 0).Distinct());
        AllStats = TripStats.Compute(_all);
        ApplyPreset();
        Status = _db.LastImportInfo() ?? "No trips imported yet. Use Import to read a MyPeugeot .myp.json export.";
    }

    public string Import(string file)
    {
        var trips = MypImporter.Read(file);
        var (added, updated) = _db.Upsert(trips, file);
        var keep = SelectedTrip;
        Load();
        if (keep is not null) SelectedTrip = Trips.FirstOrDefault(t => t.Vin == keep.Vin && t.IdPims == keep.IdPims);
        var msg = $"Imported {trips.Count} trips from {Path.GetFileName(file)}: {added} new, {updated} updated.";
        Status = msg;
        return msg;
    }

    void ApplyPreset()
    {
        var today = DateTime.Today;
        (DateTime? f, DateTime? t) = _preset switch
        {
            RangePreset.Last7Days => (today.AddDays(-6), today),
            RangePreset.Last30Days => (today.AddDays(-29), today),
            RangePreset.ThisMonth => (new DateTime(today.Year, today.Month, 1), today),
            RangePreset.LastMonth => (new DateTime(today.Year, today.Month, 1).AddMonths(-1), new DateTime(today.Year, today.Month, 1).AddDays(-1)),
            RangePreset.ThisYear => (new DateTime(today.Year, 1, 1), today),
            RangePreset.AllTime => (_all.Count > 0 ? _all.Min(x => x.StartLocal.Date) : null, _all.Count > 0 ? _all.Max(x => x.StartLocal.Date) : null),
            _ => (_from, _to),
        };
        _suppress = true;
        FromDate = f;
        ToDate = t;
        _suppress = false;
        Refilter();
    }

    void OnCustomRange()
    {
        if (_suppress) return;
        _preset = RangePreset.Custom;
        Raise(nameof(Preset));
        Refilter();
    }

    void Refilter()
    {
        IEnumerable<Trip> q = _all;
        if (FromDate is { } f) q = q.Where(t => t.StartLocal.Date >= f.Date);
        if (ToDate is { } to) q = q.Where(t => t.StartLocal.Date <= to.Date);
        if (MinKm > 0) q = q.Where(t => t.DistanceKm >= MinKm);
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var s = SearchText.Trim();
            q = q.Where(t => t.StartAddress.Contains(s, StringComparison.CurrentCultureIgnoreCase)
                          || t.EndAddress.Contains(s, StringComparison.CurrentCultureIgnoreCase)
                          || t.From.Contains(s, StringComparison.CurrentCultureIgnoreCase)
                          || t.To.Contains(s, StringComparison.CurrentCultureIgnoreCase));
        }

        var matching = q.ToList();
        ErrorCount = matching.Count(t => t.HasIssues);
        var keep = SelectedTrip;
        Trips = HideErrors ? matching.Where(t => !t.HasIssues).ToList() : matching;
        _matching = matching;
        Stats = TripStats.Compute(Trips, matching);
        Periods = PeriodRow.Build(matching, GroupBy, HideErrors);
        MonthlyRows = BuildMonthly(matching);
        SelectedTrip = keep is not null && Trips.Contains(keep) ? keep : Trips.FirstOrDefault();
    }

    List<PeriodRow> BuildMonthly(List<Trip> matching)
    {
        var byMonth = PeriodRow.Build(matching, GroupPeriod.Month, HideErrors).ToDictionary(r => r.PeriodStart);
        var list = new List<PeriodRow>();
        if (byMonth.Count == 0) return list;
        for (var m = byMonth.Keys.Min(); m <= byMonth.Keys.Max(); m = m.AddMonths(1))
            list.Add(byMonth.TryGetValue(m, out var r) ? r
                : new PeriodRow { Label = m.ToString("MMMM yyyy", CultureInfo.CurrentCulture), PeriodStart = m, Stats = TripStats.Compute([]) });
        return list;
    }

    /// <summary>Narrows the date filter to one row of the period summary.</summary>
    public void ShowPeriod(PeriodRow row)
    {
        var start = row.PeriodStart;
        var end = GroupBy switch
        {
            GroupPeriod.Day => start,
            GroupPeriod.Week => start.AddDays(6),
            GroupPeriod.Month => start.AddMonths(1).AddDays(-1),
            _ => start.AddYears(1).AddDays(-1),
        };
        _suppress = true;
        FromDate = start;
        ToDate = end;
        _suppress = false;
        OnCustomRange();
    }

    /// <summary>Selects the trip with this key, widening the date filter if needed (used by the "longest / best / worst" links).</summary>
    public void Reveal(Trip? trip)
    {
        if (trip is null) return;
        if (!Trips.Contains(trip))
        {
            _search = ""; Raise(nameof(SearchText));
            _minKm = 0; Raise(nameof(MinKm));
            if (trip.HasIssues) { _hideErrors = false; Raise(nameof(HideErrors)); }
            _preset = RangePreset.AllTime; Raise(nameof(Preset));
            ApplyPreset();
        }
        SelectedTrip = Trips.FirstOrDefault(t => t.Vin == trip.Vin && t.IdPims == trip.IdPims);
    }
}
