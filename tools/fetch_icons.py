#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Download game item icons (Enka mirror) for the bundled item list.

usage: fetch_icons.py <game.json> <out-dir> [--proxy socks5h://127.0.0.1:7890]
Only 4/5-star items are fetched by default: 3-star filler is not worth 4 MB.
"""
import json
import os
import subprocess
import sys

ENKA = "https://enka.network/ui/"


def main():
    game_path, out_dir = sys.argv[1:3]
    proxy = None
    if "--proxy" in sys.argv:
        proxy = sys.argv[sys.argv.index("--proxy") + 1]
    os.makedirs(out_dir, exist_ok=True)
    game = json.load(open(game_path, encoding="utf-8"))
    items = [(int(k), v) for k, v in game["items"].items()]
    items = [(i, v) for i, v in items if v["rarity"] >= 4 and v["icon"]]
    print(f"items to fetch: {len(items)}")
    ok = 0
    skipped = 0
    failed = []
    for idx, (item_id, item) in enumerate(items, 1):
        name = item["icon"] + ".png"
        target = os.path.join(out_dir, name)
        if os.path.exists(target) and os.path.getsize(target) > 1000:
            skipped += 1
            continue
        cmd = ["curl.exe", "-sL", "--fail", "--max-time", "30", "-o", target, ENKA + name]
        if proxy:
            cmd[1:1] = ["-x", proxy]
        result = subprocess.run(cmd, capture_output=True)
        if result.returncode == 0 and os.path.exists(target) and os.path.getsize(target) > 1000:
            ok += 1
        else:
            if os.path.exists(target):
                os.remove(target)
            failed.append(name)
        if idx % 25 == 0:
            print(f"  {idx}/{len(items)} ok={ok} skipped={skipped} failed={len(failed)}", flush=True)
    print(f"done: ok={ok} skipped={skipped} failed={len(failed)}")
    if failed:
        print("failed:", ", ".join(failed[:20]))
    with open(os.path.join(out_dir, "missing.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(failed))


if __name__ == "__main__":
    main()
