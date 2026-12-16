"""End-to-end tests against a running API (local `docker compose up`, or the CI job)."""

from simulator.fleet_simulator import SPEED_LIMIT_KPH, FleetClient, run_fleet


def reading(speed: float = 60, battery: float = 80) -> dict:
    return {"latitude": 10.7769, "longitude": 106.7009, "speedKph": speed, "batteryPercent": battery}


def test_health(client: FleetClient):
    response = client.health()

    assert response.status_code == 200
    assert response.json() == {"status": "ok"}


def test_registered_vehicle_can_be_fetched(client: FleetClient, vehicle: dict):
    response = client.get_vehicle(vehicle["id"])

    assert response.status_code == 200
    assert response.json() == vehicle


def test_normal_reading_raises_no_alert(client: FleetClient, vehicle: dict):
    response = client.send_telemetry(vehicle["id"], reading(speed=50, battery=90))

    assert response.status_code == 201
    assert response.json()["alerts"] == []
    assert client.get_alerts(vehicle["id"]).json() == []


def test_overspeed_reading_raises_alert(client: FleetClient, vehicle: dict):
    response = client.send_telemetry(vehicle["id"], reading(speed=SPEED_LIMIT_KPH + 30))

    assert response.status_code == 201
    stored = client.get_alerts(vehicle["id"]).json()
    assert [a["type"] for a in stored] == ["Overspeed"]
    assert stored[0]["telemetryReadingId"] == response.json()["reading"]["id"]


def test_invalid_reading_is_rejected(client: FleetClient, vehicle: dict):
    response = client.send_telemetry(vehicle["id"], reading(battery=150))

    assert response.status_code == 400
    assert "batteryPercent" in response.json()["errors"]
    assert client.get_telemetry(vehicle["id"]).json() == []


def test_duplicate_vin_is_rejected(client: FleetClient, vehicle: dict):
    response = client.create_vehicle(vehicle["vin"].lower(), "Duplicate")

    assert response.status_code == 409


def test_deleted_vehicle_is_gone(client: FleetClient, vehicle: dict):
    assert client.delete_vehicle(vehicle["id"]).status_code == 204
    assert client.get_vehicle(vehicle["id"]).status_code == 404


def test_simulated_fleet_alerts_match_oracle(client: FleetClient):
    """Streams a seeded fleet through the API and checks every alert decision."""
    summary = run_fleet(client, vehicles=3, readings=60, overspeed_prob=0.2, seed=42)

    assert summary.readings == 180
    assert summary.alerts > 0
    assert summary.mismatches == []
