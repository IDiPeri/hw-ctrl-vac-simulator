"""Draws App.ico: a vacuum vessel with a pressure readout, piped to a pump. Needs Pillow.

Each size is drawn on its own pixel grid, with less detail when small, rather than scaled from one image.
"""
import io
import struct
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

BG, VESSEL, EDGE, SCREEN, GREEN, PIPE = "#1C2027", "#2C5FC4", "#A9C6FF", "#0B0D11", "#3FCF8E", "#A9C6FF"
SS = 8  # supersampling, for smooth curves

# Per size, in pixels: vessel box, readout box, pipe (x0, x1), pump centre and radius, line width
SMALL = {
    16: ((1, 1, 15, 8), (4, 3, 12, 6), (10, 12), (11, 12.5), 2.5, 1),
    20: ((1, 2, 19, 11), (5, 4, 15, 9), (13, 15), (14, 16), 3, 1),
    24: ((1, 2, 23, 13), (6, 5, 18, 10), (15, 17), (16, 19), 4, 1),
    32: ((2, 3, 30, 17), (8, 6, 24, 14), (20, 23), (21.5, 25), 5, 1),
}


def draw(size):
    im = Image.new("RGBA", (size * SS, size * SS))
    d = ImageDraw.Draw(im)
    s = lambda *v: [round(x * SS) for x in v]
    # Pillow includes the last pixel of a shape; leave it out so edges land on the pixel grid.
    box = lambda x0, y0, x1, y1: [round(x0 * SS), round(y0 * SS), round(x1 * SS) - 1, round(y1 * SS) - 1]

    if size in SMALL:
        vessel, screen, pipe, (px, py), r, line = SMALL[size]
    else:
        u = size / 48
        vessel, screen, pipe = [tuple(round(x * u) for x in b) for b in ((3, 5, 45, 25), (10, 9, 38, 21), (31, 35))]
        px, py, r, line = round(33 * u), round(37 * u), round(7.5 * u), max(1, round(1.5 * u))

    d.rounded_rectangle(box(0, 0, size, size), s(size * 0.16)[0], fill=BG)
    d.rectangle(box(pipe[0], vessel[3] - line, pipe[1], py), fill=PIPE)
    # Domed ends, like a tank.
    d.rounded_rectangle(box(*vessel), s((vessel[3] - vessel[1]) * 0.42)[0], fill=VESSEL, outline=EDGE if size >= 24 else None, width=s(line)[0])
    d.rectangle(box(*screen), fill=SCREEN)

    x0, y0, x1, y1 = screen
    if size >= 48:
        height = (y1 - y0) * 0.72 * SS
        font = ImageFont.truetype("consolab.ttf", round(height * 1.35))
        d.text(((x0 + x1) / 2 * SS, (y0 + y1) / 2 * SS), "1E-7", font=font, fill=GREEN, anchor="mm")
    else:
        # Too small for digits: a lit bar reads as a display.
        inset = 1 if size < 32 else 2
        d.rectangle(box(x0 + inset, y0 + inset, x1 - inset, y1 - inset), fill=GREEN)

    d.ellipse(box(px - r, py - r, px + r, py + r), fill=GREEN)
    if size >= 24:
        inner = r - line * (1.5 if size < 48 else 1)
        d.ellipse(box(px - inner, py - inner, px + inner, py + inner), fill=BG)
    if size >= 48:
        # Converging sides, the usual pump symbol.
        for side in (-1, 1):
            d.line(s(px + side * r * 0.55, py - r * 0.72, px + side * r * 0.22, py + r * 0.85), fill=GREEN, width=s(line)[0])
    return im.resize((size, size), Image.BOX)


def write_ico(path, images):
    blobs = []
    for im in images:
        b = io.BytesIO()
        im.save(b, "PNG", optimize=True)
        blobs.append(b.getvalue())
    offset = 6 + 16 * len(images)
    out = struct.pack("<HHH", 0, 1, len(images))
    for im, blob in zip(images, blobs):
        out += struct.pack("<BBBBHHII", im.width % 256, im.height % 256, 0, 0, 1, 32, len(blob), offset)
        offset += len(blob)
    path.write_bytes(out + b"".join(blobs))


if __name__ == "__main__":
    icons = [draw(n) for n in (16, 20, 24, 32, 48, 64, 128, 256)]
    write_ico(Path(__file__).with_name("App.ico"), icons)
    if len(sys.argv) > 1:  # contact sheet: actual size above, enlarged below
        sheet = Image.new("RGB", (1240, 560), "#808790")
        sheet.paste("#F3F3F3", (0, 0, 1240, 280))
        x = 10
        for im in icons:
            sheet.paste(im, (x, 10), im); x += im.width + 14
        x = 10
        for im in icons[:5]:
            big = im.resize((230, 230), Image.NEAREST); sheet.paste(big, (x, 300), big); x += 245
        sheet.save(sys.argv[1])
