"""Builds the road graph used by the Fleet API from real OpenStreetMap data.

Downloads the drivable street network of central Ho Chi Minh City plus every
charging and fuel station in the same area, and writes a compact gzipped JSON
file that the C# routing code loads at startup.

    python tools/build_graph.py            # writes data/hcmc_graph.json.gz

Map data (c) OpenStreetMap contributors, available under the ODbL.
"""

from __future__ import annotations

import gzip
import json
import math
import re
from datetime import datetime, timezone
from pathlib import Path

import osmnx as ox

# west, south, east, north: Districts 1, 3, 4, 5, 10, Phu Nhuan and part of Binh Thanh.
BBOX = (106.66, 10.75, 106.72, 10.81)
OUTPUT = Path(__file__).resolve().parent.parent / "data" / "hcmc_graph.json.gz"

# Used when OSM has no maxspeed tag for a road. An approximation of Vietnamese
# urban limits (60 km/h on major divided roads, 50 km/h elsewhere).
DEFAULT_SPEED_KPH = {"motorway": 80, "trunk": 60, "primary": 60}
FALLBACK_SPEED_KPH = 50


def first(value):
    return value[0] if isinstance(value, list) else value


def parse_maxspeed(raw) -> float | None:
    """'50', ['50', '60'], '40 mph' -> km/h (lowest value), or None."""
    if raw is None or (isinstance(raw, float) and math.isnan(raw)):
        return None
    speeds = []
    for part in (raw if isinstance(raw, list) else re.split(r"[;,]", str(raw))):
        match = re.search(r"\d+(\.\d+)?", str(part))
        if match:
            value = float(match.group())
            speeds.append(value * 1.609 if "mph" in str(part) else value)
    return min(speeds) if speeds else None


def text(value) -> str | None:
    value = first(value)
    if value is None or (isinstance(value, float) and math.isnan(value)):
        return None
    return str(value)


def main() -> None:
    graph = ox.graph_from_bbox(BBOX, network_type="drive", simplify=True)

    node_ids = list(graph.nodes)
    index = {osm_id: i for i, osm_id in enumerate(node_ids)}
    nodes = [[round(graph.nodes[n]["y"], 7), round(graph.nodes[n]["x"], 7)] for n in node_ids]

    # Collapse parallel edges between the same pair of nodes to the shortest one.
    edges: dict[tuple[int, int], list] = {}
    tagged = 0
    for u, v, data in graph.edges(data=True):
        if u == v:
            continue
        osm_speed = parse_maxspeed(data.get("maxspeed"))
        highway = text(data.get("highway")) or "road"
        speed = osm_speed or DEFAULT_SPEED_KPH.get(highway.removesuffix("_link"), FALLBACK_SPEED_KPH)
        edge = [index[u], index[v], round(float(data["length"]), 2), speed, osm_speed is not None,
                text(data.get("name")), highway]
        key = (index[u], index[v])
        if key not in edges or edge[2] < edges[key][2]:
            edges[key] = edge
    tagged = sum(1 for e in edges.values() if e[4])

    stations = []
    for kind, tag in (("Charging", "charging_station"), ("Fuel", "fuel")):
        features = ox.features_from_bbox(BBOX, tags={"amenity": tag})
        for (element, osm_id), row in features.iterrows():
            point = row.geometry.centroid
            stations.append({
                "id": f"{element}/{osm_id}",
                "kind": kind,
                "name": text(row.get("name")) or text(row.get("brand")) or text(row.get("operator")),
                "operator": text(row.get("operator")) or text(row.get("brand")),
                "lat": round(point.y, 7),
                "lon": round(point.x, 7),
            })

    payload = {
        "source": "OpenStreetMap contributors (ODbL), downloaded with OSMnx",
        "downloadedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "bbox": {"west": BBOX[0], "south": BBOX[1], "east": BBOX[2], "north": BBOX[3]},
        "defaultSpeedKph": FALLBACK_SPEED_KPH,
        "nodes": nodes,
        # [from, to, lengthM, speedKph, speedFromOsm, name, highway]
        "edges": list(edges.values()),
        "stations": stations,
    }

    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    with gzip.open(OUTPUT, "wt", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, separators=(",", ":"))

    print(f"nodes={len(nodes)} edges={len(edges)} edges_with_osm_maxspeed={tagged} "
          f"stations={len(stations)} ({sum(s['kind'] == 'Charging' for s in stations)} charging) "
          f"-> {OUTPUT} ({OUTPUT.stat().st_size / 1024:.0f} KiB)")


if __name__ == "__main__":
    main()
