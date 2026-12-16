using FleetApi.Alerts;
using FleetApi.Contracts;
using FleetApi.Data;
using FleetApi.Domain;
using FleetApi.Routing;
using Microsoft.EntityFrameworkCore;

namespace FleetApi.Endpoints;

public static class TelemetryEndpoints
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 500;

    public static IEndpointRouteBuilder MapTelemetryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/vehicles/{vehicleId:int}/telemetry").WithTags("Telemetry");

        group.MapPost("/", async (
            int vehicleId,
            TelemetryRequest request,
            FleetDbContext db,
            AlertEvaluator evaluator,
            RoutingService routing,
            TimeProvider clock,
            CancellationToken ct) =>
        {
            if (!await db.Vehicles.AnyAsync(v => v.Id == vehicleId, ct))
            {
                return Results.NotFound();
            }

            var now = clock.GetUtcNow().UtcDateTime;
            var errors = RequestValidator.Validate(request, now);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var reading = new TelemetryReading
            {
                VehicleId = vehicleId,
                TimestampUtc = request.TimestampUtc?.ToUniversalTime() ?? now,
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                SpeedKph = request.SpeedKph,
                BatteryPercent = request.BatteryPercent,
            };
            var alerts = evaluator.Evaluate(reading);

            db.TelemetryReadings.Add(reading);
            db.Alerts.AddRange(alerts);
            await db.SaveChangesAsync(ct);

            // A low battery is only useful to report together with where to go next.
            var nearestStation = alerts.Any(a => a.Type == AlertType.LowBattery) && routing.Covers(reading.Latitude, reading.Longitude)
                ? routing.NearestStation(reading.Latitude, reading.Longitude, kind: null, CostMetric.Time)
                : null;

            var response = new IngestResponse(
                TelemetryResponse.From(reading),
                alerts.Select(AlertResponse.From).ToList(),
                nearestStation);
            return Results.Created($"/vehicles/{vehicleId}/telemetry/{reading.Id}", response);
        });

        group.MapGet("/", async (int vehicleId, int? limit, FleetDbContext db, CancellationToken ct) =>
        {
            if (!await db.Vehicles.AnyAsync(v => v.Id == vehicleId, ct))
            {
                return Results.NotFound();
            }

            var take = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
            var readings = await db.TelemetryReadings.AsNoTracking()
                .Where(r => r.VehicleId == vehicleId)
                .OrderByDescending(r => r.TimestampUtc)
                .ThenByDescending(r => r.Id)
                .Take(take)
                .ToListAsync(ct);

            return Results.Ok(readings.Select(TelemetryResponse.From));
        });

        return app;
    }
}
