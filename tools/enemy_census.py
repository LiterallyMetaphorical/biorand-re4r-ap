#!/usr/bin/env python3
"""Enemy roster census.

Runs headless fork generations and tallies what actually spawned, so enemy
preset curves get tuned against measurements instead of vibes. The output
log's enemy lines (EnemyModifier.LogEnemy) carry the final rolled kind and
health for every placement, which makes this a parser, not a pak reader.

Usage:
  python enemy_census.py --smoke                # parse-check against a log
  python enemy_census.py                        # full baseline sweep
  python enemy_census.py --scenario unstable-chaos --seeds 42
  python enemy_census.py --overrides my.json    # extra scenario from a
                                                # {key: value} override file
Outputs one JSON per run plus a combined summary table on stdout.
"""

from __future__ import annotations

import argparse
import collections
import json
import re
import subprocess
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
BASE_CONFIG = Path(__file__).resolve().parent / "census_base_config.json"

# The shipped launcher payload exe (current build, matches what testers run).
DEFAULT_EXE = Path(r"S:\Programs\GitHub\RE4R-AP-Launcher\assets\BioRand\biorand-re4r.exe")
DEFAULT_CACHE = Path.home() / "AppData" / "Local" / "RE4R-AP" / "biorand-cache"

# Crowd-key values per launcher preset, transcribed from
# EnemyConfigurationPresets.cs (launcher repo). Ratio keys deliberately NOT
# set here: today's shipped presets leave every ratio at catalog defaults,
# and measuring that inheritance is the point of the baseline sweep.
PRESETS: dict[str, dict[str, object]] = {
    "gentle-remix": {
        "extra-enemy-amount": 0.0, "enemy-multiplier": 1.0,
        "enemy-waves-probability": 0.0, "enemy-scale-probability": 0.0,
        "balanced-enemies": True, "nice-mendez-hill": True,
        "mendez-down-resistance": 0.0,
        "enemy-ratio-mendez_chase": 0.0, "enemy-ratio-mendez_2": 0.0,
    },
    "guided-variety": {
        "extra-enemy-amount": 0.10, "enemy-multiplier": 1.15,
        "enemy-waves-probability": 0.03, "enemy-waves-min": 2, "enemy-waves-max": 2,
        "enemy-scale-probability": 0.02, "balanced-enemies": True,
        "nice-mendez-hill": True, "mendez-down-resistance": 0.10,
        "enemy-ratio-mendez_chase": 0.0, "enemy-ratio-mendez_2": 0.0,
    },
    "village-siege": {
        "extra-enemy-amount": 0.25, "enemy-multiplier": 1.4,
        "enemy-waves-probability": 0.12, "enemy-waves-min": 2, "enemy-waves-max": 3,
        "enemy-scale-probability": 0.05, "balanced-enemies": True,
        "nice-mendez-hill": True, "mendez-down-resistance": 0.20,
        "enemy-ratio-mendez_chase": 0.0, "enemy-ratio-mendez_2": 0.0,
    },
    "relentless": {
        "extra-enemy-amount": 0.40, "enemy-multiplier": 1.75,
        "enemy-waves-probability": 0.25, "enemy-waves-min": 2, "enemy-waves-max": 4,
        "enemy-scale-probability": 0.10, "balanced-enemies": False,
        "nice-mendez-hill": False, "mendez-down-resistance": 0.40,
        "enemies-unleashed": True,
        "enemy-ratio-mendez_chase": 0.08, "enemy-ratio-mendez_2": 0.01,
    },
    "unstable-chaos": {
        "extra-enemy-amount": 0.60, "enemy-multiplier": 2.25,
        "enemy-variety": 35, "enemy-pack-max": 4,
        "enemy-waves-probability": 0.40, "enemy-waves-min": 3, "enemy-waves-max": 5,
        "enemy-scale-probability": 0.20, "balanced-enemies": False,
        "nice-mendez-hill": False, "mendez-down-resistance": 0.70,
        "enemies-unleashed": True,
        "enemy-ratio-mendez_chase": 0.08, "enemy-ratio-mendez_2": 0.01,
    },
}

