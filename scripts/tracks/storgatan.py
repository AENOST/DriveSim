#!/usr/bin/env python3
"""Generates packages/sim-contracts/tracks/track.town.storgatan.001.json - the two-way town (ADR-0014).

Run from the repo root:  python3 scripts/tracks/storgatan.py
then copy the result to apps/unity/Assets/StreamingAssets/tracks/ (npm test checks the copies match).

The town is a grid of two-way streets, 9 m wide with 4.5 m lanes either side of a dashed centre line:

                Västergatan                                                Östergatan
    Nygatan  (y=160)   J9 ------ J4 ------ J5 ------ J6 ------ J11
                        |         |         |         |          |
    Lindvägen (y=80)   L1 ====== L2      Skolgatan     |          |       (30, speed bumps)
                        |         |         |  30     |          |
    Storgatan (y=0)  -- R1 ------ J1 ------ J2 ------ J3 ------ R2 --   (R1, R2: roundabouts)
                        |         |                   |          |
    Björkvägen (y=-70)  |         |                  B1 ====== B2       (30, speed bumps)
                        |         |                   |          |
    Södergatan (y=-140) J10 ----- J7 ---------------- J8 ------ J12

J1 has traffic lights; R1 and R2 are roundabouts (give way to traffic in the ring); everywhere else the side
street gives way (B1). 40 km/h in town, signed; 30 on Skolgatan, Lindvägen and Björkvägen, which have bumps.
A bus runs along Storgatan and stops at its stops; other cars drive routes through the grid and its roundabouts.

Every rule here names a sourced fact in packages/rule-catalog. Nothing is invented: where the catalogue has no
fact (nothing about reversing, say) there is no rule.
"""
import json, math, os, sys

O = 2.25                      # lane centre from the street's centre line (4.5 m lanes: room to turn in)
W = 9.0                       # carriageway width
YS0, YN = 0.0, 160.0          # Storgatan, Nygatan
XK, XS2, XP = -100.0, 60.0, 170.0   # Kyrkogatan, Skolgatan, Parkvägen
YSO = -140.0                  # Södergatan
XV, XO = -260.0, 330.0        # Västergatan, Östergatan
YL, YB = 80.0, -70.0          # Lindvägen, Björkvägen
RING_R, RING_W = 12.0, 7.0    # roundabouts: ring lane radius, ring carriageway width
RING_OUT = RING_R + RING_W / 2
ST = (-400.0, 460.0); NY = (-330.0, 390.0); SO = (-330.0, 390.0); NS_EXT = (-280.0, 300.0); SK = (0.0, 160.0)
KY = PK = NS_EXT

E, N, Wd, S = (1, 0), (0, 1), (-1, 0), (0, -1)
ANG = {E: 0, N: 90, Wd: 180, S: 270}
def add(a, b, k=1.0): return (a[0] + b[0] * k, a[1] + b[1] * k)
def right(d): return (d[1], -d[0])
def left(d): return (-d[1], d[0])
def neg(d): return (-d[0], -d[1])
def r3(p): return [round(p[0], 3), round(p[1], 3)]

# ---- streets: (id, axis point, direction of the "positive" lane, extent, speed)
STREETS = {
    "storgatan": dict(horizontal=True, at=YS0, ext=ST, kmh=40),
    "nygatan": dict(horizontal=True, at=YN, ext=NY, kmh=40),
    "kyrkogatan": dict(horizontal=False, at=XK, ext=KY, kmh=40),
    "skolgatan": dict(horizontal=False, at=XS2, ext=SK, kmh=30),
    "parkvagen": dict(horizontal=False, at=XP, ext=PK, kmh=40),
    "sodergatan": dict(horizontal=True, at=YSO, ext=SO, kmh=40),
    "vastergatan": dict(horizontal=False, at=XV, ext=NS_EXT, kmh=40),
    "ostergatan": dict(horizontal=False, at=XO, ext=NS_EXT, kmh=40),
    "lindvagen": dict(horizontal=True, at=YL, ext=(XV, XK), kmh=30),
    "bjorkvagen": dict(horizontal=True, at=YB, ext=(XP, XO), kmh=30),
}
JUNCTIONS = {   # id: (centre, streets, arms present, kind, which arms give way)
    "j1": ((XK, YS0), ("storgatan", "kyrkogatan"), {E, N, Wd, S}, "signal", set()),
    "j2": ((XS2, YS0), ("storgatan", "skolgatan"), {E, N, Wd}, "priority", {N}),
    "j3": ((XP, YS0), ("storgatan", "parkvagen"), {E, N, Wd, S}, "priority", {N, S}),
    "j4": ((XK, YN), ("nygatan", "kyrkogatan"), {E, N, Wd, S}, "priority", {E, Wd}),
    "j5": ((XS2, YN), ("nygatan", "skolgatan"), {E, Wd, S}, "priority", {S}),
    "j6": ((XP, YN), ("nygatan", "parkvagen"), {E, N, Wd, S}, "priority", {E, Wd}),
    "j7": ((XK, YSO), ("sodergatan", "kyrkogatan"), {E, N, Wd, S}, "priority", {E, Wd}),
    "j8": ((XP, YSO), ("sodergatan", "parkvagen"), {E, N, Wd, S}, "priority", {E, Wd}),
    "j9": ((XV, YN), ("nygatan", "vastergatan"), {E, N, Wd, S}, "priority", {N, S}),
    "j10": ((XV, YSO), ("sodergatan", "vastergatan"), {E, N, Wd, S}, "priority", {N, S}),
    "j11": ((XO, YN), ("nygatan", "ostergatan"), {E, N, Wd, S}, "priority", {N, S}),
    "j12": ((XO, YSO), ("sodergatan", "ostergatan"), {E, N, Wd, S}, "priority", {N, S}),
    "l1": ((XV, YL), ("lindvagen", "vastergatan"), {E, N, S}, "priority", {E}),
    "l2": ((XK, YL), ("lindvagen", "kyrkogatan"), {Wd, N, S}, "priority", {Wd}),
    "b1": ((XP, YB), ("bjorkvagen", "parkvagen"), {E, N, S}, "priority", {E}),
    "b2": ((XO, YB), ("bjorkvagen", "ostergatan"), {Wd, N, S}, "priority", {Wd}),
    "r1": ((XV, YS0), ("storgatan", "vastergatan"), {E, N, Wd, S}, "roundabout", set()),
    "r2": ((XO, YS0), ("storgatan", "ostergatan"), {E, N, Wd, S}, "roundabout", set()),
}
# A "give way" arm is named by where the approach comes FROM (the arm), so an approach from arm N travels S.

