from PIL import Image, ImageDraw, ImageFilter, ImageFont
import numpy as np, math, random
from pathlib import Path
import subprocess
import os

BASE = Path(__file__).resolve().parent.parent
TMP = BASE / "obj"
TMP.mkdir(exist_ok=True)
exe = os.environ.get("FRAMEBAR_PREVIEW_EXE", str(BASE / "dist" / "FrameBar.exe"))

THEMES = [
    ("graphite", "石墨余烬", "炭黑底、琥珀高光，经典暖色"),
    ("aurora", "极光青岚", "深海蓝底、冰青与远紫极光"),
    ("sakura", "樱雾暮色", "梅子暗底、玫瑰粉与蜜桃高光"),
    ("canopy", "松间晴岚", "冷杉绿底、叶脉黄绿与松石绿"),
    ("terminal", "终端夜绿", "近黑底、荧光绿与细扫描线"),
    ("paper", "晨纸朱砂", "暖米白纸感、朱砂红与墨褐字"),
    ("frost", "雾蓝清晨", "冷雾浅蓝、墨蓝字与湖光高光"),
    ("liquidglass", "液态玻璃", "澄透水蓝、弧面折射与流银高光"),
    ("frostedglass", "磨砂玻璃", "冰雾乳白、细砂漫射与霜边高光"),
]
theme_dir = TMP / "theme-previews"
theme_dir.mkdir(exist_ok=True)
for theme_id, _, _ in THEMES:
    subprocess.run(
        [exe, "--demo", "--theme", theme_id, "--preview", str(theme_dir / (theme_id + ".png"))],
        check=True,
    )

W, H = 1600, 600
# Original stylised dusk-ridge backdrop for the product preview.
y = np.linspace(0, 1, H)[:, None]
x = np.linspace(0, 1, W)[None, :]
# sky gradient: ink blue -> muted violet -> warm ember at the horizon
stops = [(0.0, (8, 13, 29)), (0.40, (27, 36, 66)), (0.62, (90, 70, 105)), (0.74, (208, 118, 100)), (0.80, (247, 170, 110))]
arr = np.zeros((H, W, 3), dtype=np.float64)
for i in range(len(stops)-1):
    t0, c0 = stops[i]; t1, c1 = stops[i+1]
    m = ((y >= t0) & (y <= t1))[:, 0]
    f = np.clip((y[m] - t0) / (t1 - t0), 0, 1)
    col = np.array(c0)[None, :] * (1 - f) + np.array(c1)[None, :] * f
    arr[m, :, :] = col[:, None, :]
# add subtle horizontal hue drift
arr[:, :, 0] += 10 * np.sin(x * math.pi)
arr[:, :, 2] += 8 * np.sin(x * 2.2 + 0.4)
arr = np.clip(arr, 0, 255).astype(np.uint8)
img = Image.fromarray(arr, 'RGB').convert('RGBA')
# stars
stars = Image.new('RGBA', (W, H), (0,0,0,0)); sd = ImageDraw.Draw(stars)
random.seed(42)
for i in range(170):
    sx = random.randint(0, W-1); sy = random.randint(0, int(H*0.45)); r = random.choice([1,1,1,2]); a = random.randint(35, 150)
    sd.ellipse((sx, sy, sx+r, sy+r), fill=(235, 224, 214, a))
img = Image.alpha_composite(img, stars)

# sun and halo
glow = Image.new('RGBA', (W, H), (0,0,0,0)); gd = ImageDraw.Draw(glow)
cx, cy, rad = 1110, 352, 82
for r, a in [(250, 12), (190, 20), (140, 35), (100, 60)]:
    gd.ellipse((cx-r, cy-r, cx+r, cy+r), fill=(255, 170, 105, a))
glow = glow.filter(ImageFilter.GaussianBlur(26))
img = Image.alpha_composite(img, glow)
sun = Image.new('RGBA', (W, H), (0,0,0,0)); snd = ImageDraw.Draw(sun)
snd.ellipse((cx-rad, cy-rad, cx+rad, cy+rad), fill=(255, 205, 148, 242))
img = Image.alpha_composite(img, sun.filter(ImageFilter.GaussianBlur(1.2)))