# guid CTXID(...) <object name, may contain spaces> <stage> <x> <y> <z>
# <kind> <montage> [weapons...] <health|*> [parasite] <drop...>
ENEMY_LINE = re.compile(
    r"^\s+([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\s+"
    r"CTXID\([^)]*\)\s+(.+?)\s+(\d{5})\s+"
    r"(-?\d+\.\d)\s+(-?\d+\.\d)\s+(-?\d+\.\d)\s+(\S+)\s+(\d+)\s*(.*)$"
)

AREA_BY_STAGE_PREFIX = {"4": "village", "5": "castle", "6": "island"}

# The 36 ratio-slider classes (enemies.json: key == kind for all of them).
# Log lines with kinds outside this set are designed encounters, NPCs and
# arena bosses that randomization does not own; they are tallied separately.
ROSTER_KINDS = {
    "villager", "villager_range", "zealot", "zealot_shield", "zealot_range",
    "zealot_red", "soldier", "soldier_range", "soldier_shield", "colmillos",
    "super-colmillos", "novistador", "arana", "brute", "brute_hammer",
    "brute_jj", "brute_range", "brute_weapon", "armadura", "gold-armadura",
    "chainsaw", "chainsaw_mad", "garrador", "regenerador", "iron_maiden",
    "super_iron_maiden", "mendez_chase", "verdugo", "mendez_2", "krauser_1",
    "krauser_2", "pesanta", "u3", "sadler_human", "cow", "pig",
}


def parse_output_log(path: Path) -> list[dict]:
    enemies = []
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        m = ENEMY_LINE.match(line)
        if not m:
            continue
        guid, name, stage, _x, _y, _z, kind, _montage, rest = m.groups()
        tokens = rest.split()
        health = None
        for token in tokens:
            if token == "*":
                break
            if token.isdigit():
                health = int(token)
                break
        # Trailing provenance marker (fork 2026-08-16+): "rolled" = the
        # randomizer chose this identity, "kept" = preserved/unrandomized
        # vanilla. Older logs lack it; provenance stays None there.
        provenance = tokens[-1] if tokens and tokens[-1] in ("rolled", "kept") else None
        enemies.append({
            "guid": guid,
            "stage": stage,
            "area": AREA_BY_STAGE_PREFIX.get(stage[0], "other"),
            "kind": kind,
            "health": health,
            "provenance": provenance,
        })
    return enemies


def summarize(enemies: list[dict]) -> dict:
    roster = [e for e in enemies if e["kind"] in ROSTER_KINDS]
    other = collections.Counter(e["kind"] for e in enemies if e["kind"] not in ROSTER_KINDS)
    by_kind = collections.Counter(e["kind"] for e in roster)
    by_area_kind: dict[str, collections.Counter] = collections.defaultdict(collections.Counter)
    health: dict[str, list[int]] = collections.defaultdict(list)
    for e in roster:
        by_area_kind[e["area"]][e["kind"]] += 1
        if e["health"] is not None:
            health[e["kind"]].append(e["health"])
    rolled = collections.Counter(
        e["kind"] for e in roster if e["provenance"] == "rolled")
    kept = collections.Counter(
        e["kind"] for e in roster if e["provenance"] == "kept")
    return {
        "total": len(enemies),
        "roster_total": len(roster),
        "by_kind": dict(by_kind.most_common()),
        "by_kind_rolled": dict(rolled.most_common()),
        "by_kind_kept": dict(kept.most_common()),
        "by_area": {a: dict(c.most_common()) for a, c in sorted(by_area_kind.items())},
        "health": {
            k: {"min": min(v), "max": max(v), "mean": round(sum(v) / len(v))}
            for k, v in sorted(health.items()) if v
        },
        "non_roster": dict(other.most_common()),
    }


