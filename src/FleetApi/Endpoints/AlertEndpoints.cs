using FleetApi.Contracts;
using FleetApi.Data;
using FleetApi.Domain;
using Microsoft.EntityFrameworkCore;

namespace FleetApi.Endpoints;

public static class AlertEndpoints
{
    public static IEndpointRouteBuilder MapAlertEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/alerts", async (AlertType? type, FleetDbContext db, CancellationToken ct) =>
        {
            var query = db.Alerts.AsNoTracking();
            if (type is { } t)
            {
                query = query.Where(a => a.Type == t);
            }

            var alerts = await query.OrderByDescending(a => a.Id).ToListAsync(ct);
            return Results.Ok(alerts.Select(AlertResponse.From));
        }).WithTags("Alerts");

        app.MapGet("/vehicles/{vehicleId:int}/alerts", async (int vehicleId, FleetDbContext db, CancellationToken ct) =>
        {
            if (!await db.Vehicles.AnyAsync(v => v.Id == vehicleId, ct))
            {
                return Results.NotFound();
            }

            var alerts = await db.Alerts.AsNoTracking()
                .Where(a => a.VehicleId == vehicleId)
                .OrderByDescending(a => a.Id)
                .ToListAsync(ct);
            return Results.Ok(alerts.Select(AlertResponse.From));
        }).WithTags("Alerts");

        return app;
    }
}
