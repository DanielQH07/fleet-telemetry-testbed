using FleetApi.Domain;

namespace FleetApi.Contracts;

public sealed record CreateVehicleRequest(string? Vin, string? Name);

public sealed record TelemetryRequest(
    double Latitude,
    double Longitude,
    double SpeedKph,
    double BatteryPercent,
    DateTime? TimestampUtc = null);

public sealed record VehicleResponse(int Id, string Vin, string Name, DateTime CreatedAtUtc)
{
    public static VehicleResponse From(Vehicle v) => new(v.Id, v.Vin, v.Name, v.CreatedAtUtc);
}

public sealed record TelemetryResponse(
    int Id,
    int VehicleId,
    DateTime TimestampUtc,
    double Latitude,
    double Longitude,
    double SpeedKph,
    double BatteryPercent)
{
    public static TelemetryResponse From(TelemetryReading r) =>
        new(r.Id, r.VehicleId, r.TimestampUtc, r.Latitude, r.Longitude, r.SpeedKph, r.BatteryPercent);
}

public sealed record AlertResponse(
    int Id,
    int VehicleId,
    int TelemetryReadingId,
    AlertType Type,
    string Message,
    DateTime CreatedAtUtc)
{
    public static AlertResponse From(Alert a) =>
        new(a.Id, a.VehicleId, a.TelemetryReadingId, a.Type, a.Message, a.CreatedAtUtc);
}

public sealed record IngestResponse(TelemetryResponse Reading, IReadOnlyList<AlertResponse> Alerts);
