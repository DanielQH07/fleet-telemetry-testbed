using FleetApi.Data;
using FleetApi.Routing;
using Microsoft.EntityFrameworkCore;

namespace FleetApi.Endpoints;

public static class RoutingEndpoints
{
    public static IEndpointRouteBuilder MapRoutingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/stations", (StationKind? kind, RoutingService routing) =>
            Results.Ok(routing.Stations(kind))).WithTags("Routing");

        app.MapGet("/routes", (
            double fromLat, double fromLon, double toLat, double toLon,
            CostMetric? optimize, Algorithm? algorithm, bool? includeExplored,
            RoutingService routing) =>
        {
            var errors = new Dictionary<string, string[]>();
            CheckCoverage(routing, errors, "from", fromLat, fromLon);
            CheckCoverage(routing, errors, "to", toLat, toLon);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var route = routing.Route(fromLat, fromLon, toLat, toLon,
                optimize ?? CostMetric.Time, algorithm ?? Algorithm.AStar, includeExplored ?? false);
            return route is null
                ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No route",
                    detail: "The destination cannot be reached by road from the start (for example because of one-way streets).")
                : Results.Ok(route);
        }).WithTags("Routing");

        app.MapGet("/roads/nearest", (double lat, double lon, RoutingService routing) =>
        {
            var errors = new Dictionary<string, string[]>();
            CheckCoverage(routing, errors, "position", lat, lon);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            return routing.NearestRoad(lat, lon) is { } road ? Results.Ok(road) : Results.NotFound();
        }).WithTags("Routing");

        app.MapGet("/vehicles/{vehicleId:int}/nearest-station", async (
            int vehicleId, StationKind? kind, CostMetric? optimize,
            FleetDbContext db, RoutingService routing, CancellationToken ct) =>
        {
            if (!await db.Vehicles.AnyAsync(v => v.Id == vehicleId, ct))
            {
                return Results.NotFound();
            }

            var latest = await db.TelemetryReadings.AsNoTracking()
                .Where(r => r.VehicleId == vehicleId)
                .OrderByDescending(r => r.TimestampUtc).ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync(ct);
            if (latest is null)
            {
                return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "No position yet",
                    detail: "The vehicle has not sent any telemetry, so its position is unknown.");
            }
            if (!routing.Covers(latest.Latitude, latest.Longitude))
            {
                return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Outside map coverage",
                    detail: "The vehicle's last position is outside the area covered by the road map.");
            }

            var nearest = routing.NearestStation(latest.Latitude, latest.Longitude, kind, optimize ?? CostMetric.Time);
            return nearest is null
                ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No reachable station")
                : Results.Ok(nearest);
        }).WithTags("Routing");

        return app;
    }

    private static void CheckCoverage(RoutingService routing, Dictionary<string, string[]> errors, string field, double lat, double lon)
    {
        if (!routing.Covers(lat, lon))
        {
            var b = routing.Graph.Bounds;
            errors[field] = [FormattableString.Invariant(
                $"Point is outside the mapped area (lat {b.South}..{b.North}, lon {b.West}..{b.East}).")];
        }
    }
}