def lane_id(street, d): return street + "_" + {E: "e", N: "n", Wd: "w", S: "s"}[d]
def street_dirs(st): return (E, Wd) if STREETS[st]["horizontal"] else (N, S)
def lane_pts(st, d):
    s = STREETS[st]; a, b = s["ext"]
    if s["horizontal"]:
        y = s["at"] + right(d)[1] * O
        return [(a, y), (b, y)] if d == E else [(b, y), (a, y)]
    x = s["at"] + right(d)[0] * O
    return [(x, a), (x, b)] if d == N else [(x, b), (x, a)]

lanes, lane_of = [], {}
for st in STREETS:
    for d in street_dirs(st):
        lid = lane_id(st, d); lane_of[(st, d)] = lid
        lanes.append({"id": lid, "speed_limit_kmh": STREETS[st]["kmh"], "points": [r3(p) for p in lane_pts(st, d)]})
carriageways = []
for st, s in STREETS.items():
    a, b = s["ext"]
    # A street stops at a roundabout's ring and starts again after it.
    cuts = sorted((j[0][0] if s["horizontal"] else j[0][1]) for j in JUNCTIONS.values() if j[3] == "roundabout" and st in j[1])
    pieces, lo = [], a
    for cpos in cuts: pieces.append((lo, cpos - RING_OUT + 0.5)); lo = cpos + RING_OUT - 0.5
    pieces.append((lo, b))
    for k, (u, v) in enumerate(pieces):
        if v - u < 1: continue
        pts = [[u, s["at"]], [v, s["at"]]] if s["horizontal"] else [[s["at"], u], [s["at"], v]]
        carriageways.append({"id": st if len(pieces) == 1 else "%s_%d" % (st, k + 1), "points": pts, "width": W, "centre_line": "dashed"})
for jid, j in JUNCTIONS.items():
    if j[3] == "roundabout":
        carriageways.append({"id": jid + "_ring", "ring": {"center": r3(j[0]), "radius": RING_R}, "width": RING_W, "centre_line": "none"})
        lanes.append({"id": jid + "_ring", "speed_limit_kmh": 30, "ring": {"center": r3(j[0]), "radius": RING_R, "ccw": True}})

def rect(i, p, q):
    return {"id": i, "shape": "rect", "min": [round(min(p[0], q[0]), 3), round(min(p[1], q[1]), 3)],
            "max": [round(max(p[0], q[0]), 3), round(max(p[1], q[1]), 3)]}
def local_rect(i, c, d, along, lateral):
    """A rectangle in a junction's frame: along the travel direction d, lateral positive to its left."""
    l = left(d)
    p = add(add(c, d, along[0]), l, lateral[0]); q = add(add(c, d, along[1]), l, lateral[1])
    return rect(i, p, q)

zones, rules, conflict_points, signs = [], [], [], []
def cp(i, p): conflict_points.append({"id": i, "pos": r3(p)}); return i

