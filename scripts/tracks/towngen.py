"""Town generator shared by the town tracks (ADR-0014): a grid of two-way streets, 9 m wide with 4.5 m lanes
either side of a dashed centre line, with junctions that are signalled, priority (B1 on the minor arms) or
roundabouts, zebra crossings, speed bumps, a bus, and careful drivers on routes through the grid.

`build(cfg)` returns the track as a dict. The towns are configs: storgatan.py (the first grid, unchanged since it
was hand-tuned) and helastan.py (the whole town around it). Every rule names a sourced fact in
packages/rule-catalog; where the catalogue has no fact, there is no rule.
"""
import math, random

O = 2.25                      # lane centre from the street's centre line (4.5 m lanes: room to turn in)
W = 9.0                       # carriageway width
RING_R, RING_W = 12.0, 7.0    # roundabouts: ring lane radius, ring carriageway width
RING_OUT = RING_R + RING_W / 2

E, N, Wd, S = (1, 0), (0, 1), (-1, 0), (0, -1)
ANG = {E: 0, N: 90, Wd: 180, S: 270}
LETTER = {E: "e", N: "n", Wd: "w", S: "s"}
def add(a, b, k=1.0): return (a[0] + b[0] * k, a[1] + b[1] * k)
def right(d): return (d[1], -d[0])
def left(d): return (-d[1], d[0])
def neg(d): return (-d[0], -d[1])
def r3(p): return [round(p[0], 3), round(p[1], 3)]

C31 = "rf.trafikregler.vagmarken.c31-hastighetsbegransning"


def eased(raw, w1, w2, a, b, step=0.6):
    """The way a driver really takes a corner: the wheel is turned in and out gradually, so the bend tightens and opens
    again instead of starting at full lock (Kirill, 2026-12-23: "more natural while turning"). The sharp polyline raw is
    averaged over a window of w1 metres and then w2 along itself, between a and b metres along it; the bend then runs
    w1 + w2 metres, passes about 0.18 * w1 inside the sharp corner, and has no jump in curvature."""
    cum = [0.0]
    for p, q in zip(raw, raw[1:]): cum.append(cum[-1] + math.dist(p, q))
    L = cum[-1]
    def at(u):
        if u <= 0: k, t = 0, u / max(cum[1], 1e-9)                       # beyond an end: straight on
        elif u >= L: k = len(raw) - 2; t = (u - cum[k]) / max(L - cum[k], 1e-9)
        else:
            k = max(i for i in range(len(raw) - 1) if cum[i] <= u); t = (u - cum[k]) / max(cum[k + 1] - cum[k], 1e-9)
        return (raw[k][0] + (raw[k + 1][0] - raw[k][0]) * t, raw[k][1] + (raw[k + 1][1] - raw[k][1]) * t)
    n1, n2 = 48, 12
    off = [((i + 0.5) / n1 - 0.5) * w1 + ((j + 0.5) / n2 - 0.5) * w2 for i in range(n1) for j in range(n2)]
    def mean(u):
        ps = [at(u + o) for o in off]
        return (sum(p[0] for p in ps) / len(ps), sum(p[1] for p in ps) / len(ps))
    n = max(2, int(round((b - a) / step)))
    return [mean(a + (b - a) * i / n) for i in range(n + 1)]