def run_generation(exe: Path, cache: Path, config: dict, seed: int, run_dir: Path) -> Path:
    run_dir.mkdir(parents=True, exist_ok=True)
    cfg_path = run_dir / "config.json"
    cfg_path.write_text(json.dumps(config, indent=1), encoding="utf-8")
    out_zip = run_dir / "out.zip"
    cmd = [str(exe), "generate",
           "-i", str(cache), "-o", str(out_zip),
           "--seed", str(seed), "--config", str(cfg_path)]
    # Logs extract to the process working directory (GenerateCommand).
    proc = subprocess.run(cmd, cwd=run_dir, capture_output=True, text=True, timeout=900)
    if proc.returncode != 0:
        raise RuntimeError(
            f"generate failed ({proc.returncode}) in {run_dir}:\n"
            f"{proc.stdout[-2000:]}\n{proc.stderr[-2000:]}")
    log = run_dir / "output_leon.log"
    if not log.exists():
        raise RuntimeError(f"no output_leon.log in {run_dir}")
    return log


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", type=Path, default=DEFAULT_EXE)
    ap.add_argument("--cache", type=Path, default=DEFAULT_CACHE)
    ap.add_argument("--out", type=Path, help="work/output directory (required unless --smoke)")
    ap.add_argument("--scenario", action="append",
                    help="scenario name(s) to run (default: baseline + all presets)")
    ap.add_argument("--seeds", type=lambda s: [int(x) for x in s.split(",")],
                    default=[4242, 71717])
    ap.add_argument("--overrides", type=Path,
                    help="JSON {key: value} applied on top of the base config as scenario 'custom'")
    ap.add_argument("--smoke", action="store_true",
                    help="only parse-check an existing log (repo root output_leon.log)")
    args = ap.parse_args()

    if args.smoke:
        log = REPO_ROOT / "output_leon.log"
        summary = summarize(parse_output_log(log))
        print(json.dumps(summary, indent=1)[:3000])
        return 0

    if not args.out:
        ap.error("--out is required unless --smoke")

    base = json.loads(BASE_CONFIG.read_text(encoding="utf-8"))
    base["random-enemies"] = True

    scenarios: dict[str, dict] = {"baseline-defaults": {}}
    scenarios.update(PRESETS)
    if args.overrides:
        scenarios["custom"] = json.loads(args.overrides.read_text(encoding="utf-8"))
    if args.scenario:
        scenarios = {k: v for k, v in scenarios.items() if k in set(args.scenario)}
        if not scenarios:
            print("no matching scenarios", file=sys.stderr)
            return 2

    results = {}
    for name, overrides in scenarios.items():
        for seed in args.seeds:
            run_dir = args.out / f"{name}_{seed}"
            config = dict(base)
            config.update(overrides)
            print(f"[census] {name} seed {seed} ...", flush=True)
            log = run_generation(args.exe, args.cache, config, seed, run_dir)
            summary = summarize(parse_output_log(log))
            results[f"{name}_{seed}"] = summary
            (run_dir / "census.json").write_text(
                json.dumps(summary, indent=1), encoding="utf-8")
            print(f"[census]   {summary['total']} enemies, "
                  f"top: {list(summary['by_kind'].items())[:5]}", flush=True)

    combined = args.out / "census_combined.json"
    combined.write_text(json.dumps(results, indent=1), encoding="utf-8")
    print(f"[census] combined -> {combined}")

    kinds = sorted({k for r in results.values() for k in r["by_kind"]})
    header = ["kind"] + list(results.keys())
    rows = [header]
    for kind in kinds:
        rows.append([kind] + [str(r["by_kind"].get(kind, 0)) for r in results.values()])
    widths = [max(len(row[i]) for row in rows) for i in range(len(header))]
    for row in rows:
        print("  ".join(cell.ljust(w) for cell, w in zip(row, widths)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
