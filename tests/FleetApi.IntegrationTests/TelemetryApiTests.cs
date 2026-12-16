using System.Net;
using FleetApi.Contracts;
using FleetApi.Domain;
using Microsoft.AspNetCore.Mvc;

namespace FleetApi.IntegrationTests;

public class TelemetryApiTests(FleetApiFactory factory) : IClassFixture<FleetApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task PostTelemetry_UnknownVehicle_ReturnsNotFound()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PostTelemetryAsync(999999)).StatusCode);
    }

    [Fact]
    public async Task PostTelemetry_NormalReading_IsStoredWithoutAlerts()
    {
        var vehicle = await _client.CreateVehicleAsync();

        var response = await _client.PostTelemetryAsync(vehicle.Id, speed: 80, battery: 70);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.ReadAsync<IngestResponse>();
        Assert.Equal(vehicle.Id, body.Reading.VehicleId);
        Assert.Empty(body.Alerts);
    }

    [Fact]
    public async Task PostTelemetry_Overspeed_RaisesAlertVisibleOnVehicle()
    {
        var vehicle = await _client.CreateVehicleAsync();

        var body = await (await _client.PostTelemetryAsync(vehicle.Id, speed: 150)).ReadAsync<IngestResponse>();

        var alert = Assert.Single(body.Alerts);
        Assert.Equal(AlertType.Overspeed, alert.Type);
        Assert.Equal(body.Reading.Id, alert.TelemetryReadingId);

        var stored = await (await _client.GetAsync($"/vehicles/{vehicle.Id}/alerts")).ReadAsync<List<AlertResponse>>();
        Assert.Equal(alert, Assert.Single(stored));
    }

    [Fact]
    public async Task PostTelemetry_OverspeedAndLowBattery_RaisesBothAlerts()
    {
        var vehicle = await _client.CreateVehicleAsync();

        var body = await (await _client.PostTelemetryAsync(vehicle.Id, speed: 150, battery: 5)).ReadAsync<IngestResponse>();

        Assert.Equal(
            new HashSet<AlertType> { AlertType.Overspeed, AlertType.LowBattery },
            body.Alerts.Select(a => a.Type).ToHashSet());
        Assert.Equal(2, body.Alerts.Count);
    }

    [Fact]
    public async Task PostTelemetry_InvalidReading_IsRejectedAndNotStored()
    {
        var vehicle = await _client.CreateVehicleAsync();

        var response = await _client.PostTelemetryAsync(vehicle.Id, battery: 150);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("batteryPercent", (await response.ReadAsync<ValidationProblemDetails>()).Errors.Keys);
        var readings = await (await _client.GetAsync($"/vehicles/{vehicle.Id}/telemetry")).ReadAsync<List<TelemetryResponse>>();
        Assert.Empty(readings);
    }

    [Fact]
    public async Task GetTelemetry_ReturnsNewestFirst_AndRespectsLimit()
    {
        var vehicle = await _client.CreateVehicleAsync();
        var start = DateTime.UtcNow.AddMinutes(-10);
        for (var i = 0; i < 3; i++)
        {
            await _client.PostTelemetryAsync(vehicle.Id, speed: 10 * (i + 1), timestamp: start.AddMinutes(i));
        }

        var readings = await (await _client.GetAsync($"/vehicles/{vehicle.Id}/telemetry?limit=2")).ReadAsync<List<TelemetryResponse>>();

        Assert.Equal(new[] { 30.0, 20.0 }, readings.Select(r => r.SpeedKph));
        Assert.All(readings, r => Assert.Equal(DateTimeKind.Utc, r.TimestampUtc.Kind));
    }

    [Fact]
    public async Task GetAlerts_FilteredByType_ReturnsOnlyThatType()
    {
        var vehicle = await _client.CreateVehicleAsync();
        await _client.PostTelemetryAsync(vehicle.Id, speed: 150, battery: 5);

        var alerts = await (await _client.GetAsync("/alerts?type=LowBattery")).ReadAsync<List<AlertResponse>>();

        Assert.NotEmpty(alerts);
        Assert.All(alerts, a => Assert.Equal(AlertType.LowBattery, a.Type));
    }
}
