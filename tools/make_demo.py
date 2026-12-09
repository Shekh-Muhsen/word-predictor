"""Renders docs/demo.gif: an animated mock-up of Word Predictor in a text editor.

Suggestions are computed from the real dictionary (src/WordPredictor.Core/Data/words.tsv) with
the same ranking as the app (frequency, then length), so the animation shows real output.
Usage: python tools/make_demo.py
"""
import math
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
OUT = os.path.join(ROOT, "docs", "demo.gif")
W, H = 820, 360
SCALE = 2  # draw at 2x and downsample for smooth text

FONTS = "C:/Windows/Fonts/"
def font(name, size):
    for n in name:
        try:
            return ImageFont.truetype(FONTS + n, size * SCALE)
        except OSError:
            pass
    return ImageFont.load_default()

F_TEXT = font(["consola.ttf"], 17)
F_UI = font(["segoeui.ttf"], 15)
F_UI_B = font(["segoeuib.ttf"], 15)
F_SMALL = font(["segoeui.ttf"], 11)
F_TITLE = font(["segoeui.ttf"], 13)
F_KEY = font(["segoeuib.ttf"], 16)

BG = (243, 244, 247)
WIN = (255, 255, 255)
BORDER = (218, 220, 224)
TEXT = (32, 33, 36)
MUTED = (118, 124, 134)
ACCENT = (0, 90, 158)
SELECTED = (232, 241, 251)
KEYCAP = (190, 196, 205)
CARET = (0, 0, 0)

# --- real suggestions -------------------------------------------------------
WORDS = []
with open(os.path.join(ROOT, "src", "WordPredictor.Core", "Data", "words.tsv"), encoding="utf-8") as f:
    for line in f:
        w, fr, region = line.rstrip("\n").split("\t")
        WORDS.append((w, int(fr), region))

def suggest(prefix, region="G", n=4):
    lp = prefix.lower()
    out = []
    for w, fr, r in WORDS:
        if not w.lower().startswith(lp) or w.lower() == lp:
            continue
        if region == "G" and r == "U":
            continue
        if region == "U" and r == "G":
            continue
        out.append((-math.log10(fr + 10), len(w), w))
    out.sort()
    res = []
    for _, _, w in out:
        if prefix[:1].isupper() and not any(c.isupper() for c in w):
            w = w[0].upper() + w[1:]
        if w not in res:
            res.append(w)
    return res[:n]

# --- drawing ----------------------------------------------------------------
S = lambda v: int(v * SCALE)

def rrect(d, box, r, fill=None, outline=None):
    d.rounded_rectangle([S(box[0]), S(box[1]), S(box[2]), S(box[3])], radius=S(r), fill=fill, outline=outline, width=SCALE)

def text_w(d, s, f):
    return d.textlength(s, font=f) / SCALE

def frame(typed, bar=None, key=None, hover=None, mouse=None, caret_on=True):
    img = Image.new("RGB", (S(W), S(H)), BG)
    d = ImageDraw.Draw(img)
    # editor window
    rrect(d, (30, 24, W - 30, H - 56), 10, fill=WIN, outline=BORDER)
    d.rectangle([S(31), S(25), S(W - 31), S(58)], fill=(249, 249, 251))
    d.line([S(31), S(58), S(W - 31), S(58)], fill=BORDER, width=SCALE)
    d.text((S(48), S(33)), "Untitled - Notepad", font=F_TITLE, fill=MUTED)
    for i, c in enumerate([(255, 95, 87), (254, 188, 46), (40, 200, 64)]):
        pass
    for i, x in enumerate([W - 120, W - 88, W - 56]):
        d.text((S(x), S(30)), ["–", "□", "✕"][i], font=F_TITLE, fill=MUTED)

    # text lines (wrap on explicit \n)
    x0, y0, lh = 52, 120, 30
    lines = typed.split("\n")
    for i, line in enumerate(lines):
        d.text((S(x0), S(y0 + i * lh)), line, font=F_TEXT, fill=TEXT)
    cx = x0 + text_w(d, lines[-1], F_TEXT)
    cy = y0 + (len(lines) - 1) * lh
    if caret_on:
        d.line([S(cx + 1), S(cy + 1), S(cx + 1), S(cy + 22)], fill=CARET, width=SCALE * 2)

    # suggestion bar above the caret
    if bar:
        items, word_start = bar
        bx = x0 + text_w(d, lines[-1][:word_start], F_TEXT) - 6
        widths = []
        for i, w in enumerate(items):
            ww = text_w(d, w, F_UI_B if i == 0 else F_UI) + 20
            ww += (text_w(d, "Tab", F_SMALL) + 14) if i == 0 else (text_w(d, "9", F_SMALL) + 4)
            widths.append(ww)
        bw, bh = sum(widths) + 6, 34
        by = cy - bh - 4
        # soft shadow
        rrect(d, (bx + 1, by + 2, bx + bw + 1, by + bh + 2), 6, fill=(226, 228, 232))
        rrect(d, (bx, by, bx + bw, by + bh), 6, fill=WIN, outline=BORDER)
        x = bx + 3
        for i, w in enumerate(items):
            r = (x, by + 3, x + widths[i], by + bh - 3)
            if i == 0 or i == hover:
                rrect(d, (r[0] + 1, r[1], r[2] - 1, r[3]), 4, fill=SELECTED if i == 0 else (238, 240, 243))
            elif i > 1 and hover != i - 1:
                d.line([S(x), S(by + 10), S(x), S(by + bh - 10)], fill=BORDER, width=SCALE)
            tx = x + 10
            if i > 0:
                d.text((S(tx), S(by + 10)), str(i + 1), font=F_SMALL, fill=MUTED)
                tx += text_w(d, str(i + 1), F_SMALL) + 4
            f = F_UI_B if i == 0 else F_UI
            d.text((S(tx), S(by + 6)), w, font=f, fill=ACCENT if i == 0 else TEXT)
            if i == 0:
                kx = tx + text_w(d, w, f) + 6
                kw = text_w(d, "Tab", F_SMALL) + 8
                rrect(d, (kx, by + 9, kx + kw, by + bh - 9), 3, outline=KEYCAP)
                d.text((S(kx + 4), S(by + 10)), "Tab", font=F_SMALL, fill=MUTED)
            x += widths[i]
        bar_geom = (bx, by, widths)
    else:
        bar_geom = None

    # key badge
    if key:
        kw = text_w(d, key, F_KEY) + 28
        rrect(d, (W / 2 - kw / 2, H - 46, W / 2 + kw / 2, H - 12), 8, fill=(40, 42, 48))
        d.text((S(W / 2 - kw / 2 + 14), S(H - 41)), key, font=F_KEY, fill=(255, 255, 255))

    if mouse:
        mx, my = mouse
        pts = [(0, 0), (0, 17), (4, 13), (7, 20), (10, 19), (7, 12), (12, 12)]
        d.polygon([(S(mx + a), S(my + b)) for a, b in pts], fill=(0, 0, 0), outline=(255, 255, 255))

    return img.resize((W, H), Image.LANCZOS), bar_geom

