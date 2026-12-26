"""Puts icon.png (white on black) into BF1-Bots-Extra/files/Juggernaut.cs as the alpha of the class icon in the game's sizes.

Usage: python icon.py [preview.png]        Needs Pillow, numpy and OpenCV.
Small icons (24 and 16 pixels) get a thinner shield and a larger skull. The order of the sizes is that of Icon in Juggernaut.cs.
"""
import base64
import re
import sys
import zlib
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parents[1] / "BF1-Bots-Extra/files/Juggernaut.cs"
# size: where the shield of the Sentry lies in its icon of this size (left, right, top, bottom), small drawing or not
SIZES = {96: (10, 86, 9, 94, False), 48: (5, 43, 4, 47, False), 40: (4, 36, 3, 39, False), 24: (2, 22, 2, 24, True), 16: (2, 14, 2, 16, True)}


def drawings():
    mask = (np.array(Image.open(HERE / "icon.png").convert("L")) > 127).astype("uint8")
    count, labels, stats, _ = cv2.connectedComponentsWithStats(mask)
    if count != 3:
        raise SystemExit(f"expected a shield and a skull, found {count - 1} parts")
    shield, skull = sorted((1, 2), key=lambda i: -stats[i][2])
    x, y, w, h = stats[shield][:4]
    ring, head = labels[y:y + h, x:x + w] == shield, labels[y:y + h, x:x + w] == skull
    around = np.pad(ring.astype("uint8"), 1)
    cv2.floodFill(around, None, (0, 0), 2)
    inside = np.pad((around[1:-1, 1:-1] != 2).astype("uint8"), 1)
    thin = (inside > 0) & (cv2.distanceTransform(inside, cv2.DIST_L2, 5) <= 90)
    sx, sy, sw, sh = cv2.boundingRect(head.astype("uint8"))
    larger = Image.fromarray((head[sy:sy + sh, sx:sx + sw] * 255).astype("uint8")).resize((int(sw * 1.15), int(sh * 1.15)), Image.LANCZOS)
    canvas = Image.new("L", (int(w), int(h)))
    canvas.paste(larger, ((w - larger.size[0]) // 2, sy + sh // 2 - larger.size[1] // 2 - 10))
    return ring | head, thin[1:-1, 1:-1] | (np.array(canvas) > 127)


def draw(mask, size, left, right, top, bottom):
    big = Image.new("L", (size * 16, size * 16))
    icon = Image.fromarray((mask * 255).astype("uint8")).resize(((right - left) * 16, (bottom - top) * 16), Image.LANCZOS)
    big.paste(icon, (left * 16, top * 16))
    return big.resize((size, size), Image.BOX)


def main():
    full, small = drawings()
    icons = [draw(small if row[4] else full, size, *row[:4]) for size, row in SIZES.items()]
    pack = zlib.compressobj(9, zlib.DEFLATED, -15)
    text = base64.b64encode(pack.compress(b"".join(i.tobytes() for i in icons)) + pack.flush()).decode()
    rows = " +\r\n".join(f'        "{text[i:i + 160]}"' for i in range(0, len(text), 160))
    code = SOURCE.read_bytes().decode("utf-8")
    new, count = re.subn(r"(const string IconData =\r\n).*?;", lambda m: m.group(1) + rows + ";", code, count=1, flags=re.S)
    if count != 1:
        raise SystemExit("IconData was not found in Juggernaut.cs")
    SOURCE.write_bytes(new.encode("utf-8"))
    if len(sys.argv) == 2:
        sheet = Image.new("L", (1000, 200), 45)
        for i, icon in enumerate(icons):
            shown = icon.resize((192, 192), Image.NEAREST)
            sheet.paste(255, (i * 200, 4), shown)
        sheet.save(sys.argv[1])
    print(f"icon ok: {len(text)} characters")


if __name__ == "__main__":
    main()
