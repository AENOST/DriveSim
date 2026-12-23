#!/usr/bin/env python3
"""Generates packages/sim-contracts/tracks/track.town.storgatan.001.json - the two-way town (ADR-0014).

Run from the repo root:  python3 scripts/tracks/storgatan.py   (the logic is in towngen.py, shared with helastan.py)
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
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from towngen import build, lively, blocks_and_people, O, W, E, N, Wd, S

YS0, YN = 0.0, 160.0          # Storgatan, Nygatan
XK, XS2, XP = -100.0, 60.0, 170.0   # Kyrkogatan, Skolgatan, Parkvägen
YSO = -140.0                  # Södergatan
XV, XO = -260.0, 330.0        # Västergatan, Östergatan
YL, YB = 80.0, -70.0          # Lindvägen, Björkvägen
ST = (-400.0, 460.0); NY = (-330.0, 390.0); SO = (-330.0, 390.0); NS_EXT = (-280.0, 300.0); SK = (0.0, 160.0)
KY = PK = NS_EXT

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

EW = {"red_s": 17, "red_yellow_s": 1.5, "green_s": 12, "yellow_s": 3, "offset_s": 0}
NS = {"red_s": 18.5, "red_yellow_s": 1.5, "green_s": 10.5, "yellow_s": 3, "offset_s": 18}

ZEBRAS = [   # id, centre, on a horizontal street?, people: (offset, km/h, first walk, period, from the far side)
    ("xw_storgatan", (-20, YS0), True, [(-0.5, 4.5, 5, 34, False), (0.5, 5, 6, 34, True), (0, 4, 22, 68, False)]),
    ("xw_storgatan_e", (260, YS0), True, [(0, 4.5, 12, 45, True)]),
    ("xw_skola", (XS2, 45), False, [(-0.5, 4, 3, 28, False), (0.5, 3.5, 4, 28, False)]),
    ("xw_skola_n", (XS2, 115), False, [(0, 4, 15, 40, True)]),
    ("xw_nygatan", (-30, YN), True, [(0, 4.5, 8, 38, False), (0.5, 4, 26, 76, True)]),
    ("xw_sodergatan", (40, YSO), True, [(0, 4.5, 10, 42, True)]),
    ("xw_vastergatan", (XV, 100), False, [(0, 4.5, 7, 40, False)]),
    ("xw_ostergatan", (XO, -100), False, [(0, 4.5, 11, 44, True)]),
    ("xw_lindvagen", (-180, YL), True, [(0, 3.5, 5, 30, False), (0.6, 4, 19, 60, True)]),
    ("xw_bjorkvagen", (250, YB), True, [(0, 4, 9, 36, True)]),
]
# People on the pavements, coming and going, and waiting at the bus stops.
WALKS = [(i, [p, q], kmh, t0, per) for i, (p, q), kmh, t0, per in [
        ("walk_st_e", ((210, W / 2 + 3), (300, W / 2 + 3)), 4.5, 4, 85), ("walk_st_w", ((-240, -(W / 2 + 3)), (-130, -(W / 2 + 3))), 4, 12, 110),
        ("walk_so", ((-60, YSO + W / 2 + 3), (40, YSO + W / 2 + 3)), 4.5, 3, 90), ("walk_li", ((-240, YL - W / 2 - 3), (-120, YL - W / 2 - 3)), 4, 6, 120),
        ("walk_bj", ((190, YB + W / 2 + 3), (310, YB + W / 2 + 3)), 4, 10, 120), ("walk_va", ((XV + W / 2 + 3, 30), (XV + W / 2 + 3, 140)), 4.5, 8, 100),
        ("walk_os", ((XO - W / 2 - 3, -130), (XO - W / 2 - 3, -20)), 4.5, 2, 100), ("walk_ny_e", ((200, YN - W / 2 - 3), (310, YN - W / 2 - 3)), 4, 14, 110),
        ("walk_sk", ((XS2 + W / 2 + 3, 20), (XS2 + W / 2 + 3, 140)), 3.5, 1, 140),
        ("bus_wait_1", ((198, W / 2 + 3.2), (199.5, W / 2 + 3.2)), 1, 0, 300), ("bus_wait_2", ((-57, W / 2 + 3.2), (-55.5, W / 2 + 3.2)), 1, 0, 300)]]
WALKS += [(i, path, kmh, t0, per) for i, path, kmh, t0, per in [("walk_st_n", [(-60, W / 2 + 3), (20, W / 2 + 3)], 4.5, 0, 70), ("walk_st_s", [(120, -(W / 2 + 3)), (0, -(W / 2 + 3))], 4, 2, 115),
                              ("walk_p", [(XP + W / 2 + 3, 20), (XP + W / 2 + 3, 140)], 4.5, 1, 110), ("walk_ny", [(-200, YN + W / 2 + 3), (-120, YN + W / 2 + 3)], 4, 5, 80),
                              ("walk_k", [(XK - W / 2 - 3, 30), (XK - W / 2 - 3, 130)], 4.5, 9, 90)]]
# Speed bumps on the 30 streets.
BUMPS = [("bump_li_1", (-215, YL), 0), ("bump_li_2", (-140, YL), 0), ("bump_bj_1", (215, YB), 0), ("bump_bj_2", (290, YB), 0),
                    ("bump_sk_1", (XS2, 80), 90)]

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

# People round the blocks (2026-12-23), as in the middle of Hela stan.
WALK_LOOPS, LOOP_PEOPLE = blocks_and_people(STREETS, JUNCTIONS, lambda x, y: 7, 20261224)

track = build({
    "id": "track.town.storgatan.001", "version": 3,
    "title": {"sv": "Storgatan – stadskärna med mötande trafik, trafikljus, väjningsplikt och skolgata",
              "en": "Storgatan – town centre with oncoming traffic, traffic lights, give way and a school street"},
    "learning_goals": ["rf.trafikregler.korfalt.hoger", "rf.trafikregler.mote.hoger", "rf.trafikregler.svangning.forvissa",
                       "rf.trafikregler.svangning.vanstersvang", "rf.trafikregler.trafiksignal.rott-gult",
                       "rf.trafikregler.vagmarken.b1-vajningsplikt", "rf.trafikregler.overgangsstalle.obevakat",
                       "rf.trafikregler.vagmarken.c31-hastighetsbegransning", "rf.trafikregler.cirkulationsplats.vajningsplikt",
                       "rf.trafikregler.cirkulationsplats.motsols"],
    "streets": STREETS, "junctions": JUNCTIONS, "signals": {"j1": (EW, NS)}, "start": ("storgatan", E),
    "zebras": ZEBRAS, "walks": WALKS, "bumps": BUMPS, "routes": ROUTES, "spawns": SPAWNS, "bus_stops": {"bus": BUS_STOPS},
    # Busier and less like a timetable (2026-12-22): towngen.lively - respawning, varied drivers, per-run variety.
    "npc_extra": lively(1201, {"bus"}), "ped_vary": True, "npc_alt": True, "walk_loops": WALK_LOOPS, "loop_people": LOOP_PEOPLE,
    # 4.5 m, as Hela stan: a car turning right out of a side street then counts as that street's traffic where the
    # main-road car looks for it. At 5.5 m it passed 2.3 m from that point, outside the 2 m, so neither gave way;
    # the old fixed timetable never brought the two together, the varied one did (2026-12-22, 0.5 m apart).
    "right_turn_radius": 4.5,
})
out = sys.argv[1] if len(sys.argv) > 1 else "packages/sim-contracts/tracks/track.town.storgatan.001.json"
with open(out, "w") as f: f.write(json.dumps(track, ensure_ascii=False, indent=2) + "\n")
