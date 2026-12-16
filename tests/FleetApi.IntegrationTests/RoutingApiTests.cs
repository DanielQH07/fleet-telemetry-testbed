using System.Net;
using System.Net.Http.Json;
using FleetApi.Contracts;
using FleetApi.Routing;
using Microsoft.AspNetCore.Mvc;

namespace FleetApi.IntegrationTests;

public class RoutingApiTests(FleetApiFactory factory) : IClassFixture<FleetApiFactory>
{
    // Two real landmarks in District 1, Ho Chi Minh City.
    private const string BenThanhMarket = "fromLat=10.7725&fromLon=106.6980";
    private const string NotreDameCathedral = "toLat=10.7798&toLon=106.6990";

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Stations_CanBeFilteredByKind()
    {
        var all = await (await _client.GetAsync("/stations")).ReadAsync<List<StationResponse>>();
        var charging = await (await _client.GetAsync("/stations?kind=Charging")).ReadAsync<List<StationResponse>>();

        Assert.True(all.Count > charging.Count);
        Assert.NotEmpty(charging);
        Assert.All(charging, s => Assert.Equal(StationKind.Charging, s.Kind));
    }

    [Fact]
    public async Task Route_BetweenRealLandmarks_IsLongerThanTheStraightLine()
    {
        var response = await _client.GetAsync($"/routes?{BenThanhMarket}&{NotreDameCathedral}&optimize=Distance");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var route = await response.ReadAsync<RouteResponse>();
        var straightLine = GeoMath.HaversineM(10.7725, 106.6980, 10.7798, 106.6990);
        Assert.InRange(route.DistanceM, straightLine, straightLine * 3);
        Assert.True(route.Path.Count > 2);
        Assert.Null(route.Explored);
    }

    [Fact]
    public async Task Route_AStarAndDijkstraAgreeOnDistance_ButAStarExpandsLess()
    {
        var astar = await (await _client.GetAsync($"/routes?{BenThanhMarket}&{NotreDameCathedral}&algorithm=AStar&includeExplored=true"))
            .ReadAsync<RouteResponse>();
        var dijkstra = await (await _client.GetAsync($"/routes?{BenThanhMarket}&{NotreDameCathedral}&algorithm=Dijkstra"))
            .ReadAsync<RouteResponse>();

        Assert.Equal(dijkstra.DurationS, astar.DurationS, precision: 0);
        Assert.True(astar.NodesExpanded < dijkstra.NodesExpanded);
        Assert.Equal(astar.NodesExpanded, astar.Explored!.Count);
    }

    [Fact]
    public async Task Route_OutsideTheMap_IsRejected()
    {
        var response = await _client.GetAsync($"/routes?fromLat=21.0285&fromLon=105.8542&{NotreDameCathedral}"); // Hanoi

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("from", (await response.ReadAsync<ValidationProblemDetails>()).Errors.Keys);
    }

    [Fact]
    public async Task NearestRoad_ReturnsASpeedLimit()
    {
        var road = await (await _client.GetAsync("/roads/nearest?lat=10.7740&lon=106.7000")).ReadAsync<RoadResponse>();

        Assert.True(road.SpeedLimitKph > 0);
        Assert.Contains(road.SpeedLimitSource, new[] { "osm", "default" });
        Assert.InRange(road.DistanceM, 0, 200);
    }

    [Fact]
    public async Task LowBatteryInsideTheMap_SuggestsNearestStation()
    {
        var vehicle = await _client.CreateVehicleAsync();

        var body = await (await _client.PostTelemetryAsync(vehicle.Id, battery: 10)).ReadAsync<IngestResponse>();

        Assert.NotNull(body.NearestStation);
        Assert.True(body.NearestStation.Route.DistanceM > 0);
    }

    [Fact]
    public async Task LowBatteryOutsideTheMap_HasNoSuggestion()
    {
        var vehicle = await _client.CreateVehicleAsync();

        var response = await _client.PostAsJsonAsync($"/vehicles/{vehicle.Id}/telemetry",
            new TelemetryRequest(21.0285, 105.8542, 40, 10)); // Hanoi

        var body = await response.ReadAsync<IngestResponse>();
        Assert.Contains(body.Alerts, a => a.Type == Domain.AlertType.LowBattery);
        Assert.Null(body.NearestStation);
    }

    [Fact]
    public async Task NearestStation_NeedsAKnownPosition()
    {
        var vehicle = await _client.CreateVehicleAsync();

        var before = await _client.GetAsync($"/vehicles/{vehicle.Id}/nearest-station");
        await _client.PostTelemetryAsync(vehicle.Id);
        var after = await _client.GetAsync($"/vehicles/{vehicle.Id}/nearest-station?kind=Charging");

        Assert.Equal(HttpStatusCode.Conflict, before.StatusCode);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        Assert.Equal(StationKind.Charging, (await after.ReadAsync<NearestStationResponse>()).Station.Kind);
    }
}
