#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""生成星铁卡池数据（Wish.Core/hsr-banners.json）。

数据来源：
  1. 版本/半场/起止时间/池名/UP —— StarRail-plugin 的 utils/gatcha/poolData.js
     （上游由 miao-plugin 的 poolDetailSr 生成；这里取 2026-10 的版本，
      4.7 由官方公告人工补录）。
  2. gacha_id -> 池名/UP —— DimbreathBot/TurnBasedGameData 的
     ExcelOutput/GachaBasicInfo.json + TextMap/TextMapCHS.json
     + AvatarConfig / EquipmentConfig（UP 五星角色/光锥名）。

用法：
  python tools/gen_hsr_banners.py            # 缺文件时自动下载（走 HSR_PROXY）
  python tools/gen_hsr_banners.py --no-net   # 只用 tools/.hsr-cache 里的缓存

代理：默认 socks5h://127.0.0.1:7890，可用环境变量 HSR_PROXY 覆盖。
"""

from __future__ import annotations

import argparse
import html
import json
import os
import re
import subprocess
import sys
from datetime import datetime, timedelta, timezone

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CACHE = os.path.join(ROOT, "tools", ".hsr-cache")
OUT = os.path.join(ROOT, "src", "Wish.Core", "hsr-banners.json")

PROXY = os.environ.get("HSR_PROXY", "socks5h://127.0.0.1:7890")
TZ = timezone(timedelta(hours=8))

SOURCES = {
    "poolData.js": "https://raw.githubusercontent.com/TsukinaKasumi/StarRail-plugin/master/utils/gatcha/poolData.js",
    "GachaBasicInfo.json": "https://raw.githubusercontent.com/DimbreathBot/TurnBasedGameData/main/ExcelOutput/GachaBasicInfo.json",
    "AvatarConfig.json": "https://raw.githubusercontent.com/DimbreathBot/TurnBasedGameData/main/ExcelOutput/AvatarConfig.json",
    "EquipmentConfig.json": "https://raw.githubusercontent.com/DimbreathBot/TurnBasedGameData/main/ExcelOutput/EquipmentConfig.json",
    "TextMapCHS.json": "https://raw.githubusercontent.com/DimbreathBot/TurnBasedGameData/main/TextMap/TextMapCHS.json",
}

# 官方公告补录：4.7 上半 2026/11/11 06:00 ~ 2026/12/02 11:59，
# 下半 2026/12/02 12:00 ~ 2026/12/22 15:00（版本 12/23 06:00 结束）。
MANUAL_PHASES = [
    {
        "version": "4.7",
        "half": "上半",
        "from": "2026-11-11 06:00:00",
        "to": "2026-12-02 11:59:59",
        "poolName": "愚戏众星",
        "char5": ["星神★阿哈", "银狼"],
        "weapon5": ["当第一声『阿哈』响起", "欢迎来到银河城"],
    },
    {
        "version": "4.7",
        "half": "下半",
        "from": "2026-12-02 12:00:00",
        "to": "2026-12-22 15:00:00",
        "poolName": "铭心之萃",
        "char5": [],
        "weapon5": [],
    },
]


def ensure_file(name: str, net: bool) -> str:
    os.makedirs(CACHE, exist_ok=True)
    path = os.path.join(CACHE, name)
    if os.path.exists(path) and os.path.getsize(path) > 1000:
        return path
    if not net:
        sys.exit(f"缺少缓存文件 {path}，去掉 --no-net 重跑")
    url = SOURCES[name]
    tmp = path + ".part"
    cmd = ["curl.exe" if os.name == "nt" else "curl", "-sSL", "--fail", "-m", "300",
           "--proxy", PROXY, "-o", tmp, url]
    print(f"下载 {name} …", flush=True)
    subprocess.run(cmd, check=True)
    os.replace(tmp, path)
    return path


def parse_pool_data(path: str) -> list[dict]:
    text = open(path, encoding="utf-8").read()
    start = text.index("[")
    body = text[start:text.rindex("]") + 1]
    body = re.sub(r"(?m)^\s*([A-Za-z_]\w*)\s*:", lambda m: '"%s":' % m.group(1), body)
    body = body.replace("'", '"')
    body = re.sub(r",\s*([}\]])", r"\1", body)
    return json.loads(body)


def to_ms(text: str) -> int:
    dt = datetime.strptime(text, "%Y-%m-%d %H:%M:%S").replace(tzinfo=TZ)
    return int(dt.timestamp() * 1000)


def clean(text: str) -> str:
    text = re.sub(r"<[^>]+>", "", text or "")
    return html.unescape(text).replace("\xa0", " ").strip()


def build_phases(pool: list[dict]) -> list[dict]:
    phases: list[dict] = []
    seen = set()
    have = {(str(b.get("version", "")), b.get("half", "")) for b in pool}
    manual = [m for m in MANUAL_PHASES if (m["version"], m["half"]) not in have]
    raw = pool + manual
    for i, b in enumerate(raw, start=1):
        version = str(b.get("version", ""))
        half = b.get("half", "")
        key = f"{version}-{i}"
        if (version, half, b.get("poolName")) in seen:
            continue
        seen.add((version, half, b.get("poolName")))
        phases.append({
            "key": key,
            "version": version,
            "half": half,
            "type": int(b["gachaType"]) if b.get("gachaType") else 0,
            "name": clean(b.get("poolName", "")),
            "from": to_ms(b["from"]),
            "to": to_ms(b["to"]),
            "char5": [clean(x) for x in (b.get("char5") or [])],
            "weapon5": [clean(x) for x in (b.get("weapon5") or [])],
        })
    phases.sort(key=lambda p: (p["from"], p["type"]))
    return phases


PREFAB_ID = re.compile(r"_(\d+)\.prefab$")

# 联动角色不在 AvatarConfig 里（客户端单独打包），按联动池顺序补名字。
COLLAB_AVATARS = {
    "5001": "Saber",
    "5002": "Archer",
    "5003": "远坂凛",
    "5004": "吉尔伽美什",
}


def build_banners(gacha: list[dict], textmap: dict, avatars: dict, weapons: dict) -> dict:
    def tm(node) -> str:
        if not isinstance(node, dict):
            return ""
        return clean(textmap.get(str(node.get("Hash")), ""))

    avatar_names = {int(a["AvatarID"]): tm(a.get("AvatarName")) for a in avatars}
    weapon_names = {int(e["EquipmentID"]): tm(e.get("EquipmentName")) for e in weapons}

    type_map = {
        "Normal": 1,
        "Newbie": 2,
        "AvatarUp": 11,
        "WeaponUp": 12,
        "CollaborationAvatarUp": 21,
        "CollaborationWeaponUp": 22,
    }

    banners: dict[str, dict] = {}
    for e in gacha:
        gid = str(e.get("GachaID", ""))
        kind = e.get("GachaType", "")
        if not gid or kind not in type_map:
            continue
        up: list[str] = []
        m = PREFAB_ID.search(e.get("PrefabPath", "") or "")
        if m:
            item_id = int(m.group(1))
            name = avatar_names.get(item_id) or weapon_names.get(item_id) or ""
            if name:
                up.append(name)
        if gid in COLLAB_AVATARS:
            up = [COLLAB_AVATARS[gid]]
        if type_map[kind] in (1, 2):
            up = []   # 常驻/新手池的 prefab 图标不是 UP
        banners[gid] = {
            "name": tm(e.get("PoolName")) or "跃迁",
            "type": type_map[kind],
            "up": up,
        }
    return banners


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--no-net", action="store_true", help="只用缓存")
    args = ap.parse_args()

    pool_path = ensure_file("poolData.js", not args.no_net)
    gacha_path = ensure_file("GachaBasicInfo.json", not args.no_net)
    avatar_path = ensure_file("AvatarConfig.json", not args.no_net)
    weapon_path = ensure_file("EquipmentConfig.json", not args.no_net)
    textmap_path = ensure_file("TextMapCHS.json", not args.no_net)

    pool = parse_pool_data(pool_path)
    phases = build_phases(pool)
    gacha = json.load(open(gacha_path, encoding="utf-8"))
    textmap = json.load(open(textmap_path, encoding="utf-8"))
    avatars = json.load(open(avatar_path, encoding="utf-8"))
    weapons = json.load(open(weapon_path, encoding="utf-8"))
    banners = build_banners(gacha, textmap, avatars, weapons)

    data = {
        "generatedFrom": "StarRail-plugin poolData (miao poolDetailSr) + DimbreathBot GachaBasicInfo/TextMap",
        "generatedAt": datetime.now(TZ).strftime("%Y-%m-%d %H:%M:%S"),
        "phases": phases,
        "banners": banners,
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)
        f.write("\n")
    print(f"写入 {OUT}: {len(phases)} 期卡池, {len(banners)} 个 gacha_id")


if __name__ == "__main__":
    main()
