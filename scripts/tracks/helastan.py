#!/usr/bin/env python3
"""Generates packages/sim-contracts/tracks/track.town.helastan.001.json - "Hela stan", the whole town (2026-12-13).

Run from the repo root:  python3 scripts/tracks/helastan.py
then copy the result to apps/unity/Assets/StreamingAssets/tracks/ (npm test checks the copies match).

Storgatan's grid (storgatan.py) is the centre, with every street, junction, sign and light where it was. Around it
the town goes on: 16 streets north-south and 14 east-west, about 2.35 x 1.75 km built up (2026-12-14: "ännu
större och mer populariserad"). Same rules as the centre: 40 km/h, signed, with 30 on short residential streets
that have bumps; traffic lights; roundabouts; B1 on the minor arms everywhere else; zebras; two bus lines.

Outside town a country road (landsväg, 70 km/h) runs all the way round, about 2.7 x 2.1 km. Six of the town's main
streets go out to it and cross it (the town street gives way). Its four corners are roundabouts, each with a stub
leading away from town: that is where a motorway can join later. The country road is marked rural, so the 3D town
draws it without pavements, houses or street lamps. Other drivers keep 2 km/h under the signed limit there.

The rules for new junctions are written down rather than hand-placed: the street with the higher rank keeps
priority; between equals it alternates, so a learner meets give way from both directions. Other road users drive
routes drawn from a fixed seed, so the file is the same every time it is generated.
"""
import json, os, random, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from towngen import build, O, W, E, N, Wd, S, RING_OUT, add, right, ANG
import math

# ---- streets: horizontal (y) and vertical (x). ext = where they start and end.
HX = (-1140.0, 1210.0)        # most east-west streets run the whole width, 80 m past the outermost cross streets
VY = (-860.0, 880.0)          # and north-south ones the whole height
# The country road round the town, and how far the streets that reach it go on past it (into the fields).
RING_X, RING_Y = (-1320.0, 1390.0), (-1040.0, 1060.0)
OUT_X, OUT_Y = (RING_X[0] - 140, RING_X[1] + 140), (RING_Y[0] - 140, RING_Y[1] + 140)
H = [  # id, y, ext, km/h, rank
    ("landsvag_n", RING_Y[1], OUT_X, 70, 4),            # the country road, north side
    ("hagvagen", 800.0, HX, 40, 1),
    ("villagatan", 720.0, (-420.0, -260.0), 30, 0),     # villas, between Torggatan and Västergatan
    ("solvagen", 640.0, HX, 40, 2),
    ("kvarngatan", 480.0, HX, 40, 1),
    ("skogsvagen", 320.0, HX, 40, 2),
    ("rosengatan", 240.0, (-740.0, -580.0), 30, 0),     # residential, between Bergsgatan and Brogatan
    ("nygatan", 160.0, OUT_X, 40, 2),                   # out to the country road both ways
    ("lindvagen", 80.0, (-260.0, -100.0), 30, 0),       # Storgatan's
    ("storgatan", 0.0, OUT_X, 40, 3),
    ("bjorkvagen", -70.0, (170.0, 330.0), 30, 0),       # Storgatan's
    ("sodergatan", -140.0, HX, 40, 2),
    ("hamngatan", -300.0, OUT_X, 40, 2),
    ("strandvagen", -460.0, HX, 40, 1),
    ("sjogatan", -620.0, HX, 40, 2),
    ("tallvagen", -700.0, (330.0, 490.0), 30, 0),       # villas, between Östergatan and Verkstadsgatan
    ("badvagen", -780.0, HX, 40, 1),
    ("landsvag_s", RING_Y[0], OUT_X, 70, 4),            # the country road, south side
]
V = [  # id, x, ext, km/h, rank
    ("landsvag_v", RING_X[0], OUT_Y, 70, 4),            # the country road, west side
    ("mollevagen", -1060.0, VY, 40, 1),
    ("kullagatan", -900.0, VY, 40, 2),
    ("bergsgatan", -740.0, VY, 40, 1),
    ("brogatan", -580.0, VY, 40, 1),
    ("torggatan", -420.0, OUT_Y, 40, 2),
    ("vastergatan", -260.0, VY, 40, 1),
    ("kyrkogatan", -100.0, VY, 40, 2),
    ("skolgatan", 60.0, (0.0, 160.0), 30, 0),           # Storgatan's school street
    ("parkvagen", 170.0, OUT_Y, 40, 2),
    ("ostergatan", 330.0, VY, 40, 1),
    ("verkstadsgatan", 490.0, VY, 40, 1),
    ("almvagen", 570.0, (-300.0, -140.0), 30, 0),       # residential, between Hamngatan and Södergatan
    ("industrivagen", 650.0, OUT_Y, 40, 2),
    ("angsvagen", 810.0, VY, 40, 1),
    ("fabriksgatan", 970.0, VY, 40, 2),
    ("akervagen", 1130.0, VY, 40, 1),
    ("landsvag_o", RING_X[1], OUT_Y, 70, 4),            # the country road, east side
]
STREETS = {}
for i, y, ext, kmh, rank in H: STREETS[i] = dict(horizontal=True, at=y, ext=ext, kmh=kmh)
for i, x, ext, kmh, rank in V: STREETS[i] = dict(horizontal=False, at=x, ext=ext, kmh=kmh)
for i in STREETS:
    if i.startswith("landsvag_"): STREETS[i]["rural"] = True
