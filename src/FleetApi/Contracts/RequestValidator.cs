using System.Text.RegularExpressions;

namespace FleetApi.Contracts;

/// <summary>Validates API requests; an empty result means the request is valid.</summary>
public static partial class RequestValidator
{
    public const int MaxNameLength = 100;
    public const double MaxSpeedKph = 400;
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);

    // 17 characters, letters I, O and Q are not allowed in a VIN.
    [GeneratedRegex("^[A-HJ-NPR-Z0-9]{17}$")]
    private static partial Regex VinPattern();

    public static string NormalizeVin(string vin) => vin.Trim().ToUpperInvariant();

    public static Dictionary<string, string[]> Validate(CreateVehicleRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Vin))
        {
            errors["vin"] = ["VIN is required."];
        }
        else if (!VinPattern().IsMatch(NormalizeVin(request.Vin)))
        {
            errors["vin"] = ["VIN must be 17 characters (A-Z, 0-9, excluding I, O, Q)."];
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            errors["name"] = ["Name is required."];
        }
        else if (request.Name.Trim().Length > MaxNameLength)
        {
            errors["name"] = [$"Name must be at most {MaxNameLength} characters."];
        }

        return errors;
    }

    public static Dictionary<string, string[]> Validate(TelemetryRequest request, DateTime utcNow)
    {
        var errors = new Dictionary<string, string[]>();

        CheckRange(errors, "latitude", request.Latitude, -90, 90);
        CheckRange(errors, "longitude", request.Longitude, -180, 180);
        CheckRange(errors, "speedKph", request.SpeedKph, 0, MaxSpeedKph);
        CheckRange(errors, "batteryPercent", request.BatteryPercent, 0, 100);

        if (request.TimestampUtc is { } ts && ts.ToUniversalTime() > utcNow + MaxClockSkew)
        {
            errors["timestampUtc"] = ["Timestamp cannot be in the future."];
        }

        return errors;
    }

    private static void CheckRange(Dictionary<string, string[]> errors, string field, double value, double min, double max)
    {
        if (double.IsNaN(value) || value < min || value > max)
        {
            errors[field] = [$"{field} must be between {min} and {max}."];
        }
    }
}