# ---- roads (directed segments between junctions and street ends) and the junction moves between them
def nodes_on(st, d):
    """Junctions on a street in travel order, with the street's two ends."""
    s = STREETS[st]; a, b = s["ext"]
    js = [(jid, j) for jid, j in JUNCTIONS.items() if st in j[1]]
    key = (lambda jj: jj[1][0][0]) if s["horizontal"] else (lambda jj: jj[1][0][1])
    js.sort(key=key, reverse=d in (Wd, S))
    start = a if d in (E, N) else b; end = b if d in (E, N) else a
    pt = (lambda v: (v, s["at"])) if s["horizontal"] else (lambda v: (s["at"], v))
    out = [(jid, j[0]) for jid, j in js]
    # A street that ends at a junction (Lindvägen, Björkvägen) has no dead end there.
    if not out or math.dist(out[0][1], pt(start)) > 1: out = [("end", pt(start))] + out
    if math.dist(out[-1][1], pt(end)) > 1: out = out + [("end", pt(end))]
    return out

roads, road_from_into = [], {}    # (junction, travel dir) -> road leaving it / arriving at it
finish_ok = []
for st in STREETS:
    for d in street_dirs(st):
        ns = nodes_on(st, d)
        for k in range(len(ns) - 1):
            (na, pa), (nb, pb) = ns[k], ns[k + 1]
            rid = "%s_%s%d" % (st, {E: "e", N: "n", Wd: "w", S: "s"}[d], k)
            length = math.hypot(pb[0] - pa[0], pb[1] - pa[1])
            road = {"id": rid, "lane": lane_of[(st, d)]}
            # Somewhere to stop on every road long enough for it, so a lesson can end after any decision:
            # on a dead end near its end, otherwise a stretch after the first 30 m.
            if length >= 70 and not (st == "storgatan" and d == E and k == 0):
                a0, a1 = (length - 45, length - 15) if nb == "end" else (30, 60)
                zid = "fin_" + rid
                zones.append(local_rect(zid, pa, d, (a0, a1), (-W / 2, 0)))
                road["finish_zone"] = zid
            roads.append(road)
            if na != "end": road_from_into[(na, d, "out")] = rid
            if nb != "end": road_from_into[(nb, d, "in")] = rid

junctions = []
for jid, (c, sts, arms, kind, giveway) in JUNCTIONS.items():
    rbt = kind == "roundabout"
    if rbt: zones.append({"id": jid + "_at", "shape": "circle", "center": r3(c), "radius": RING_OUT + 2})
    else: zones.append(rect(jid + "_at", add(c, (-6, -6)), add(c, (6, 6))))
    exits = {}
    for d in arms:   # an exit leaves the junction towards arm d
        zid = "%s_to_%s" % (jid, {E: "e", N: "n", Wd: "w", S: "s"}[d])
        a0 = RING_OUT + 6 if rbt else 11
        zones.append(local_rect(zid, c, d, (a0, a0 + 10), (-W / 2, 0)))
        exits[d] = zid
    moves = []
    for arm in arms:
        d_in = neg(arm)                       # coming from arm, travelling away from it
        rin = road_from_into.get((jid, d_in, "in"))
        if rin is None: continue
        for d_out in arms:
            if d_out == arm: continue         # no U-turns
            mv = {"from": rin, "to": road_from_into[(jid, d_out, "out")], "zone": exits[d_out]}
            if rbt:
                # Exits counted counter-clockwise from the entry: the first is the one to the right.
                order = sorted((a2 for a2 in arms if a2 != arm), key=lambda a2: (ANG[a2] - ANG[arm]) % 360)
                mv["turn"] = "exit"; mv["exit"] = order.index(d_out) + 1
            else:
                cross = d_in[0] * d_out[1] - d_in[1] * d_out[0]
                mv["turn"] = "left" if cross > 0 else "right" if cross < 0 else "straight"
            moves.append(mv)
    junctions.append({"id": jid, "kind": "roundabout" if rbt else "junction", "at_zone": jid + "_at", "moves": moves})

network = {"start_road": "storgatan_e0", "roads": roads, "junctions": junctions}

# ---- rules
C31 = "rf.trafikregler.vagmarken.c31-hastighetsbegransning"
for st, s in STREETS.items():
    a, b = s["ext"]
    h = W / 2
    if s["kmh"] == 30: p, q = ((s["at"] - h, a + 8), (s["at"] + h, b - 8)) if not s["horizontal"] else ((a + 8, s["at"] - h), (b - 8, s["at"] + h))   # clear of both junctions
    elif s["horizontal"]: p, q = (a - 5, s["at"] - h), (b + 5, s["at"] + h)
    else: p, q = (s["at"] - h, a - 5), (s["at"] + h, b + 5)
    zones.append(rect("speed_" + st, p, q))
    rules.append({"id": "speed_" + st, "type": "max_speed", "zone": "speed_" + st, "kmh": s["kmh"],
                  "tolerance_kmh": 3, "fact": C31, "severity": "major"})
rules.append({"id": "keep_right", "type": "keep_right", "fact": "rf.trafikregler.korfalt.hoger", "severity": "major"})

def sign_c31(i, at, d, rule):
    p = add(at, right(d), W / 2 + 1.3)
    signs.append({"id": i, "type": "c31", "pos": r3(p), "facing_deg": (ANG[d] + 180) % 360, "rule": rule, "fact": C31})