# Ridges, back to front.
def ridge(points, base, amp, color, rim=None, seed=1):
    rnd = random.Random(seed)
    pts = [(0, H)]
    n = 36
    waves = [rnd.uniform(0.3, 1.0) for _ in range(6)]
    for i in range(n+1):
        px = W * i / n
        py = base - amp * (0.50*math.sin(i*0.42+seed) + 0.30*math.sin(i*0.92+seed*2) + 0.20*math.sin(i*1.9+seed*3)) - rnd.uniform(-amp*0.08, amp*0.08)
        pts.append((px, py))
    pts.append((W, H))
    layer = Image.new('RGBA', (W, H), (0,0,0,0))
    ImageDraw.Draw(layer).polygon(pts, fill=color)
    if rim:
        ImageDraw.Draw(layer).line(pts[1:-1], fill=rim, width=2)
    return layer
for b, a, col, rim, sd in [(405, 78, (51, 47, 76, 255), (115, 78, 109, 100), 3),
                            (466, 96, (31, 35, 60, 255), (105, 76, 104, 85), 7),
                            (538, 108, (15, 23, 43, 255), (88, 64, 92, 75), 11),
                            (622, 120, (6, 12, 24, 255), None, 15)]:
    img = Image.alpha_composite(img, ridge(None, b, a, col, rim, sd))

# drifting mist at the horizon
mist = Image.new('RGBA', (W, H), (0,0,0,0)); md = ImageDraw.Draw(mist)
for i in range(16):
    yy = random.randint(385, 530); xx = random.randint(-200, W); ww = random.randint(200, 700); hh = random.randint(18, 60)
    md.ellipse((xx, yy, xx+ww, yy+hh), fill=(237, 162, 133, random.randint(7, 18)))
mist = mist.filter(ImageFilter.GaussianBlur(30))
img = Image.alpha_composite(img, mist)

# foreground pines at lower corners, very subdued
fg = Image.new('RGBA', (W, H), (0,0,0,0)); fd = ImageDraw.Draw(fg)
for side in [0, 1]:
    for i in range(8):
        bx = (50 + i*37) if side == 0 else (W - 46 - i*39)
        bh = 60 + (i % 4) * 26
        by = H + 6 - (i % 3) * 16
        fd.polygon([(bx, by), (bx-22, by-bh*0.48), (bx-11, by-bh*0.48), (bx-28, by-bh*0.78), (bx-12, by-bh*0.78), (bx, by-bh)], fill=(3, 9, 17, 255))
        fd.polygon([(bx, by), (bx+22, by-bh*0.48), (bx+11, by-bh*0.48), (bx+28, by-bh*0.78), (bx+12, by-bh*0.78), (bx, by-bh)], fill=(3, 9, 17, 255))
img = Image.alpha_composite(img, fg)

# Vignette
vig = Image.new('L', (W, H), 0); vd = ImageDraw.Draw(vig)
vd.ellipse((-W*0.25, -H*0.55, W*1.25, H*1.45), fill=255)
vig = vig.filter(ImageFilter.GaussianBlur(120))
black = Image.new('RGBA', (W, H), (0,0,0,255)); black.putalpha(Image.eval(vig, lambda v: int((255-v)*0.58)))
img = Image.alpha_composite(img, black)

# Slight grain and softness so the glass overlay is easy to judge.
noise = np.random.default_rng(8).normal(0, 2.0, (H, W, 1))
rgb = np.clip(np.asarray(img.convert('RGB')).astype(np.float32) + noise, 0, 255).astype(np.uint8)
img = Image.fromarray(rgb, 'RGB').convert('RGBA')
img.save(str(TMP / 'preview-bg.png'))

def overlay(src, out, x=None, y=22):
    ov = Image.open(src).convert('RGBA')
    canvas = img.copy()
    if x is None: x = (W - ov.width)//2
    canvas.alpha_composite(ov, (x, y))
    canvas.convert('RGB').save(out)
    print(out)
overlay(str(theme_dir / 'graphite.png'), str(TMP / 'preview-composite-full.png'))
overlay(str(theme_dir / 'graphite-compact.png'), str(TMP / 'preview-composite-mini.png'), y=36)
# A closer 1200px wide hero crop for the README and chat.
im = Image.open(str(TMP / 'preview-composite-full.png')).convert('RGB')
im.crop((140, 0, 1460, 360)).save(str(BASE / 'preview-hero.png'))
# A close crop of the docked compact strip.
scene = Image.open(str(TMP / 'preview-composite-mini.png')).convert('RGB')
scene.crop((500, 0, 1100, 150)).resize((1200, 300), Image.Resampling.LANCZOS).save(str(BASE / 'preview-mini.png'))