def lively(seed, bus_names, respawn=(15, 45)):
    """Road users that feel like people, not a timetable (Kirill, 2026-12-21/22: "a lot more populated and more
    realistic", "more active ... almost like a free will"). Returns an npc_extra hook for build(): what each one is
    (mostly cars, some vans, a few lorries on routes that go straight through - an 8.5 m lorry turning in a 4.5 m
    corner would cut the kerb in the view), how far under the limit it keeps (1-6 km/h, never over), how close it
    follows (1.6-2.6 s) and how briskly it pulls away; and that it comes back 15-45 s after leaving town, at a time
    that differs from run to run by up to vary_s. Drawn from its own seeded generator, so the file is the same every
    time it is generated, and adding a field never reshuffles the routes. respawn: the range of return times; longer
    keeps a lesson that is meant to be light, light."""
    xrng = random.Random(seed)
    def extra(name, k, seq, n):
        out = {}
        if name == "lead": return out
        if name in bus_names:
            out.update(kind="bus", respawn_s=60, vary_s=30)
            return out
        r = xrng.random()
        if len(seq) == 1 and r < 0.07:
            out.update(kind="lorry", length_m=8.5, accel=1.2)
            if n.get("follow_limits"): out.update(speed_kmh=62, margin_kmh=4)   # keeps 60 on the country road
        elif r < 0.17: out.update(kind="van", length_m=5.2)
        if n.get("follow_limits"): out.setdefault("margin_kmh", xrng.choice([1, 2, 2, 3, 3, 4, 5, 6]))
        out["respawn_s"] = xrng.randint(*respawn)
        out["vary_s"] = xrng.randint(20, 90)
        out["follow_s"] = round(xrng.uniform(1.6, 2.6), 1)
        out.setdefault("accel", round(xrng.uniform(1.6, 2.6), 1))
        return out
    return extra