sign_c31("c31_start", (ST[0] + 22, YS0), E, "speed_storgatan")
# Each 30 street: a 30 sign just inside it at both ends, and a 40 sign on the street you turn out onto.
def on_street(st, p):
    s_ = STREETS[st]; a, b = s_["ext"]; v = p[0] if s_["horizontal"] else p[1]; w = p[1] if s_["horizontal"] else p[0]
    return a - 0.5 <= v <= b + 0.5 and abs(w - s_["at"]) < 1
for st30, s30 in STREETS.items():
    if s30["kmh"] != 30: continue
    for jid, (c, sts, arms, kind, giveway) in JUNCTIONS.items():
        if st30 not in sts: continue
        for d in street_dirs(st30):
            if on_street(st30, add(c, d, 20)): sign_c31("c31_%s_%s" % (jid, st30), add(c, d, 12), d, "speed_" + st30)
        other = [x for x in sts if x != st30][0]
        for d in street_dirs(other):
            if d in arms: sign_c31("c31_%s_%s_%d" % (jid, other, ANG[d]), add(c, d, 12), d, "speed_" + other)

# Traffic lights at J1, one cycle: east-west and north-south never green together, all-red between.
EW = {"red_s": 17, "red_yellow_s": 1.5, "green_s": 12, "yellow_s": 3, "offset_s": 0}
NS = {"red_s": 18.5, "red_yellow_s": 1.5, "green_s": 10.5, "yellow_s": 3, "offset_s": 18}
signals = []
c1 = JUNCTIONS["j1"][0]
for d, ph in ((E, EW), (Wd, EW), (N, NS), (S, NS)):
    sid = "sig_j1_" + {E: "e", N: "n", Wd: "w", S: "s"}[d]
    line_c = add(c1, d, -7)
    signals.append({"id": sid, "pos": r3(add(add(c1, d, -7.5), right(d), W / 2 + 1.1)), "facing_deg": (ANG[d] + 180) % 360,
                    "stop_line": [r3(add(line_c, right(d), W / 2)), r3(line_c)], "phases": ph})
    zid = sid + "_zone"
    zones.append(local_rect(zid, c1, d, (-7, 0), (-W / 2, 0.5)))
    rules.append({"id": "signal_j1_" + str(ANG[d]), "type": "must_stop_at_signal", "zone": zid, "signal": sid,
                  "heading_deg": ANG[d], "heading_tol_deg": 45,
                  "fact": "rf.trafikregler.trafiksignal.rott-gult", "severity": "critical", "yellow_severity": "major"})

for jid, (c, sts, arms, kind, giveway) in JUNCTIONS.items():
    for arm in arms:
        d = neg(arm)                                   # travelling into the junction from that arm
        if (jid, d, "in") not in road_from_into: continue
        my_street = [st for st in sts if (STREETS[st]["horizontal"] == (d in (E, Wd)))][0]
        other = [st for st in sts if st != my_street][0]
        tag = "%s_%d" % (jid, ANG[d])
        if kind == "roundabout":
            # Entering a roundabout: give way to everyone already in the ring (TrF 3 kap. 22 §).
            entry = add(add(c, arm, math.sqrt(RING_R ** 2 - O ** 2)), right(d), O)
            zid = "entry_" + tag
            zones.append(local_rect(zid, c, d, (-(RING_OUT + 4), -(RING_OUT - 1)), (-W / 2, 0)))
            rules.append({"id": "yield_ring_" + tag, "type": "must_yield", "zone": zid,
                          "conflict_point": cp("cp_ring_" + tag, entry), "to_lane": jid + "_ring", "min_gap_s": 3.0,
                          "heading_deg": ANG[d], "heading_tol_deg": 45,
                          "fact": "rf.trafikregler.cirkulationsplats.vajningsplikt", "severity": "critical"})
            continue
        if arm in giveway:
            # B1: give way to traffic on the crossing street, both ways (TrF 3 kap. 18 §, sign B1).
            line_c = add(c, d, -W / 2 - 0.7)
            signs.append({"id": "b1_" + tag, "type": "b1", "pos": r3(add(add(c, d, -W / 2 - 2), right(d), W / 2 + 1.3)),
                          "facing_deg": (ANG[d] + 180) % 360,
                          "line": [r3(add(line_c, right(d), W / 2)), r3(line_c)],
                          "fact": "rf.trafikregler.vagmarken.b1-vajningsplikt"})
            zid = "giveway_" + tag
            zones.append(local_rect(zid, c, d, (-W / 2 - 3, -2), (-W / 2, 0)))
            mine_x = add(c, right(d), O)               # my lane's line through the junction
            for od in street_dirs(other):
                ol = lane_of[(other, od)]
                orr = right(od)
                # where my lane crosses that lane
                if d in (N, S): pt = (mine_x[0], c[1] + orr[1] * O)
                else: pt = (c[0] + orr[0] * O, mine_x[1])
                rules.append({"id": "yield_%s_%s" % (tag, ol), "type": "must_yield", "zone": zid,
                              "conflict_point": cp("cp_%s_%s" % (tag, ol), pt), "to_lane": ol, "min_gap_s": 3.0,
                              "heading_deg": ANG[d], "heading_tol_deg": 45,
                              "fact": "rf.trafikregler.vagmarken.b1-vajningsplikt", "severity": "critical"})
        else:
            # Turning left across traffic coming the other way (TrF 3 kap. 24 §): only where there is any.
            if d not in arms: continue                 # no road ahead, nobody coming the other way
            onc = lane_of[(my_street, neg(d))]
            zid = "leftturn_" + tag
            zones.append(local_rect(zid, c, d, (-W / 2, W / 2), (-1.0, W / 2)))
            rules.append({"id": "yield_left_" + tag, "type": "must_yield", "zone": zid,
                          "conflict_point": cp("cp_left_" + tag, add(c, left(d), O)), "to_lane": onc, "min_gap_s": 3.0,
                          "heading_deg": (ANG[d] + 60) % 360, "heading_tol_deg": 40,
                          "fact": "rf.trafikregler.svangning.forvissa", "severity": "critical"})

