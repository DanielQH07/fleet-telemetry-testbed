using System.Net;
using System.Net.Http.Json;
using FleetApi.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace FleetApi.IntegrationTests;

public class VehicleApiTests(FleetApiFactory factory) : IClassFixture<FleetApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Health_ReturnsOk()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CreateVehicle_ThenGet_ReturnsSameVehicle()
    {
        var vin = TestData.NewVin();

        var response = await _client.PostAsJsonAsync("/vehicles", new CreateVehicleRequest(vin.ToLowerInvariant(), "  Truck 07 "));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadAsync<VehicleResponse>();
        Assert.Equal($"/vehicles/{created.Id}", response.Headers.Location?.ToString());
        Assert.Equal(vin, created.Vin); // stored upper case
        Assert.Equal("Truck 07", created.Name); // stored trimmed

        var fetched = await (await _client.GetAsync($"/vehicles/{created.Id}")).ReadAsync<VehicleResponse>();
        Assert.Equal(created, fetched);
    }

    [Fact]
    public async Task CreateVehicle_DuplicateVin_ReturnsConflict()
    {
        var vehicle = await _client.CreateVehicleAsync();

        var response = await _client.PostAsJsonAsync("/vehicles", new CreateVehicleRequest(vehicle.Vin.ToLowerInvariant(), "Copy"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task CreateVehicle_InvalidVin_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/vehicles", new CreateVehicleRequest("BAD", "Truck"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadAsync<ValidationProblemDetails>();
        Assert.Contains("vin", problem.Errors.Keys);
    }

    [Fact]
    public async Task GetVehicle_Unknown_ReturnsNotFound()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/vehicles/999999")).StatusCode);
    }

    [Fact]
    public async Task DeleteVehicle_RemovesItsTelemetryAndAlerts()
    {
        var vehicle = await _client.CreateVehicleAsync();
        await _client.PostTelemetryAsync(vehicle.Id, speed: 200);

        var delete = await _client.DeleteAsync($"/vehicles/{vehicle.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/vehicles/{vehicle.Id}")).StatusCode);
        var remaining = await (await _client.GetAsync("/alerts")).ReadAsync<List<AlertResponse>>();
        Assert.DoesNotContain(remaining, a => a.VehicleId == vehicle.Id);
    }
}