def build(cfg):
    STREETS, JUNCTIONS = cfg["streets"], cfg["junctions"]
    # Optional, off for Storgatan so its file stays as it was tuned: a car turning left out of a give-way arm also
    # lets the car coming the other way out of the opposite give-way arm go first (TrF 3 kap. 24 §).
    LEFT_FROM_MINOR = cfg.get("left_turn_yields_from_minor", False)
    # Corner radii of the drivers' routes (lane centre). Storgatan's 5.5 m right turn passes 2.3 m from where a car
    # coming out of the side street looks for traffic, just outside the 2 m in which the simulation counts it as
    # traffic of that street; 4.5 m (0.414 r <= 2) puts it inside, so side-street cars give way to it.
    R_RIGHT, R_LEFT = cfg.get("right_turn_radius", 5.5), cfg.get("left_turn_radius", 7.0)

    EASED = cfg.get("eased_turns", False)      # corners and roundabouts as a driver steers them, see eased()

    def lane_id(street, d): return street + "_" + LETTER[d]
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
            cw = {"id": st if len(pieces) == 1 else "%s_%d" % (st, k + 1), "points": pts, "width": W, "centre_line": "dashed"}
            if s.get("rural"): cw["rural"] = True     # a country road: no pavements, houses or street lamps along it
            carriageways.append(cw)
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

    start_street, start_dir = cfg["start"]
    roads, road_from_into = [], {}    # (junction, travel dir) -> road leaving it / arriving at it
    for st in STREETS:
        for d in street_dirs(st):
            ns = nodes_on(st, d)
            for k in range(len(ns) - 1):
                (na, pa), (nb, pb) = ns[k], ns[k + 1]
                rid = "%s_%s%d" % (st, LETTER[d], k)
                length = math.hypot(pb[0] - pa[0], pb[1] - pa[1])
                road = {"id": rid, "lane": lane_of[(st, d)]}
                # Somewhere to stop on every road long enough for it, so a lesson can end after any decision:
                # on a dead end near its end, otherwise a stretch after the first 30 m.
                if length >= 70 and not (st == start_street and d == start_dir and k == 0):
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
            zid = "%s_to_%s" % (jid, LETTER[d])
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

    network = {"start_road": "%s_%s0" % (start_street, LETTER[start_dir]), "roads": roads, "junctions": junctions}

    # ---- rules
    for st, s in STREETS.items():
        a, b = s["ext"]
        h = W / 2
        if s["kmh"] == 30: p, q = ((s["at"] - h, a + 8), (s["at"] + h, b - 8)) if not s["horizontal"] else ((a + 8, s["at"] - h), (b - 8, s["at"] + h))   # clear of both junctions
        elif s["horizontal"]: p, q = (a - 5, s["at"] - h), (b + 5, s["at"] + h)
        else: p, q = (s["at"] - h, a - 5), (s["at"] + h, b + 5)
        # Where this street crosses a road faster than town (a town street over the country road), its limit stops short
        # of the crossing, so a driver on the faster road is not held to it there. The longest piece keeps the
        # plain id, which the signs name.
        k_ = 0 if s["horizontal"] else 1
        faster = sorted(j[0][k_] for j in JUNCTIONS.values() if st in j[1] and any(STREETS[o]["kmh"] > max(40, s["kmh"]) for o in j[1] if o != st))
        lo_, hi_ = p[k_], q[k_]; spans, cur = [], lo_
        for f in faster: spans.append((cur, f - h - 0.5)); cur = f + h + 0.5
        spans.append((cur, hi_)); spans = [sp for sp in spans if sp[1] - sp[0] > 1]
        main = max(range(len(spans)), key=lambda m: spans[m][1] - spans[m][0])
        for m, (u, v) in enumerate(spans):
            zid = "speed_" + st if m == main else "speed_%s_%d" % (st, m + 1)
            pz, qz = ((u, p[1]), (v, q[1])) if s["horizontal"] else ((p[0], u), (q[0], v))
            zones.append(rect(zid, pz, qz))
            rules.append({"id": zid, "type": "max_speed", "zone": zid, "kmh": s["kmh"], "tolerance_kmh": 3, "fact": C31, "severity": "major"})
    def speed_rule_at(st, pt):
        for z in zones:
            if z["id"] == "speed_" + st or z["id"].startswith("speed_" + st + "_"):
                if z["min"][0] - 0.01 <= pt[0] <= z["max"][0] + 0.01 and z["min"][1] - 0.01 <= pt[1] <= z["max"][1] + 0.01: return z["id"]
        return "speed_" + st
    rules.append({"id": "keep_right", "type": "keep_right", "fact": "rf.trafikregler.korfalt.hoger", "severity": "major"})

    def sign_c31(i, at, d, rule):
        p = add(at, right(d), W / 2 + 1.3)
        signs.append({"id": i, "type": "c31", "pos": r3(p), "facing_deg": (ANG[d] + 180) % 360, "rule": rule, "fact": C31})
    ss = STREETS[start_street]
    sign_c31("c31_start", (ss["ext"][0] + 22, ss["at"]) if ss["horizontal"] else (ss["at"], ss["ext"][0] + 22), start_dir, speed_rule_at(start_street, (ss["ext"][0] + 22, ss["at"]) if ss["horizontal"] else (ss["at"], ss["ext"][0] + 22)))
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

    # Where the country road meets a town street: the limit of the road you turn onto, just past the junction, on
    # every arm (70 out on the country road, 40 back into town).
    for jid, (c, sts, arms, kind, giveway) in JUNCTIONS.items():
        ks = [STREETS[x]["kmh"] for x in sts]
        if max(ks) <= 40 or min(ks) == max(ks): continue
        for st_ in sts:
            for d in street_dirs(st_):
                if d in arms:
                    at = add(c, d, (RING_OUT + 8) if kind == "roundabout" else 12)
                    sign_c31("c31_%s_%s_%d" % (jid, st_, ANG[d]), at, d, speed_rule_at(st_, add(at, d, 2)))

    # Traffic lights: one cycle per junction; its two directions never green together, all-red between.
    signals = []
    for jid, (EW, NS) in cfg["signals"].items():
        c1 = JUNCTIONS[jid][0]
        for d, ph in ((E, EW), (Wd, EW), (N, NS), (S, NS)):
            sid = "sig_%s_%s" % (jid, LETTER[d])
            line_c = add(c1, d, -7)
            # The pole stands 1.1 m past the stop line: the line goes at least 1.0 m before the signal (TSFS 2010:171,
            # M13), so the first car in the queue can see it.
            signals.append({"id": sid, "pos": r3(add(add(c1, d, -5.9), right(d), W / 2 + 1.1)), "facing_deg": (ANG[d] + 180) % 360,
                            "stop_line": [r3(add(line_c, right(d), W / 2)), r3(line_c)], "phases": ph})
            zid = sid + "_zone"
            zones.append(local_rect(zid, c1, d, (-7, 0), (-W / 2, 0.5)))
            rules.append({"id": "signal_%s_%s" % (jid, ANG[d]), "type": "must_stop_at_signal", "zone": zid, "signal": sid,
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
                # B1 and its give-way line (vajningslinje, M14) at every entry: the rule was judged but nothing on the
                # road said so (Kirill, 2026-12-22). The view adds the D3 roundabout sign on the same pole.
                line_c = add(c, d, -RING_OUT - 0.7)
                signs.append({"id": "b1_" + tag, "type": "b1", "pos": r3(add(add(c, d, -RING_OUT - 2), right(d), W / 2 + 1.3)),
                              "facing_deg": (ANG[d] + 180) % 360,
                              "line": [r3(add(line_c, right(d), W / 2)), r3(line_c)],
                              "fact": "rf.trafikregler.vagmarken.b1-vajningsplikt"})
                # On the country road, a roundabout comes after a long fast stretch: warn of it in good time with
                # A30 and a T2 plate showing the real distance to the ring (Kirill, 2026-12-15: "in reality there
                # is a sign saying e.g. 'roundabout in 400 m'"). The furthest of 400/300/250/150 m that is still on
                # this stretch, clear of the junction behind it.
                if STREETS[my_street].get("rural"):
                    sv = STREETS[my_street]; k_ = 0 if sv["horizontal"] else 1
                    behind = [ (c[k_] - jj[0][k_]) * d[k_] for jj in JUNCTIONS.values() if my_street in jj[1] and (c[k_] - jj[0][k_]) * d[k_] > 1 ]
                    end = (c[k_] - sv["ext"][0]) if d[k_] > 0 else (sv["ext"][1] - c[k_])
                    room = min(behind + [end]) - RING_OUT - 60
                    for dist in (400, 300, 250, 150):
                        if dist <= room:
                            signs.append({"id": "a30_" + tag, "type": "a30",
                                          "pos": r3(add(add(c, d, -(RING_OUT + dist)), right(d), W / 2 + 1.3)),
                                          "facing_deg": (ANG[d] + 180) % 360, "distance_m": dist,
                                          "fact": "rf.trafikregler.vagmarken.a30-cirkulationsplats"})
                            break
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
                if LEFT_FROM_MINOR and d in arms and neg(arm) in giveway:
                    # Both arms give way to the crossing street; between the two of them, turning left still means
                    # letting the one coming the other way go first (TrF 3 kap. 24 §).
                    onc = lane_of[(my_street, neg(d))]
                    zid = "leftturn_" + tag
                    zones.append(local_rect(zid, c, d, (-W / 2, W / 2), (-1.0, W / 2)))
                    rules.append({"id": "yield_left_" + tag, "type": "must_yield", "zone": zid,
                                  "conflict_point": cp("cp_left_" + tag, add(c, left(d), O)), "to_lane": onc, "min_gap_s": 3.0,
                                  "heading_deg": (ANG[d] + 60) % 360, "heading_tol_deg": 40,
                                  "fact": "rf.trafikregler.svangning.forvissa", "severity": "critical"})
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
        # While they wait between crossings they stroll along the pavement and come back, instead of standing at
        # the kerb looking as if about to step out (Kirill, 2026-12-14). Which way: where the pavement goes on
        # furthest before the next cross street or the street's end, keeping 8 m clear of the corner.
        along = (1.0, 0.0) if horizontal_street else (0.0, 1.0)
        here = c[0] if horizontal_street else c[1]; line = c[1] if horizontal_street else c[0]
        stops = [ (jc[0] if horizontal_street else jc[1]) for jc, sts, _a, _k, _g in JUNCTIONS.values()
                  if abs((jc[1] if horizontal_street else jc[0]) - line) < 1 ]
        for st_, s_ in STREETS.items():
            if s_["horizontal"] == horizontal_street and abs(s_["at"] - line) < 1 and s_["ext"][0] - 1 <= here <= s_["ext"][1] + 1:
                stops += list(s_["ext"])
        room_pos = min([x - here for x in stops if x > here + 0.5] or [0]) - (W / 2 + 8)
        room_neg = min([here - x for x in stops if x < here - 0.5] or [0]) - (W / 2 + 8)
        for k, (off, kmh, t0, period, flip) in enumerate(people):
            if horizontal_street: p, q = (c[0] + off, c[1] - W / 2 - 2.5), (c[0] + off, c[1] + W / 2 + 2.5)
            else: p, q = (c[0] - W / 2 - 2.5, c[1] + off), (c[0] + W / 2 + 2.5, c[1] + off)
            if flip: p, q = q, p
            sign = 1 if room_pos >= room_neg else -1
            if min(room_pos, room_neg) >= 20 and k % 2 == 1: sign = -sign      # two people: one each way
            L = min(room_pos if sign > 0 else room_neg, 14.0 + 4 * (k % 3))
            def stroll(pt):
                return None if L < 4 else r3((pt[0] + along[0] * sign * L, pt[1] + along[1] * sign * L))
            pedestrians.append({"id": "%s_p%d" % (i, k + 1), "path": [r3(p), r3(q)], "speed_kmh": kmh, "spawn_t": t0, "period_s": period,
                                "strolls": [stroll(p), stroll(q)]})
            # Free will (2026-12-22): where they may wander, each way, up to 25 m and as clear of corners as a stroll.
            if cfg.get("ped_vary") and L >= 4:
                back, on = max(0.0, min(25.0, room_neg)), max(0.0, min(25.0, room_pos))
                pedestrians[-1]["roam"] = [r3((-along[0] * back, -along[1] * back)), r3((along[0] * on, along[1] * on))]
    for i, c, horiz, people in cfg["zebras"]: zebra(i, c, horiz, people)
    # People on the pavements, coming and going, and waiting at the bus stops.
    for i, path, kmh, t0, per in cfg["walks"]:
        # People strolling on the pavement turn round at the end and walk back after a moment, rather than
        # standing there for a minute; somebody waiting at a bus stop (a short path, slow) keeps waiting.
        walk_s = math.dist(path[0], path[-1]) / (kmh / 3.6)
        if walk_s > 10: per = min(per, round(walk_s + 3, 1))
        pedestrians.append({"id": i, "path": [r3(p) for p in path], "speed_kmh": kmh, "spawn_t": t0, "period_s": per})
    # People walking round the blocks (2026-12-23): walk_loops and the people on them, from blocks_and_people below.
    walk_loops = cfg.get("walk_loops", [])
    pedestrians += cfg.get("loop_people", [])
    # Per-run variety (2026-12-22): each run starts every person at a different point of their walk-wait cycle.
    if cfg.get("ped_vary"):
        for p_ in pedestrians: p_["vary"] = True
    # Speed bumps on the 30 streets (no rule: the catalogue has no fact; they slow careful drivers and shake the car).
    bumps = [{"id": bid, "at": r3(at), "heading_deg": hd, "width": W} for bid, at, hd in cfg["bumps"]]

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
        if EASED:
            # Into the ring and out of it in one flowing movement, not a corner at the give-way line and another on
            # the way out. Straight for long enough at both ends that the averaging has settled.
            raw = [add(pts[0], neg(d_in), 8)] + pts + [add(pts[-1], d_out, 8)]
            total = sum(math.dist(p, q) for p, q in zip(raw, raw[1:]))
            return eased(raw, 10.0, 3.0, 7.0, total - 7.0)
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
            if EASED:
                w1 = 16.5 if cross > 0 else 10.4; reach = (w1 + 3.0) / 2
                pts += eased([add(corner, d, -30), corner, add(corner, nd, 30)], w1, 3.0, 30 - reach, 30 + reach)
                turns.append((j, d, nd, "left" if cross > 0 else "right")); continue
            r = R_LEFT if cross > 0 else R_RIGHT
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
        # Only at that junction. A right turn never crosses the far lane there, and the nearest place its way did
        # cross that lane's line was inside a roundabout 300 m on: it then gave way in the ring to cars waiting to
        # enter, they gave way to it, and the roundabout locked up for good (2026-12-22, Hela stan r4 and r5).
        return best if best is not None and math.dist(best, near) < 12 else None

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
                if p: out.append({"to": "ego", "at": r3(p), "gap_s": 5}); out.append({"to": ol, "at": r3(p), "gap_s": 5})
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
            elif LEFT_FROM_MINOR and cross > 0 and arm in giveway and d in arms:
                # Out of a give-way arm, left: the car coming out of the opposite give-way arm goes first too.
                ol = lane_of[(st, neg(d))]; lp = lane_pts(st, neg(d))[0]
                p = path_cross(pts, lp, STREETS[st]["horizontal"], c)
                if p: out.append({"to": "ego", "at": r3(p), "gap_s": 6}); out.append({"to": ol, "at": r3(p), "gap_s": 6})
        # one entry per (to, point)
        seen, uniq = set(), []
        for y in out:
            key = (y["to"], tuple(y["at"]))
            if key not in seen: seen.add(key); uniq.append(y)
        return uniq

    npcs = []
    for name, seq in cfg["routes"].items():
        pts, _ = route_points(seq)
        lid = "r_" + name
        lanes.append({"id": lid, "speed_limit_kmh": 40, "points": pts})
        ys = yields_for(seq, pts)
        for k, t0 in enumerate(cfg["spawns"][name]):
            n = {"id": "%s_%d" % (name, k + 1), "lane": lid, "s0": 30 if name == "lead" else 0, "speed_kmh": 38 if name != "lead" else 36,
                 "spawn_t": t0, "drive": "careful"}
            if cfg.get("npc_follow_limits") and name != "lead":
                n["speed_kmh"] = 68; n["follow_limits"] = True      # 2 under the sign: 68 out on the country road, 38 in town
            if ys: n["yield"] = ys
            if name in cfg["bus_stops"]:
                n["length_m"] = 10; n["speed_kmh"] = 34
                n["stops"] = [{"at": r3(p), "wait_s": 12} for p in cfg["bus_stops"][name]]
            # Optional, per NPC: kind/length, respawning, its own margin under the limit (helastan.py, 2026-12-21).
            if "npc_extra" in cfg: n.update(cfg["npc_extra"](name, k, seq, n))
            npcs.append(n)

    # Free will (2026-12-22, Kirill: "almost like a free will"): a respawning car may come back on any other way that
    # starts where its own does - another turn at the first junction, another place to leave town. The simulation
    # picks one per return from the run's seed. Not buses (their stops) and not lorries (they only go straight).
    if cfg.get("npc_alt"):
        start_of = {l["id"]: tuple(l["points"][0]) for l in lanes if l["id"].startswith("r_") and "points" in l}   # a ring has none
        primary = {n["lane"] for n in npcs}
        for n in npcs:
            if not n.get("respawn_s") or n.get("stops") or n.get("kind") in ("lorry", "bus") or n["lane"] == "r_lead": continue
            alts = sorted(l for l, p0 in start_of.items()
                          if l != n["lane"] and l in primary and l != "r_lead" and math.dist(p0, start_of[n["lane"]]) < 0.5)
            if alts: n["alt"] = alts
    # On the road from the first second (2026-12-23, "create more traffic"): the timetable alone fills a big town over
    # four minutes. Each gets a place along its own way, 30 m clear of every junction (45 m of a roundabout) and 25 m of
    # a zebra, at least 16 m from anyone else and 70 m from the learner's start. Half of them where the town is busiest.
    if cfg.get("npc_started"):
        import random
        srng = random.Random(cfg["npc_started"])
        by_id = {l["id"]: l["points"] for l in lanes if "points" in l}
        ego_at = (ss["ext"][0] + 5, ss["at"]) if ss["horizontal"] else (ss["at"], ss["ext"][0] + 5)
        zeb = [((c_["a"][0] + c_["b"][0]) / 2, (c_["a"][1] + c_["b"][1]) / 2) for c_ in crossings]
        taken = {}
        def near(p, r, grid=20.0):
            gx, gy = int(p[0] // grid), int(p[1] // grid)
            return any(math.dist(p, q) < r for i in (-1, 0, 1) for j in (-1, 0, 1) for q in taken.get((gx + i, gy + j), ()))
        for n in npcs:
            if not n.get("respawn_s") or n.get("stops"): continue
            pts = by_id[n["lane"]]; cum = [0.0]
            for p, q in zip(pts, pts[1:]): cum.append(cum[-1] + math.dist(p, q))
            tries = []
            for _ in range(60):
                s = srng.uniform(10, cum[-1] - 40); k = max(i for i in range(len(pts) - 1) if cum[i] <= s)
                t = (s - cum[k]) / max(cum[k + 1] - cum[k], 1e-9)
                p = (pts[k][0] + (pts[k + 1][0] - pts[k][0]) * t, pts[k][1] + (pts[k + 1][1] - pts[k][1]) * t)
                if math.dist(p, ego_at) < 70 or near(p, 16): continue
                if any(math.dist(p, z_) < 25 for z_ in zeb): continue
                if any(math.dist(p, j[0]) < (45 if j[3] == "roundabout" else 30) for j in JUNCTIONS.values()): continue
                tries.append((math.hypot(*p), s, p))
                if len(tries) == 3: break
            if not tries: continue
            _, s, p = min(tries) if srng.random() < 0.5 else tries[0]
            n["start_s"] = round(s, 1); taken.setdefault((int(p[0] // 20), int(p[1] // 20)), []).append(p)

    ego = cfg["ego"] if "ego" in cfg else None
    if ego is None:
        a = ss["ext"][0] + 5
        ego = {"pos": [a, -O] if ss["horizontal"] else [O, a], "heading_deg": ANG[start_dir], "speed_kmh": 0}
    end_prefix = "%s_%s" % (start_street, LETTER[start_dir])
    return {
        "schema": "drivesim.track/1", "id": cfg["id"], "version": cfg["version"], "family": "urban",
        "title": cfg["title"],
        "learning_goals": cfg["learning_goals"],
        "conditions": {"time": "day", "weather": "clear", "friction": 0.8},
        "map": {"lanes": lanes, "carriageways": carriageways, "zones": zones, "conflict_points": conflict_points,
                "network": network, "signs": signs, "crossings": crossings, **({"walk_loops": walk_loops} if walk_loops else {}), "pedestrians": pedestrians,
                "signals": signals, "bumps": bumps},
        "ego": ego,
        "npcs": npcs,
        "end": {"zone": [r["finish_zone"] for r in roads if r["id"].startswith(end_prefix) and "finish_zone" in r][-1], "timeout_s": cfg.get("timeout_s", 600)},
        "rules": rules,
        "scoring": {"weights": {"rules": 0.5, "risk": 0.3, "smooth": 0.1, "eco": 0.1}},
        "pass": {"min_score": 75, "no_critical_faults": True},
    }


# ---- people walking round the blocks (Kirill, 2026-12-23: more people, and more realistic ones)
# A closed way along the pavement on the inside of a block's streets never meets a road, so nobody on it has to cross
# one or turn round in the middle of the street. Two ways per block: 1.45 m from the road's edge one way round, and
# 3.0 m, inside the lamps and trees (which stand 2.4 m from it), the other way.
NEAR_KERB, NEAR_WALL = 1.45, 3.0

def _corner(c, sx, sy, off, rbt):
    """The way round one corner of a block: c the junction, (sx, sy) which quadrant of it the block lies in."""
    e = W / 2 + off
    if rbt:   # along the roundabout's own pavement, between the two streets
        R = RING_OUT + off; q = math.sqrt(R * R - e * e); a0, a1 = math.atan2(e, q), math.atan2(q, e)
        pts = [(R * math.cos(a0 + (a1 - a0) * k / 8), R * math.sin(a0 + (a1 - a0) * k / 8)) for k in range(9)]
    else:     # people cut a corner a little
        r = 1.6; m = e + r
        pts = [(m - r * math.sin(math.pi / 2 * k / 5), m - r * math.cos(math.pi / 2 * k / 5)) for k in range(6)]
    return [(c[0] + sx * x, c[1] + sy * y) for x, y in pts]      # from the horizontal street to the vertical one

def blocks(streets, junctions):
    """Every rectangle of town streets with no street inside it: (x0, y0, x1, y1)."""
    town = {k: v for k, v in streets.items() if not v.get("rural")}
    xs = sorted({v["at"] for v in streets.values() if not v["horizontal"]}); ys = sorted({v["at"] for v in streets.values() if v["horizontal"]})
    def runs(st, horizontal, at, a, b):
        return any(v["horizontal"] == horizontal and abs(v["at"] - at) < 1e-6 and v["ext"][0] <= a + 1e-6 and v["ext"][1] >= b - 1e-6 for v in st.values())
    def touches(horizontal, at, a, b):
        return any(v["horizontal"] == horizontal and abs(v["at"] - at) < 1e-6 and v["ext"][0] < b - 1e-6 and v["ext"][1] > a + 1e-6 for v in streets.values())
    at_junction = {(round(j[0][0], 3), round(j[0][1], 3)) for j in junctions.values()}
    out = []
    for i, x0 in enumerate(xs):
        for k, y0 in enumerate(ys):
            found = None
            for x1 in xs[i + 1:]:
                for y1 in ys[k + 1:]:
                    if not (runs(town, True, y0, x0, x1) and runs(town, True, y1, x0, x1) and runs(town, False, x0, y0, y1) and runs(town, False, x1, y0, y1)): continue
                    if any(touches(True, y, x0, x1) for y in ys if y0 < y < y1) or any(touches(False, x, y0, y1) for x in xs if x0 < x < x1): continue
                    if all((round(x, 3), round(y, 3)) in at_junction for x in (x0, x1) for y in (y0, y1)): found = (x0, y0, x1, y1)
                    break
                if found: break
            if found: out.append(found)
    return out

def blocks_and_people(streets, junctions, per_100m, seed):
    """walk_loops and loop_people for build(). per_100m(x, y): people per 100 m of block edge around there. Fixed draw."""
    rnd = random.Random(seed); loops, people = [], []
    kind = {(round(j[0][0], 3), round(j[0][1], 3)): j[3] == "roundabout" for j in junctions.values()}
    for n, (x0, y0, x1, y1) in enumerate(blocks(streets, junctions)):
        ring = {}
        for tag, off in (("a", NEAR_KERB), ("b", NEAR_WALL)):
            pts = []
            # Anticlockwise from the south-west corner. _corner goes horizontal street -> vertical street.
            for x, y, sx, sy, back in ((x0, y0, 1, 1, True), (x1, y0, -1, 1, False), (x1, y1, -1, -1, True), (x0, y1, 1, -1, False)):
                c = _corner((x, y), sx, sy, off, kind[(round(x, 3), round(y, 3))]); pts += c[::-1] if back else c
            if tag == "b": pts = pts[::-1]                      # near the walls they go the other way round
            ring[tag] = sum(math.dist(p, q) for p, q in zip(pts, pts[1:] + pts[:1]))
            loops.append({"id": "b%d%s" % (n, tag), "points": [r3(p) for p in pts]})
        count = ring["a"] / 100 * per_100m((x0 + x1) / 2, (y0 + y1) / 2)
        count = int(count) + (rnd.random() < count % 1); k = 0
        while k < count:
            tag = "a" if rnd.random() < 0.55 else "b"; L = ring[tag]
            two = tag == "a" and k + 1 < count and rnd.random() < 0.3   # friends and couples, side by side
            kmh = round(3.6 + rnd.random() * (0.9 if two else 1.9), 1); start = round(rnd.random() * L, 1)
            pause = [round(rnd.random() * L, 1), rnd.choice([6, 10, 15, 25, 40])] if rnd.random() < 0.5 else None
            for side in ((-0.3, 0.3) if two else (round(rnd.uniform(-0.12, 0.12), 2),)):
                p = {"id": "loop_%d_%d" % (n, k), "loop": "b%d%s" % (n, tag), "speed_kmh": kmh, "start_m": start, "side_m": side}
                if pause: p["pause"] = pause
                if two: p["group"] = "g_%d_%d" % (n, k if side < 0 else k - 1)
                people.append(p); k += 1
    return loops, people
