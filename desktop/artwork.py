"""Paint the original Littoral wallpaper and the Weston's panel icons."""

from pathlib import Path
import math
import sys

from PIL import Image, ImageDraw, ImageFilter

out = Path(sys.argv[1])
width, height = 1536, 960
image = Image.new("RGB", (width, height))
pixels = image.load()
for y in range(height):
    v = y / height
    for x in range(width):
        u = x / width
        light = math.exp(-4.5 * ((u - 0.66)**2 + (v - 0.35)**2))
        bloom = math.exp(-12 * ((u - 0.79)**2 + (v - 0.22)**2))
        pixels[x, y] = (
            round(10 + light * 16 + bloom * 34),
            round(18 + light * 24 + bloom * 22),
            round(31 + light * 31 + bloom * 28),
        )

draw = ImageDraw.Draw(image)
draw.ellipse((1040, 124, 1176, 260), fill="#ebcbaa")
layers = [
    ("#435569", 0.41, 0.078, 0.08),
    ("#324c5a", 0.49, 0.101, 0.20),
    ("#224652", 0.56, 0.091, 0.36),
    ("#173d45", 0.65, 0.12, 0.50),
    ("#0e313a", 0.76, 0.098, 0.68),
    ("#0a202a", 0.87, 0.080, 0.87),
]
for index, (color, baseline, amplitude, phase) in enumerate(layers):
    contour = []
    for x in range(0, width + 4, 4):
        u = x / width
        wave = math.sin(6.7 * u + phase * 8) + 0.42 * math.sin(13 * u + index * 0.8)
        contour.append((x, round(height * (baseline + amplitude * wave))))
    draw.polygon(contour + [(width, height), (0, height)], fill=color)
    if index in (2, 4):
        draw.line(contour, fill=("#507f7c" if index == 2 else "#356264"), width=2)
image.filter(ImageFilter.GaussianBlur(radius=0.35)).save(out / "littoral.png", optimize=True)

for name, fill, ink in [
    ("home", "#8fe5bb", "#14332c"),
    ("browser", "#f1bd9c", "#462b37"),
    ("files", "#b5c7fa", "#253964"),
    ("terminal", "#283d52", "#d2e4f4"),
]:
    icon = Image.new("RGBA", (112, 112))
    line = ImageDraw.Draw(icon)
    line.rounded_rectangle((4, 4, 108, 108), radius=28, fill=fill)
    if name == "home":
        line.line([(31, 68), (56, 32), (80, 68), (71, 79), (56, 58), (42, 79), (31, 68)], fill=ink, width=6, joint="curve")
    elif name == "browser":
        line.ellipse((29, 29, 83, 83), outline=ink, width=5)
        line.polygon([(68, 43), (61, 62), (43, 68), (50, 49)], fill=ink)
    elif name == "files":
        line.rounded_rectangle((28, 44, 83, 77), radius=7, outline=ink, width=5)
        line.line([(30, 44), (30, 37), (54, 37), (61, 44)], fill=ink, width=5)
    else:
        line.line([(35, 41), (50, 55), (35, 69)], fill=ink, width=5)
        line.line([(55, 70), (77, 70)], fill=ink, width=5)
    icon.resize((28, 28), Image.Resampling.LANCZOS).save(out / f"{name}.png")
