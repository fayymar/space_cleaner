# Builds the V1 / V2.1 / V2.2 comparison sheets for docs/V22_VISUAL_COMPARISON.md.
# usage: python make_comparison.py <v22 capture dir>   (Pillow required)
import os
import sys
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
V1 = os.path.join(ART, "full_pass_d")
V21 = os.path.join(ART, "v21")
V22 = sys.argv[1]

# (sheet name, V1 frame, V2.1 frame, V2.2 frame); None = that version has no such view
PAIRS = [
    ("cmp_01_hud", "c01_hud_compass_ru.jpg", "v21_09_hud_aim_piece.jpg", "25_hud_compass_ru.png"),
    ("cmp_02_hall", "cmp_11_hall.jpg", "v21_01_hall.jpg", "02_hall_interior.png"),
    ("cmp_03_airlock_exit", "cmp_12_pod_outside.jpg", "v21_02_airlock_out.jpg", "04_airlock_exit.png"),
    ("cmp_04_ship_from_field", "cmp_08_ship_far.jpg", "v21_04_ship_from_field.jpg", "06_ship_in_the_centre.png"),
    ("cmp_05_furnace", None, "v21_03_outside_furnace.jpg", "07_furnace.png"),
    ("cmp_06_dense_field", "c06_compass_dense_ru.jpg", "v21_08_field_deep.jpg", "08_near_small.png"),
    ("cmp_07_hands", "c01_hud_compass_ru.jpg", "v21_06_inside_field.jpg", "11_robo_hand.png"),
]

W, H, BAR = 800, 450, 34


def panel(path, label):
    img = Image.new("RGB", (W, H + BAR), (12, 16, 24))
    if path and os.path.exists(path):
        src = Image.open(path).convert("RGB")
        src.thumbnail((W, H))
        img.paste(src, ((W - src.width) // 2, BAR + (H - src.height) // 2))
    else:
        ImageDraw.Draw(img).text((W // 2 - 60, BAR + H // 2), "no such view", fill=(140, 140, 140))
    d = ImageDraw.Draw(img)
    try:
        font = ImageFont.truetype("arial.ttf", 22)
    except OSError:
        font = ImageFont.load_default()
    d.text((10, 5), label, fill=(74, 215, 255), font=font)
    return img


os.makedirs(HERE, exist_ok=True)
for name, a, b, c in PAIRS:
    tiles = [
        panel(os.path.join(V1, a) if a else None, "V1 (full pass D)"),
        panel(os.path.join(V21, b) if b else None, "V2.1"),
        panel(os.path.join(V22, c) if c else None, "V2.2"),
    ]
    sheet = Image.new("RGB", (W * 3 + 8, H + BAR), (0, 0, 0))
    for i, t in enumerate(tiles):
        sheet.paste(t, (i * (W + 4), 0))
    out = os.path.join(HERE, name + ".jpg")
    sheet.save(out, quality=86)
    print("saved", out)
