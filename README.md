# ServicePulse

ServicePulse is a morning dashboard for an operations lead. It shows the most recent seven calendar days in a usage snapshot, with services ranked by error count and a callout for the largest rise in error rate.

## Run

From the repository root with the .NET 10 SDK installed:

```sh
dotnet run --project src/ServicePulse
```

Open the HTTP URL printed by the application. A clean clone runs with a labeled synthetic dataset. To review the original assessment data, save the supplied JSON as `src/ServicePulse/Data/service-usage.local.json` before starting the app. Git ignores that file. The supplied dataset is available through the local API while the app is running with that file.

```sh
dotnet test
```

The xUnit suite covers duplicate and conflict handling, request-weighted error rates with missing latency, inclusive date and service filtering, dashboard date validation, and the deterioration callout's ranking and coverage rules.

## Dashboard and API

Click a table header to sort and click it again to reverse the order. The service overview starts with most errors first, and daily details start with newest dates first. Missing values stay at the bottom when sorting by a metric.

- **Requests** measures traffic in the selected scope. **Errors** measures failure volume. **Error rate** is 100 × total errors ÷ total requests. Zero requests produce an unavailable rate.
- Use **From**, **To**, and **Apply dates** to update the KPIs and tables. Both dates are included. The page starts on the latest seven dates in the dataset.
- Open the **Service** picker and type to narrow its options. Select a service to update the KPIs and see daily request counts, errors, error rates and p95. Choose **All services** to restore the overview. Daily p95 values cannot reconstruct a weekly p95.
- The callout always compares the latest seven dataset days with the preceding seven, using the selected service scope. It shows both comparison periods when you browse other dates. Each period needs seven reported dates and a defined error rate. The callout ranks positive changes by percentage points.
- `GET /api/usage` serves cleaned rows across the complete snapshot with source, date bounds and quality counts. Optional `service`, `from` and `to` parameters can be combined, for example `/api/usage?service=search&from=2026-10-24&to=2026-10-30`. Dates use `YYYY-MM-DD` and are inclusive. Reversed bounds return HTTP 400. An unknown service or a range without matching rows returns an empty row list.

The ASP.NET Core Minimal API and Blazor Interactive Server page share a snapshot loaded once at startup. The app uses one web project, in-memory queries and no database. Service-day coverage assumes each observed service should report each calendar day, consistent with this dataset's single-region-per-service shape.

## Supplied dataset findings

The source had 241 rows from October 1–30, 2026. Cleanup leaves 238 usable rows across eight services.

At startup the app normalizes service and region names and groups rows by date, service and region. Identical copies count once. If distinct records still share a key, the app excludes every conflicting observation for that key. Missing service-days remain gaps in the dashboard, and valid request and error counts still contribute when latency is missing. The dashboard and API expose quality counts for the full snapshot.

| Finding | Handling |
| --- | --- |
| Duplicate `payments-api` row on October 12 | Count identical normalized records once. |
| Conflicting `payments-api` and `Payments-API` rows on October 19 | Trim and lowercase identifiers, then exclude both conflicting observations for the same date, service and region. |
| Missing `web-gateway` row on October 19 | Report the gap. The conflicting payments row may be mislabeled, and the source does not establish which service owns it. The excluded payments rows create a second missing service-day. |
| Null p95 for `media-resize` on October 5 and `auth-api` on October 15 | Keep request and error counts. Display latency as unavailable where applicable. |
| Negative `search` cost on October 9 | Flag the value and preserve it in the API. Cost is outside the dashboard KPIs because the source gives no credit policy. |

On the supplied file, October 24–30 has **10,454,127 requests and 62,655 errors (0.60%)**. The `search` error rate rises from **0.84% to 2.70%**. Its daily p95 reaches **1,389 ms** on October 30.

## With more time

Add an error-rate trend chart. Review the flagged rows with the data owner, define service-specific SLOs and minimum traffic for alerting, and collect latency histograms to calculate percentiles over multiple days.