RANK = {i: r for i, _, _, _, r in H + V}
HIDX = {i: k for k, (i, *_) in enumerate(H)}; VIDX = {i: k for k, (i, *_) in enumerate(V)}

# Storgatan's junctions keep their ids, kinds and give-way arms exactly.
CORE = {   # (x, y): (id, kind, give-way arms)
    (-100.0, 0.0): ("j1", "signal", set()), (60.0, 0.0): ("j2", "priority", {N}), (170.0, 0.0): ("j3", "priority", {N, S}),
    (-100.0, 160.0): ("j4", "priority", {E, Wd}), (60.0, 160.0): ("j5", "priority", {S}), (170.0, 160.0): ("j6", "priority", {E, Wd}),
    (-100.0, -140.0): ("j7", "priority", {E, Wd}), (170.0, -140.0): ("j8", "priority", {E, Wd}),
    (-260.0, 160.0): ("j9", "priority", {N, S}), (-260.0, -140.0): ("j10", "priority", {N, S}),
    (330.0, 160.0): ("j11", "priority", {N, S}), (330.0, -140.0): ("j12", "priority", {N, S}),
    (-260.0, 80.0): ("l1", "priority", {E}), (-100.0, 80.0): ("l2", "priority", {Wd}),
    (170.0, -70.0): ("b1", "priority", {E}), (330.0, -70.0): ("b2", "priority", {Wd}),
    (-260.0, 0.0): ("r1", "roundabout", set()), (330.0, 0.0): ("r2", "roundabout", set()),
}
NEW_KIND = {   # the new town's lights and roundabouts
    (-420.0, 0.0): ("s2", "signal"), (490.0, 0.0): ("s3", "signal"), (170.0, 320.0): ("s4", "signal"), (-100.0, -300.0): ("s5", "signal"),
    (-580.0, 320.0): ("r3", "roundabout"), (650.0, -300.0): ("r4", "roundabout"), (-740.0, -140.0): ("r5", "roundabout"),
    (-900.0, 0.0): ("s6", "signal"), (970.0, 0.0): ("s7", "signal"), (970.0, 480.0): ("r6", "roundabout"),
    # the country road's corners: roundabouts with a stub leading away from town, for a motorway later
    (RING_X[0], RING_Y[1]): ("m1", "roundabout"), (RING_X[1], RING_Y[1]): ("m2", "roundabout"),
    (RING_X[0], RING_Y[0]): ("m3", "roundabout"), (RING_X[1], RING_Y[0]): ("m4", "roundabout"),
}

