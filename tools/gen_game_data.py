#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Build game.json for the wish exporter from Snap.Metadata JSON.

Output schema (one file, ~200 KB):
{
  "generatedFrom": {"repo": ..., "commit": ...},
  "items": {
     "10000002": {"name":"Kamisato Ayaka","nameZh":"神里绫华","kind":"character","rarity":5,"key":"KamisatoAyaka","icon":"UI_AvatarIcon_Ayaka"},
     "15501":   {"name":"Skyward Harp","nameZh":"天空之翼","kind":"weapon","rarity":5,"key":"SkywardHarp","icon":"UI_EquipIcon_Bow_Dvalin"}
  },
  "banners": [
     {"name":"神里绫华","nameEn":"Kamisato Ayaka","version":"2.6","phase":1,"from":1650247200000,"to":1652019000000,
      "type":301,"up5":[10000002],"up4":[...]}
  ],
  "standard": [10000002, ...],          // standard-pool five-stars, by item id (5-star pool + beginner)
  "poolOfType": {"100":"novice","200":"standard","301":"character","302":"weapon","400":"character","500":"chronicled"},
  "hardPity": {"character":90,"weapon":80,"chronicled":90,"standard":90,"novice":20}
}
"""
import json, os, sys, hashlib, datetime

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Snap.Metadata", "Genshin")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "out", "game.json")
COMMIT = "5acafba64ecff932bd4130bb9d546b9c5f434dac"
TZ = datetime.timezone(datetime.timedelta(hours=8))


def load(path):
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)


def good_key(name: str) -> str:
    """Genshin Optimizer's nameToKey, same as Moongazer's datagen."""
    cleaned = "".join(c for c in name if c.isalnum() or c == " ")
    return "".join(part[:1].upper() + part[1:] for part in cleaned.split(" ") if part)


def parse_time(text: str) -> int:
    """ISO 8601 with offset -> unix ms."""
    return int(datetime.datetime.fromisoformat(text).timestamp() * 1000)


def main():
    chs_weapons = load(os.path.join(ROOT, "CHS", "Weapon.json"))
    en_weapons = load(os.path.join(ROOT, "EN", "Weapon.json"))
    en_by_id = {w["Id"]: w for w in en_weapons}

    items = {}
    for w in chs_weapons:
        en = en_by_id.get(w["Id"])
        if not en:
            continue
        items[str(w["Id"])] = {
            "name": en["Name"],
            "nameZh": w["Name"],
            "kind": "weapon",
            "rarity": int(w["RankLevel"]),
            "key": good_key(en["Name"]),
            "icon": w.get("Icon", ""),
        }

    avatar_dir = os.path.join(ROOT, "CHS", "Avatar")
    en_avatar_dir = os.path.join(ROOT, "EN", "Avatar")
    for fn in sorted(os.listdir(avatar_dir)):
        if not fn.endswith(".json"):
            continue
        a = load(os.path.join(avatar_dir, fn))
        en = load(os.path.join(en_avatar_dir, fn)) if os.path.exists(os.path.join(en_avatar_dir, fn)) else None
        name_en = (en or {}).get("Name") or a.get("Name")
        name_zh = a.get("Name")
        if not name_zh or not name_en:
            continue
        items[fn[:-5]] = {
            "name": name_en,
            "nameZh": name_zh,
            "kind": "character",
            "rarity": int(a.get("RankLevel") or 0),
            "key": good_key(name_en),
            "icon": a.get("Icon", ""),
        }

    banners = []
    chs_events = load(os.path.join(ROOT, "CHS", "GachaEvent.json"))
    en_events = load(os.path.join(ROOT, "EN", "GachaEvent.json"))
    # 角色文件的 RankLevel 不可靠（没有星级字段），从卡池的 UP 列表反推：
    # 出现在 UpOrangeList 的是五星，UpPurpleList 的是四星。
    rarity_from_banner = {}
    for row in chs_events:
        for i in row.get("UpOrangeList") or []:
            rarity_from_banner.setdefault(int(i), 5)
        for i in row.get("UpPurpleList") or []:
            rarity_from_banner.setdefault(int(i), 4)
    for key, item in items.items():
        if item["kind"] == "character" and item["rarity"] == 0:
            item["rarity"] = rarity_from_banner.get(int(key), 4)

    # Pair by (Version, Order, Type, From): the two files hold the same rows.
    en_index = {}
    for row in en_events:
        en_index[(row.get("Version"), row.get("Order"), row.get("Type"), row.get("From"))] = row
    missing = 0
    for row in chs_events:
        if row.get("Type") not in (100, 200, 301, 302, 400, 500):
            continue
        key = (row.get("Version"), row.get("Order"), row.get("Type"), row.get("From"))
        en = en_index.get(key)
        if not en:
            missing += 1
        up5 = [int(i) for i in (row.get("UpOrangeList") or []) if str(i) in items]
        up4 = [int(i) for i in (row.get("UpPurpleList") or []) if str(i) in items]
        banners.append({
            "name": row.get("Name"),
            "nameEn": (en or {}).get("Name") or row.get("Name"),
            "version": str(row.get("Version")),
            "phase": int(row.get("Order") or 1),
            "from": parse_time(row["From"]),
            "to": parse_time(row["To"]),
            "type": int(row.get("Type")),
            "up5": up5,
            "up4": up4,
        })
    banners.sort(key=lambda b: (b["from"], b["type"]))

    # The standard pool's five-stars: Moongazer keeps this list in its manual data.
    standard_names = [
        "Diluc", "Jean", "Qiqi", "Mona", "Keqing", "Tighnari", "Dehya",
        "Skyward Blade", "Skyward Harp", "Skyward Atlas", "Skyward Pride",
        "Skyward Spine", "Lost Prayer to the Sacred Winds", "Primordial Jade Winged-Spear",
        "Amos' Bow", "Aquila Favonia", "Wolf's Gravestone", "The Unforged",
    ]
    by_name = {v["name"]: int(k) for k, v in items.items()}
    standard = [by_name[n] for n in standard_names if n in by_name]

    # 圣遗物套装：GOOD 的 setKey 是英文名去掉空格标点；中文名与图标来自 ReliquarySet。
    chs_sets = load(os.path.join(ROOT, "CHS", "ReliquarySet.json"))
    en_sets = {s["SetId"]: s for s in load(os.path.join(ROOT, "EN", "ReliquarySet.json"))}
    artifact_sets = {}
    for s in chs_sets:
        en = en_sets.get(s["SetId"])
        if not en:
            continue
        artifact_sets[good_key(en["Name"])] = {
            "name": en["Name"],
            "nameZh": s["Name"],
            "icon": s.get("Icon", ""),
        }

    out = {
        "generatedFrom": {"repo": "SnapHutaoRemasteringProject/Snap.Metadata", "commit": COMMIT},
        "items": items,
        "banners": banners,
        "standard": standard,
        "artifactSets": artifact_sets,
        "poolOfType": {"100": "novice", "200": "standard", "301": "character", "302": "weapon", "400": "character", "500": "chronicled"},
        "hardPity": {"character": 90, "weapon": 80, "chronicled": 90, "standard": 90, "novice": 20},
    }
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, ensure_ascii=False, separators=(",", ":"))
    size = os.path.getsize(OUT)
    print(f"items={len(items)} characters={sum(1 for v in items.values() if v['kind']=='character')} "
          f"weapons={sum(1 for v in items.values() if v['kind']=='weapon')} banners={len(banners)} "
          f"standard={len(standard)} missingEn={missing} bytes={size}")
    print("sha256=" + hashlib.sha256(open(OUT, "rb").read()).hexdigest())


if __name__ == "__main__":
    main()
