"""End-to-end checks of routing on the real Ho Chi Minh City road map."""

import math

from simulator.fleet_simulator import FleetClient

BEN_THANH_MARKET = (10.7725, 106.6980)
NOTRE_DAME_CATHEDRAL = (10.7798, 106.6990)
HANOI = (21.0285, 105.8542)


def straight_line_m(a: tuple[float, float], b: tuple[float, float]) -> float:
    lat1, lon1, lat2, lon2 = map(math.radians, (*a, *b))
    h = math.sin((lat2 - lat1) / 2) ** 2 + math.cos(lat1) * math.cos(lat2) * math.sin((lon2 - lon1) / 2) ** 2
    return 2 * 6_371_008.8 * math.asin(math.sqrt(h))


def test_stations_come_from_openstreetmap(client: FleetClient):
    stations = client.get_stations().json()

    assert {s["kind"] for s in stations} == {"Charging", "Fuel"}
    assert all(s["id"].startswith(("node/", "way/", "relation/")) for s in stations)


def test_astar_and_dijkstra_agree_on_a_real_route(client: FleetClient):
    astar = client.get_route(BEN_THANH_MARKET, NOTRE_DAME_CATHEDRAL, algorithm="AStar").json()
    dijkstra = client.get_route(BEN_THANH_MARKET, NOTRE_DAME_CATHEDRAL, algorithm="Dijkstra").json()

    assert astar["durationS"] == dijkstra["durationS"]
    assert astar["nodesExpanded"] < dijkstra["nodesExpanded"]
    assert astar["distanceM"] >= straight_line_m(BEN_THANH_MARKET, NOTRE_DAME_CATHEDRAL)


def test_route_outside_the_map_is_rejected(client: FleetClient):
    assert client.get_route(HANOI, NOTRE_DAME_CATHEDRAL).status_code == 400


def test_low_battery_vehicle_is_sent_to_nearest_station(client: FleetClient, vehicle: dict):
    reading = {"latitude": BEN_THANH_MARKET[0], "longitude": BEN_THANH_MARKET[1], "speedKph": 30, "batteryPercent": 8}

    ingest = client.send_telemetry(vehicle["id"], reading).json()
    nearest = client.get_nearest_station(vehicle["id"]).json()

    assert [a["type"] for a in ingest["alerts"]] == ["LowBattery"]
    assert ingest["nearestStation"] == nearest
    path = nearest["route"]["path"]
    assert straight_line_m(tuple(path[-1]), (nearest["station"]["lat"], nearest["station"]["lon"])) < 300