def inside(v, ext, slack=0.5): return ext[0] - slack <= v <= ext[1] + slack
JUNCTIONS, n_new = {}, 0
for hid, y, hext, _, _ in H:
    for vid, x, vext, _, _ in V:
        if not (inside(x, hext) and inside(y, vext)): continue
        arms = set()
        if hext[1] > x + 1: arms.add(E)
        if hext[0] < x - 1: arms.add(Wd)
        if vext[1] > y + 1: arms.add(N)
        if vext[0] < y - 1: arms.add(S)
        if (x, y) in CORE:
            jid, kind, gw = CORE[(x, y)]
        elif (x, y) in NEW_KIND:
            jid, kind = NEW_KIND[(x, y)]; gw = set()
        else:
            n_new += 1; jid, kind = "x%02d" % n_new, "priority"
            rh, rv = RANK[hid], RANK[vid]
            if rh > rv or (rh == rv and (HIDX[hid] + VIDX[vid]) % 2 == 1): gw = {N, S}      # the north-south street gives way
            else: gw = {E, Wd}
            if len(arms) == 3:   # a T: the stem gives way, whichever street it is
                stem = [a for a in (E, N, Wd, S) if a in arms and (a[0], a[1]) not in [(-b[0], -b[1]) for b in arms]]
                gw = set(stem)
        JUNCTIONS[jid] = ((x, y), (hid, vid), arms, kind, gw & arms)

# Traffic lights: the same cycle as Storgatan's J1, offset per junction so the town does not pulse in step.
def phases(off):
    return ({"red_s": 17, "red_yellow_s": 1.5, "green_s": 12, "yellow_s": 3, "offset_s": off},
            {"red_s": 18.5, "red_yellow_s": 1.5, "green_s": 10.5, "yellow_s": 3, "offset_s": (off + 18) % 34})
SIGNALS = {"j1": phases(0), "s2": phases(7), "s3": phases(13), "s4": phases(21), "s5": phases(4), "s6": phases(10), "s7": phases(16)}
SIGNALS["j1"] = ({"red_s": 17, "red_yellow_s": 1.5, "green_s": 12, "yellow_s": 3, "offset_s": 0},
                 {"red_s": 18.5, "red_yellow_s": 1.5, "green_s": 10.5, "yellow_s": 3, "offset_s": 18})

