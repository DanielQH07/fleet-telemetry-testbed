# Fleet Telemetry Testbed

[![CI](https://github.com/DanielQH07/fleet-telemetry-testbed/actions/workflows/ci.yml/badge.svg)](https://github.com/DanielQH07/fleet-telemetry-testbed/actions/workflows/ci.yml)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4)
![Python 3.12](https://img.shields.io/badge/Python-3.12-3776AB)
![Tests](https://img.shields.io/badge/automated%20tests-47-success)

A small vehicle-fleet backend built to practise **test automation and release readiness**:
a C# REST API that receives telemetry from vehicles and raises safety alerts, protected by
unit, integration and end-to-end tests that run in GitHub Actions on every push and pull request.

![How a fleet telemetry system works](docs/real-world-scenario.svg)

---

## Table of contents

1. [Motivation](#motivation)
2. [The real-world problem](#the-real-world-problem)
3. [The data](#the-data)
4. [How it is evaluated](#how-it-is-evaluated)
5. [Architecture](#architecture)
6. [API reference](#api-reference)
7. [Run it](#run-it)
8. [CI pipeline](#ci-pipeline)
9. [Design decisions](#design-decisions)
10. [What this project demonstrates](#what-this-project-demonstrates)
11. [Limitations and roadmap](#limitations-and-roadmap)

---

## Motivation

Connected vehicles (delivery trucks, buses, police cars, electric scooters) constantly report
their position, speed and battery to a back-end server. Operators rely on that server to spot
problems in real time. **If the backend silently drops a reading or misses an alert, nobody
notices until something goes wrong on the road.**

That makes the *testing* of such systems as important as the features themselves. Teams that
own vehicle software usually have a dedicated "test, automation and release readiness" function
whose job is to prove, automatically and on every change, that the end-to-end flow from vehicle
to server still works.

This project is a compact, self-contained version of that problem:

- a **realistic backend** (validation, persistence, business rules, REST contract), and
- a **layered automated test suite** that guards it, including a simulator that plays the role
  of the vehicles so the whole flow can be tested without hardware.

The goal is not to build a production fleet platform, but to practise the engineering habits
that keep one reliable: clean OOP design, contract-first REST APIs, regression tests at the
right layer, and CI that blocks a broken change before it ships.

## The real-world problem

A typical scenario the system handles:

1. **Truck 07** is driving in Ho Chi Minh City. Every ~10 seconds its telematics unit sends a reading.
2. One reading says the truck is doing **134.7 km/h** with **14.2 %** battery left.
3. The API validates the reading, stores it, and runs the alert rules. Two rules fire:
   *Overspeed* (limit 120 km/h) and *LowBattery* (threshold 20 %).
4. A fleet operator sees both alerts and can call the driver or reroute the truck to a charger.

At the same time, the system must **reject bad data**: a faulty sensor reporting 150 % battery
or a latitude of 91° must not be stored or trigger false alerts.

## The data

### What a reading looks like

Each vehicle sends one **telemetry reading** at a time:

| Field | Type | Valid range | Meaning |
|---|---|---|---|
| `latitude` | number | -90 … 90 | GPS latitude (degrees) |
| `longitude` | number | -180 … 180 | GPS longitude (degrees) |
| `speedKph` | number | 0 … 400 | Current speed in km/h |
| `batteryPercent` | number | 0 … 100 | Remaining battery / fuel level |
| `timestampUtc` | ISO-8601, optional | not more than 5 min in the future | When the reading was taken (defaults to server time) |

Vehicles are identified by a **VIN** (Vehicle Identification Number): 17 characters, letters
and digits, never `I`, `O` or `Q` (the real-world ISO 3779 format).

### Real request / response examples

Captured from a local run of the API:

<details open>
<summary><b>A normal reading: stored, no alerts</b></summary>

```http
POST /vehicles/1/telemetry
{ "latitude": 10.7769, "longitude": 106.7009, "speedKph": 58.4, "batteryPercent": 76.5,
  "timestampUtc": "2026-12-16T08:00:00Z" }
```
```json
{
  "reading": { "id": 1, "vehicleId": 1, "timestampUtc": "2026-12-16T08:00:00Z",
               "latitude": 10.7769, "longitude": 106.7009, "speedKph": 58.4, "batteryPercent": 76.5 },
  "alerts": []
}
```
</details>

<details open>
<summary><b>A dangerous reading: two alerts raised</b></summary>

```http
POST /vehicles/1/telemetry
{ "latitude": 10.78, "longitude": 106.70, "speedKph": 134.7, "batteryPercent": 14.2,
  "timestampUtc": "2026-12-16T08:00:10Z" }
```
```json
{
  "reading": { "id": 2, "vehicleId": 1, "speedKph": 134.7, "batteryPercent": 14.2, "...": "..." },
  "alerts": [
    { "id": 1, "vehicleId": 1, "telemetryReadingId": 2, "type": "Overspeed",
      "message": "Speed 134.7 km/h exceeds limit of 120 km/h" },
    { "id": 2, "vehicleId": 1, "telemetryReadingId": 2, "type": "LowBattery",
      "message": "Battery 14.2% is below 20%" }
  ]
}
```
</details>

<details>
<summary><b>A faulty sensor reading: rejected with 400</b></summary>

```http
POST /vehicles/1/telemetry
{ "latitude": 10.78, "longitude": 106.70, "speedKph": 60, "batteryPercent": 150 }
```
```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "batteryPercent": ["batteryPercent must be between 0 and 100."] }
}
```
</details>

### Where the data comes from

There is **no real vehicle fleet behind this repo**, and no public dataset is used. Instead, the
[Python simulator](simulator/fleet_simulator.py) generates **synthetic telemetry**:

- each simulated vehicle starts in central Ho Chi Minh City (10.7769, 106.7009) and drifts a
  little with every reading, like a vehicle moving through the city;
- the battery drains by 0.5–2 % per reading, so long runs eventually trigger low-battery alerts;
- speed is normally 0–110 km/h, and with a configurable probability (`--overspeed-prob`) the
  vehicle speeds at 125–180 km/h;
- readings are 10 seconds apart, and a `--seed` makes every run exactly reproducible.

Synthetic data is a deliberate choice for testing: because we know exactly what was sent, we can
compute exactly which alerts *should* appear and compare them with what the API actually returns.
With real data you would not have that ground truth.

## How it is evaluated

"Evaluation" here means **proving the system behaves correctly**, not measuring model accuracy.

![Test strategy](docs/test-strategy.svg)

| Layer | Tests | Tooling | What it proves |
|---|---:|---|---|
| Unit | 26 | xUnit | Alert rules and validation are correct, including boundaries (exactly 120 km/h does **not** alert, 120.1 does) |
| Integration | 13 | xUnit + `WebApplicationFactory` + in-memory SQLite | The full HTTP pipeline works: status codes, persistence, newest-first ordering, cascade deletes |
| End-to-end | 8 | PyTest + simulator + Docker | The real container works when driven like a fleet of vehicles |
| **Total** | **47** | | All run on every push in CI |

### The simulator oracle

The most important E2E test, `test_simulated_fleet_alerts_match_oracle`, works like this:

1. The simulator registers 3 vehicles and streams **180 readings** (seed 42, 20 % overspeed probability).
2. For every reading, an independent Python function (`expected_alerts`) computes which alerts
   *should* be raised from the raw numbers.
3. The test compares that with the alerts the API actually returned and fails on **any mismatch**.

This "oracle" approach catches bugs that hand-written examples miss, for example a rule using
`>=` instead of `>`, or a threshold read from the wrong config key.

A larger manual run against the API:

```text
$ python -m simulator.fleet_simulator --vehicles 5 --readings 40 --overspeed-prob 0.15 --seed 7
vehicles=5 readings=200 alerts=40 mismatches=0
```

## Architecture

```mermaid
flowchart LR
    SIM["Vehicle simulator<br/>(Python)"] -- "POST /vehicles/{id}/telemetry" --> API
    subgraph API["Fleet API (C# / ASP.NET Core 8)"]
        direction TB
        EP["Endpoints<br/>(minimal APIs)"] --> VAL["RequestValidator"]
        EP --> EVAL["AlertEvaluator"]
        EVAL --> R1["OverspeedRule"]
        EVAL --> R2["LowBatteryRule"]
        EP --> DB[("SQLite via EF Core")]
    end
    E2E["PyTest E2E suite"] -- "drives" --> SIM
    E2E -- "asserts via REST" --> API
```

```
src/FleetApi/
├── Domain/          Vehicle, TelemetryReading, Alert entities
├── Data/            FleetDbContext (EF Core, unique VIN index, cascade deletes, UTC handling)
├── Alerts/          IAlertRule, OverspeedRule, LowBatteryRule, AlertEvaluator, AlertOptions
├── Contracts/       Request/response records + RequestValidator
├── Endpoints/       Vehicle, telemetry and alert routes
└── Program.cs       DI wiring and startup
tests/FleetApi.UnitTests/         Rule and validator tests
tests/FleetApi.IntegrationTests/  In-memory API tests
simulator/                        Fleet simulator + API client (Python)
e2e/                              PyTest end-to-end suite
docs/                             Diagrams used in this README
```

## API reference

| Method | Route | Success | Errors |
|---|---|---|---|
| `GET` | `/health` | `200 {"status":"ok"}` | |
| `GET` | `/vehicles` | `200` list | |
| `POST` | `/vehicles` | `201` + `Location` header | `400` invalid VIN/name, `409` VIN already registered |
| `GET` | `/vehicles/{id}` | `200` | `404` |
| `DELETE` | `/vehicles/{id}` | `204` (also deletes its readings and alerts) | `404` |
| `POST` | `/vehicles/{id}/telemetry` | `201` reading + alerts raised | `400` out-of-range values, `404` unknown vehicle |
| `GET` | `/vehicles/{id}/telemetry?limit=50` | `200` newest first (limit 1–500) | `404` |
| `GET` | `/vehicles/{id}/alerts` | `200` | `404` |
| `GET` | `/alerts?type=Overspeed` | `200` fleet-wide, optional type filter | `400` unknown type |

Alert thresholds are configurable in [`appsettings.json`](src/FleetApi/appsettings.json):

```json
"Alerts": { "SpeedLimitKph": 120, "LowBatteryPercent": 20 }
```

## Run it

**Prerequisites:** .NET 8 SDK, Python 3.12, Docker.

```bash
# 1. Unit + integration tests (no Docker needed)
dotnet test

# 2. Start the API in Docker
docker compose up -d --build

# 3. End-to-end tests against the running container
pip install -r requirements.txt
pytest -v

# 4. Stream a simulated fleet and watch the alert counts
python -m simulator.fleet_simulator --vehicles 5 --readings 20 --overspeed-prob 0.1

# 5. Clean up
docker compose down -v
```

The API listens on `http://localhost:8080`. Point the E2E suite at another environment with
`FLEET_API_URL=https://staging.example.com pytest`.

Without Docker, you can run the API directly:

```bash
dotnet run --project src/FleetApi --urls http://localhost:8080
```

## CI pipeline

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) runs on every push to `main` and every pull request:

```mermaid
flowchart LR
    A["push / PR"] --> B["Restore + build<br/>(Release)"]
    B --> C["Unit + integration tests<br/>TRX report uploaded"]
    C --> D["Build Docker image<br/>docker compose up"]
    D --> E["PyTest E2E<br/>JUnit report uploaded"]
    E --> F["API logs printed on failure<br/>containers torn down"]
```

The E2E job only starts if the faster .NET tests pass, so a broken unit test gives feedback in
under a minute without spending time on Docker builds.

## Design decisions

- **Strategy pattern for alert rules.** Each rule is a small class implementing `IAlertRule`.
  Adding a new rule (for example a geofence) means one new class and one DI line, with no change
  to the endpoint code.
- **Validation returns RFC 7807 problem details.** Clients get a machine-readable error per field
  instead of a generic 500.
- **`TimeProvider` injection.** Time is injected instead of calling `DateTime.UtcNow` directly,
  so time-dependent logic can be tested deterministically.
- **SQLite + EF Core.** Zero-setup database that works the same in tests, Docker and CI.
  A value converter forces every `DateTime` read back from SQLite to UTC.
- **Each integration test class gets its own in-memory database**, and tests generate random
  VINs, so they never interfere with each other.
- **Seeded simulator.** The same seed always produces the same fleet, so a failing E2E run can be
  reproduced exactly.

## What this project demonstrates

| Skill | Where to look |
|---|---|
| C# / ASP.NET Core REST API design | [`src/FleetApi/Endpoints`](src/FleetApi/Endpoints) |
| Object-oriented design (interfaces, DI, strategy pattern) | [`src/FleetApi/Alerts/AlertRules.cs`](src/FleetApi/Alerts/AlertRules.cs) |
| Database access with EF Core | [`src/FleetApi/Data/FleetDbContext.cs`](src/FleetApi/Data/FleetDbContext.cs) |
| Unit testing with boundary cases | [`tests/FleetApi.UnitTests`](tests/FleetApi.UnitTests) |
| Integration testing an HTTP API in memory | [`tests/FleetApi.IntegrationTests`](tests/FleetApi.IntegrationTests) |
| Python test tooling and simulation | [`simulator/`](simulator), [`e2e/`](e2e) |
| Containerisation | [`Dockerfile`](Dockerfile), [`docker-compose.yml`](docker-compose.yml) |
| CI/CD with GitHub Actions | [`.github/workflows/ci.yml`](.github/workflows/ci.yml) |

## Limitations and roadmap

This is a learning project, and some things are intentionally simplified:

- **No authentication.** A real system would authenticate each vehicle (e.g. mutual TLS or API keys).
- **Synchronous ingestion.** Real fleets send millions of readings; production systems put a
  message queue (Kafka, MQTT, Azure Event Hubs) between vehicles and the API.
- **SQLite** is fine for a demo but not for concurrent writes at scale; PostgreSQL or a
  time-series database would be used in production.
- **No UI.** The dashboard in the diagram is illustrative.

Planned next steps:

- [ ] Geofence rule: alert when a vehicle leaves an allowed area
- [ ] Replay a public GPS trace dataset through the simulator for more realistic movement
- [ ] Playwright tests for a small React dashboard
- [ ] Contract tests to lock the JSON schema between vehicle and server