# Zebra crossings, and people using them and the pavements.
crossings, pedestrians = [], []
def zebra(i, c, horizontal_street, people):
    h = W / 2
    if horizontal_street: a, b = (c[0], c[1] - h), (c[0], c[1] + h); road = rect(i, (c[0] - 2, c[1] - h), (c[0] + 2, c[1] + h)); walk = rect(i + "_walk", (c[0] - 2, c[1] - h - 2), (c[0] + 2, c[1] + h + 2))
    else: a, b = (c[0] - h, c[1]), (c[0] + h, c[1]); road = rect(i, (c[0] - h, c[1] - 2), (c[0] + h, c[1] + 2)); walk = rect(i + "_walk", (c[0] - h - 2, c[1] - 2), (c[0] + h + 2, c[1] + 2))
    crossings.append({"id": i, "a": r3(a), "b": r3(b), "width": 4})
    zones.extend([road, walk])
    rules.append({"id": "yield_ped_" + i, "type": "must_yield_pedestrian", "zone": i, "walk_zone": i + "_walk",
                  "fact": "rf.trafikregler.overgangsstalle.obevakat", "severity": "critical"})
    for k, (off, kmh, t0, period, flip) in enumerate(people):
        if horizontal_street: p, q = (c[0] + off, c[1] - W / 2 - 2.5), (c[0] + off, c[1] + W / 2 + 2.5)
        else: p, q = (c[0] - W / 2 - 2.5, c[1] + off), (c[0] + W / 2 + 2.5, c[1] + off)
        if flip: p, q = q, p
        pedestrians.append({"id": "%s_p%d" % (i, k + 1), "path": [r3(p), r3(q)], "speed_kmh": kmh, "spawn_t": t0, "period_s": period})
zebra("xw_storgatan", (-20, YS0), True, [(-0.5, 4.5, 5, 34, False), (0.5, 5, 6, 34, True), (0, 4, 22, 68, False)])
zebra("xw_storgatan_e", (260, YS0), True, [(0, 4.5, 12, 45, True)])
zebra("xw_skola", (XS2, 45), False, [(-0.5, 4, 3, 28, False), (0.5, 3.5, 4, 28, False)])
zebra("xw_skola_n", (XS2, 115), False, [(0, 4, 15, 40, True)])
zebra("xw_nygatan", (-30, YN), True, [(0, 4.5, 8, 38, False), (0.5, 4, 26, 76, True)])
zebra("xw_sodergatan", (40, YSO), True, [(0, 4.5, 10, 42, True)])
zebra("xw_vastergatan", (XV, 100), False, [(0, 4.5, 7, 40, False)])
zebra("xw_ostergatan", (XO, -100), False, [(0, 4.5, 11, 44, True)])
zebra("xw_lindvagen", (-180, YL), True, [(0, 3.5, 5, 30, False), (0.6, 4, 19, 60, True)])
zebra("xw_bjorkvagen", (250, YB), True, [(0, 4, 9, 36, True)])
# People on the pavements, coming and going, and waiting at the bus stops.
for i, (p, q), kmh, t0, per in (
        ("walk_st_e", ((210, W / 2 + 3), (300, W / 2 + 3)), 4.5, 4, 85), ("walk_st_w", ((-240, -(W / 2 + 3)), (-130, -(W / 2 + 3))), 4, 12, 110),
        ("walk_so", ((-60, YSO + W / 2 + 3), (40, YSO + W / 2 + 3)), 4.5, 3, 90), ("walk_li", ((-240, YL - W / 2 - 3), (-120, YL - W / 2 - 3)), 4, 6, 120),
        ("walk_bj", ((190, YB + W / 2 + 3), (310, YB + W / 2 + 3)), 4, 10, 120), ("walk_va", ((XV + W / 2 + 3, 30), (XV + W / 2 + 3, 140)), 4.5, 8, 100),
        ("walk_os", ((XO - W / 2 - 3, -130), (XO - W / 2 - 3, -20)), 4.5, 2, 100), ("walk_ny_e", ((200, YN - W / 2 - 3), (310, YN - W / 2 - 3)), 4, 14, 110),
        ("walk_sk", ((XS2 + W / 2 + 3, 20), (XS2 + W / 2 + 3, 140)), 3.5, 1, 140),
        ("bus_wait_1", ((198, W / 2 + 3.2), (199.5, W / 2 + 3.2)), 1, 0, 300), ("bus_wait_2", ((-57, W / 2 + 3.2), (-55.5, W / 2 + 3.2)), 1, 0, 300)):
    pedestrians.append({"id": i, "path": [r3(p), r3(q)], "speed_kmh": kmh, "spawn_t": t0, "period_s": per})