# ---- zebras (mid-block, clear of junctions) and people on the pavements
ZEBRAS = [
    ("xw_storgatan", (-20, 0.0), True, [(-0.5, 4.5, 5, 34, False), (0.5, 5, 6, 34, True), (0, 4, 22, 68, False)]),
    ("xw_storgatan_e", (260, 0.0), True, [(0, 4.5, 12, 45, True)]),
    ("xw_skola", (60.0, 45), False, [(-0.5, 4, 3, 28, False), (0.5, 3.5, 4, 28, False)]),
    ("xw_skola_n", (60.0, 115), False, [(0, 4, 15, 40, True)]),
    ("xw_nygatan", (-30, 160.0), True, [(0, 4.5, 8, 38, False), (0.5, 4, 26, 76, True)]),
    ("xw_sodergatan", (40, -140.0), True, [(0, 4.5, 10, 42, True)]),
    ("xw_vastergatan", (-260.0, 100), False, [(0, 4.5, 7, 40, False)]),
    ("xw_ostergatan", (330.0, -100), False, [(0, 4.5, 11, 44, True)]),
    ("xw_lindvagen", (-180, 80.0), True, [(0, 3.5, 5, 30, False), (0.6, 4, 19, 60, True)]),
    ("xw_bjorkvagen", (250, -70.0), True, [(0, 4, 9, 36, True)]),
    # the new town
    ("xw_kvarn_v", (-500, 480.0), True, [(0, 4.5, 6, 50, False)]),
    ("xw_kvarn_o", (410, 480.0), True, [(0, 4, 14, 56, True)]),
    ("xw_skog_v", (-340, 320.0), True, [(0, 4.5, 3, 40, True), (0.5, 4, 21, 80, False)]),
    ("xw_skog_o", (570, 320.0), True, [(0, 4.5, 9, 48, False)]),
    ("xw_ny_v", (-660, 160.0), True, [(0, 4, 12, 52, True)]),
    ("xw_ny_o", (570, 160.0), True, [(0, 4.5, 4, 44, False)]),
    ("xw_st_v", (-500, 0.0), True, [(0, 4.5, 8, 38, False), (0.5, 5, 25, 76, True)]),
    ("xw_st_o", (570, 0.0), True, [(0, 4.5, 15, 42, True)]),
    ("xw_hamn_v", (-180, -300.0), True, [(0, 4, 5, 46, False)]),
    ("xw_hamn_o", (410, -300.0), True, [(0, 4.5, 11, 50, True)]),
    ("xw_strand", (-20, -460.0), True, [(0, 4, 2, 60, False), (0.5, 3.5, 30, 120, True)]),
    ("xw_berg", (-740.0, 400), False, [(0, 4.5, 7, 54, False)]),
    ("xw_torg", (-420.0, -220), False, [(0, 4.5, 10, 46, True)]),
    ("xw_verk", (490.0, 240), False, [(0, 4, 13, 50, False)]),
    ("xw_angs", (810.0, -220), False, [(0, 4.5, 6, 58, True)]),
    ("xw_bro", (-580.0, -380), False, [(0, 4, 16, 62, False)]),
    # the outer town (2026-12-14)
    ("xw_sol_v", (-500, 640.0), True, [(0, 4.5, 4, 44, False), (0.5, 4, 22, 70, True)]),
    ("xw_sol_o", (410, 640.0), True, [(0, 4.5, 9, 48, True)]),
    ("xw_hag", (-20, 800.0), True, [(0, 4, 13, 56, False)]),
    ("xw_sjo_v", (-340, -620.0), True, [(0, 4.5, 6, 46, True)]),
    ("xw_sjo_o", (570, -620.0), True, [(0, 4.5, 17, 52, False)]),
    ("xw_bad", (250, -780.0), True, [(0, 4, 8, 60, True)]),
    ("xw_st_vv", (-980, 0.0), True, [(0, 4.5, 5, 40, False), (0.5, 4, 24, 72, True)]),
    ("xw_st_oo", (1050, 0.0), True, [(0, 4.5, 11, 46, True)]),
    ("xw_kulla", (-900.0, 400), False, [(0, 4.5, 3, 50, False)]),
    ("xw_kulla_s", (-900.0, -380), False, [(0, 4, 14, 54, True)]),
    ("xw_fabrik", (970.0, 240), False, [(0, 4.5, 7, 48, True)]),
    ("xw_fabrik_s", (970.0, -380), False, [(0, 4.5, 19, 58, False)]),
]
P = W / 2 + 3   # pavement, from the street's middle
WALKS = [(i, [p, q], kmh, t0, per) for i, (p, q), kmh, t0, per in [
    ("walk_st_e", ((210, P), (300, P)), 4.5, 4, 85), ("walk_st_w", ((-240, -P), (-130, -P)), 4, 12, 110),
    ("walk_so", ((-60, -140.0 + P), (40, -140.0 + P)), 4.5, 3, 90), ("walk_li", ((-240, 80.0 - P), (-120, 80.0 - P)), 4, 6, 120),
    ("walk_bj", ((190, -70.0 + P), (310, -70.0 + P)), 4, 10, 120), ("walk_va", ((-260.0 + P, 30), (-260.0 + P, 140)), 4.5, 8, 100),
    ("walk_os", ((330.0 - P, -130), (330.0 - P, -20)), 4.5, 2, 100), ("walk_ny_e", ((200, 160.0 - P), (310, 160.0 - P)), 4, 14, 110),
    ("walk_sk", ((60.0 + P, 20), (60.0 + P, 140)), 3.5, 1, 140),
    ("bus_wait_1", ((198, P + 0.2), (199.5, P + 0.2)), 1, 0, 300), ("bus_wait_2", ((-57, P + 0.2), (-55.5, P + 0.2)), 1, 0, 300),
    ("bus_wait_3", ((698, P + 0.2), (699.5, P + 0.2)), 1, 0, 300), ("bus_wait_4", ((-652, P + 0.2), (-650.5, P + 0.2)), 1, 0, 300),
    ("bus_wait_5", ((248, -140.0 - P - 0.2), (249.5, -140.0 - P - 0.2)), 1, 0, 300),
]]
WALKS += [(i, path, kmh, t0, per) for i, path, kmh, t0, per in [
    ("walk_st_n", [(-60, P), (20, P)], 4.5, 0, 70), ("walk_st_s", [(120, -P), (0, -P)], 4, 2, 115),
    ("walk_p", [(170.0 + P, 20), (170.0 + P, 140)], 4.5, 1, 110), ("walk_ny", [(-200, 160.0 + P), (-120, 160.0 + P)], 4, 5, 80),
    ("walk_k", [(-100.0 - P, 92), (-100.0 - P, 148)], 4.5, 9, 90),
]]
# More people about: a stretch of pavement on block edges all over town, on a fixed draw - most in the middle of
# town, fewer out among the villas (2026-12-14: "mer populariserad", "centrum mer packat"). Each walks a block edge
# and back, never into a cross street: it stops 6 m short of the corner, on the pavement, 3 m from the road's edge.
_rw = random.Random(20261214)
def _crowd(mx, my):
    d = math.hypot(mx, my)
    return 0.85 if d < 350 else 0.6 if d < 650 else 0.4 if d < 950 else 0.25
