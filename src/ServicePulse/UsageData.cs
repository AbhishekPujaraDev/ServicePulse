using System.Text.Json;
using System.Text.Json.Serialization;

namespace ServicePulse;

public sealed record UsageRow(DateOnly Date, string Service, string Region, long Requests, long Errors,
    [property: JsonPropertyName("p95_ms")] int? P95Ms,
    [property: JsonPropertyName("cost_usd")] decimal CostUsd);

public sealed record Totals(long Requests, long Errors, int Days)
{
    public decimal? ErrorRate => Rate(Requests, Errors);
    public static decimal? Rate(long requests, long errors) => requests == 0 ? null : 100m * errors / requests;

    public static Totals From(IEnumerable<UsageRow> rows)
    {
        var list = rows.ToArray();
        return new(list.Sum(row => row.Requests), list.Sum(row => row.Errors),
            list.Select(row => row.Date).Distinct().Count());
    }
}

public sealed record DataQuality(int DuplicateRows, int ConflictingRows, int MissingServiceDays,
    int MissingLatencyRows, int NegativeCostRows);

public sealed record Deterioration(string Service, decimal Previous, decimal Current)
{
    public decimal Change => Current - Previous;
}

public sealed class UsageData
{
    private readonly UsageRow[] rows;

    private UsageData(UsageRow[] rows, string[] services, DateOnly firstDay, DateOnly lastDay,
        DataQuality quality, bool isSample)
    {
        this.rows = rows;
        Services = Array.AsReadOnly(services);
        FirstDay = firstDay;
        LastDay = lastDay;
        Quality = quality;
        IsSample = isSample;
    }

    public IReadOnlyList<string> Services { get; }
    public DateOnly FirstDay { get; }
    public DateOnly LastDay { get; }
    public DataQuality Quality { get; }
    public bool IsSample { get; }
    public int WindowDays => Math.Min(7, LastDay.DayNumber - FirstDay.DayNumber + 1);
    public DateOnly WindowStart => LastDay.AddDays(1 - WindowDays);

    public static UsageData Load(string json, bool isSample = false)
    {
        var input = JsonSerializer.Deserialize<UsageRow[]>(json, JsonSerializerOptions.Web);
        if (input is null || input.Length == 0)
            throw new InvalidDataException("The usage file must contain at least one row.");

        var normalized = input.Select(row =>
        {
            if (row is null || string.IsNullOrWhiteSpace(row.Service) || string.IsNullOrWhiteSpace(row.Region)
                || row.Date == default || row.Requests < 0 || row.Errors < 0 || row.Errors > row.Requests
                || row.P95Ms < 0)
                throw new InvalidDataException("The usage file contains an invalid row.");

            return row with { Service = row.Service.Trim().ToLowerInvariant(),
                Region = row.Region.Trim().ToLowerInvariant() };
        }).ToArray();

        var distinct = normalized.Distinct().ToArray();
        var clean = distinct.GroupBy(row => (row.Date, row.Service, row.Region))
            .Where(group => group.Count() == 1)
            .Select(group => group.Single())
            .OrderByDescending(row => row.Date)
            .ThenBy(row => row.Service, StringComparer.Ordinal)
            .ThenBy(row => row.Region, StringComparer.Ordinal)
            .ToArray();
        var first = normalized.Min(row => row.Date);
        var last = normalized.Max(row => row.Date);
        var services = normalized.Select(row => row.Service).Distinct().Order(StringComparer.Ordinal).ToArray();
        var expectedDays = (last.DayNumber - first.DayNumber + 1) * services.Length;
        var quality = new DataQuality(normalized.Length - distinct.Length, distinct.Length - clean.Length,
            expectedDays - clean.Select(row => (row.Service, row.Date)).Distinct().Count(),
            clean.Count(row => row.P95Ms is null), clean.Count(row => row.CostUsd < 0));
        return new(clean, services, first, last, quality, isSample);
    }

    public IEnumerable<UsageRow> Select(string? service = null, DateOnly? from = null, DateOnly? to = null)
    {
        var name = service?.Trim();
        return rows.Where(row => (string.IsNullOrEmpty(name)
                || string.Equals(row.Service, name, StringComparison.OrdinalIgnoreCase))
            && (from is null || row.Date >= from)
            && (to is null || row.Date <= to));
    }

    public Deterioration? FindDeterioration(string? service = null)
    {
        if (LastDay.DayNumber - FirstDay.DayNumber < 13)
            return null;

        return Select(service, LastDay.AddDays(-13)).GroupBy(row => row.Service)
            .Select(group =>
            {
                var previous = Totals.From(group.Where(row => row.Date < WindowStart));
                var recent = Totals.From(group.Where(row => row.Date >= WindowStart));
                if (previous.Days == 7 && recent.Days == 7 &&
                    previous.ErrorRate is decimal before && recent.ErrorRate is decimal after && after > before)
                    return new Deterioration(group.Key, before, after);
                return null;
            })
            .OfType<Deterioration>()
            .OrderByDescending(change => change.Change)
            .ThenBy(change => change.Service, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    public string? ValidateDashboardDates(DateOnly? from, DateOnly? to)
    {
        if (from is null || to is null)
            return "Enter both dates.";
        if (from > to)
            return "From must be on or before To.";
        if (from < FirstDay || to > LastDay)
            return "Use dates within the dataset.";
        return null;
    }
}
