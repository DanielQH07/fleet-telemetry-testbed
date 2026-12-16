using System.Text.Json.Serialization;
using FleetApi.Alerts;
using FleetApi.Data;
using FleetApi.Endpoints;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<FleetDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Fleet") ?? "Data Source=fleet.db"));

builder.Services.Configure<AlertOptions>(builder.Configuration.GetSection(AlertOptions.SectionName));
builder.Services.AddSingleton<IAlertRule, OverspeedRule>();
builder.Services.AddSingleton<IAlertRule, LowBatteryRule>();
builder.Services.AddSingleton<AlertEvaluator>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<FleetDbContext>().Database.EnsureCreated();
}

app.UseExceptionHandler();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapVehicleEndpoints();
app.MapTelemetryEndpoints();
app.MapAlertEndpoints();

app.Run();

// Exposed so integration tests can host the app with WebApplicationFactory<Program>.
public partial class Program { }