# Speed bumps on the 30 streets (no rule: the catalogue has no fact; they slow careful drivers and shake the car).
bumps = []
for bid, at, hd in (("bump_li_1", (-215, YL), 0), ("bump_li_2", (-140, YL), 0), ("bump_bj_1", (215, YB), 0), ("bump_bj_2", (290, YB), 0),
                    ("bump_sk_1", (XS2, 80), 90)):
    bumps.append({"id": bid, "at": r3(at), "heading_deg": hd, "width": W})
for i, path, kmh, t0, per in (("walk_st_n", [(-60, W / 2 + 3), (20, W / 2 + 3)], 4.5, 0, 70), ("walk_st_s", [(120, -(W / 2 + 3)), (0, -(W / 2 + 3))], 4, 2, 115),
                              ("walk_p", [(XP + W / 2 + 3, 20), (XP + W / 2 + 3, 140)], 4.5, 1, 110), ("walk_ny", [(-200, YN + W / 2 + 3), (-120, YN + W / 2 + 3)], 4, 5, 80),
                              ("walk_k", [(XK - W / 2 - 3, 30), (XK - W / 2 - 3, 130)], 4.5, 9, 90)):
    pedestrians.append({"id": i, "path": [r3(p) for p in path], "speed_kmh": kmh, "spawn_t": t0, "period_s": per})

# ---- other road users: careful drivers on routes through the grid, turning, blinking and giving way
def ring_arc(c, d_in, d_out):
    """Through a roundabout: from the approach lane into the ring, counter-clockwise round, out into the exit lane."""
    k = math.sqrt(RING_R ** 2 - O ** 2)
    p_in = add(add(c, neg(d_in), k), right(d_in), O); p_out = add(add(c, d_out, k), right(d_out), O)
    a1 = math.atan2(p_in[1] - c[1], p_in[0] - c[0]); a2 = math.atan2(p_out[1] - c[1], p_out[0] - c[0])
    while a2 <= a1 + 0.2: a2 += 2 * math.pi
    n = max(4, int((a2 - a1) / 0.2))
    pts = [add(add(c, neg(d_in), RING_OUT + 6), right(d_in), O)]
    pts += [(c[0] + RING_R * math.cos(a1 + (a2 - a1) * i / n), c[1] + RING_R * math.sin(a1 + (a2 - a1) * i / n)) for i in range(n + 1)]
    pts.append(add(add(c, d_out, RING_OUT + 6), right(d_out), O))
    return pts

def route_points(street_dirs_seq):
    """[(street, dir, junction where it leaves or None), ...] -> polyline: corner arcs (right 5.5 m, left 7 m) at
    turns, and round the ring at every roundabout on the way, whether it turns there or goes straight on."""
    pts = []
    first_st, first_d, _ = street_dirs_seq[0]
    pts.append(lane_pts(first_st, first_d)[0])
    turns, prev = [], None
    for k, (st, d, j) in enumerate(street_dirs_seq):
        order = [jid for jid, _ in nodes_on(st, d) if jid != "end"]
        lo = order.index(prev) + 1 if prev in order else 0
        hi = order.index(j) if j in order else len(order)
        for jj in order[lo:hi]:
            if JUNCTIONS[jj][3] == "roundabout": pts += ring_arc(JUNCTIONS[jj][0], d, d)
        prev = j
        if j is None: break
        nst, nd, _ = street_dirs_seq[k + 1]
        c = JUNCTIONS[j][0]
        if JUNCTIONS[j][3] == "roundabout":
            pts += ring_arc(c, d, nd); turns.append((j, d, nd, "ring")); continue
        a = lane_pts(st, d); b = lane_pts(nst, nd)
        if d == nd: continue
        # corner = intersection of the two lane lines
        if d in (E, Wd): corner = (b[0][0], a[0][1])
        else: corner = (a[0][0], b[0][1])
        cross = d[0] * nd[1] - d[1] * nd[0]
        r = 7.0 if cross > 0 else 5.5
        t1 = add(corner, d, -r); t2 = add(corner, nd, r)
        cen = add(t1, nd, r)
        a1 = math.atan2(t1[1] - cen[1], t1[0] - cen[0]); a2 = math.atan2(t2[1] - cen[1], t2[0] - cen[0])
        da = (a2 - a1 + math.pi) % (2 * math.pi) - math.pi
        pts += [(cen[0] + r * math.cos(a1 + da * i / 8), cen[1] + r * math.sin(a1 + da * i / 8)) for i in range(9)]
        turns.append((j, d, nd, "left" if cross > 0 else "right"))
    last_st, last_d, _ = street_dirs_seq[-1]
    pts.append(lane_pts(last_st, last_d)[1])
    return [r3(p) for p in pts], turns

