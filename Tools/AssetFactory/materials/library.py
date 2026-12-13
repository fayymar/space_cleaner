"""
Shared PBR material library of the Space Cleaner Asset Factory.

Every game asset (debris, wrecks, tools, drones, capsule, ship kit) is textured from ONE atlas:
an 8x8 grid of tileable 256 px swatches in a 2048 px texture set (BaseColor, Normal,
MetallicSmoothness, Emission). Each model part is assigned a material key from this table; the
factory maps the part's UVs into that swatch. In Unity all those models share a single URP Lit
material (SC_Atlas), so thousands of debris pieces batch/instance together.

Glass is the only transparent surface and uses a separate small material (SC_Glass).

Colours are sRGB hex values from docs/art/ART_DIRECTION.md (palette is a starting point;
adjusted after render review, see docs/art/ART_DECISIONS.md).
"""

ATLAS_SIZE = 2048
GRID = 8
TILE = ATLAS_SIZE // GRID  # 256 px
# UV inset inside a swatch, in swatch units, so mip levels do not bleed the neighbour in.
INSET = 0.06

# Palette (sRGB hex). "Approved" = owner's art direction; others are derived supporting tones.
PALETTE = {
    "off_white": "#DEDCD5",      # approved
    "safety_orange": "#F47721",  # approved
    "charcoal": "#30343C",       # approved
    "hazard_yellow": "#F4BD37",  # approved
    "solar_blue": "#234C82",     # approved
    "emissive_cyan": "#38DDEB",  # approved
    "warm_amber": "#FFBA63",     # approved
    "warning_red": "#E74D4D",    # approved
    # supporting
    "aluminum": "#B7BBC0",
    "steel": "#9A9EA4",
    "titanium": "#8C8984",
    "dark_metal": "#3B3F47",
    "burnt": "#2A2523",
    "copper": "#B9683D",
    "gold_foil": "#D6A445",
    "silver_foil": "#C6CBD1",
    "rubber": "#24262B",
    "composite": "#2C2F35",
    "pcb_green": "#1E5A3A",
    "pcb_dark": "#1C2628",
    "glass_dark": "#0C141C",
    "fabric_white": "#E6E3DB",
}

