"""Generates the Dungeon Draft app icon: a tilted room card showing a torch-lit dungeon doorway.

Writes Assets/DungeonDraft/Icon/icon.png (full icon), icon_bg.png and icon_fg.png
(Android adaptive icon layers). Run: python3 tools/make_icon.py
"""
import math
import os

from PIL import Image, ImageDraw, ImageFilter

S = 1024
SS = 3
W = S * SS
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "DungeonDraft", "Icon")


def hexc(h, a=255):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (a,)


def lerp(a, b, t):
    return tuple(int(a[i] * (1 - t) + b[i] * t) for i in range(4))


def background():
    img = Image.new("RGBA", (W, W))
    d = ImageDraw.Draw(img)
    cx = cy = W / 2
    rmax = W * 0.75
    for r in range(int(rmax), 0, -6):
        t = r / rmax
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=lerp(hexc("#5A2E6E"), hexc("#140B1C"), min(1, t ** 0.8)))
    return img


def card(scale):
    """Card artwork on a transparent layer; scale shrinks it for the adaptive safe zone."""
    cw, ch = int(W * 0.56 * scale), int(W * 0.76 * scale)
    c = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    d = ImageDraw.Draw(c)
    rad = int(cw * 0.08)
    d.rounded_rectangle([0, 0, cw - 1, ch - 1], rad, fill=hexc("#E8B64A"))
    m = int(cw * 0.06)
    d.rounded_rectangle([m, m, cw - m, ch - m], int(rad * 0.7), fill=hexc("#2A1D2E"))
    # stone wall
    iw0, ih0, iw1, ih1 = m * 2, m * 2, cw - m * 2, ch - m * 2
    bh = int((ih1 - ih0) / 9)
    for row in range(9):
        y = ih0 + row * bh
        off = (row % 2) * int(cw * 0.09)
        x = iw0 - off
        while x < iw1:
            bw = int(cw * 0.18)
            d.rectangle([max(x, iw0) + 6, y + 6, min(x + bw, iw1) - 6, y + bh - 6], fill=hexc("#4A3B52"))
            x += bw
    # doorway arch with warm light inside
    dx0, dx1 = int(cw * 0.3), int(cw * 0.7)
    dtop, dbot = int(ch * 0.36), ih1
    ar = (dx1 - dx0) // 2
    glow = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.ellipse([dx0 - ar, dtop - ar // 2, dx1 + ar, dbot], fill=hexc("#FF9A3C", 120))
    glow = glow.filter(ImageFilter.GaussianBlur(cw * 0.06))
    c.alpha_composite(glow)
    d = ImageDraw.Draw(c)
    d.rectangle([dx0 - 14, dtop, dx1 + 14, dbot], fill=hexc("#6B5872"))
    d.ellipse([dx0 - 14, dtop - ar - 14, dx1 + 14, dtop + ar + 14], fill=hexc("#6B5872"))
    for y in range(dtop - ar, dbot):
        t = (y - (dtop - ar)) / (dbot - (dtop - ar))
        if y < dtop:
            half = math.sqrt(max(0, ar * ar - (dtop - y) ** 2))
        else:
            half = ar
        d.line([(cw / 2 - half, y), (cw / 2 + half, y)], fill=lerp(hexc("#FFD27A"), hexc("#B8441E"), t))
    # torches either side
    for tx in (int(cw * 0.17), int(cw * 0.83)):
        ty = int(ch * 0.42)
        d.rectangle([tx - 10, ty, tx + 10, ty + int(ch * 0.1)], fill=hexc("#5B3A1E"))
        d.ellipse([tx - 28, ty - 60, tx + 28, ty + 6], fill=hexc("#FF8C2A"))
        d.ellipse([tx - 14, ty - 38, tx + 14, ty + 2], fill=hexc("#FFE08A"))
    # gold gem at the top of the card
    gx, gy, gr = cw // 2, int(ch * 0.15), int(cw * 0.07)
    d.polygon([(gx, gy - gr), (gx + gr, gy), (gx, gy + gr), (gx - gr, gy)], fill=hexc("#E8B64A"))
    d.polygon([(gx, gy - gr // 2), (gx + gr // 2, gy), (gx, gy + gr // 2), (gx - gr // 2, gy)], fill=hexc("#7FE0FF"))
    return c


def place(layer, art, angle):
    art = art.rotate(angle, resample=Image.BICUBIC, expand=True)
    shadow = Image.new("RGBA", art.size, (0, 0, 0, 0))
    shadow.putalpha(art.getchannel("A").point(lambda a: int(a * 0.55)))
    shadow = shadow.filter(ImageFilter.GaussianBlur(W * 0.015))
    x = (W - art.width) // 2
    y = (W - art.height) // 2
    layer.alpha_composite(shadow, (x + int(W * 0.015), y + int(W * 0.025)))
    layer.alpha_composite(art, (x, y))
    return layer


def save(img, name):
    img.resize((S, S), Image.LANCZOS).save(os.path.join(OUT, name))


def main():
    os.makedirs(OUT, exist_ok=True)
    bg = background()
    full = place(bg.copy(), card(1.0), -8)
    save(full, "icon.png")
    save(bg, "icon_bg.png")
    fg = place(Image.new("RGBA", (W, W), (0, 0, 0, 0)), card(0.72), -8)
    save(fg, "icon_fg.png")


if __name__ == "__main__":
    main()
