import os
import time

import pytest
import requests

from simulator.fleet_simulator import FleetClient, random_vin

BASE_URL = os.environ.get("FLEET_API_URL", "http://localhost:8080")
STARTUP_TIMEOUT_S = float(os.environ.get("FLEET_API_STARTUP_TIMEOUT", "60"))


@pytest.fixture(scope="session")
def client() -> FleetClient:
    """A client for the running API; waits for /health so tests can start right after `docker compose up`."""
    client = FleetClient(BASE_URL)
    deadline = time.monotonic() + STARTUP_TIMEOUT_S
    while True:
        try:
            if client.health().status_code == 200:
                return client
        except requests.ConnectionError:
            pass
        if time.monotonic() > deadline:
            pytest.fail(f"Fleet API at {BASE_URL} did not become healthy within {STARTUP_TIMEOUT_S}s")
        time.sleep(1)


@pytest.fixture
def vehicle(client: FleetClient):
    """A freshly registered vehicle, deleted again after the test."""
    response = client.create_vehicle(random_vin(), "E2E vehicle")
    assert response.status_code == 201, response.text
    body = response.json()
    yield body
    client.delete_vehicle(body["id"])
