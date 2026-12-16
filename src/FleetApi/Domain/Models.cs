namespace FleetApi.Domain;

public sealed class Vehicle
{
    public int Id { get; set; }
    public required string Vin { get; set; }
    public required string Name { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    public List<TelemetryReading> Readings { get; set; } = [];
    public List<Alert> Alerts { get; set; } = [];
}

public sealed class TelemetryReading
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public DateTime TimestampUtc { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double SpeedKph { get; set; }
    public double BatteryPercent { get; set; }
}

public enum AlertType
{
    Overspeed,
    LowBattery,
}

public sealed class Alert
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public int TelemetryReadingId { get; set; }
    public TelemetryReading? Reading { get; set; }
    public AlertType Type { get; set; }
    public required string Message { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
