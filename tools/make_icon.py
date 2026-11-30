#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Draw the app icon (a crescent moon with a star) and write app.ico next to it.

usage: make_icon.py <out.ico>
"""
import math
import sys

from PIL import Image, ImageDraw

SIZE = 1024
BG_TOP = (27, 43, 74)
BG_BOTTOM = (15, 22, 38)
ACCENT = (127, 212, 255)
GOLD = (255, 201, 107)


def rounded_mask(size, radius):
    mask = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(mask)
    draw.rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return mask


def gradient(size):
    image = Image.new("RGB", (size, size))
    draw = ImageDraw.Draw(image)
    for y in range(size):
        t = y / (size - 1)
        color = tuple(round(a + (b - a) * t) for a, b in zip(BG_TOP, BG_BOTTOM))
        draw.line([(0, y), (size, y)], fill=color)
    return image


def star(draw, cx, cy, outer, inner, points=4, color=GOLD):
    coords = []
    for i in range(points * 2):
        angle = -math.pi / 2 + i * math.pi / points
        radius = outer if i % 2 == 0 else inner
        coords.append((cx + radius * math.cos(angle), cy + radius * math.sin(angle)))
    draw.polygon(coords, fill=color)


def main():
    out = sys.argv[1]
    image = gradient(SIZE)
    draw = ImageDraw.Draw(image)

    # 星点
    for x, y, r in [(170, 210, 5), (840, 300, 4), (760, 800, 5), (250, 760, 3), (600, 140, 3)]:
        draw.ellipse((x - r, y - r, x + r, y + r), fill=(255, 255, 255, 90))

    # 月牙：大圆减去偏移的小圆
    crescent = Image.new("L", (SIZE, SIZE), 0)
    cdraw = ImageDraw.Draw(crescent)
    cdraw.ellipse((240, 260, 800, 820), fill=255)
    cdraw.ellipse((430, 180, 990, 740), fill=0)
    image.paste(Image.new("RGB", (SIZE, SIZE), ACCENT), (0, 0), crescent.point(lambda v: v // 2 + 40))
    # 月牙的亮边
    edge = Image.new("L", (SIZE, SIZE), 0)
    edraw = ImageDraw.Draw(edge)
    edraw.ellipse((240, 260, 800, 820), outline=200, width=18)
    edraw.ellipse((430, 180, 990, 740), outline=0, width=36)
    image.paste(Image.new("RGB", (SIZE, SIZE), (200, 240, 255)), (0, 0), edge.point(lambda v: v // 3))

    star(draw, 700, 690, 110, 34, points=4)
    star(draw, 790, 560, 46, 15, points=4, color=(255, 255, 255))

    image.putalpha(rounded_mask(SIZE, 220))
    image.save(out, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print("wrote", out)


if __name__ == "__main__":
    main()
