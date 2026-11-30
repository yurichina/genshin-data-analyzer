#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Convert the old genshin-wish-export gacha-list JSON into UIGF v4 for testing.

usage: old_to_uigf.py <gacha-list.json> <game.json> <out.uigf.json> [--uid UID]
"""
import json
import sys

PREFIX = "https://raw.githubusercontent.com/Capybara-sea/moongazer"


def main():
    gacha_path, game_path, out_path = sys.argv[1:4]
    uid_override = None
    if "--uid" in sys.argv:
        uid_override = sys.argv[sys.argv.index("--uid") + 1]

    game = json.load(open(game_path, encoding="utf-8"))
    by_name = {}
    for item_id, item in game["items"].items():
        by_name.setdefault(item["nameZh"], item_id)
        by_name.setdefault(item["name"], item_id)
    by_name.pop("", None)

    data = json.load(open(gacha_path, encoding="utf-8"))
    uid = str(uid_override or data.get("uid") or "")
    records = []
    unknown = 0
    for gacha_type, rows in data.get("result", []):
        for row in rows:
            # 旧版工具的行有两种：4 列 [时间, 名字, 类型, 星级] 或 6 列（末尾是 gacha_type 与记录 id）。
            time_text, name, kind, rank = row[0], row[1], row[2], row[3]
            record_id = str(row[5]) if len(row) > 5 else None
            item_id = by_name.get(name, "")
            if not item_id:
                unknown += 1
            records.append({
                "uigf_gacha_type": "301" if str(gacha_type) == "400" else str(gacha_type),
                "gacha_type": str(gacha_type),
                "item_id": str(item_id),
                "count": "1",
                "time": time_text,
                "name": name,
                "item_type": kind,
                "rank_type": str(rank),
                # 旧版没写记录 id 的行：用时间 + 序号造一个稳定且单调的。
                "id": record_id or f"{int(__import__('datetime').datetime.strptime(time_text, '%Y-%m-%d %H:%M:%S').timestamp())}{len(records):06d}",
            })

    records.sort(key=lambda r: (r["time"], r["id"]))
    out = {
        "info": {
            "export_timestamp": 0,
            "export_app": "old-to-uigf-test",
            "export_app_version": "1",
            "version": "v4.0",
        },
        "hk4e": [{
            "uid": uid,
            "timezone": 8,
            "lang": "zh-cn",
            "list": records,
        }],
    }
    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, ensure_ascii=False, indent=1)
    print(f"uid={uid} records={len(records)} unknownItems={unknown} -> {out_path}")


if __name__ == "__main__":
    main()
