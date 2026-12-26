"""Draws the logo once, large, and writes every size the Store package needs into msix/Assets."""
import os
from PIL import Image, ImageDraw
here = os.path.dirname(os.path.abspath(__file__)); out = os.path.join(here, "Assets"); os.makedirs(out, exist_ok=True)
N = 1024

def logo(small=False):
    g = Image.new("RGB", (N, N)); d = ImageDraw.Draw(g)
    a, b = (124, 92, 255), (0, 178, 214)
    for y in range(N):
        t = y / (N - 1); d.line([(0, y), (N, y)], fill=tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3)))
    mask = Image.new("L", (N, N), 0); ImageDraw.Draw(mask).rounded_rectangle([40, 40, N - 40, N - 40], 220, fill=255)
    im = Image.new("RGBA", (N, N), (0, 0, 0, 0)); im.paste(g, (0, 0), mask); d = ImageDraw.Draw(im)
    if small:                      # tiny sizes: only the play mark over the bar
        d.polygon([(360, 190), (360, 610), (725, 400)], fill="white"); d.rounded_rectangle([170, 710, 854, 830], 60, fill="white")
    else:
        d.polygon([(390, 210), (390, 590), (720, 400)], fill="white", outline="white", width=30)
        d.rounded_rectangle([150, 690, 874, 850], 48, fill="white")
        d.rounded_rectangle([182, 722, 278, 818], 22, fill=(124, 92, 255))
        d.rounded_rectangle([312, 742, 560, 766], 12, fill=(60, 66, 90)); d.rounded_rectangle([312, 784, 480, 804], 10, fill=(150, 156, 176))
        for x in (690, 730): d.rounded_rectangle([x, 738, x + 20, 802], 8, fill=(60, 66, 90))
        d.polygon([(785, 738), (785, 802), (830, 770)], fill=(60, 66, 90))
    return im

big, tiny = logo(), logo(True)
def at(px): return (tiny if px <= 40 else big).resize((px, px), Image.LANCZOS)
def canvas(w, h, share):
    im = Image.new("RGBA", (w, h), (0, 0, 0, 0)); s = round(min(w, h) * share); im.alpha_composite(at(s), ((w - s) // 2, (h - s) // 2)); return im
for name, w, h, share in (("StoreLogo", 50, 50, 1), ("Square150x150Logo", 150, 150, .62), ("Square44x44Logo", 44, 44, 1), ("Wide310x150Logo", 310, 150, .62)):
    canvas(w, h, share).save(os.path.join(out, name + ".png"))
    for s in (100, 125, 150, 200, 400): canvas(round(w * s / 100), round(h * s / 100), share).save(os.path.join(out, "%s.scale-%d.png" % (name, s)))
for px in (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256):
    for alt in ("", "_altform-unplated", "_altform-lightunplated"): at(px).save(os.path.join(out, "Square44x44Logo.targetsize-%d%s.png" % (px, alt)))
big.save(os.path.join(here, "app.ico"), sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)], append_images=[at(s) for s in (16, 20, 24, 32, 40)])
canvas(300, 300, 1).save(os.path.join(here, "store-logo-300.png")); print("icons ok")