for st, s_ in STREETS.items():
    if s_.get("rural"): continue
    k_ = 0 if s_["horizontal"] else 1
    lim = HX if s_["horizontal"] else VY
    rnd = set(j[0][k_] for j in JUNCTIONS.values() if st in j[1] and j[3] == "roundabout")
    stops = sorted(set(j[0][k_] for j in JUNCTIONS.values() if st in j[1]) | {max(s_["ext"][0], lim[0]), min(s_["ext"][1], lim[1])})
    stops = [x for x in stops if lim[0] - 1 <= x <= lim[1] + 1]
    clear = lambda x: (RING_OUT + 6) if x in rnd else (W / 2 + 6)      # a roundabout takes more room than a crossing
    for a_, b_ in zip(stops, stops[1:]):
        u, v = a_ + clear(a_), b_ - clear(b_)
        if v - u < 25: continue
        for side in (-1, 1):
            mid = (u + v) / 2
            mx, my = (mid, s_["at"]) if s_["horizontal"] else (s_["at"], mid)
            if _rw.random() > _crowd(mx, my): continue
            L = min(v - u, 70 + _rw.random() * 50); u2 = u + _rw.random() * (v - u - L)
            off = s_["at"] + side * P
            path = [(u2, off), (u2 + L, off)] if s_["horizontal"] else [(off, u2), (off, u2 + L)]
            if _rw.random() < 0.5: path = path[::-1]
            WALKS.append(("walk_%s_%d_%s" % (st, int(a_), "a" if side > 0 else "b"), [tuple(round(c, 1) for c in q) for q in path],
                          round(3.6 + _rw.random() * 1.4, 1), _rw.randint(0, 40), 999))

BUMPS = [("bump_li_1", (-215, 80.0), 0), ("bump_li_2", (-140, 80.0), 0), ("bump_bj_1", (215, -70.0), 0), ("bump_bj_2", (290, -70.0), 0),
         ("bump_sk_1", (60.0, 80), 90),
         ("bump_ro_1", (-700, 240.0), 0), ("bump_ro_2", (-620, 240.0), 0), ("bump_al_1", (570.0, -260), 90), ("bump_al_2", (570.0, -180), 90),
         ("bump_vi_1", (-380, 720.0), 0), ("bump_vi_2", (-300, 720.0), 0), ("bump_ta_1", (370, -700.0), 0), ("bump_ta_2", (450, -700.0), 0)]