# Material definitions. kind selects the painter in textures/synth.py.
#   base: palette key or hex, metal/smooth: 0..1 scalars (painters add variation),
#   wear: chip amount for paints, emit: emission strength multiplier (linear, before Unity HDR gain),
#   meters: real-world size of one swatch (texel density target; large parts are fitted, see core/uv.py).
MATERIALS = [
    # --- paints (row 0)
    dict(key="paint_white", kind="paint", base="off_white", metal=0.0, smooth=0.46, wear=0.04, meters=0.8),
    dict(key="paint_white_worn", kind="paint", base="off_white", metal=0.0, smooth=0.40, wear=0.22, grime=0.35, meters=0.8),
    dict(key="paint_orange", kind="paint", base="safety_orange", metal=0.0, smooth=0.48, wear=0.04, meters=0.8),
    dict(key="paint_orange_worn", kind="paint", base="safety_orange", metal=0.0, smooth=0.40, wear=0.24, grime=0.35, meters=0.8),
    dict(key="paint_charcoal", kind="paint", base="charcoal", metal=0.0, smooth=0.42, wear=0.06, meters=0.8),
    dict(key="paint_yellow", kind="paint", base="hazard_yellow", metal=0.0, smooth=0.45, wear=0.08, meters=0.8),
    dict(key="paint_blue", kind="paint", base="solar_blue", metal=0.0, smooth=0.45, wear=0.08, meters=0.8),
    dict(key="paint_red", kind="paint", base="warning_red", metal=0.0, smooth=0.45, wear=0.08, meters=0.8),
    # --- metals (row 1)
    dict(key="aluminum", kind="brushed", base="aluminum", metal=1.0, smooth=0.62, meters=0.6),
    dict(key="aluminum_raw", kind="metal", base="aluminum", metal=1.0, smooth=0.45, meters=0.6),
    dict(key="titanium", kind="titanium", base="titanium", metal=1.0, smooth=0.52, meters=0.6),
    dict(key="dark_metal", kind="anodized", base="dark_metal", metal=0.85, smooth=0.5, meters=0.6),
    dict(key="steel", kind="brushed", base="steel", metal=1.0, smooth=0.55, meters=0.4),
    dict(key="burnt_metal", kind="burnt", base="burnt", metal=0.55, smooth=0.22, meters=0.6),
    dict(key="copper", kind="brushed", base="copper", metal=1.0, smooth=0.55, meters=0.3),
    dict(key="chrome", kind="metal", base="#D9DBDE", metal=1.0, smooth=0.86, meters=0.4),
    # --- soft goods & composites (row 2)
    dict(key="rubber", kind="rubber", base="rubber", metal=0.0, smooth=0.24, meters=0.3),
    dict(key="rubber_grip", kind="grip", base="rubber", metal=0.0, smooth=0.28, meters=0.12),
    dict(key="composite", kind="weave", base="composite", metal=0.0, smooth=0.62, meters=0.25),
    dict(key="plastic_white", kind="plastic", base="#E3E1DA", metal=0.0, smooth=0.55, meters=0.5),
    dict(key="plastic_dark", kind="plastic", base="#2A2D33", metal=0.0, smooth=0.42, meters=0.5),
    dict(key="fabric_white", kind="fabric", base="fabric_white", metal=0.0, smooth=0.18, meters=0.15),
    dict(key="fabric_orange", kind="fabric", base="#E2732B", metal=0.0, smooth=0.18, meters=0.15),
    dict(key="rubber_seal", kind="rubber", base="#1A1B1E", metal=0.0, smooth=0.35, meters=0.2),
    # --- space hardware surfaces (row 3)
    dict(key="gold_foil", kind="foil", base="gold_foil", metal=1.0, smooth=0.66, meters=0.5),
    dict(key="silver_foil", kind="foil", base="silver_foil", metal=1.0, smooth=0.62, meters=0.5),
    dict(key="solar_cell", kind="solar", base="solar_blue", metal=0.35, smooth=0.82, meters=0.5),
    dict(key="solar_cell_damaged", kind="solar", base="solar_blue", metal=0.35, smooth=0.7, cracks=1.0, meters=0.5),
    dict(key="pcb_green", kind="pcb", base="pcb_green", metal=0.0, smooth=0.5, meters=0.15),
    dict(key="pcb_dark", kind="pcb", base="pcb_dark", metal=0.0, smooth=0.5, meters=0.15),
    dict(key="radiator", kind="radiator", base="#D7D8D6", metal=0.0, smooth=0.5, meters=0.6),
    dict(key="vent_grille", kind="grille", base="dark_metal", metal=0.8, smooth=0.4, meters=0.4),
    # --- markings & floors (row 4)
    dict(key="hazard_stripes", kind="stripes", base="hazard_yellow", metal=0.0, smooth=0.45, wear=0.05, meters=0.5),
    dict(key="hazard_stripes_worn", kind="stripes", base="hazard_yellow", metal=0.0, smooth=0.4, wear=0.25, meters=0.5),
    dict(key="marking_chevrons", kind="chevrons", base="off_white", metal=0.0, smooth=0.46, wear=0.05, meters=0.6),
    dict(key="marking_panel_lines", kind="panel_lines", base="off_white", metal=0.0, smooth=0.46, wear=0.06, meters=1.0),
    dict(key="floor_plate", kind="tread", base="dark_metal", metal=0.85, smooth=0.38, meters=0.6),
    dict(key="floor_grating", kind="grating", base="#4A4E55", metal=0.85, smooth=0.4, meters=0.5),
    dict(key="glass_dark", kind="glass", base="glass_dark", metal=0.0, smooth=0.95, meters=1.0),
    dict(key="insulation_white", kind="quilt", base="#E9E7E1", metal=0.0, smooth=0.3, meters=0.4),
    # --- light emitters (row 5)
    dict(key="emissive_cyan", kind="emissive", base="emissive_cyan", metal=0.0, smooth=0.9, emit=1.0, meters=1.0),
    dict(key="emissive_amber", kind="emissive", base="warm_amber", metal=0.0, smooth=0.9, emit=1.0, meters=1.0),
    dict(key="emissive_red", kind="emissive", base="warning_red", metal=0.0, smooth=0.9, emit=1.0, meters=1.0),
    dict(key="emissive_white", kind="emissive", base="#EEF6FF", metal=0.0, smooth=0.9, emit=1.0, meters=1.0),
    dict(key="emissive_orange", kind="emissive", base="#FF7A1E", metal=0.0, smooth=0.9, emit=1.0, meters=1.0),
    dict(key="screen_cyan", kind="screen", base="#0E2F3A", metal=0.0, smooth=0.9, emit=1.0, meters=0.6),
    dict(key="screen_amber", kind="screen_amber", base="#2A1C0C", metal=0.0, smooth=0.9, emit=1.0, meters=0.6),
    dict(key="led_strip", kind="leds", base="#20262C", metal=0.2, smooth=0.6, emit=1.0, meters=0.3),
    # --- row 6: transparent glass (exported to a separate SC_Glass slot), rarely used extras
    dict(key="glass_clear", kind="glass", base="#9FC7D9", metal=0.0, smooth=0.97, meters=1.0),
    dict(key="concrete_dark", kind="rubber", base="#3A3C40", metal=0.0, smooth=0.2, meters=1.0),
    dict(key="paint_white_scorched", kind="paint", base="off_white", metal=0.0, smooth=0.35, wear=0.25, soot=0.8, meters=0.6),
    dict(key="paint_orange_scorched", kind="paint", base="safety_orange", metal=0.0, smooth=0.35, wear=0.25, soot=0.8, meters=0.6),
    dict(key="foil_scorched", kind="foil", base="#7A5A2A", metal=1.0, smooth=0.4, meters=0.5),
    # --- art pass 2 additions (appended: existing indices stay stable)
    dict(key="anodized_orange", kind="anodized", base="#D8641C", metal=0.9, smooth=0.55, meters=0.4),
    dict(key="anodized_blue", kind="anodized", base="#2C5C9A", metal=0.9, smooth=0.55, meters=0.4),
    # --- M12 research components (appended: existing indices stay stable)
    dict(key="emissive_violet", kind="emissive", base="#9A6BFF", metal=0.0, smooth=0.9, emit=1.0, meters=1.0),
    dict(key="alloy_gold", kind="anodized", base="#C9A55C", metal=1.0, smooth=0.72, meters=0.3),
]

