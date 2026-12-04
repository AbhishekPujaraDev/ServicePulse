using System.Text.Json;

namespace ServicePulse.Tests;

public class UsageDataTests
{
    [Fact]
    public void CanonicalKeysCollapseDuplicatesAndExcludeEveryConflictingRow()
    {
        var first = Row(12, "payments-api", 100, 5);
        var conflict = Row(19, "payments-api", 200, 8);
        var data = Load(first, first with { Service = " PAYMENTS-API " },
            conflict, conflict with { Service = "Payments-API", Requests = 400 });

        Assert.Equal(first, Assert.Single(data.Select("Payments-API")));
        Assert.Equal(1, data.Quality.DuplicateRows);
        Assert.Equal(2, data.Quality.ConflictingRows);
    }

    [Fact]
    public void FilteredErrorRateUsesTotalRequestsAndRetainsRowsWithoutLatency()
    {
        var data = Load(Row(23, "search", 80, 20), Row(24, "search", 10, 5) with { P95Ms = null },
            Row(25, "search", 90, 1), Row(25, "ledger", 500, 40), Row(26, "search", 100, 20));

        var totals = Totals.From(data.Select("search", new DateOnly(2026, 10, 24), new DateOnly(2026, 10, 25)));

        Assert.Equal(new Totals(100, 6, 2), totals);
        Assert.Equal(6m, totals.ErrorRate);
        Assert.Null(Totals.From(data.Select("unknown")).ErrorRate);
        Assert.Equal(1, data.Quality.MissingLatencyRows);
    }

    [Theory]
    [InlineData(null, 20, "Enter both dates.")]
    [InlineData(21, 20, "From must be on or before To.")]
    [InlineData(9, 20, "Use dates within the dataset.")]
    [InlineData(10, 21, "Use dates within the dataset.")]
    [InlineData(10, 20, null)]
    [InlineData(20, 20, null)]
    public void DashboardDateValidationAcceptsInclusiveBounds(int? from, int? to, string? error)
    {
        var data = Load(Row(10, "search", 100, 1), Row(20, "search", 100, 1));

        Assert.Equal(error, data.ValidateDashboardDates(
            from is int start ? new DateOnly(2026, 10, start) : null,
            to is int end ? new DateOnly(2026, 10, end) : null));
    }

    [Fact]
    public void DeteriorationRanksCompleteServicesAndSkipsIncompleteWindows()
    {
        var rows = Enumerable.Range(17, 14).SelectMany(day => new[]
        {
            Row(day, "search", 100, day < 24 ? 1 : 4),
            Row(day, "ledger", 100, day < 24 ? 1 : 2),
            Row(day, "gateway", 100, day < 24 ? 1 : 20)
        }).Where(row => row.Service != "gateway" || row.Date.Day != 19).ToArray();
        var data = Load(rows);

        Assert.Equal(new Deterioration("search", 1m, 4m), data.FindDeterioration());
        Assert.Equal(new Deterioration("ledger", 1m, 2m), data.FindDeterioration("ledger"));
        Assert.Null(data.FindDeterioration("gateway"));
    }

    private static UsageData Load(params UsageRow[] rows) =>
        UsageData.Load(JsonSerializer.Serialize(rows, JsonSerializerOptions.Web));

    private static UsageRow Row(int day, string service, long requests, long errors) =>
        new(new DateOnly(2026, 10, day), service, "ap-south-1", requests, errors, 120, 10m);
}