# ---- other road users. Routes start where a street comes into town, go straight on for a while, turn once or
# twice, and leave town at another street's end. Drawn from a fixed seed.
def street_junctions(st, d):
    s = STREETS[st]
    js = [(jid, j) for jid, j in JUNCTIONS.items() if st in j[1]]
    js.sort(key=(lambda jj: jj[1][0][0]) if s["horizontal"] else (lambda jj: jj[1][0][1]), reverse=d in (Wd, S))
    return [jid for jid, _ in js]

def dirs(st): return (E, Wd) if STREETS[st]["horizontal"] else (N, S)
def other_street(jid, st): return [x for x in JUNCTIONS[jid][1] if x != st][0]

rng = random.Random(1213)
ROUTES = {"lead": [("storgatan", E, "j1"), ("kyrkogatan", S, None)]}
entries = [(st, d) for st in STREETS for d in dirs(st) if STREETS[st]["kmh"] >= 40]
tries = 0
while len(ROUTES) < 115 and tries < 8000:
    tries += 1
    st, d = rng.choice(entries)
    seq, used, ok = [], set(), True
    turns = rng.choice([0, 1, 1, 2, 2])
    cur_st, cur_d, after = st, d, None
    for t in range(turns + 1):
        order = street_junctions(cur_st, cur_d)
        if after is not None: order = order[order.index(after) + 1:]
        if t == turns or not order:
            seq.append((cur_st, cur_d, None)); break
        # turn somewhere ahead, not at the first junction met, onto a 40 street that goes on past it
        cand = [j for j in order[1:] if STREETS[other_street(j, cur_st)]["kmh"] >= 40]
        if not cand: seq.append((cur_st, cur_d, None)); break
        j = rng.choice(cand); nst = other_street(j, cur_st)
        nd_opts = [nd for nd in dirs(nst) if nd in JUNCTIONS[j][2]]
        # Where other drivers turn: at lights and in roundabouts any way, and at a give-way junction only right, out
        # of the give-way arm onto the main road. Those are the moves the simulation's giving way covers fully. A
        # car turning off the main road merges with side-street traffic going straight, and the model gives way
        # at crossings, not merges: in testing such pairs came within 1.2 m. They still drive straight through
        # every junction, so the learner meets traffic from every side.
        if JUNCTIONS[j][3] == "priority":
            from_minor = (-cur_d[0], -cur_d[1]) in JUNCTIONS[j][4]
            nd_opts = [nd for nd in nd_opts if from_minor and cur_d[0] * nd[1] - cur_d[1] * nd[0] < 0]
        if not nd_opts or j in used: ok = False; break
        nd = rng.choice(nd_opts); used.add(j)
        seq.append((cur_st, cur_d, j)); cur_st, cur_d, after = nst, nd, j
    if not ok or len(seq) < 1: continue
    key = json.dumps(seq)
    name = "c%02d" % len(ROUTES)
    if key in [json.dumps(v) for v in ROUTES.values()]: continue
    ROUTES[name] = seq
ROUTES["bus"] = [("storgatan", Wd, None)]
ROUTES["bus2"] = [("sodergatan", E, None)]

SPAWNS = {"lead": [0], "bus": [5, 125, 245], "bus2": [20, 140, 260]}
# Denser traffic (Kirill, 2026-12-21: "make the traffic a lot more populated and more realistic"): five cars per route,
# 35-60 s apart, instead of three 80-120 s apart; and every one of them comes back to its street end a while after it
# has driven out of town (respawn_s), so the town stays this busy for the whole lesson instead of emptying after
# five minutes, when the last timetabled car had gone.
for name in ROUTES:
    if name in SPAWNS: continue
    first = rng.randint(0, 40)
    SPAWNS[name] = [first + k * rng.randint(35, 60) for k in range(5)]
# Two cars may not appear at the same street end at once: routes that come in the same way are spaced 9 s apart.
by_entry = {}
for name, seq in ROUTES.items():
    # The lead car starts 30 m in, ahead of the learner, at t = 0; it is not an arrival at the street end. Pushed back
    # 9 s behind a car that does arrive there, it appeared on top of that car (2026-12-21).
    if name == "lead": continue
    by_entry.setdefault((seq[0][0], seq[0][1]), []).extend((t, name, k) for k, t in enumerate(SPAWNS[name]))