# How hero bakes (textures/hero_bake.py) wear each material kind:
#   paint - edge chips reveal bare aluminium (metallic, smoother, lighter), cavities collect grime
#   metal - edges get polished/brightened, slight cavity grime
#   soft  - rubber/fabric: edges scuffed lighter and rougher, no chips
#   none  - emitters, screens, glass, circuit boards: untouched except ambient occlusion
WEAR_CLASS = {
    "paint": "paint", "stripes": "paint", "chevrons": "paint", "panel_lines": "paint", "plastic": "paint",
    "radiator": "paint", "metal": "metal", "anodized": "metal", "brushed": "metal", "titanium": "metal",
    "burnt": "metal", "grille": "metal", "tread": "metal", "grating": "metal", "foil": "metal",
    "rubber": "soft", "grip": "soft", "fabric": "soft", "quilt": "soft", "weave": "soft",
}

# Scorch transitions: material near a burn -> (outer ring material, core material)
SCORCH = {
    "paint_white": ("paint_white_scorched", "burnt_metal"),
    "paint_white_worn": ("paint_white_scorched", "burnt_metal"),
    "paint_orange": ("paint_orange_scorched", "burnt_metal"),
    "paint_orange_worn": ("paint_orange_scorched", "burnt_metal"),
    "marking_panel_lines": ("paint_white_scorched", "burnt_metal"),
    "marking_chevrons": ("paint_white_scorched", "burnt_metal"),
    "gold_foil": ("foil_scorched", "burnt_metal"),
    "silver_foil": ("foil_scorched", "burnt_metal"),
    "insulation_white": ("paint_white_scorched", "burnt_metal"),
    "aluminum": ("titanium", "burnt_metal"),
    "aluminum_raw": ("titanium", "burnt_metal"),
    "plastic_white": ("paint_white_scorched", "burnt_metal"),
    "hazard_stripes": ("paint_white_scorched", "burnt_metal"),
}

INDEX = {m["key"]: i for i, m in enumerate(MATERIALS)}
assert len(MATERIALS) <= GRID * GRID


def hex_to_rgb(value):
    value = PALETTE.get(value, value).lstrip("#")
    return tuple(int(value[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


def tile_rect(key):
    """UV rectangle (u0, v0, u1, v1) of a material swatch, already inset. Row 0 is the TOP of the image."""
    i = INDEX[key]
    col, row = i % GRID, i // GRID
    s = 1.0 / GRID
    u0 = col * s
    v1 = 1.0 - row * s  # image rows go down, UV v goes up
    v0 = v1 - s
    pad = s * INSET
    return (u0 + pad, v0 + pad, u0 + s - pad, v1 - pad)


def material(key):
    return MATERIALS[INDEX[key]]


def is_emissive(key):
    return material(key).get("emit", 0.0) > 0.0


def wear_class(key):
    return WEAR_CLASS.get(material(key)["kind"], "none")
