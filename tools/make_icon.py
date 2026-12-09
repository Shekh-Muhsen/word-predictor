"""Draws the app icon (src/WordPredictor/app.ico): a rounded blue tile, a text caret and suggestion lines."""
import os
import sys
from PIL import Image, ImageDraw

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "src", "WordPredictor", "app.ico")
S = 256
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([8, 8, S - 8, S - 8], radius=52, fill=(0, 103, 192))
# typed text line with a caret
d.rounded_rectangle([44, 60, 132, 84], radius=12, fill=(255, 255, 255))
d.rectangle([142, 46, 152, 98], fill=(255, 214, 10))
# suggestion card
d.rounded_rectangle([44, 116, 212, 212], radius=18, fill=(255, 255, 255))
d.rounded_rectangle([60, 132, 196, 156], radius=10, fill=(0, 103, 192))
d.rounded_rectangle([60, 172, 160, 192], radius=10, fill=(170, 190, 215))
img.save(OUT, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("wrote", OUT)