for entry, items in by_entry.items():
    items.sort(); last = -1e9
    for t, name, k in items:
        t2 = max(t, last + 9); SPAWNS[name][k] = t2; last = t2
BUS_STOPS = {"bus": [(700.0, O), (200.0, O), (-55.0, O), (-650.0, O)],
             "bus2": [(-500.0, -140.0 - O), (250.0, -140.0 - O), (720.0, -140.0 - O)]}
if len(sys.argv) > 2: SPAWNS.update(json.loads(sys.argv[2]))

# What each road user is, drawn from its own seeded generator so adding a field never reshuffles the routes above.
# Roughly what passes on a Swedish town street: mostly cars, some vans (skåpbilar), a few lorries. Lorries only on
# routes that go straight through - an 8.5 m rigid lorry turning in a 4.5 m corner would cut across the kerb in the
# view, since the simulation follows one point along the lane. Drivers differ: 1-6 km/h under the limit, never over.
# Lorries keep 60 on the country road (lastbil with släp-like caution), so queues form behind them, as they do.
xrng = random.Random(2112)
def npc_extra(name, k, seq, n):
    out = {}
    if name == "lead": return out
    if name in BUS_STOPS:
        out["kind"] = "bus"; out["respawn_s"] = 60
        return out
    r = xrng.random()
    straight = len(seq) == 1
    if straight and r < 0.07: out.update(kind="lorry", length_m=8.5, speed_kmh=62, margin_kmh=4)
    elif r < 0.17: out.update(kind="van", length_m=5.2)
    out.setdefault("margin_kmh", xrng.choice([1, 2, 2, 3, 3, 4, 5, 6]))
    out["respawn_s"] = xrng.randint(15, 45)
    return out

track = build({
    "id": "track.town.helastan.001", "version": 1,
    "title": {"sv": "Hela stan – stor stad med trafikljus, rondeller, väjningsplikt, skolgata, bussar, mycket trafik och landsväg runt om",
              "en": "The whole town – a big town with traffic lights, roundabouts, give way, a school street, buses, lots of traffic and a country road round it"},
    "learning_goals": ["rf.trafikregler.korfalt.hoger", "rf.trafikregler.mote.hoger", "rf.trafikregler.svangning.forvissa",
                       "rf.trafikregler.svangning.vanstersvang", "rf.trafikregler.trafiksignal.rott-gult",
                       "rf.trafikregler.vagmarken.b1-vajningsplikt", "rf.trafikregler.overgangsstalle.obevakat",
                       "rf.trafikregler.vagmarken.c31-hastighetsbegransning", "rf.trafikregler.cirkulationsplats.vajningsplikt",
                       "rf.trafikregler.cirkulationsplats.motsols"],
    "streets": STREETS, "junctions": JUNCTIONS, "signals": SIGNALS, "start": ("storgatan", E),
    "zebras": ZEBRAS, "walks": WALKS, "bumps": BUMPS, "routes": ROUTES, "spawns": SPAWNS, "bus_stops": BUS_STOPS,
    "left_turn_yields_from_minor": True, "timeout_s": 1200, "right_turn_radius": 4.5, "npc_follow_limits": True,
    "npc_extra": npc_extra,
})
out = sys.argv[1] if len(sys.argv) > 1 else "packages/sim-contracts/tracks/track.town.helastan.001.json"
with open(out, "w") as f: f.write(json.dumps(track, ensure_ascii=False, indent=2) + "\n")
print("%s: %d junctions (%d new), %d road users, %d people, %d zebras, %d signals, %.1f MB" % (
    out, len(JUNCTIONS), n_new, len(track["npcs"]), len(track["map"]["pedestrians"]), len(track["map"]["crossings"]),
    len(track["map"]["signals"]), os.path.getsize(out) / 1e6), file=sys.stderr)
