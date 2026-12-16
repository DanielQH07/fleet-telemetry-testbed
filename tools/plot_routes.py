"""Draws the README figures from real API responses.

Start the API first (`docker compose up -d` or `dotnet run --project src/FleetApi --urls http://localhost:8080`),
then run:

    python tools/plot_routes.py
"""

from __future__ import annotations

import gzip
import json
import os
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import requests  # noqa: E402

ROOT = Path(__file__).resolve().parent.parent
API = os.environ.get("FLEET_API_URL", "http://localhost:8080")

BEN_THANH_MARKET = (10.7725, 106.6980)
TAN_DINH_CHURCH = (10.7883, 106.6906)
LOW_BATTERY_TRUCK = (10.7870, 106.7050)  # a truck in Da Kao, District 1


def load_streets():
    with gzip.open(ROOT / "data" / "hcmc_graph.json.gz", "rt", encoding="utf-8") as f:
        graph = json.load(f)
    nodes = graph["nodes"]
    segments = [((nodes[e[0]][1], nodes[e[1]][1]), (nodes[e[0]][0], nodes[e[1]][0])) for e in graph["edges"]]
    return segments


def draw_streets(ax, segments):
    for xs, ys in segments:
        ax.plot(xs, ys, color="#d4d4d8", linewidth=0.5, zorder=1)
    ax.set_aspect(1 / 0.984)  # 1 degree of longitude is ~0.984 of a degree of latitude at 10.8 N
    ax.set_xticks([])
    ax.set_yticks([])


def route(start, goal, algorithm):
    response = requests.get(f"{API}/routes", params={
        "fromLat": start[0], "fromLon": start[1], "toLat": goal[0], "toLon": goal[1],
        "algorithm": algorithm, "optimize": "Distance", "includeExplored": "true",
    }, timeout=30)
    response.raise_for_status()
    return response.json()


def plot_astar_vs_dijkstra(segments):
    fig, axes = plt.subplots(1, 2, figsize=(13, 6.8))
    for ax, algorithm, colour in ((axes[0], "Dijkstra", "#60a5fa"), (axes[1], "AStar", "#f59e0b")):
        result = route(BEN_THANH_MARKET, TAN_DINH_CHURCH, algorithm)
        draw_streets(ax, segments)
        explored = result["explored"]
        ax.scatter([p[1] for p in explored], [p[0] for p in explored], s=4, color=colour, alpha=0.7, zorder=2,
                   label=f"explored: {result['nodesExpanded']:,} intersections")
        path = result["path"]
        ax.plot([p[1] for p in path], [p[0] for p in path], color="#dc2626", linewidth=2.5, zorder=3,
                label=f"shortest route: {result['distanceM'] / 1000:.2f} km")
        ax.scatter(*BEN_THANH_MARKET[::-1], marker="o", s=80, color="#16a34a", zorder=4, label="start: Ben Thanh Market")
        ax.scatter(*TAN_DINH_CHURCH[::-1], marker="*", s=200, color="#7c3aed", zorder=4, label="goal: Tan Dinh Church")
        name = "A*" if algorithm == "AStar" else "Dijkstra"
        ax.set_title(f"{name}: {result['nodesExpanded']:,} intersections explored", fontsize=13, fontweight="bold")
        ax.legend(loc="lower left", fontsize=9, framealpha=0.95)

    fig.suptitle("Same shortest route, very different amount of work (real OpenStreetMap streets, central HCMC)",
                 fontsize=13)
    fig.tight_layout(rect=(0, 0, 1, 0.95))
    out = ROOT / "docs" / "astar-vs-dijkstra.png"
    fig.savefig(out, dpi=130)
    print("wrote", out)


def plot_nearest_station(segments):
    vehicle = requests.post(f"{API}/vehicles", json={"vin": "PLT0TR0CK0DEM0001", "name": "Truck 07"}, timeout=10)
    if vehicle.status_code == 409:
        vehicle_id = next(v["id"] for v in requests.get(f"{API}/vehicles", timeout=10).json()
                          if v["vin"] == "PLT0TR0CK0DEM0001")
    else:
        vehicle.raise_for_status()
        vehicle_id = vehicle.json()["id"]

    reading = {"latitude": LOW_BATTERY_TRUCK[0], "longitude": LOW_BATTERY_TRUCK[1], "speedKph": 35, "batteryPercent": 9}
    ingest = requests.post(f"{API}/vehicles/{vehicle_id}/telemetry", json=reading, timeout=30).json()
    suggestion = ingest["nearestStation"]
    stations = requests.get(f"{API}/stations", timeout=10).json()

    fig, ax = plt.subplots(figsize=(8, 8))
    draw_streets(ax, segments)
    for kind, colour, marker in (("Fuel", "#f97316", "s"), ("Charging", "#16a34a", "P")):
        group = [s for s in stations if s["kind"] == kind]
        ax.scatter([s["lon"] for s in group], [s["lat"] for s in group], color=colour, marker=marker, s=40,
                   zorder=3, label=f"{kind.lower()} station ({len(group)})")

    path = suggestion["route"]["path"]
    ax.plot([p[1] for p in path], [p[0] for p in path], color="#dc2626", linewidth=3, zorder=4,
            label=f"A* route: {suggestion['route']['distanceM'] / 1000:.2f} km, "
                  f"{suggestion['route']['durationS'] / 60:.1f} min at the speed limit")
    ax.scatter(LOW_BATTERY_TRUCK[1], LOW_BATTERY_TRUCK[0], marker="o", s=140, color="#1d4ed8", zorder=5,
               label="Truck 07: battery 9 %")
    target = suggestion["station"]
    ax.scatter(target["lon"], target["lat"], marker="*", s=320, color="#facc15", edgecolor="black", zorder=5,
               label=f"nearest by road: {target['name'] or target['kind'] + ' station'}")
    alert = next(a for a in ingest["alerts"] if a["type"] == "LowBattery")
    ax.set_title(f"LowBattery alert -> nearest station by road\n\"{alert['message']}\"", fontsize=12, fontweight="bold")
    ax.legend(loc="lower left", fontsize=9, framealpha=0.95)
    fig.tight_layout(rect=(0, 0, 1, 0.95))
    out = ROOT / "docs" / "nearest-station.png"
    fig.savefig(out, dpi=130)
    print("wrote", out)


if __name__ == "__main__":
    streets = load_streets()
    plot_astar_vs_dijkstra(streets)
    plot_nearest_station(streets)
