using FleetApi.Routing;

namespace FleetApi.UnitTests;

public sealed class RealMapFixture
{
    public RoadGraph Graph { get; } = RoadGraph.Load(Path.Combine(AppContext.BaseDirectory, "data", "hcmc_graph.json.gz"));
}

/// <summary>
/// Property-based checks on the real OpenStreetMap graph of central Ho Chi Minh City.
/// Dijkstra is the oracle: whatever route A* returns must cost exactly the same.
/// </summary>
public class RealMapPropertyTests(RealMapFixture map) : IClassFixture<RealMapFixture>
{
    private const int Pairs = 200;
    private readonly RoadGraph _graph = map.Graph;

    [Fact]
    public void Map_HasTheExpectedRealData()
    {
        Assert.InRange(_graph.NodeCount, 5_000, 6_000);
        Assert.InRange(_graph.EdgeCount, 12_000, 13_000);
        Assert.Contains(_graph.Stations, s => s.Kind == StationKind.Charging);
        Assert.Contains(_graph.Stations, s => s.Kind == StationKind.Fuel);
    }

    [Theory]
    [InlineData(CostMetric.Distance, 0.5)] // metres
    [InlineData(CostMetric.Time, 0.05)] // seconds
    public void AStar_MatchesDijkstra_OnRandomRealRoutes(CostMetric metric, double tolerance)
    {
        var rng = new Random(2026);
        long astarExpanded = 0, dijkstraExpanded = 0;
        var compared = 0;

        for (var i = 0; i < Pairs; i++)
        {
            int start = rng.Next(_graph.NodeCount), goal = rng.Next(_graph.NodeCount);
            var dijkstra = PathFinder.Find(_graph, start, goal, metric, Algorithm.Dijkstra);
            var astar = PathFinder.Find(_graph, start, goal, metric, Algorithm.AStar);

            Assert.Equal(dijkstra.Found, astar.Found);
            if (!astar.Found)
            {
                continue;
            }

            Assert.True(Math.Abs(dijkstra.Cost - astar.Cost) <= tolerance,
                $"{start}->{goal}: A* {astar.Cost} vs Dijkstra {dijkstra.Cost}");
            AssertValidPath(astar, metric, tolerance);

            astarExpanded += astar.NodesExpanded;
            dijkstraExpanded += dijkstra.NodesExpanded;
            compared++;
        }

        Assert.True(compared > Pairs / 2, $"only {compared} of {Pairs} random pairs were connected");
        Assert.True(astarExpanded < dijkstraExpanded,
            $"A* expanded {astarExpanded} nodes in total, Dijkstra {dijkstraExpanded}");
    }

    [Fact]
    public void RouteByRoad_IsNeverShorterThanTheStraightLine()
    {
        var rng = new Random(7);
        for (var i = 0; i < Pairs; i++)
        {
            int start = rng.Next(_graph.NodeCount), goal = rng.Next(_graph.NodeCount);
            var route = PathFinder.Find(_graph, start, goal, CostMetric.Distance);
            if (route.Found)
            {
                Assert.True(route.DistanceM >= _graph.DistanceM(start, goal) - 0.5);
            }
        }
    }

    [Fact]
    public void NearestStationSearch_MatchesCheckingEveryStationOneByOne()
    {
        var rng = new Random(11);
        var stationNodes = _graph.Stations.Select(s => s.Node).Distinct().ToArray();

        for (var i = 0; i < 15; i++)
        {
            var start = rng.Next(_graph.NodeCount);
            var multiGoal = PathFinder.Find(_graph, start, stationNodes, CostMetric.Time);

            // Oracle: route to every station separately and keep the cheapest.
            var best = stationNodes
                .Select(s => PathFinder.Find(_graph, start, s, CostMetric.Time, Algorithm.Dijkstra))
                .Where(r => r.Found)
                .MinBy(r => r.Cost);

            Assert.Equal(best is not null, multiGoal.Found);
            if (best is not null)
            {
                Assert.Equal(best.Cost, multiGoal.Cost, precision: 2);
            }
        }
    }

    private void AssertValidPath(PathResult result, CostMetric metric, double tolerance)
    {
        double total = 0;
        for (var i = 1; i < result.Nodes.Count; i++)
        {
            var edge = _graph.Outgoing(result.Nodes[i - 1]).Where(e => e.To == result.Nodes[i])
                .MinBy(e => PathFinder.Weight(e, metric));
            Assert.NotNull(edge);
            total += PathFinder.Weight(edge, metric);
        }
        Assert.True(Math.Abs(total - result.Cost) <= tolerance, $"path sums to {total}, reported {result.Cost}");
    }
}
