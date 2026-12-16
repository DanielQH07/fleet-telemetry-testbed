// Compares A* with Dijkstra on random routes across the real Ho Chi Minh City road graph.
//
//   dotnet run -c Release --project benchmarks/RoutingBenchmark -- [pairs] [seed]
//
// Every A* result is checked against Dijkstra; any cost difference is reported as a mismatch.

using System.Diagnostics;
using System.Globalization;
using FleetApi.Routing;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var pairs = args.Length > 0 ? int.Parse(args[0]) : 1000;
var seed = args.Length > 1 ? int.Parse(args[1]) : 42;

var graph = RoadGraph.Load(Path.Combine(AppContext.BaseDirectory, "data", "hcmc_graph.json.gz"));
Console.WriteLine($"Graph: {graph.NodeCount} intersections, {graph.EdgeCount} road segments (OpenStreetMap, central HCMC)");
Console.WriteLine($"Routes: {pairs} random start/goal pairs, seed {seed}");
Console.WriteLine();

// Warm up the JIT so the first measured search is not penalised.
for (var i = 0; i < 50; i++)
{
    PathFinder.Find(graph, i, graph.NodeCount - 1 - i, CostMetric.Time, Algorithm.AStar);
    PathFinder.Find(graph, i, graph.NodeCount - 1 - i, CostMetric.Time, Algorithm.Dijkstra);
}

Console.WriteLine("| Optimise | Straight-line distance | Routes | Dijkstra nodes | A* nodes | Nodes saved | Dijkstra ms | A* ms | Mismatches |");
Console.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|");

foreach (var metric in new[] { CostMetric.Distance, CostMetric.Time })
{
    var rng = new Random(seed);
    var rows = new List<(double StraightM, int DNodes, int ANodes, double DMs, double AMs, bool Mismatch)>();

    while (rows.Count < pairs)
    {
        int start = rng.Next(graph.NodeCount), goal = rng.Next(graph.NodeCount);

        var sw = Stopwatch.StartNew();
        var dijkstra = PathFinder.Find(graph, start, goal, metric, Algorithm.Dijkstra);
        var dMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var astar = PathFinder.Find(graph, start, goal, metric, Algorithm.AStar);
        var aMs = sw.Elapsed.TotalMilliseconds;

        if (!dijkstra.Found)
        {
            continue; // unreachable pair (one-way streets at the edge of the map)
        }

        var tolerance = metric == CostMetric.Distance ? 0.5 : 0.05;
        rows.Add((graph.DistanceM(start, goal), dijkstra.NodesExpanded, astar.NodesExpanded, dMs, aMs,
            !astar.Found || Math.Abs(astar.Cost - dijkstra.Cost) > tolerance));
    }

    var buckets = new (string Label, Func<double, bool> InBucket)[]
    {
        ("< 1 km", d => d < 1000),
        ("1 - 3 km", d => d >= 1000 && d < 3000),
        (">= 3 km", d => d >= 3000),
        ("**all**", _ => true),
    };

    foreach (var (label, inBucket) in buckets)
    {
        var b = rows.Where(r => inBucket(r.StraightM)).ToList();
        if (b.Count == 0)
        {
            continue;
        }

        double dNodes = b.Average(r => r.DNodes), aNodes = b.Average(r => r.ANodes);
        Console.WriteLine(
            $"| {metric} | {label} | {b.Count} | {dNodes:0} | {aNodes:0} | {1 - aNodes / dNodes:P0} | " +
            $"{b.Average(r => r.DMs):0.00} | {b.Average(r => r.AMs):0.00} | {b.Count(r => r.Mismatch)} |");
    }
}
