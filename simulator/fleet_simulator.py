"""Simulates vehicles sending telemetry to the Fleet API.

Stands in for the on-vehicle client software, so the backend can be exercised
end to end without real hardware.

    python -m simulator.fleet_simulator --vehicles 5 --readings 20
"""

from __future__ import annotations

import argparse
import random
import string
from dataclasses import dataclass, field
from datetime import datetime, timedelta, timezone

import requests

VIN_CHARS = "".join(c for c in string.ascii_uppercase + string.digits if c not in "IOQ")

# Default thresholds; keep in sync with src/FleetApi/appsettings.json.
SPEED_LIMIT_KPH = 120
LOW_BATTERY_PERCENT = 20


def random_vin(rng: random.Random | None = None) -> str:
    rng = rng or random.Random()
    return "".join(rng.choice(VIN_CHARS) for _ in range(17))


class FleetClient:
    """Thin HTTP client for the Fleet API."""

    def __init__(self, base_url: str, timeout: float = 5.0) -> None:
        self.base_url = base_url.rstrip("/")
        self.timeout = timeout
        self.session = requests.Session()

    def _url(self, path: str) -> str:
        return f"{self.base_url}{path}"

    def health(self) -> requests.Response:
        return self.session.get(self._url("/health"), timeout=self.timeout)

    def create_vehicle(self, vin: str, name: str) -> requests.Response:
        return self.session.post(self._url("/vehicles"), json={"vin": vin, "name": name}, timeout=self.timeout)

    def get_vehicle(self, vehicle_id: int) -> requests.Response:
        return self.session.get(self._url(f"/vehicles/{vehicle_id}"), timeout=self.timeout)

    def delete_vehicle(self, vehicle_id: int) -> requests.Response:
        return self.session.delete(self._url(f"/vehicles/{vehicle_id}"), timeout=self.timeout)

    def send_telemetry(self, vehicle_id: int, reading: dict) -> requests.Response:
        return self.session.post(
            self._url(f"/vehicles/{vehicle_id}/telemetry"), json=reading, timeout=self.timeout
        )

    def get_telemetry(self, vehicle_id: int, limit: int = 50) -> requests.Response:
        return self.session.get(
            self._url(f"/vehicles/{vehicle_id}/telemetry"), params={"limit": limit}, timeout=self.timeout
        )

    def get_stations(self, kind: str | None = None) -> requests.Response:
        params = {"kind": kind} if kind else None
        return self.session.get(self._url("/stations"), params=params, timeout=self.timeout)

    def get_route(self, start: tuple[float, float], goal: tuple[float, float], **params) -> requests.Response:
        query = {"fromLat": start[0], "fromLon": start[1], "toLat": goal[0], "toLon": goal[1], **params}
        return self.session.get(self._url("/routes"), params=query, timeout=self.timeout)

    def get_nearest_station(self, vehicle_id: int, **params) -> requests.Response:
        return self.session.get(
            self._url(f"/vehicles/{vehicle_id}/nearest-station"), params=params, timeout=self.timeout
        )

    def get_alerts(self, vehicle_id: int | None = None) -> requests.Response:
        path = f"/vehicles/{vehicle_id}/alerts" if vehicle_id is not None else "/alerts"
        return self.session.get(self._url(path), timeout=self.timeout)


@dataclass
class SimulatedVehicle:
    """A vehicle driving around Ho Chi Minh City with a slowly draining battery."""

    vehicle_id: int
    rng: random.Random
    latitude: float = 10.7769
    longitude: float = 106.7009
    battery: float = 100.0
    clock: datetime = field(default_factory=lambda: datetime.now(timezone.utc) - timedelta(hours=1))

    def next_reading(self, overspeed: bool = False) -> dict:
        self.latitude += self.rng.uniform(-0.001, 0.001)
        self.longitude += self.rng.uniform(-0.001, 0.001)
        self.battery = max(0.0, self.battery - self.rng.uniform(0.5, 2.0))
        self.clock += timedelta(seconds=10)
        speed = (
            self.rng.uniform(SPEED_LIMIT_KPH + 5, SPEED_LIMIT_KPH + 60)
            if overspeed
            else self.rng.uniform(0, SPEED_LIMIT_KPH - 10)
        )
        return {
            "latitude": round(self.latitude, 6),
            "longitude": round(self.longitude, 6),
            "speedKph": round(speed, 1),
            "batteryPercent": round(self.battery, 1),
            "timestampUtc": self.clock.isoformat().replace("+00:00", "Z"),
        }


def expected_alerts(reading: dict) -> set[str]:
    """Alert types the API should raise for a reading (the test oracle)."""
    expected = set()
    if reading["speedKph"] > SPEED_LIMIT_KPH:
        expected.add("Overspeed")
    if reading["batteryPercent"] < LOW_BATTERY_PERCENT:
        expected.add("LowBattery")
    return expected


@dataclass
class RunSummary:
    vehicles: int = 0
    readings: int = 0
    alerts: int = 0
    mismatches: list[str] = field(default_factory=list)


def run_fleet(
    client: FleetClient, vehicles: int, readings: int, overspeed_prob: float, seed: int | None = None
) -> RunSummary:
    """Registers vehicles, streams readings, and checks every response against the oracle."""
    rng = random.Random(seed)
    summary = RunSummary()

    for i in range(vehicles):
        response = client.create_vehicle(random_vin(rng), f"Sim vehicle {i + 1}")
        response.raise_for_status()
        sim = SimulatedVehicle(response.json()["id"], rng)
        summary.vehicles += 1

        for _ in range(readings):
            reading = sim.next_reading(overspeed=rng.random() < overspeed_prob)
            result = client.send_telemetry(sim.vehicle_id, reading)
            result.raise_for_status()
            summary.readings += 1

            actual = {a["type"] for a in result.json()["alerts"]}
            summary.alerts += len(actual)
            if actual != expected_alerts(reading):
                summary.mismatches.append(
                    f"vehicle {sim.vehicle_id}: {reading} -> got {sorted(actual)}, "
                    f"expected {sorted(expected_alerts(reading))}"
                )

    return summary


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--base-url", default="http://localhost:8080")
    parser.add_argument("--vehicles", type=int, default=5)
    parser.add_argument("--readings", type=int, default=20)
    parser.add_argument("--overspeed-prob", type=float, default=0.1)
    parser.add_argument("--seed", type=int, default=None)
    args = parser.parse_args()

    summary = run_fleet(FleetClient(args.base_url), args.vehicles, args.readings, args.overspeed_prob, args.seed)
    print(
        f"vehicles={summary.vehicles} readings={summary.readings} "
        f"alerts={summary.alerts} mismatches={len(summary.mismatches)}"
    )
    for line in summary.mismatches:
        print("  MISMATCH", line)
    return 1 if summary.mismatches else 0


if __name__ == "__main__":
    raise SystemExit(main())
