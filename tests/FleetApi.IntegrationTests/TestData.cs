using System.Net;
using System.Net.Http.Json;
using FleetApi.Contracts;

namespace FleetApi.IntegrationTests;

internal static class TestData
{
    private const string VinChars = "ABCDEFGHJKLMNPRSTUVWXYZ0123456789";

    /// <summary>A random valid VIN, so tests sharing one database never collide.</summary>
    public static string NewVin() =>
        new(Enumerable.Range(0, 17).Select(_ => VinChars[Random.Shared.Next(VinChars.Length)]).ToArray());

    public static async Task<VehicleResponse> CreateVehicleAsync(this HttpClient client, string? vin = null)
    {
        var response = await client.PostAsJsonAsync("/vehicles", new CreateVehicleRequest(vin ?? NewVin(), "Test vehicle"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<VehicleResponse>(FleetApiFactory.Json))!;
    }

    public static Task<HttpResponseMessage> PostTelemetryAsync(
        this HttpClient client, int vehicleId, double speed = 60, double battery = 80, DateTime? timestamp = null) =>
        client.PostAsJsonAsync($"/vehicles/{vehicleId}/telemetry",
            new TelemetryRequest(10.7769, 106.7009, speed, battery, timestamp));

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(FleetApiFactory.Json))!;
}