# A two-column gallery to compare every palette at a glance. It uses the real
# compact renders from FrameBar, on an original synthetic midnight backdrop.
GW, GH = 1540, 1240
top = np.array([7, 12, 23], dtype=np.float32)
bottom = np.array([19, 29, 46], dtype=np.float32)
gradient = np.linspace(0, 1, GH, dtype=np.float32)[:, None, None]
gallery = np.broadcast_to(top, (GH, GW, 3)) * (1 - gradient) + bottom * gradient
gallery = Image.fromarray(np.clip(gallery, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
glows = Image.new("RGBA", (GW, GH), (0, 0, 0, 0))
gd = ImageDraw.Draw(glows)
for cx, cy, rx, ry, color in [
    (1240, 75, 520, 230, (236, 119, 97, 42)),
    (110, 790, 440, 320, (70, 165, 196, 32)),
    (770, 1070, 760, 220, (134, 113, 199, 30)),
]:
    gd.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), fill=color)
glows = glows.filter(ImageFilter.GaussianBlur(150))
gallery = Image.alpha_composite(gallery, glows)

# Sparse fine dust, deterministic and low contrast.
dust = Image.new("RGBA", (GW, GH), (0, 0, 0, 0))
dd = ImageDraw.Draw(dust)
rng = random.Random(104)
for _ in range(135):
    dx = rng.randrange(GW)
    dy = rng.randrange(GH)
    radius = rng.choice([1, 1, 2])
    alpha = rng.randrange(10, 42)
    dd.ellipse((dx, dy, dx + radius, dy + radius), fill=(220, 234, 246, alpha))
gallery = Image.alpha_composite(gallery, dust)

