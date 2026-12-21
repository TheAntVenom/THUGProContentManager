"""Draws the app's skateboard icon: app.ico, and images/icon.png for the README. Needs Pillow."""
import math
from PIL import Image, ImageDraw

GRIP, DECK, EDGE = (84, 196, 206), (240, 84, 56), (112, 30, 24)
TRUCK, WHEEL, RIM, HUB = (168, 174, 184), (255, 206, 84), (112, 76, 12), (112, 76, 12)


def draw(size):
    n = 2048 if size > 48 else size * 32       # drawn big, then shrunk for smooth edges
    small = size <= 24                          # tiny sizes get a chunkier board
    im = Image.new("RGBA", (n, n))
    d = ImageDraw.Draw(im)
    a = math.radians(-22)                       # nose up

    def at(x, y):
        """From board space (-1..1, y down) to pixels, tilted."""
        return ((0.5 + (x * math.cos(a) - y * math.sin(a)) * 0.4) * n, (0.5 + (x * math.sin(a) + y * math.cos(a)) * 0.4) * n)

    def dot(x, y, r, fill):
        cx, cy = at(x, y)
        r *= n * 0.4
        d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=fill)

    def board(dy, thick, fill):
        """The side of a deck: flat in the middle, both ends curving up."""
        for i in range(1201):
            x = -1 + i / 600
            x *= 0.82
            bend = max(0.0, abs(x) - 0.44)
            dot(x, dy - 1.25 * bend ** 1.7, thick, fill)

    thick = 0.15 if small else 0.115
    wheel = 0.21 if small else 0.185
    top = -0.12
    for x in (-0.42, 0.42):                     # trucks
        d.polygon([at(x - 0.15, top), at(x + 0.15, top), at(x + 0.07, 0.24), at(x - 0.07, 0.24)], fill=TRUCK)
    board(top, thick + 0.028, EDGE)
    board(top, thick, DECK)
    board(top - thick * 0.55, thick * 0.45, GRIP)
    for x in (-0.42, 0.42):
        dot(x, 0.25, wheel + 0.03, RIM)
        dot(x, 0.25, wheel, WHEEL)
        if not small:
            dot(x, 0.25, wheel * 0.36, HUB)
    # centred, filling the square but for a thin edge
    x0, y0, x1, y1 = im.getbbox()
    r = max(x1 - x0, y1 - y0) / 2 * 1.02
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    return im.crop([round(v) for v in (cx - r, cy - r, cx + r, cy + r)]).resize((size, size), Image.LANCZOS)


sizes = [256, 128, 64, 48, 40, 32, 24, 20, 16]
frames = [draw(s) for s in sizes]
frames[0].save("app.ico", sizes=[(s, s) for s in sizes], append_images=frames[1:])
frames[0].save("images/icon.png")
