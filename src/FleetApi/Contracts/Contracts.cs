using FleetApi.Domain;
using FleetApi.Routing;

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

/// <param name="NearestStation">Set when a LowBattery alert fires inside the mapped area.</param>
public sealed record IngestResponse(
    TelemetryResponse Reading,
    IReadOnlyList<AlertResponse> Alerts,
    NearestStationResponse? NearestStation = null);

public sealed record StationResponse(string Id, StationKind Kind, string? Name, string? Operator, double Lat, double Lon)
{
    public static StationResponse From(Station s) => new(s.Id, s.Kind, s.Name, s.Operator, s.Lat, s.Lon);
}

/// <param name="Path">[lat, lon] of every intersection on the route, in order.</param>
/// <param name="Explored">[lat, lon] of every node the search expanded, when requested.</param>
public sealed record RouteResponse(
    Algorithm Algorithm,
    CostMetric Optimize,
    double DistanceM,
    double DurationS,
    int NodesExpanded,
    IReadOnlyList<double[]> Path,
    IReadOnlyList<double[]>? Explored = null);

public sealed record NearestStationResponse(StationResponse Station, RouteResponse Route);

/// <param name="SpeedLimitSource">"osm" when the road is tagged in OpenStreetMap, otherwise "default".</param>
public sealed record RoadResponse(string? Name, string Highway, double SpeedLimitKph, string SpeedLimitSource, double DistanceM);
