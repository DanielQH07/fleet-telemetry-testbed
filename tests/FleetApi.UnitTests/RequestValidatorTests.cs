using FleetApi.Contracts;

namespace FleetApi.UnitTests;

public class RequestValidatorTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("1HGCM82633A004352")]
    [InlineData("1hgcm82633a004352")] // lower case is normalized
    [InlineData("  1HGCM82633A004352 ")] // surrounding spaces are trimmed
    public void Vehicle_ValidVin_HasNoErrors(string vin)
    {
        Assert.Empty(RequestValidator.Validate(new CreateVehicleRequest(vin, "Truck 01")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("TOO-SHORT")]
    [InlineData("1HGCM82633A0043521")] // 18 characters
    [InlineData("1HGCM82633A00435O")] // contains the letter O
    public void Vehicle_InvalidVin_ReportsVinError(string? vin)
    {
        var errors = RequestValidator.Validate(new CreateVehicleRequest(vin, "Truck 01"));

        Assert.Equal(["vin"], errors.Keys);
    }

    [Fact]
    public void Vehicle_MissingName_ReportsNameError()
    {
        var errors = RequestValidator.Validate(new CreateVehicleRequest("1HGCM82633A004352", " "));

        Assert.Equal(["name"], errors.Keys);
    }

    [Fact]
    public void Telemetry_ValidReading_HasNoErrors()
    {
        var request = new TelemetryRequest(10.77, 106.70, 60, 80, Now.AddSeconds(-5));

        Assert.Empty(RequestValidator.Validate(request, Now));
    }

    [Theory]
    [InlineData(91, 0, 0, 50, "latitude")]
    [InlineData(0, -181, 0, 50, "longitude")]
    [InlineData(0, 0, -1, 50, "speedKph")]
    [InlineData(0, 0, 401, 50, "speedKph")]
    [InlineData(0, 0, 0, 100.1, "batteryPercent")]
    [InlineData(0, 0, 0, double.NaN, "batteryPercent")]
    public void Telemetry_OutOfRangeValue_ReportsThatField(double lat, double lon, double speed, double battery, string field)
    {
        var errors = RequestValidator.Validate(new TelemetryRequest(lat, lon, speed, battery), Now);

        Assert.Equal([field], errors.Keys);
    }

    [Fact]
    public void Telemetry_TimestampFarInFuture_IsRejected()
    {
        var request = new TelemetryRequest(0, 0, 0, 50, Now.AddMinutes(10));

        Assert.Contains("timestampUtc", RequestValidator.Validate(request, Now).Keys);
    }
}