# --- script -----------------------------------------------------------------
frames, durations = [], []
def add(img, ms):
    frames.append(img)
    durations.append(ms)

def type_out(base, word_typed, region="G", start_bar_at=2):
    """Type word_typed after base, showing live suggestions. Returns last suggestions."""
    last = None
    for i in range(1, len(word_typed) + 1):
        part = word_typed[:i]
        sugg = suggest(part, region) if i >= start_bar_at else None
        ws = len(base.split("\n")[-1])
        img, _ = frame(base + part, (sugg, ws) if sugg else None)
        add(img, 110)
        last = sugg
    return last

text = ""
add(frame(text)[0], 600)

# 1) plain typing, Tab accepts
for ch in "Thanks for the ":
    text += ch
    add(frame(text)[0], 70)
s = type_out(text, "beau")
ws = len(text)
add(frame(text + "beau", (s, ws))[0], 900)
add(frame(text + "beau", (s, ws), key="Tab")[0], 500)
text += s[0] + " "
add(frame(text, key="Tab")[0], 500)

# 2) UK spelling, Ctrl+number picks
s = type_out(text, "colo")
ws = len(text)
add(frame(text + "colo", (s, ws))[0], 1000)
pick = s.index("colours") if "colours" in s else 1
add(frame(text + "colo", (s, ws), key=f"Ctrl + {pick + 1}")[0], 650)
text += s[pick] + " "
add(frame(text, key=f"Ctrl + {pick + 1}")[0], 500)

# 3) just keep typing to ignore suggestions, then click one with the mouse
type_out(text, "today")
text += "today"
for ch in ".\n":
    text += ch
    add(frame(text)[0], 70)
for ch in "See you ":
    text += ch
    add(frame(text)[0], 70)
s = type_out(text, "tomo")
ws = len(text)
img, geom = frame(text + "tomo", (s, ws))
bx, by, widths = geom
target_x = bx + 3 + widths[0] / 2
for t in range(8):
    mx = 560 + (target_x - 560) * (t + 1) / 8
    my = 300 + (by + 14 - 300) * (t + 1) / 8
    add(frame(text + "tomo", (s, ws), mouse=(mx, my), hover=0)[0], 60)
add(frame(text + "tomo", (s, ws), mouse=(target_x, by + 14), key="Click")[0], 600)
text += s[0] + " "
for i in range(4):
    add(frame(text, mouse=(target_x, by + 14), caret_on=i % 2 == 0)[0], 450)

os.makedirs(os.path.dirname(OUT), exist_ok=True)
pal = [f.convert("P", palette=Image.ADAPTIVE, colors=128) for f in frames]
pal[0].save(OUT, save_all=True, append_images=pal[1:], duration=durations, loop=0, optimize=True, disposal=2)
print("wrote", OUT, len(frames), "frames", os.path.getsize(OUT) // 1024, "KB")
