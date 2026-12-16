using FleetApi.Routing;

namespace FleetApi.UnitTests;

/// <summary>A* and Dijkstra on small hand-built graphs where the right answer is obvious.</summary>
public class PathFinderTests
{
    // Roughly 100 m between neighbouring grid points near Ho Chi Minh City.
    private const double Step = 0.0009;

    /// <summary>An n x n grid of two-way streets, every edge exactly as long as the straight line.</summary>
    private static RoadGraph Grid(int n, double speedKph = 50)
    {
        var nodes = new List<(double, double)>();
        for (var r = 0; r < n; r++)
        for (var c = 0; c < n; c++)
        {
            nodes.Add((10.77 + r * Step, 106.70 + c * Step));
        }

        var edges = new List<RoadEdge>();
        void Link(int a, int b)
        {
            var length = GeoMath.HaversineM(nodes[a].Item1, nodes[a].Item2, nodes[b].Item1, nodes[b].Item2);
            edges.Add(new RoadEdge(a, b, length, speedKph, true, null, "residential"));
            edges.Add(new RoadEdge(b, a, length, speedKph, true, null, "residential"));
        }

        for (var r = 0; r < n; r++)
        for (var c = 0; c < n; c++)
        {
            var i = r * n + c;
            if (c + 1 < n) Link(i, i + 1);
            if (r + 1 < n) Link(i, i + n);
        }
        return new RoadGraph(nodes, edges);
    }

    [Fact]
    public void AStar_FindsSameCostAsDijkstra_ButExpandsFewerNodes()
    {
        var grid = Grid(20);
        const int start = 0, goal = 20 * 20 - 1; // opposite corners

        var dijkstra = PathFinder.Find(grid, start, goal, CostMetric.Distance, Algorithm.Dijkstra);
        var astar = PathFinder.Find(grid, start, goal, CostMetric.Distance, Algorithm.AStar);

        Assert.True(astar.Found);
        Assert.Equal(dijkstra.Cost, astar.Cost, precision: 6);
        Assert.True(astar.NodesExpanded < dijkstra.NodesExpanded,
            $"A* expanded {astar.NodesExpanded}, Dijkstra {dijkstra.NodesExpanded}");
    }

    [Fact]
    public void Path_StartsAtStart_EndsAtGoal_AndFollowsRealEdges()
    {
        var grid = Grid(5);

        var result = PathFinder.Find(grid, 0, 24);

        Assert.Equal(0, result.Nodes[0]);
        Assert.Equal(24, result.Nodes[^1]);
        Assert.Equal(9, result.Nodes.Count); // 8 moves on a 5x5 grid
        for (var i = 1; i < result.Nodes.Count; i++)
        {
            Assert.Contains(grid.Outgoing(result.Nodes[i - 1]), e => e.To == result.Nodes[i]);
        }
    }

    [Fact]
    public void Distance_And_Time_CanChooseDifferentRoutes()
    {
        // A -> C directly is short but slow (20 km/h); A -> B -> C is longer but fast (60 km/h).
        var nodes = new List<(double, double)> { (10.0, 106.0), (10.003, 106.004565), (10.0, 106.00913) };
        var edges = new[]
        {
            new RoadEdge(0, 2, 1000, 20, true, "Slow alley", "residential"),
            new RoadEdge(0, 1, 700, 60, true, "Main road", "primary"),
            new RoadEdge(1, 2, 700, 60, true, "Main road", "primary"),
        };
        var graph = new RoadGraph(nodes, edges);

        var shortest = PathFinder.Find(graph, 0, 2, CostMetric.Distance);
        var fastest = PathFinder.Find(graph, 0, 2, CostMetric.Time);

        Assert.Equal([0, 2], shortest.Nodes);
        Assert.Equal(1000, shortest.DistanceM);
        Assert.Equal([0, 1, 2], fastest.Nodes);
        Assert.Equal(1400 / (60 / 3.6), fastest.DurationS, precision: 6);
    }

    [Fact]
    public void OneWayStreet_CannotBeDrivenBackwards()
    {
        var graph = new RoadGraph([(10.0, 106.0), (10.001, 106.0)], [new RoadEdge(0, 1, 120, 50, true, null, "residential")]);

        Assert.True(PathFinder.Find(graph, 0, 1).Found);
        var backwards = PathFinder.Find(graph, 1, 0);
        Assert.False(backwards.Found);
        Assert.Empty(backwards.Nodes);
    }

    [Fact]
    public void StartEqualsGoal_IsAnEmptyRoute()
    {
        var result = PathFinder.Find(Grid(3), 4, 4);

        Assert.True(result.Found);
        Assert.Equal([4], result.Nodes);
        Assert.Equal(0, result.Cost);
    }

    [Fact]
    public void MultipleGoals_ReturnsTheClosestByRoad()
    {
        var grid = Grid(10);
        const int start = 0, near = 3, far = 99; // near is 3 steps away, far is 18

        var result = PathFinder.Find(grid, start, [far, near]);

        Assert.Equal(near, result.Goal);
    }

    [Fact]
    public void NoGoals_IsNotFound()
    {
        Assert.False(PathFinder.Find(Grid(3), 0, Array.Empty<int>()).Found);
    }

    [Fact]
    public void RecordExpanded_ListsEveryExpandedNodeOnce()
    {
        var result = PathFinder.Find(Grid(8), 0, 63, recordExpanded: true);

        Assert.Equal(result.NodesExpanded, result.Expanded.Count);
        Assert.Equal(result.Expanded.Count, result.Expanded.Distinct().Count());
    }

    [Fact]
    public void Graph_RejectsEdgesToMissingNodes()
    {
        Assert.Throws<ArgumentException>(() =>
            new RoadGraph([(10.0, 106.0)], [new RoadEdge(0, 5, 10, 50, true, null, "residential")]));
    }

    [Fact]
    public void Haversine_OneDegreeOfLatitude_IsAbout111Km()
    {
        Assert.Equal(111_195, GeoMath.HaversineM(10, 106, 11, 106), precision: 0);
    }

    [Fact]
    public void PointToSegment_MeasuresPerpendicularDistance()
    {
        // A point ~111 m north of the middle of an east-west segment.
        var d = GeoMath.PointToSegmentM(10.001, 106.001, 10.0, 106.0, 10.0, 106.002);

        Assert.InRange(d, 110, 112);
    }
}
