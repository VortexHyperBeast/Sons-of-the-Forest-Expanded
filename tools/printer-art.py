"""Draws the pictures of the 3D printer: item icons, the page in the blueprint book and the printed blueprint.

    python3 tools/printer-art.py

Nothing in them comes from the game. The printer and the laptop are drawn after tools/book_page.py of
"Bring the Printer" by Luis David Choque Castro (MIT, see THIRD-PARTY-NOTICES.md).
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

OUT = Path(__file__).resolve().parent.parent / "mods/ExpandedCore/Resources"
S = 4  # Drawn larger and scaled down, for smooth edges.
INK = (42, 37, 34, 255)
PAGE = (216, 198, 183)
BOX = (196, 180, 166)
TEAL = (111, 146, 145)
BLUE = (30, 74, 128)
WHITE = (226, 238, 250)

PRINTER = {
    "top": [(52, 92), (98, 66), (206, 66), (160, 92)],
    "side": [(160, 92), (206, 66), (206, 206), (160, 236)],
    "vent": [(172, 118), (194, 104), (194, 172), (172, 188)],
    "front": [(52, 92), (160, 92), (160, 236), (52, 236)],
    "plate": [(60, 132), (146, 132), (152, 122), (66, 122)],
    "print": [(98, 120), (128, 120), (130, 114), (100, 114)],
    "resin": [(60, 196), (148, 196), (154, 184), (66, 184)],
    "base": [(52, 200), (160, 200), (160, 236), (52, 236)],
    "display": [(62, 208), (110, 208), (110, 228), (62, 228)],
    "post": [(146, 92), (160, 92), (160, 200), (146, 200)],
}
LAPTOP = {
    "lid": [(60, 70), (176, 58), (192, 150), (70, 166)],
    "screen": [(70, 80), (170, 70), (183, 142), (78, 155)],
    "window": [(100, 96), (146, 91), (152, 124), (106, 130)],
    "body": [(70, 166), (192, 150), (226, 196), (90, 216)],
    "keys": [(86, 172), (186, 158), (206, 186), (100, 200)],
    "pad": [(134, 202), (170, 197), (176, 206), (140, 211)],
}


def font(size, weight="Regular"):
    for path in (f"/usr/share/fonts/opentype/inter/Inter-{weight}.otf", "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"):
        if Path(path).exists():
            return ImageFont.truetype(path, size)
    raise SystemExit("no font found")


def canvas(w, h):
    return Image.new("RGBA", (w * S, h * S), (0, 0, 0, 0))


def shape(draw, points, fill=None, ink=INK, width=3):
    big = [(x * S, y * S) for x, y in points]
    if fill:
        draw.polygon(big, fill=fill)
    draw.line(big + big[:2], fill=ink, width=round(width * S), joint="curve")


def key_rows():
    a, b, c, d = LAPTOP["keys"]
    for i in range(1, 4):
        t = i / 4
        yield (a[0] + (d[0] - a[0]) * t, a[1] + (d[1] - a[1]) * t), (b[0] + (c[0] - b[0]) * t, b[1] + (c[1] - b[1]) * t)


def finish(img, shadow):
    out = Image.new("RGBA", img.size, (0, 0, 0, 0))
    if shadow:
        ImageDraw.Draw(out).ellipse([v * S for v in shadow], fill=(90, 75, 65, 120))
        out = out.filter(ImageFilter.GaussianBlur(6 * S))
    out.alpha_composite(img)
    return out.resize((img.width // S, img.height // S), Image.LANCZOS)


def printer(shadow=True):
    img = canvas(250, 278)
    d = ImageDraw.Draw(img)
    p = PRINTER
    shape(d, p["top"], (172, 162, 146))
    shape(d, p["side"], (122, 113, 100))
    shape(d, p["vent"], (40, 40, 44), width=2)
    shape(d, p["front"], (76, 92, 108))
    shape(d, p["plate"], (98, 96, 96), width=2)
    shape(d, p["print"], (60, 62, 66), width=2)
    shape(d, p["resin"], (74, 124, 190), width=2)
    shape(d, p["base"], (88, 82, 74))
    shape(d, p["display"], (24, 30, 26), width=2)
    for x in (66, 88):
        d.rectangle([x * S, 213 * S, (x + 17) * S, 223 * S], fill=(80, 220, 90))
    shape(d, p["post"], (150, 140, 124))
    d.line([(64 * S, 104 * S), (84 * S, 104 * S)], fill=(230, 240, 245), width=3 * S)
    return finish(img, (40, 226, 220, 250) if shadow else None)


def laptop(shadow=True):
    img = canvas(250, 278)
    d = ImageDraw.Draw(img)
    p = LAPTOP
    shape(d, p["lid"], (58, 60, 66))
    shape(d, p["screen"], (36, 122, 150), width=2)
    shape(d, p["window"], (180, 230, 240), width=2)
    shape(d, p["body"], (96, 98, 104))
    shape(d, p["keys"], (62, 64, 70), width=2)
    for a, b in key_rows():
        d.line([(a[0] * S, a[1] * S), (b[0] * S, b[1] * S)], fill=(40, 42, 46), width=2 * S)
    shape(d, p["pad"], (80, 82, 88), width=2)
    return finish(img, (60, 200, 240, 236) if shadow else None)


def circuit():
    img = canvas(64, 64)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([8 * S, 14 * S, 56 * S, 50 * S], 3 * S, fill=(72, 140, 84), outline=INK, width=2 * S)
    d.rectangle([25 * S, 24 * S, 39 * S, 38 * S], fill=(44, 52, 48), outline=INK, width=S)
    for y in (26, 31, 36):
        d.line([(13 * S, y * S), (25 * S, y * S)], fill=(178, 214, 150), width=S)
        d.line([(39 * S, y * S), (51 * S, y * S)], fill=(178, 214, 150), width=S)
    for x in range(14, 52, 6):
        d.rectangle([x * S, 45 * S, (x + 3) * S, 49 * S], fill=(222, 190, 96))
    return finish(img.rotate(24, Image.BICUBIC), None)


def wire():
    img = canvas(64, 64)
    d = ImageDraw.Draw(img)
    copper = (190, 98, 60)
    d.rectangle([18 * S, 14 * S, 46 * S, 50 * S], fill=copper, outline=INK, width=2 * S)
    for y in range(20, 48, 5):
        d.line([(19 * S, y * S), (45 * S, (y + 3) * S)], fill=(120, 58, 34), width=S)
    for y in (8, 48):
        d.ellipse([10 * S, y * S, 54 * S, (y + 11) * S], fill=(206, 122, 84), outline=INK, width=2 * S)
    return finish(img, None)


def tape():
    img = canvas(64, 64)
    d = ImageDraw.Draw(img)
    d.ellipse([7 * S, 7 * S, 57 * S, 57 * S], fill=(170, 172, 176), outline=INK, width=2 * S)
    for r in (21, 17):
        d.ellipse([(32 - r) * S, (32 - r) * S, (32 + r) * S, (32 + r) * S], outline=(128, 130, 136), width=S)
    d.ellipse([20 * S, 20 * S, 44 * S, 44 * S], fill=PAGE, outline=INK, width=2 * S)
    return finish(img, None)


def fit(img, size):
    img = img.crop(img.getbbox())
    scale = size / max(img.size)
    return img.resize((max(1, round(img.width * scale)), max(1, round(img.height * scale))), Image.LANCZOS)


def icon(img, size=256):
    small = fit(img, size - 24)
    out = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    out.alpha_composite(small, ((size - small.width) // 2, (size - small.height) // 2))
    return out


def book_page():
    page = Image.new("RGBA", (1024, 1024), PAGE)
    d = ImageDraw.Draw(page)
    # The game writes the title and the names on the coloured fields.
    d.rectangle([0, 0, 676, 120], fill=TEAL)
    d.rounded_rectangle([78, 935, 356, 994], 12, fill=TEAL)
    d.rounded_rectangle([387, 935, 660, 994], 12, fill=TEAL)
    for top in (215, 595):
        d.rounded_rectangle([91, top, 342, top + 278], 22, fill=BOX, outline=(110, 98, 90), width=1)
    page.alpha_composite(printer(), (92, 216))
    page.alpha_composite(laptop(), (92, 596))
    rows = [(268, printer(False), 1), (332, circuit(), 2), (396, wire(), 4), (460, tape(), 2), (658, laptop(False), 1)]
    for y, picture, count in rows:
        small = fit(picture, 58)
        page.alpha_composite(small, (402 - small.width // 2, y - small.height // 2))
        d.text((454, y), f"x{count}", font=font(32, "Light"), fill=(30, 30, 30), anchor="lm")
    return page.convert("RGB")


def outlines(shapes, scale, at):
    return [[(at[0] + x * scale, at[1] + y * scale) for x, y in points] for points in shapes]


def paper(w=1024, h=720):
    """The printed sheet, white lines on blue."""
    img = Image.new("RGB", (w * 2, h * 2), BLUE)
    d = ImageDraw.Draw(img)

    def line(points, width=2, color=WHITE):
        d.line([(x * 2, y * 2) for x, y in points], fill=color, width=round(width * 2), joint="curve")

    for x in range(32, w, 32):
        line([(x, 0), (x, h)], 1 if x % 160 else 2, (48, 95, 152))
    for y in range(24, h, 32):
        line([(0, y), (w, y)], 1 if (y - 24) % 160 else 2, (48, 95, 152))
    line([(24, 24), (w - 24, 24), (w - 24, h - 24), (24, h - 24), (24, 24)], 3)
    line([(560, 24), (560, h - 116)])
    line([(24, h - 116), (w - 24, h - 116)], 3)
    for points in outlines(PRINTER.values(), 2.3, (0, -30)):
        line(points + points[:1], 2.5)
    for points in outlines([*LAPTOP.values(), *map(list, key_rows())], 1.7, (555, 90)):
        line(points + points[:1], 2.5)
    # Measures
    for a, b, tick in (((120, 548), (368, 548), (0, 8)), ((92, 182), (92, 513), (8, 0)), ((657, 480), (939, 480), (0, 8))):
        line([a, b], 1.5)
        for x, y in (a, b):
            line([(x - tick[0], y - tick[1]), (x + tick[0], y + tick[1])], 1.5)
    d.text((56 * 2, (h - 70) * 2), "3D PRINTER", font=font(88, "SemiBold"), fill=WHITE, anchor="lm")
    d.text((584 * 2, (h - 70) * 2), "PRINTER + LAPTOP", font=font(60), fill=WHITE, anchor="lm")
    return img.resize((w, h), Image.LANCZOS)


def paper_icon():
    sheet = paper().resize((440, 310), Image.LANCZOS).convert("RGBA")
    ImageDraw.Draw(sheet).rectangle([0, 0, 439, 309], outline=INK, width=6)
    return icon(sheet.rotate(12, Image.BICUBIC, expand=True))


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for name, picture in {
        "PrinterIcon": icon(printer(False)), "PrinterLaptopIcon": icon(laptop(False)), "PrinterPaperIcon": paper_icon(),
        "PrinterPage": book_page(), "PrinterPaper": paper(),
    }.items():
        picture.save(OUT / f"{name}.png")
