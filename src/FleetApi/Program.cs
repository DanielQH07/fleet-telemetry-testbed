using System.Text.Json.Serialization;
using FleetApi.Alerts;
using FleetApi.Data;
using FleetApi.Endpoints;
using FleetApi.Routing;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<FleetDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Fleet") ?? "Data Source=fleet.db"));

builder.Services.Configure<AlertOptions>(builder.Configuration.GetSection(AlertOptions.SectionName));
builder.Services.AddSingleton<IAlertRule, OverspeedRule>();
builder.Services.AddSingleton<IAlertRule, LowBatteryRule>();
builder.Services.AddSingleton<AlertEvaluator>();
builder.Services.AddSingleton(TimeProvider.System);

// Real road network of central Ho Chi Minh City, built from OpenStreetMap by tools/build_graph.py.
builder.Services.AddSingleton(_ =>
{
    var path = builder.Configuration["Routing:GraphPath"] ?? "data/hcmc_graph.json.gz";
    return RoadGraph.Load(Path.IsPathRooted(path) ? path : Path.Combine(AppContext.BaseDirectory, path));
});
builder.Services.AddSingleton<RoutingService>();

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<FleetDbContext>().Database.EnsureCreated();
}

// Load the road graph at startup so a missing or corrupt map fails fast, not on the first request.
var graph = app.Services.GetRequiredService<RoadGraph>();
app.Logger.LogInformation("Road graph loaded: {Nodes} nodes, {Edges} edges, {Stations} stations",
    graph.NodeCount, graph.EdgeCount, graph.Stations.Count);

app.UseExceptionHandler();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapVehicleEndpoints();
app.MapTelemetryEndpoints();
app.MapAlertEndpoints();
app.MapRoutingEndpoints();

app.Run();

// Exposed so integration tests can host the app with WebApplicationFactory<Program>.
public partial class Program { }
