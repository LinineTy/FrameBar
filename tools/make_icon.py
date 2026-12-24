from PIL import Image, ImageDraw, ImageFilter
import os, sys
from pathlib import Path

ASSETS = Path(__file__).resolve().parent.parent / "assets"

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# Rounded tile with a warm graphite gradient.
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle((44, 44, S-44, S-44), radius=240, fill=255)
base = Image.new("RGBA", (S, S), (0, 0, 0, 0))
px = base.load()
for y in range(S):
    t = y / (S - 1)
    r = int(31 * (1-t) + 10 * t)
    g = int(30 * (1-t) + 10 * t)
    b = int(32 * (1-t) + 12 * t)
    for x in range(S):
        px[x, y] = (r, g, b, 255)
img.paste(base, (0, 0), mask)
d = ImageDraw.Draw(img)
# Inner highlight and rim
d.rounded_rectangle((56, 58, S-56, S-58), radius=230, outline=(255, 244, 225, 30), width=8)

# Ambient amber glow behind the signal bars.
glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
gd = ImageDraw.Draw(glow)
gd.ellipse((120, 250, 800, 830), fill=(255, 194, 112, 74))
glow = glow.filter(ImageFilter.GaussianBlur(150))
img = Image.alpha_composite(img, glow)
d = ImageDraw.Draw(img)

# Three ascending bars, the last one brightest. Warm signal on graphite.
bars = [(228, 576, 336, 748, 172), (408, 444, 516, 748, 188), (588, 300, 696, 748, 204)]
for i, (x0, y0, x1, y1, rad) in enumerate(bars):
    col = [(210, 158, 90, 255), (231, 182, 108, 255), (255, 205, 122, 255)][i]
    d.rounded_rectangle((x0, y0, x1, y1), radius=rad//2, fill=col)
# Bright highlight on the final bar
hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(hl).rounded_rectangle((604, 322, 636, 606), radius=16, fill=(255, 247, 229, 54))
img = Image.alpha_composite(img, hl)

# Small warm pulse dot in the upper-right corner.
d = ImageDraw.Draw(img)
d.ellipse((730, 192, 808, 270), fill=(255, 222, 166, 255))
d.ellipse((750, 212, 788, 250), fill=(18, 17, 17, 255))

img.save(str(ASSETS / "FrameBar-1024.png"))
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
img.save(str(ASSETS / "FrameBar.ico"), format="ICO", sizes=[(s, s) for s in sizes])
print("saved icon", os.path.getsize(str(ASSETS / "FrameBar.ico")))