cards = Image.new("RGBA", (GW, GH), (0, 0, 0, 0))
cd = ImageDraw.Draw(cards)
cardW, cardH, gapX, gapY = 718, 192, 24, 14
x0, y0 = 40, 148
for index in range(len(THEMES)):
    cx = x0 + (index % 2) * (cardW + gapX)
    if index == len(THEMES) - 1 and len(THEMES) % 2 == 1:
        cx = (GW - cardW) // 2
    cy = y0 + (index // 2) * (cardH + gapY)
    cd.rounded_rectangle((cx, cy, cx + cardW, cy + cardH), radius=25,
                         fill=(11, 19, 32, 210), outline=(228, 239, 249, 26), width=1)
gallery = Image.alpha_composite(gallery, cards)

font_path = r"C:\Windows\Fonts\msyh.ttc"
font_bold_path = r"C:\Windows\Fonts\msyhbd.ttc"
try:
    title_font = ImageFont.truetype(font_bold_path, 42)
    subtitle_font = ImageFont.truetype(font_path, 20)
    name_font = ImageFont.truetype(font_bold_path, 28)
    blurb_font = ImageFont.truetype(font_path, 18)
    footer_font = ImageFont.truetype(font_path, 18)
    kicker_font = ImageFont.truetype(font_bold_path, 16)
except OSError:
    title_font = subtitle_font = name_font = blurb_font = footer_font = kicker_font = ImageFont.load_default()

gd = ImageDraw.Draw(gallery)
gd.text((44, 32), "FrameBar 主题图鉴", font=title_font, fill=(246, 241, 231, 255))
gd.text((47, 92), "九套主题 · 从炭黑余烬、晨纸霜蓝，到液态折射与磨砂漫射。形态不变，气质改变。", font=subtitle_font,
        fill=(164, 180, 198, 255))
gd.text((GW - 300, 48), "NINE FINISHES / ONE STRIP", font=kicker_font, fill=(255, 198, 109, 230))

for index, (theme_id, name, blurb) in enumerate(THEMES):
    cx = x0 + (index % 2) * (cardW + gapX)
    if index == len(THEMES) - 1 and len(THEMES) % 2 == 1:
        cx = (GW - cardW) // 2
    cy = y0 + (index // 2) * (cardH + gapY)
    gd.text((cx + 27, cy + 13), name, font=name_font, fill=(245, 241, 233, 255))
    name_width = int(gd.textlength(name, font=name_font))
    gd.text((cx + 40 + name_width, cy + 24), blurb, font=blurb_font, fill=(163, 178, 195, 255))
    strip = Image.open(str(theme_dir / (theme_id + "-compact.png"))).convert("RGBA")
    # Keep each strip's aspect ratio: v1.6's compact bar is wider because of
    # the FPS sparkline, so a fixed 654x90 resize would stretch its type.
    strip = strip.resize((654, round(654 * strip.height / strip.width)), Image.Resampling.LANCZOS)
    gallery.alpha_composite(strip, (cx + (cardW - strip.width) // 2,
                                    cy + 64 + (90 - strip.height) // 2))

gd.text((46, GH - 53), "默认仍为石墨余烬 · 主题只改变外观，不改变指标、采集方式或显示项。", font=footer_font,
        fill=(128, 145, 164, 255))
gallery.convert("RGB").save(str(BASE / "preview-themes.png"))
print(str(BASE / "preview-themes.png"))


# A dedicated, larger showpiece for the two live-backdrop glass finishes.
# The strips are the real --demo renders (synthetic light scenes baked in by
# GlassRenderer for preview mode), not drawn-over mockups.
GW, GH = 1540, 800
top = np.array([6, 10, 24], dtype=np.float32)
bottom = np.array([13, 23, 42], dtype=np.float32)
gradient = np.linspace(0, 1, GH, dtype=np.float32)[:, None, None]
board = np.broadcast_to(top, (GH, GW, 3)) * (1 - gradient) + bottom * gradient
board = Image.fromarray(np.clip(board, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
orbits = Image.new("RGBA", (GW, GH), (0, 0, 0, 0))
od = ImageDraw.Draw(orbits)
for cx, cy, rx, ry, color in [
    (150, 230, 560, 220, (27, 191, 224, 42)),
    (1385, 205, 500, 245, (114, 83, 235, 43)),
    (1230, 650, 480, 205, (239, 143, 91, 36)),
    (250, 685, 520, 190, (51, 188, 171, 34)),
]:
    od.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), fill=color)
orbits = orbits.filter(ImageFilter.GaussianBlur(140))
board = Image.alpha_composite(board, orbits)

panels = Image.new("RGBA", (GW, GH), (0, 0, 0, 0))
pd = ImageDraw.Draw(panels)
panel_x, panel_w, panel_h = 40, GW - 80, 285
panel_ys = [142, 447]
for py in panel_ys:
    pd.rounded_rectangle((panel_x, py, panel_x + panel_w, py + panel_h), radius=32,
                         fill=(255, 255, 255, 9), outline=(220, 235, 252, 28), width=1)
board = Image.alpha_composite(board, panels)

try:
    hero_title_font = ImageFont.truetype(font_bold_path, 46)
    glass_name_font = ImageFont.truetype(font_bold_path, 38)
except OSError:
    hero_title_font = glass_name_font = title_font
bd = ImageDraw.Draw(board)
bd.text((46, 36), "两种玻璃，同一根悬浮条", font=hero_title_font, fill=(247, 242, 234, 255))
bd.text((48, 98), "FrameBar v1.6 · 液态玻璃与磨砂玻璃 · 同一组演示数据的真实渲染输出，背景为合成彩色光景。",
        font=subtitle_font, fill=(158, 177, 198, 255))

glass_cards = [
    ("liquidglass", "液态玻璃", "LIQUID GLASS", "澄透水蓝、弧面折射与流银高光",
     "真实背景 · 弧形折射 · 微量色散 · 湿亮高光", (112, 230, 255)),
    ("frostedglass", "磨砂玻璃", "FROSTED GLASS", "冰雾乳白、细砂漫射与霜边高光",
     "真实背景 · 大半径漫射 · 乳白渗层 · 细砂颗粒", (190, 231, 255)),
]
for index, (theme_id, name, english, blurb, tags, accent_color) in enumerate(glass_cards):
    py = panel_ys[index]
    bd.text((72, py + 21), name, font=glass_name_font, fill=(246, 248, 252, 255))
    name_width = int(bd.textlength(name, font=glass_name_font))
    bd.text((88 + name_width, py + 34), english, font=kicker_font, fill=accent_color + (235,))
    bd.text((73, py + 78), blurb, font=blurb_font, fill=(176, 193, 211, 255))
    tag_width = bd.textlength(tags, font=blurb_font)
    bd.text((GW - 73 - tag_width, py + 78), tags, font=blurb_font, fill=accent_color + (210,))
    strip = Image.open(str(theme_dir / (theme_id + ".png"))).convert("RGBA")
    board.alpha_composite(strip, ((GW - strip.width) // 2, py + 126))

bd.text((47, GH - 44), "玻璃条带取自 FrameBar --demo --preview 的真实渲染；运行时实时采样悬浮条后的真实桌面，不保存、不上传。",
        font=footer_font, fill=(128, 145, 166, 255))
board.convert("RGB").save(str(BASE / "preview-glass.png"))
print(str(BASE / "preview-glass.png"))