def path_cross(pts, lane_line_pt, horizontal, near):
    """First point where the polyline crosses a horizontal (y=k) or vertical (x=k) line, nearest to `near`."""
    best = None
    for (ax, ay), (bx, by) in zip(pts, pts[1:]):
        if horizontal:
            k = lane_line_pt[1]
            if (ay - k) * (by - k) <= 0 and ay != by: t = (k - ay) / (by - ay); p = (ax + (bx - ax) * t, k)
            else: continue
        else:
            k = lane_line_pt[0]
            if (ax - k) * (bx - k) <= 0 and ax != bx: t = (k - ax) / (bx - ax); p = (k, ay + (by - ay) * t)
            else: continue
        if best is None or math.dist(p, near) < math.dist(best, near): best = p
    return best

def yields_for(seq, pts):
    """Where a car on this route must let others go first: at each give-way approach, both lanes of the crossing
    street (and the learner); at each left turn from a priority road or at the lights, the oncoming lane."""
    out = []
    def ring_entry(j, d):
        c = JUNCTIONS[j][0]
        p = add(add(c, neg(d), math.sqrt(RING_R ** 2 - O ** 2)), right(d), O)
        out.append({"to": "ego", "at": r3(p), "gap_s": 4}); out.append({"to": j + "_ring", "at": r3(p), "gap_s": 4})
    def giveway_at(j, st, d):
        c, sts, arms, kind, giveway = JUNCTIONS[j]
        if kind == "roundabout": ring_entry(j, d); return
        other = [s2 for s2 in sts if s2 != st][0]
        if neg(d) not in giveway: return
        for od in street_dirs(other):
            ol = lane_of[(other, od)]; lp = lane_pts(other, od)[0]
            p = path_cross(pts, lp, STREETS[other]["horizontal"], c)
            if p and math.dist(p, c) < 12: out.append({"to": "ego", "at": r3(p), "gap_s": 5}); out.append({"to": ol, "at": r3(p), "gap_s": 5})
    # Junctions a leg drives straight through: give way there too where its approach has a B1.
    prev = None
    for k, (st, d, j) in enumerate(seq):
        order = [jid for jid, _ in nodes_on(st, d) if jid != "end"]
        lo = order.index(prev) + 1 if prev in order else 0
        hi = order.index(j) if j in order else len(order)
        for jj in order[lo:hi]: giveway_at(jj, st, d)
        prev = j
    for k in range(len(seq) - 1):
        st, d, j = seq[k]
        nst, nd, _ = seq[k + 1]
        c, sts, arms, kind, giveway = JUNCTIONS[j]
        if kind == "roundabout": ring_entry(j, d); continue
        arm = neg(d)
        other = [s2 for s2 in sts if s2 != st][0]
        if arm in giveway:
            for od in street_dirs(other):
                ol = lane_of[(other, od)]; lp = lane_pts(other, od)[0]
                p = path_cross(pts, lp, STREETS[other]["horizontal"], c)
                if p: out.append({"to": "ego", "at": r3(p), "gap_s": 5}); out.append({"to": ol, "at": r3(p), "gap_s": 5})
        cross = d[0] * nd[1] - d[1] * nd[0]
        if cross > 0 and arm not in giveway and d in arms:
            ol = lane_of[(st, neg(d))]; lp = lane_pts(st, neg(d))[0]
            p = path_cross(pts, lp, STREETS[st]["horizontal"], c)
            if p: out.append({"to": "ego", "at": r3(p), "gap_s": 6}); out.append({"to": ol, "at": r3(p), "gap_s": 6})
    # one entry per (to, point)
    seen, uniq = set(), []
    for y in out:
        key = (y["to"], tuple(y["at"]))
        if key not in seen: seen.add(key); uniq.append(y)
    return uniq

