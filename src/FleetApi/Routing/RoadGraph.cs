using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FleetApi.Routing;

public enum StationKind
{
    Charging,
    Fuel,
}

public sealed record Station(string Id, StationKind Kind, string? Name, string? Operator, double Lat, double Lon, int Node);

public sealed record RoadEdge(int From, int To, double LengthM, double SpeedKph, bool SpeedFromOsm, string? Name, string Highway)
{
    /// <summary>Time to drive the edge at its speed limit, in seconds.</summary>
    public double TravelTimeS => LengthM / (SpeedKph / 3.6);
}

public sealed record BoundingBox(double West, double South, double East, double North)
{
    public bool Contains(double lat, double lon, double marginDeg = 0.005) =>
        lat >= South - marginDeg && lat <= North + marginDeg && lon >= West - marginDeg && lon <= East + marginDeg;
}

/// <summary>
/// A directed road network stored as an adjacency list. One-way streets have an edge in one
/// direction only; two-way streets have one edge each way.
/// </summary>
public sealed class RoadGraph
{
    private readonly double[] _lat;
    private readonly double[] _lon;
    private readonly RoadEdge[][] _outgoing;
    private readonly RoadEdge[] _edges;

    public RoadGraph(
        IReadOnlyList<(double Lat, double Lon)> nodes,
        IEnumerable<RoadEdge> edges,
        IEnumerable<(string Id, StationKind Kind, string? Name, string? Operator, double Lat, double Lon)>? stations = null,
        BoundingBox? bounds = null)
    {
        _lat = nodes.Select(n => n.Lat).ToArray();
        _lon = nodes.Select(n => n.Lon).ToArray();
        _edges = edges.ToArray();

        foreach (var e in _edges)
        {
            if (e.From < 0 || e.From >= NodeCount || e.To < 0 || e.To >= NodeCount)
            {
                throw new ArgumentException($"Edge {e.From}->{e.To} references a node that does not exist.");
            }
            if (e.LengthM < 0 || e.SpeedKph <= 0)
            {
                throw new ArgumentException($"Edge {e.From}->{e.To} needs a non-negative length and a positive speed.");
            }
        }

        _outgoing = _edges.GroupBy(e => e.From)
            .Aggregate(new RoadEdge[NodeCount][], (acc, g) => { acc[g.Key] = g.ToArray(); return acc; });
        for (var i = 0; i < NodeCount; i++)
        {
            _outgoing[i] ??= [];
        }

        MaxSpeedKph = _edges.Length == 0 ? 1 : _edges.Max(e => e.SpeedKph);
        Bounds = bounds ?? new BoundingBox(_lon.DefaultIfEmpty().Min(), _lat.DefaultIfEmpty().Min(),
                                           _lon.DefaultIfEmpty().Max(), _lat.DefaultIfEmpty().Max());
        Stations = (stations ?? []).Select(s => new Station(s.Id, s.Kind, s.Name, s.Operator, s.Lat, s.Lon, NearestNode(s.Lat, s.Lon)))
            .ToList();
    }

    public int NodeCount => _lat.Length;
    public int EdgeCount => _edges.Length;
    public double MaxSpeedKph { get; }
    public BoundingBox Bounds { get; }
    public IReadOnlyList<Station> Stations { get; }
    public string? Source { get; init; }

    public double Lat(int node) => _lat[node];
    public double Lon(int node) => _lon[node];
    public IReadOnlyList<RoadEdge> Outgoing(int node) => _outgoing[node];

    public double DistanceM(int a, int b) => GeoMath.HaversineM(_lat[a], _lon[a], _lat[b], _lon[b]);

    /// <summary>The intersection closest to a GPS point (linear scan; a few thousand nodes is fast enough).</summary>
    public int NearestNode(double lat, double lon)
    {
        var best = -1;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < NodeCount; i++)
        {
            var d = GeoMath.HaversineM(lat, lon, _lat[i], _lon[i]);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = i;
            }
        }
        return best;
    }

    /// <summary>The road segment closest to a GPS point, and how far the point is from it.</summary>
    public (RoadEdge Edge, double DistanceM)? NearestEdge(double lat, double lon)
    {
        (RoadEdge, double)? best = null;
        foreach (var e in _edges)
        {
            var d = GeoMath.PointToSegmentM(lat, lon, _lat[e.From], _lon[e.From], _lat[e.To], _lon[e.To]);
            if (best is null || d < best.Value.Item2)
            {
                best = (e, d);
            }
        }
        return best;
    }

    /// <summary>Loads the gzipped JSON produced by tools/build_graph.py.</summary>
    public static RoadGraph Load(string path)
    {
        using var file = File.OpenRead(path);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        var data = JsonSerializer.Deserialize<GraphFile>(gzip, FileJson)
            ?? throw new InvalidDataException($"{path} is empty.");

        var nodes = data.Nodes.Select(n => (n[0], n[1])).ToList();
        var edges = data.Edges.Select(e => new RoadEdge(
            e[0].GetInt32(), e[1].GetInt32(), e[2].GetDouble(), e[3].GetDouble(), e[4].GetBoolean(),
            e[5].ValueKind == JsonValueKind.Null ? null : e[5].GetString(), e[6].GetString() ?? "road"));
        var stations = data.Stations.Select(s => (s.Id, s.Kind, s.Name, s.Operator, s.Lat, s.Lon));

        return new RoadGraph(nodes, edges, stations, data.Bbox) { Source = data.Source };
    }

    private static readonly JsonSerializerOptions FileJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed record GraphFile(
        string? Source,
        BoundingBox Bbox,
        List<double[]> Nodes,
        List<JsonElement[]> Edges,
        List<StationFile> Stations);

    private sealed record StationFile(string Id, StationKind Kind, string? Name, string? Operator, double Lat, double Lon);
}
