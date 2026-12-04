using ServicePulse;
using ServicePulse.Components;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
var folder = Path.Combine(builder.Environment.ContentRootPath, "Data");
var local = Path.Combine(folder, "service-usage.local.json");
var sample = !File.Exists(local);
var file = sample ? Path.Combine(folder, "service-usage.sample.json") : local;
builder.Services.AddSingleton(UsageData.Load(File.ReadAllText(file), sample));

var app = builder.Build();
app.MapStaticAssets();
app.UseAntiforgery();
app.MapGet("/api/usage", (string? service, DateOnly? from, DateOnly? to, UsageData data) =>
{
    if (from > to)
        return Results.BadRequest(new { Error = "From must be on or before To." });

    return Results.Ok(new { data.IsSample, data.FirstDay, data.LastDay, data.Quality,
        Rows = data.Select(service, from, to) });
});
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
