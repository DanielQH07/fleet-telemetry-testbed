namespace FleetApi.Routing;

public enum CostMetric
{
    /// <summary>Shortest route in metres.</summary>
    Distance,

    /// <summary>Fastest route in seconds, driving every road at its speed limit.</summary>
    Time,
}

public enum Algorithm
{
    AStar,
    Dijkstra,
}

public sealed record PathResult(
    bool Found,
    IReadOnlyList<int> Nodes,
    double Cost,
    double DistanceM,
    double DurationS,
    int NodesExpanded,
    IReadOnlyList<int> Expanded)
{
    public int? Goal => Found ? Nodes[^1] : null;
}

/// <summary>
/// Shortest paths on a <see cref="RoadGraph"/>. Dijkstra and A* share one implementation:
/// Dijkstra is A* with a heuristic that always returns 0.
/// </summary>
public static class PathFinder
{
    public static PathResult Find(
        RoadGraph graph,
        int start,
        IReadOnlyCollection<int> goals,
        CostMetric metric = CostMetric.Distance,
        Algorithm algorithm = Algorithm.AStar,
        bool recordExpanded = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(start, graph.NodeCount);
        if (goals.Count == 0)
        {
            return NotFound(0, []);
        }

        var goalSet = goals.ToHashSet();
        Func<int, double> heuristic = algorithm == Algorithm.Dijkstra
            ? _ => 0
            : Heuristic(graph, goalSet, metric);

        var n = graph.NodeCount;
        var g = new double[n];          // best known cost from start
        var parent = new RoadEdge?[n];  // edge used to reach each node
        var closed = new bool[n];       // nodes whose cost is final
        Array.Fill(g, double.PositiveInfinity);
        g[start] = 0;

        // Ordered by f = g + h. Stale entries are skipped instead of decreasing keys.
        var open = new PriorityQueue<int, double>();
        open.Enqueue(start, heuristic(start));

        var expanded = recordExpanded ? new List<int>() : null;
        var expandedCount = 0;

        while (open.TryDequeue(out var node, out _))
        {
            if (closed[node])
            {
                continue;
            }
            closed[node] = true;
            expandedCount++;
            expanded?.Add(node);

            if (goalSet.Contains(node))
            {
                return Build(graph, start, node, parent, g[node], expandedCount, expanded ?? []);
            }

            foreach (var edge in graph.Outgoing(node))
            {
                if (closed[edge.To])
                {
                    continue;
                }
                var candidate = g[node] + Weight(edge, metric);
                if (candidate < g[edge.To])
                {
                    g[edge.To] = candidate;
                    parent[edge.To] = edge;
                    open.Enqueue(edge.To, candidate + heuristic(edge.To));
                }
            }
        }

        return NotFound(expandedCount, expanded ?? []);
    }

    public static PathResult Find(RoadGraph graph, int start, int goal,
        CostMetric metric = CostMetric.Distance, Algorithm algorithm = Algorithm.AStar, bool recordExpanded = false) =>
        Find(graph, start, [goal], metric, algorithm, recordExpanded);

    public static double Weight(RoadEdge edge, CostMetric metric) =>
        metric == CostMetric.Distance ? edge.LengthM : edge.TravelTimeS;

    /// <summary>
    /// Straight-line distance to the closest goal. It never overestimates the real road cost:
    /// for time, it assumes driving the whole way at the fastest speed limit in the map.
    /// </summary>
    private static Func<int, double> Heuristic(RoadGraph graph, IReadOnlySet<int> goals, CostMetric metric)
    {
        var goalList = goals.ToArray();
        var fastestMps = graph.MaxSpeedKph / 3.6;
        return node =>
        {
            var closest = double.PositiveInfinity;
            foreach (var goal in goalList)
            {
                closest = Math.Min(closest, graph.DistanceM(node, goal));
            }
            return metric == CostMetric.Distance ? closest : closest / fastestMps;
        };
    }

    private static PathResult Build(RoadGraph graph, int start, int goal, RoadEdge?[] parent, double cost,
        int expandedCount, IReadOnlyList<int> expanded)
    {
        var nodes = new List<int> { goal };
        double distance = 0, duration = 0;
        for (var node = goal; node != start;)
        {
            var edge = parent[node]!;
            distance += edge.LengthM;
            duration += edge.TravelTimeS;
            node = edge.From;
            nodes.Add(node);
        }
        nodes.Reverse();
        return new PathResult(true, nodes, cost, distance, duration, expandedCount, expanded);
    }

    private static PathResult NotFound(int expandedCount, IReadOnlyList<int> expanded) =>
        new(false, [], double.PositiveInfinity, 0, 0, expandedCount, expanded);
}
