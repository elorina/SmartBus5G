"""Gjeneron backend/SmartBus.Api/Data/route-waypoints.json nga OSRM (rrugët e OpenStreetMap)
për çdo çift stacionesh të njëpasnjëshme.

Ekzekutim:  python tools/generate_route_waypoints.py
Dërgohen vetëm koordinatat e stacioneve te serveri publik demo i OSRM (router.project-osrm.org).
Pas ekzekutimit rindërto backend-in, sepse skedari ngulitet në projekt.
"""
import json
import math
import pathlib
import re
import time
import urllib.request

DATA = pathlib.Path(__file__).resolve().parent.parent / "backend" / "SmartBus.Api" / "Data"
SRC = DATA / "PrishtinaNetwork.cs"
OUT = DATA / "route-waypoints.json"
EPSILON_M = 4.0  # thjeshtimi i polilinjës (Douglas-Peucker)

text = SRC.read_text(encoding="utf-8")
stations = {m[0]: (float(m[1]), float(m[2])) for m in re.findall(r'new\("(S\d+)",\s*"[^"]*",\s*([\d.]+),\s*([\d.]+)\)', text)}
line_blocks = re.findall(r'new\("L\d+".*?\[(.*?)\]\)', text, re.S)

pairs = []
for blk in line_blocks:
    ids = re.findall(r'"(S\d+)"', blk)
    for a, b in zip(ids, ids[1:]):
        if (a, b) not in pairs and (b, a) not in pairs:
            pairs.append((a, b))
print(f"{len(stations)} stacione, {len(pairs)} çifte unike")


def meters(p, q):
    return math.hypot((p[0] - q[0]) * 111_320, (p[1] - q[1]) * 111_320 * math.cos(math.radians(p[0])))


def perpendicular(p, a, b):
    """Distanca (m) e pikës p nga segmenti a-b, në projeksion lokal."""
    k = math.cos(math.radians(a[0]))
    ax, ay, bx, by, px, py = a[1] * k, a[0], b[1] * k, b[0], p[1] * k, p[0]
    dx, dy = bx - ax, by - ay
    len2 = dx * dx + dy * dy
    t = 0 if len2 == 0 else max(0, min(1, ((px - ax) * dx + (py - ay) * dy) / len2))
    return meters(p, (ay + t * dy, (ax + t * dx) / k))


def simplify(points, eps):
    if len(points) < 3:
        return points
    best, idx = 0.0, 0
    for i in range(1, len(points) - 1):
        d = perpendicular(points[i], points[0], points[-1])
        if d > best:
            best, idx = d, i
    if best > eps:
        return simplify(points[: idx + 1], eps)[:-1] + simplify(points[idx:], eps)
    return [points[0], points[-1]]


result = {}
for a, b in pairs:
    (lat_a, lng_a), (lat_b, lng_b) = stations[a], stations[b]
    url = (f"https://router.project-osrm.org/route/v1/driving/{lng_a},{lat_a};{lng_b},{lat_b}"
           "?overview=full&geometries=geojson&steps=false")
    data = None
    for _ in range(3):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": "SmartBus5G-route-import"})
            with urllib.request.urlopen(req, timeout=30) as r:
                data = json.load(r)
            break
        except Exception as e:  # rrjeti i paqëndrueshëm: riprovo
            print("  riprovë", a, b, e)
            time.sleep(3)
    if not data or data.get("code") != "Ok":
        print("DËSHTOI", a, b)
        continue
    pts = [(c[1], c[0]) for c in data["routes"][0]["geometry"]["coordinates"]]
    inner = [[round(p[0], 5), round(p[1], 5)] for p in simplify(pts, EPSILON_M)[1:-1]]
    result[f"{a}>{b}"] = inner
    print(a, b, f"{len(pts)} -> {len(inner)} pika, {data['routes'][0]['distance']:.0f} m")
    time.sleep(0.4)  # mos e ngarko serverin publik

OUT.write_text(json.dumps(result, separators=(",", ":")), encoding="utf-8")
print("U shkrua", OUT, len(result), "çifte")
