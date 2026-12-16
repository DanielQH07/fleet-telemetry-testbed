using FleetApi.Contracts;
using FleetApi.Data;
using FleetApi.Domain;
using Microsoft.EntityFrameworkCore;

namespace FleetApi.Endpoints;

public static class VehicleEndpoints
{
    public static IEndpointRouteBuilder MapVehicleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/vehicles").WithTags("Vehicles");

        group.MapGet("/", async (FleetDbContext db, CancellationToken ct) =>
        {
            var vehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync(ct);
            return Results.Ok(vehicles.Select(VehicleResponse.From));
        });

        group.MapGet("/{id:int}", async (int id, FleetDbContext db, CancellationToken ct) =>
        {
            var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, ct);
            return vehicle is null ? Results.NotFound() : Results.Ok(VehicleResponse.From(vehicle));
        });

        group.MapPost("/", async (CreateVehicleRequest request, FleetDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var errors = RequestValidator.Validate(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var vin = RequestValidator.NormalizeVin(request.Vin!);
            if (await db.Vehicles.AnyAsync(v => v.Vin == vin, ct))
            {
                return Results.Problem(statusCode: StatusCodes.Status409Conflict,
                    title: "Vehicle already exists", detail: $"A vehicle with VIN {vin} is already registered.");
            }

            var vehicle = new Vehicle
            {
                Vin = vin,
                Name = request.Name!.Trim(),
                CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
            };
            db.Vehicles.Add(vehicle);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/vehicles/{vehicle.Id}", VehicleResponse.From(vehicle));
        });

        group.MapDelete("/{id:int}", async (int id, FleetDbContext db, CancellationToken ct) =>
        {
            var vehicle = await db.Vehicles.FindAsync([id], ct);
            if (vehicle is null)
            {
                return Results.NotFound();
            }

            db.Vehicles.Remove(vehicle);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }
}
