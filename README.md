# Fleet Telemetry Testbed: A* routing on real Ho Chi Minh City streets

[![CI](https://github.com/DanielQH07/fleet-telemetry-testbed/actions/workflows/ci.yml/badge.svg)](https://github.com/DanielQH07/fleet-telemetry-testbed/actions/workflows/ci.yml)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4)
![Python 3.12](https://img.shields.io/badge/Python-3.12-3776AB)
![Tests](https://img.shields.io/badge/automated%20tests-75-success)
![Map data](https://img.shields.io/badge/map-OpenStreetMap-7EBC6F)

I built this project to **learn the A\* search algorithm properly**: not as pseudocode, but
implemented from scratch, run on a **real city road network**, and proven correct by tests.

The setting is a small vehicle-fleet backend in C#. Vehicles report their position, speed and
battery; when a battery runs low, the server uses A\* on the OpenStreetMap streets of central
Ho Chi Minh City to send the vehicle to the **nearest charging or fuel station by road**.

![A* vs Dijkstra on real HCMC streets](docs/astar-vs-dijkstra.png)

> Both searches find the same 2.93 km route from Ben Thanh Market to Tan Dinh Church.
> Dijkstra has to look at **1,506** intersections; A\* looks at **182**.

---

## Table of contents

1. [Why this project](#why-this-project)
2. [The data](#the-data)
3. [How A\* works here](#how-a-works-here)
4. [Results](#results)
5. [How correctness is tested](#how-correctness-is-tested)
6. [What the API does](#what-the-api-does)
7. [Architecture](#architecture)
8. [Run it](#run-it)
9. [What I learned](#what-i-learned)
10. [Limitations and next steps](#limitations-and-next-steps)

---

## Why this project

A\* is usually taught on a small grid with a Manhattan-distance heuristic. That hides the questions
that matter once the graph is real:

- Real streets are **one-way**, curved, and have different **speed limits**. Is the "straight line"
  heuristic still safe, and is it still useful?
- Optimising for **time** instead of distance changes the heuristic. How much does that cost?
- How do you search for the **nearest of many goals** (72 stations) without running 72 searches?
- How do you **prove** your implementation is right, beyond "the route looks plausible"?

To answer these, I implemented Dijkstra and A\* myself (no routing library), ran them on real
OpenStreetMap data, measured them against each other on 1,000 random routes, and wrote tests that
treat Dijkstra as the ground truth for A\*.

## The data

### Road network: real, from OpenStreetMap

[`tools/build_graph.py`](tools/build_graph.py) downloads the drivable street network of central
Ho Chi Minh City with [OSMnx](https://github.com/gboeing/osmnx) and writes a compact file,
[`data/hcmc_graph.json.gz`](data/hcmc_graph.json.gz) (173 KB), that the C# code loads at startup.

| | |
|---|---|
| Area | lat 10.75 – 10.81, lon 106.66 – 106.72 (≈ 6.6 × 6.6 km: Districts 1, 3, 4, 5, 10, Phu Nhuan, part of Binh Thanh) |
| Intersections (nodes) | **5,516** |
| Directed road segments (edges) | **12,341** (one-way streets have one direction only) |
| Segments with a speed limit tagged in OSM | 2,400 (19 %) |
| Speed limit when untagged | 60 km/h on trunk/primary roads, 50 km/h elsewhere (approximation of Vietnamese urban limits) |
| Stations | **72**: 3 EV charging stations + 69 fuel stations (OSM `amenity=charging_station` / `amenity=fuel`) |

Only 3 EV charging stations are mapped in this area of OpenStreetMap, so fuel stations are included
as well. Every station keeps its OSM id (e.g. `node/13306066684`), so it can be checked on
openstreetmap.org.

Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright), available under the ODbL.

### Vehicle telemetry: simulated

There is no real fleet behind this repo. A [Python simulator](simulator/fleet_simulator.py)
generates vehicles driving around District 1: position drifts with every reading, battery drains
0.5–2 % per reading, and speed occasionally exceeds the limit. A `--seed` makes every run
reproducible, which is what lets the tests know exactly which alerts *should* appear.

## How A\* works here

A\* explores intersections in order of **f(n) = g(n) + h(n)**:

- **g(n)**: the real cost from the start to intersection *n* along the roads found so far;
- **h(n)**: an estimate of the remaining cost from *n* to the goal.

If *h* never overestimates the true remaining cost (it is **admissible**), and never drops by more
than the cost of a single road (it is **consistent**), A\* is guaranteed to return the optimal
route while expanding far fewer nodes than Dijkstra, which is simply A\* with *h = 0*.
In this repo they are literally the same function ([`PathFinder.cs`](src/FleetApi/Routing/PathFinder.cs)):
Dijkstra passes a heuristic that returns 0.

| Optimise for | Edge cost | Heuristic h(n) | Why it is admissible |
|---|---|---|---|
| **Distance** | road length (m) | great-circle (haversine) distance to the goal | no road can be shorter than the straight line |
| **Time** | length ÷ speed limit (s) | haversine distance ÷ **fastest** speed limit in the map | nothing can drive the straight line faster than the fastest road allows |

**Nearest of many goals.** To find the closest station, the heuristic is the straight-line
distance to the *closest* station. The search stops at the first station it settles, which is the
nearest by road: one search instead of 72.

**Snapping GPS to the graph.** A vehicle's GPS position is snapped to the closest intersection
before searching.

## Results

Measured by [`benchmarks/RoutingBenchmark`](benchmarks/RoutingBenchmark/Program.cs) on 1,000 random
start/goal pairs (seed 42, Release build). Full output: [`docs/benchmark-results.md`](docs/benchmark-results.md).

| Optimise | Straight-line distance | Routes | Dijkstra nodes | A\* nodes | Nodes saved | Dijkstra ms | A\* ms | Mismatches |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Distance | < 1 km | 83 | 274 | 81 | 70 % | 0.09 | 0.05 | 0 |
| Distance | 1 – 3 km | 367 | 1,554 | 317 | 80 % | 0.57 | 0.15 | 0 |
| Distance | ≥ 3 km | 550 | 3,810 | 956 | 75 % | 1.39 | 0.51 | 0 |
| **Distance** | **all** | **1,000** | **2,689** | **649** | **76 %** | **0.98** | **0.34** | **0** |
| Time | < 1 km | 83 | 280 | 124 | 56 % | 0.08 | 0.05 | 0 |
| Time | 1 – 3 km | 367 | 1,574 | 581 | 63 % | 0.48 | 0.23 | 0 |
| Time | ≥ 3 km | 550 | 3,798 | 1,786 | 53 % | 1.15 | 0.77 | 0 |
| **Time** | **all** | **1,000** | **2,690** | **1,206** | **55 %** | **0.81** | **0.51** | **0** |

*Timings are from one run on a laptop and only meaningful relative to each other.*

**What the numbers show**

- **A\* never disagreed with Dijkstra** on any of the 2,000 routes: same optimal cost every time.
- For shortest-distance routing, A\* expands **76 % fewer** intersections and is ~3× faster.
- For fastest-time routing the saving drops to **55 %**. The reason is in the data: the time
  heuristic divides by the *fastest* speed limit in the map, which is 80 km/h, but only 3 of the
  12,341 road segments have that limit; almost all roads are 50–60 km/h. The heuristic therefore
  underestimates the remaining time by roughly a third, so it guides the search less tightly.
  A single unusually fast road weakens the heuristic for the whole city. Fixing that properly needs
  techniques such as landmarks (ALT), which is a natural next step.

### Low battery → nearest station

![Nearest station by road](docs/nearest-station.png)

When a reading triggers a `LowBattery` alert inside the mapped area, the API response includes the
nearest station by road and the A\* route to it:

```json
{
  "alerts": [{ "type": "LowBattery", "message": "Battery 9% is below 20%" }],
  "nearestStation": {
    "station": { "id": "way/718492440", "kind": "Fuel", "name": "Cửa hàng Xăng dầu Petrolimex Số 01",
                 "operator": "Petrolimex", "lat": 10.7841776, "lon": 106.6970933 },
    "route": { "algorithm": "AStar", "optimize": "Time", "distanceM": 1221.2, "durationS": 79.9,
               "nodesExpanded": 59,
               "path": [[10.787102, 106.7048614], [10.7862349, 106.70399], "... 13 intersections"] }
  }
}
```

## How correctness is tested

![Test strategy](docs/test-strategy.svg)

| Layer | Tests | What it proves |
|---|---:|---|
| **Unit**: toy graphs | 11 | A\* and Dijkstra on graphs where the answer is obvious: grids, a one-way street that cannot be driven backwards, a short-but-slow road vs a long-but-fast one (distance and time pick different routes), start = goal, several goals |
| **Unit**: real-map properties | 5 | On the real HCMC graph, with seeded random routes: **A\* cost = Dijkstra cost** (both metrics), every route follows real edges and sums to its reported cost, no route is shorter than the straight line, and the one-search nearest-station result equals checking all 72 stations one by one |
| **Unit**: alerts & validation | 26 | Alert thresholds at their exact boundaries, VIN and telemetry validation |
| **Integration** | 21 | The full ASP.NET pipeline in memory: routing endpoints, coverage checks, low-battery suggestions, CRUD, persistence |
| **End-to-end** | 12 | The real Docker container driven over HTTP by PyTest and the fleet simulator |
| **Total** | **75** | All run on every push in GitHub Actions |

The key idea is **using a simpler algorithm as an oracle**: Dijkstra is easy to get right and has
no heuristic, so if A\* ever returns a different cost, the heuristic or the implementation is wrong.

## What the API does

| Method | Route | Purpose |
|---|---|---|
| `GET` | `/routes?fromLat&fromLon&toLat&toLon&optimize=Time\|Distance&algorithm=AStar\|Dijkstra&includeExplored=false` | Route between two points; `includeExplored` returns every intersection the search looked at |
| `GET` | `/stations?kind=Charging\|Fuel` | Stations from OpenStreetMap |
| `GET` | `/vehicles/{id}/nearest-station?kind&optimize` | Nearest station by road from the vehicle's last position |
| `GET` | `/roads/nearest?lat&lon` | The road a point is on, with its speed limit and whether that limit came from OSM |
| `POST` | `/vehicles/{id}/telemetry` | Ingest a reading; raises `Overspeed` / `LowBattery` alerts, and suggests a station on low battery |
| `GET/POST/DELETE` | `/vehicles`, `/vehicles/{id}` | Register vehicles (VIN validated, unique) |
| `GET` | `/vehicles/{id}/telemetry`, `/vehicles/{id}/alerts`, `/alerts?type=` | History |

Points outside the mapped area return `400` (routes) or `422` (vehicle position), with a message
giving the covered bounds.

## Architecture

```mermaid
flowchart LR
    OSM["OpenStreetMap"] -- "tools/build_graph.py (OSMnx)" --> FILE[("data/hcmc_graph.json.gz")]
    FILE --> GRAPH
    SIM["Vehicle simulator<br/>(Python)"] -- "POST telemetry" --> EP
    subgraph API["Fleet API (C# / ASP.NET Core 8)"]
        direction TB
        EP["Endpoints"] --> RULES["Alert rules<br/>Overspeed · LowBattery"]
        EP --> RS["RoutingService"]
        RS --> PF["PathFinder<br/>A* / Dijkstra"]
        PF --> GRAPH["RoadGraph<br/>adjacency list"]
        EP --> DB[("SQLite via EF Core")]
    end
```

```
src/FleetApi/
├── Routing/       RoadGraph, PathFinder (A*/Dijkstra), GeoMath (haversine), RoutingService
├── Alerts/        IAlertRule, OverspeedRule, LowBatteryRule, AlertEvaluator
├── Endpoints/     Vehicle, telemetry, alert and routing routes
├── Contracts/     Request/response records, validation
├── Data/ Domain/  EF Core model
tests/             xUnit unit tests (incl. real-map property tests) and integration tests
benchmarks/        A* vs Dijkstra benchmark on the real map
tools/             build_graph.py (OSM download), plot_routes.py (README figures)
simulator/ e2e/    Python fleet simulator and PyTest end-to-end suite
```

## Run it

**Prerequisites:** .NET 8 SDK, Python 3.12, Docker (for the container and E2E tests).

```bash
# Unit + integration tests, including A* vs Dijkstra on the real map
dotnet test

# Benchmark A* against Dijkstra on 1,000 random routes
dotnet run -c Release --project benchmarks/RoutingBenchmark -- 1000 42

# Start the API and run the end-to-end tests
docker compose up -d --build
pip install -r requirements.txt
pytest -v

# Try a route: Ben Thanh Market -> Notre-Dame Cathedral
curl "http://localhost:8080/routes?fromLat=10.7725&fromLon=106.6980&toLat=10.7798&toLon=106.6990"

docker compose down -v
```

Rebuilding the map or the figures needs the extra Python packages `osmnx` and `matplotlib`:

```bash
pip install osmnx matplotlib
python tools/build_graph.py      # re-download OpenStreetMap data
python tools/plot_routes.py      # redraw docs/*.png from a running API
```

## What I learned

- **Admissible vs consistent heuristics**, and why a closed set needs the stronger property.
  Haversine distance is consistent for road length because every road segment is at least as
  long as the straight line between its ends.
- **The heuristic's strength matters as much as its correctness.** Switching from distance to time
  kept A\* correct but cut its advantage from 76 % to 55 %, because one 80 km/h road sets the bound
  for the whole map.
- **Multi-goal search**: one A\* with "distance to the closest goal" replaces 72 separate searches.
- **Testing algorithms with an oracle and properties** instead of hand-picked examples. Hand-picked
  routes would never have covered 2,000 random pairs across one-way streets.
- **Real data is messy**: only 19 % of roads have a speed limit tagged, and only 3 EV chargers are
  mapped, so the defaults and the inclusion of fuel stations had to be explicit decisions.

## Limitations and next steps

- GPS points snap to the nearest **intersection**, not the nearest point on a road; a vehicle in the
  middle of a long street may start its route from the wrong end.
- Travel time assumes every road is driven at its speed limit; there is no traffic data.
- The map covers about 6.6 × 6.6 km; positions outside it are rejected.
- No authentication and synchronous ingestion; a real fleet backend would use a message queue.

Next:

- [ ] **ALT heuristic** (A\* with landmarks and the triangle inequality) to recover the lost speed-up when optimising for time
- [ ] **Bidirectional search** and a comparison against A\*
- [ ] Snap GPS points to the nearest road segment instead of the nearest intersection
- [ ] Larger map (whole city) to see how the algorithms scale