ROUTES = {   # name: [(street, direction, junction it leaves at), ...]; the last leg runs to the street's end
    "lead":  [("storgatan", E, "j1"), ("kyrkogatan", S, None)],
    "st_wb": [("storgatan", Wd, None)],
    "st_j3": [("storgatan", Wd, "j3"), ("parkvagen", S, None)],
    "st_sk": [("storgatan", Wd, "j2"), ("skolgatan", N, "j5"), ("nygatan", E, None)],
    "st_eb": [("storgatan", E, "r2"), ("ostergatan", N, None)],
    "ky_n":  [("kyrkogatan", N, None)],
    "ky_s":  [("kyrkogatan", S, "j1"), ("storgatan", E, None)],
    "pk_n":  [("parkvagen", N, None)],
    "pk_s":  [("parkvagen", S, "j3"), ("storgatan", Wd, None)],
    "ny_e":  [("nygatan", E, "j6"), ("parkvagen", N, None)],
    "ny_w":  [("nygatan", Wd, "j5"), ("skolgatan", S, "j2"), ("storgatan", Wd, None)],
    "so_e":  [("sodergatan", E, "j8"), ("parkvagen", N, None)],
    "so_w":  [("sodergatan", Wd, None)],
    "ky_so": [("kyrkogatan", N, "j7"), ("sodergatan", E, None)],
    "va_n":  [("vastergatan", N, None)],
    "va_s":  [("vastergatan", S, "r1"), ("storgatan", E, None)],
    "os_s":  [("ostergatan", S, "r2"), ("storgatan", Wd, None)],
    "os_n":  [("ostergatan", N, None)],
    "li_w":  [("kyrkogatan", N, "l2"), ("lindvagen", Wd, "l1"), ("vastergatan", N, None)],
    "bj_e":  [("parkvagen", S, "b1"), ("bjorkvagen", E, "b2"), ("ostergatan", S, None)],
    "bus":   [("storgatan", Wd, None)],
}
SPAWNS = {
    "lead": [0], "st_wb": [0, 26, 61, 99, 140, 182, 226], "st_j3": [12, 80, 158], "st_sk": [40, 120, 205], "st_eb": [55, 150, 230],
    "ky_n": [4, 50, 104, 160, 214], "ky_s": [20, 75, 132, 190], "pk_n": [8, 66, 124, 186], "pk_s": [30, 92, 150, 210],
    "ny_e": [2, 58, 118, 176], "ny_w": [16, 72, 136, 198],
    "so_e": [6, 70, 140, 204], "so_w": [14, 84, 150], "ky_so": [24, 96, 170],
    "va_n": [3, 64, 128, 196], "va_s": [18, 90, 160], "os_s": [9, 77, 146, 215], "os_n": [33, 110, 188],
    "li_w": [28, 118], "bj_e": [44, 134], "bus": [5, 125, 245],
}
# The bus stops twice along Storgatan (westbound), out of the way of junctions and zebras.
BUS_STOPS = [(200.0, YS0 + O), (-55.0, YS0 + O)]
if len(sys.argv) > 2: SPAWNS.update(json.loads(sys.argv[2]))
npcs = []
for name, seq in ROUTES.items():
    pts, _ = route_points(seq)
    lid = "r_" + name
    lanes.append({"id": lid, "speed_limit_kmh": 40, "points": pts})
    ys = yields_for(seq, pts)
    for k, t0 in enumerate(SPAWNS[name]):
        n = {"id": "%s_%d" % (name, k + 1), "lane": lid, "s0": 30 if name == "lead" else 0, "speed_kmh": 38 if name != "lead" else 36,
             "spawn_t": t0, "drive": "careful"}
        if ys: n["yield"] = ys
        if name == "bus":
            n["length_m"] = 10; n["speed_kmh"] = 34
            n["stops"] = [{"at": r3(p), "wait_s": 12} for p in BUS_STOPS]
        npcs.append(n)

track = {
    "schema": "drivesim.track/1", "id": "track.town.storgatan.001", "version": 3, "family": "urban",
    "title": {"sv": "Storgatan – stadskärna med mötande trafik, trafikljus, väjningsplikt och skolgata",
              "en": "Storgatan – town centre with oncoming traffic, traffic lights, give way and a school street"},
    "learning_goals": ["rf.trafikregler.korfalt.hoger", "rf.trafikregler.mote.hoger", "rf.trafikregler.svangning.forvissa",
                       "rf.trafikregler.svangning.vanstersvang", "rf.trafikregler.trafiksignal.rott-gult",
                       "rf.trafikregler.vagmarken.b1-vajningsplikt", "rf.trafikregler.overgangsstalle.obevakat",
                       "rf.trafikregler.vagmarken.c31-hastighetsbegransning", "rf.trafikregler.cirkulationsplats.vajningsplikt",
                       "rf.trafikregler.cirkulationsplats.motsols"],
    "conditions": {"time": "day", "weather": "clear", "friction": 0.8},
    "map": {"lanes": lanes, "carriageways": carriageways, "zones": zones, "conflict_points": conflict_points,
            "network": network, "signs": signs, "crossings": crossings, "pedestrians": pedestrians, "signals": signals,
            "bumps": bumps},
    "ego": {"pos": [ST[0] + 5, -O], "heading_deg": 0, "speed_kmh": 0},
    "npcs": npcs,
    "end": {"zone": [r["finish_zone"] for r in roads if r["id"].startswith("storgatan_e") and "finish_zone" in r][-1], "timeout_s": 600},
    "rules": rules,
    "scoring": {"weights": {"rules": 0.5, "risk": 0.3, "smooth": 0.1, "eco": 0.1}},
    "pass": {"min_score": 75, "no_critical_faults": True},
}
out = sys.argv[1] if len(sys.argv) > 1 else "packages/sim-contracts/tracks/track.town.storgatan.001.json"
with open(out, "w") as f: f.write(json.dumps(track, ensure_ascii=False, indent=2) + "\n")
