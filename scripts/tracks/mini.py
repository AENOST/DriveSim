#!/usr/bin/env python3
"""Generates the three small tracks the driving course starts with (2026-12-15):

    packages/sim-contracts/tracks/track.mini.rondell.001.json       c1 "Rondellen"               light traffic
    packages/sim-contracts/tracks/track.mini.rondelltre.001.json   c2 "Rondell med tre avfarter" more traffic
    packages/sim-contracts/tracks/track.mini.kvarteret.001.json     c3 "Kvarteret"

Run from the repo root:  python3 scripts/tracks/mini.py   then copy the three files to
apps/unity/Assets/StreamingAssets/tracks/ (npm test checks the copies match).

Why: the course's first lessons ran on the hand-made sample tracks (track.roundabout.*.001, track.town.block.001),
which have one-way lanes drawn as single strips and a handful of scripted cars all going one way. Kirill: "there are
other cars on the street but the traffic is one-sided" - he wants oncoming traffic, more of it, and roads that look
two-way. These are built with the same generator as Storgatan (towngen.py): two-way 9 m streets with a dashed centre
line, cars driving routes both ways through the junctions and round the ring, and every rule citing a sourced fact.
The sample tracks are kept unchanged: the SimCore tests and replay fixtures are pinned to them.
"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from towngen import build, lively, E, N, Wd, S

ROUNDABOUT_GOALS = ["rf.trafikregler.korfalt.hoger", "rf.trafikregler.mote.hoger",
                    "rf.trafikregler.cirkulationsplats.vajningsplikt", "rf.trafikregler.cirkulationsplats.motsols",
                    "rf.trafikregler.vagmarken.c31-hastighetsbegransning"]


def walks(*lines):
    """People on the pavements, back and forth: life beside the road. They never cross it, so nothing new is asked of a
    beginner. (id, from, to, km/h, first walk, period)"""
    return [("walk_" + i, [p, q], kmh, t0, per) for i, p, q, kmh, t0, per in lines]

P = 7.5   # the middle of a street to the middle of its pavement


def roundabout(track_id, title, spawns, seed, respawn):
    """A crossroads with a roundabout in the middle: four two-way arms, 40 km/h. The learner starts on the west arm."""
    streets = {
        "vagen": dict(horizontal=True, at=0.0, ext=(-240.0, 240.0), kmh=40),
        "tvargatan": dict(horizontal=False, at=0.0, ext=(-200.0, 200.0), kmh=40),
    }
    junctions = {"r": ((0.0, 0.0), ("vagen", "tvargatan"), {E, N, Wd, S}, "roundabout", set())}
    # Every arm has cars coming in and going out, so whichever exit the instructor asks for there is traffic coming
    # the other way. Nothing starts on the learner's own lane (west arm, eastbound): it would start in their boot.
    routes = {
        "e_w": [("vagen", Wd, None)],                          # straight through, towards the learner: oncoming
        "e_n": [("vagen", Wd, "r"), ("tvargatan", N, None)],
        "e_s": [("vagen", Wd, "r"), ("tvargatan", S, None)],
        "n_s": [("tvargatan", S, None)],
        "n_w": [("tvargatan", S, "r"), ("vagen", Wd, None)],
        "n_e": [("tvargatan", S, "r"), ("vagen", E, None)],
        "s_n": [("tvargatan", N, None)],
        "s_e": [("tvargatan", N, "r"), ("vagen", E, None)],
        "s_w": [("tvargatan", N, "r"), ("vagen", Wd, None)],
    }
    return build({
        "id": track_id, "version": 2, "title": title, "learning_goals": ROUNDABOUT_GOALS,
        "streets": streets, "junctions": junctions, "signals": {}, "start": ("vagen", E),
        "zebras": [], "bumps": [], "routes": routes, "spawns": spawns, "bus_stops": {},
        # Livelier (2026-12-22): cars come back, on another way if they like, each with its own habits, differently per
        # run. Every arm still has cars both ways. 4.5 m right turns: see storgatan.py.
        "npc_extra": lively(seed, set(), respawn), "npc_alt": True, "ped_vary": True, "right_turn_radius": 4.5,
        "walks": walks(
            ("w1", (-200, P), (-60, P), 4.5, 2, 116), ("w2", (-60, -P), (-170, -P), 4, 9, 104), ("e1", (50, P), (180, P), 4.5, 5, 108),
            ("e2", (200, -P), (70, -P), 4, 12, 122), ("n1", (P, 50), (P, 160), 4.5, 3, 92), ("n2", (-P, 170), (-P, 60), 4, 7, 104),
            ("s1", (P, -160), (P, -50), 4.5, 6, 92), ("s2", (-P, -60), (-P, -170), 4, 11, 104)),
    })


def kvarteret():
    """One town block: two streets across, two along, four junctions where the side street gives way (B1)."""
    streets = {
        "storgatan": dict(horizontal=True, at=0.0, ext=(-260.0, 260.0), kmh=40),
        "norra": dict(horizontal=True, at=130.0, ext=(-260.0, 260.0), kmh=40),
        "vastra": dict(horizontal=False, at=-90.0, ext=(-130.0, 260.0), kmh=40),
        "ostra": dict(horizontal=False, at=90.0, ext=(-130.0, 260.0), kmh=40),
    }
    junctions = {   # id: (centre, streets, arms present, kind, arms that give way)
        "k1": ((-90.0, 0.0), ("storgatan", "vastra"), {E, N, Wd, S}, "priority", {N, S}),
        "k2": ((90.0, 0.0), ("storgatan", "ostra"), {E, N, Wd, S}, "priority", {N, S}),
        "k3": ((-90.0, 130.0), ("norra", "vastra"), {E, N, Wd, S}, "priority", {E, Wd}),
        "k4": ((90.0, 130.0), ("norra", "ostra"), {E, N, Wd, S}, "priority", {N, S}),
    }
    routes = {
        "st_w": [("storgatan", Wd, None)],                                     # oncoming on the learner's street
        "st_w_n": [("storgatan", Wd, "k2"), ("ostra", N, None)],
        "st_w_s": [("storgatan", Wd, "k1"), ("vastra", S, None)],
        "ny_e": [("norra", E, None)],
        "ny_w": [("norra", Wd, None)],
        "ny_s": [("norra", Wd, "k4"), ("ostra", S, "k2"), ("storgatan", Wd, None)],
        "va_n": [("vastra", N, None)],
        "va_s": [("vastra", S, "k1"), ("storgatan", E, None)],
        "os_n": [("ostra", N, "k4"), ("norra", Wd, None)],
        "os_s": [("ostra", S, None)],
    }
    spawns = {
        "st_w": [0, 22, 50, 81, 112, 146, 180, 215], "st_w_n": [10, 95, 175], "st_w_s": [36, 128, 205],
        "ny_e": [2, 45, 92, 140, 190], "ny_w": [14, 63, 118, 170, 222], "ny_s": [30, 150],
        "va_n": [6, 58, 116, 178], "va_s": [24, 88, 160, 228], "os_n": [12, 74, 138, 200], "os_s": [40, 104, 166],
    }
    return build({
        "id": "track.mini.kvarteret.001", "version": 2,
        "title": {"sv": "Kvarteret – svängar och väjningsplikt med mötande trafik",
                  "en": "The block – turns and give way, with oncoming traffic"},
        "learning_goals": ["rf.trafikregler.korfalt.hoger", "rf.trafikregler.mote.hoger", "rf.trafikregler.svangning.forvissa",
                           "rf.trafikregler.svangning.vanstersvang", "rf.trafikregler.vagmarken.b1-vajningsplikt",
                           "rf.trafikregler.vagmarken.c31-hastighetsbegransning"],
        "streets": streets, "junctions": junctions, "signals": {}, "start": ("storgatan", E),
        "zebras": [], "bumps": [], "routes": routes, "spawns": spawns, "bus_stops": {},
        # Livelier (2026-12-22): cars come back, on another way if they like, each with its own habits, differently per
        # run. Every arm still has cars both ways. 4.5 m right turns: see storgatan.py.
        "npc_extra": lively(303, set()), "npc_alt": True, "ped_vary": True, "right_turn_radius": 4.5,
        "walks": walks(
            ("st1", (-60, P), (60, P), 4.5, 2, 100), ("st2", (50, -P), (-60, -P), 4, 8, 104), ("st3", (-230, P), (-120, P), 4.5, 5, 92),
            ("st4", (120, -P), (230, -P), 4, 12, 104), ("no1", (-60, 130 - P), (60, 130 - P), 4.5, 4, 100), ("no2", (120, 130 + P), (230, 130 + P), 4, 9, 104),
            ("va1", (-90 - P, 30), (-90 - P, 100), 4.5, 3, 60), ("va2", (-90 + P, 230), (-90 + P, 160), 4, 7, 66),
            ("os1", (90 + P, 30), (90 + P, 100), 4.5, 6, 60), ("os2", (90 - P, -110), (90 - P, -30), 4, 10, 76)),
    })


LIGHT = {"e_w": [0, 30, 66, 104, 150, 200], "e_n": [48, 170], "e_s": [86], "n_s": [8, 96, 186], "n_w": [40, 130],
         "n_e": [64, 210], "s_n": [20, 110, 196], "s_e": [56, 140], "s_w": [78, 224]}
BUSY = {"e_w": [0, 16, 34, 55, 77, 98, 122, 148, 175, 204], "e_n": [24, 90, 160], "e_s": [44, 120, 214],
        "n_s": [4, 40, 80, 118, 158, 198], "n_w": [22, 66, 140, 220], "n_e": [52, 104, 182],
        "s_n": [12, 50, 92, 132, 170, 212], "s_e": [30, 74, 150], "s_w": [60, 112, 190]}

OUT = "packages/sim-contracts/tracks/"
tracks = [
    roundabout("track.mini.rondell.001", {"sv": "Rondellen – en rondell med trafik åt alla håll",
                                          "en": "The roundabout – one roundabout with traffic every way"}, LIGHT, 301, (60, 140)),
    roundabout("track.mini.rondelltre.001", {"sv": "Rondell med tre avfarter – mer trafik åt alla håll",
                                              "en": "Roundabout with three exits – more traffic every way"}, BUSY, 302, (15, 45)),
    kvarteret(),
]
for t in tracks:
    path = os.path.join(OUT, t["id"] + ".json")
    with open(path, "w") as f: f.write(json.dumps(t, ensure_ascii=False, indent=2) + "\n")
    print("%s: %d road users, %d signs" % (path, len(t["npcs"]), len(t["map"].get("signs", []))))
