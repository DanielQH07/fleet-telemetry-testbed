using FleetApi.Contracts;

namespace FleetApi.Routing;

/// <summary>Turns GPS coordinates into graph searches and API responses.</summary>
public sealed class RoutingService(RoadGraph graph)
{
    public RoadGraph Graph => graph;

    public bool Covers(double lat, double lon) => graph.Bounds.Contains(lat, lon);

    public IEnumerable<StationResponse> Stations(StationKind? kind) =>
        graph.Stations.Where(s => kind is null || s.Kind == kind).Select(StationResponse.From);

    public RouteResponse? Route(
        double fromLat, double fromLon, double toLat, double toLon,
        CostMetric metric, Algorithm algorithm, bool includeExplored)
    {
        var start = graph.NearestNode(fromLat, fromLon);
        var goal = graph.NearestNode(toLat, toLon);
        var result = PathFinder.Find(graph, start, goal, metric, algorithm, includeExplored);
        return result.Found ? ToResponse(result, metric, algorithm, includeExplored) : null;
    }

    /// <summary>
    /// The station that is closest by road (not in a straight line). One multi-goal A* search
    /// stops at whichever station it reaches first, which is the nearest one.
    /// </summary>
    public NearestStationResponse? NearestStation(double lat, double lon, StationKind? kind, CostMetric metric)
    {
        var candidates = graph.Stations.Where(s => kind is null || s.Kind == kind).ToList();
        var start = graph.NearestNode(lat, lon);
        var result = PathFinder.Find(graph, start, candidates.Select(s => s.Node).ToHashSet(), metric);
        if (!result.Found)
        {
            return null;
        }

        var station = candidates.First(s => s.Node == result.Goal);
        return new NearestStationResponse(StationResponse.From(station), ToResponse(result, metric, Algorithm.AStar, false));
    }

    public RoadResponse? NearestRoad(double lat, double lon)
    {
        if (graph.NearestEdge(lat, lon) is not { } match)
        {
            return null;
        }

        var e = match.Edge;
        return new RoadResponse(e.Name, e.Highway, e.SpeedKph, e.SpeedFromOsm ? "osm" : "default", Math.Round(match.DistanceM, 1));
    }

    private RouteResponse ToResponse(PathResult result, CostMetric metric, Algorithm algorithm, bool includeExplored) =>
        new(algorithm,
            metric,
            Math.Round(result.DistanceM, 1),
            Math.Round(result.DurationS, 1),
            result.NodesExpanded,
            result.Nodes.Select(Coordinate).ToList(),
            includeExplored ? result.Expanded.Select(Coordinate).ToList() : null);

    private double[] Coordinate(int node) => [graph.Lat(node), graph.Lon(node)];
}
