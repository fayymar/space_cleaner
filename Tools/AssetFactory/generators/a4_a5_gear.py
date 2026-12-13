"""
A4 player gear and A5 drones.

Tools and the glove share the tool convention: origin = grip centre, forward = +Y (Unity +Z), up = +Z.
Tier variants (V0..V2) are visual only: the game's stats come from the balance config, unchanged.
"""
import math
import random

from mathutils import Vector

from core import geo
from core.registry import family
from generators import common as C


# =====================================================================================
# Plasma cutter (visually distinct from the magnet: long nozzle, heat fins, orange energy)
# =====================================================================================

@family("Tool_Cutter", "Tools", "tool:cutter", variants=3, budget=(3000, 30000), pivot=None, lods=(1.0, 0.5),
        views=((60, 12), (300, 22), (180, 10)), render_res=(640, 520), notes="Emitter at Unity (0, 0.075, 0.36).")
def cutter(v, seed):
    """
    Plasma cutter in the magnet's industrial language: white chamfered housing over a charcoal chassis,
    orange side armour, rear power cell with a cyan charge window, top display, finned barrel with a
    visible orange plasma core, orange shroud and ceramic/chrome nozzle. Same grip (origin, tilt -12),
    trigger (0, 0.045, 0.03) and emitter (0, 0.36, 0.075) = Unity (0, 0.075, 0.36) as before.
    """
    P = []
    yb = 0.075
    accent = ["paint_orange", "paint_orange", "paint_yellow"][v]
    chassis = "paint_charcoal" if v < 2 else "dark_metal"
    glow = "emissive_cyan"

    # ---------------- housing (outline in YZ, extruded along X)
    outline = [(-0.195, yb - 0.040), (-0.195, yb + 0.044), (-0.182, yb + 0.058), (-0.030, yb + 0.058), (0.036, yb + 0.034),
               (0.036, yb - 0.030), (0.022, yb - 0.040)]
    P.append(geo.prism(outline, 0.074, (0, 0, 0), mat="paint_white", plane="YZ", bevel=0.008, seg=3, name="housing"))
    P.append(geo.box((0.080, 0.220, 0.026), (0, -0.082, yb - 0.040), mat=chassis, bevel=0.007, seg=2, name="chassis"))
    P.append(geo.box((0.082, 0.006, 0.090), (0, -0.120, yb + 0.004), mat="paint_charcoal", bevel=0.002, name="seam"))
    for sx in (-1, 1):
        arm = geo.prism([(-0.178, yb - 0.026), (-0.178, yb + 0.040), (-0.082, yb + 0.040), (-0.052, yb + 0.008),
                         (-0.052, yb - 0.026)], 0.006, (sx * 0.0385, 0, 0), mat=accent, plane="YZ", bevel=0.0022, seg=2,
                        name="side_armor")
        P.append(arm)
        P.append(geo.box((0.004, 0.060, 0.030), (sx * 0.0385, -0.005, yb + 0.004), mat="vent_grille", bevel=0.001, name="vent"))
        P += C.bolt_row((sx * 0.0418, -0.17, yb - 0.018), (sx * 0.0418, -0.06, yb - 0.018), 3, 0.0032, (0, 90 * sx, 0))
        P.append(geo.box((0.003, 0.050, 0.005), (sx * 0.0420, -0.115, yb + 0.030),
                         mat=glow if v else "plastic_dark", bevel=0.001, name="side_led"))
        if v == 2:
            P.append(geo.box((0.004, 0.12, 0.005), (sx * 0.0410, -0.07, yb - 0.034), mat=glow, bevel=0.0015, name="t3_strip"))
    # top display pod + carry rail
    P.append(geo.box((0.050, 0.070, 0.016), (0, -0.110, yb + 0.064), mat="paint_charcoal", bevel=0.005, seg=2, name="display_pod"))
    P.append(geo.box((0.036, 0.050, 0.003), (0, -0.112, yb + 0.0725), mat="screen_amber", name="screen", uv="fit_xy"))
    for k in range(3):
        P.append(geo.box((0.006, 0.005, 0.003), (-0.012 + 0.012 * k, -0.068, yb + 0.0700),
                         mat=glow if k <= v else "plastic_dark", bevel=0.001, name="charge_led"))
    rail = [(0, -0.165, yb + 0.056), (0, -0.160, yb + 0.090), (0, -0.040, yb + 0.090), (0, -0.030, yb + 0.050)]
    P.append(geo.sweep(rail, 0.0055, "dark_metal", sides=10, smooth=3, name="rail"))
    for p in (rail[0], rail[-1]):
        P.append(geo.cyl(0.009, 0.008, p, (0, 0, 0), "steel", sides=12, name="rail_foot"))

    # ---------------- rear power cell
    cell = [(0.0, -0.272), (0.026, -0.272), (0.033, -0.268), (0.036, -0.260), (0.036, -0.205), (0.033, -0.196), (0.0, -0.196)]
    P.append(C.lathe_y(cell, yb, chassis, "cell", sides=32, bevel=0.0015, seg=1))
    P.append(C.ring_y(-0.233, yb, 0.0372, 0.034, 0.030 if v else 0.018, glow, sides=32, name="cell_window"))
    for y in (-0.252, -0.214):
        P.append(C.ring_y(y, yb, 0.039, 0.034, 0.006, accent, sides=32, name="cell_band", bevel=0.001, seg=1))
    P.append(C.torus_y(-0.2735, yb, 0.019, 0.0035, "steel", sides=24, ring_sides=6, name="cell_handle"))
    P.append(geo.cyl(0.010, 0.004, (0, -0.2745, yb), (90, 0, 0), "emissive_orange", sides=16, name="cell_eye"))
    if v == 2:  # twin auxiliary capacitors on the flanks of the cell
        for sx in (-1, 1):
            P.append(geo.cyl(0.012, 0.06, (sx * 0.038, -0.236, yb - 0.022), (90, 0, 0), "paint_blue", sides=14, bevel=0.003, seg=1,
                             name="capacitor"))
            P.append(geo.cyl(0.0125, 0.006, (sx * 0.038, -0.236, yb - 0.022), (90, 0, 0), glow, sides=14, name="cap_glow"))

    # ---------------- barrel: collar, finned heat sink around an orange plasma core, shroud, nozzle
    P.append(C.lathe_y([(0.030, 0.030), (0.036, 0.034), (0.036, 0.052), (0.031, 0.056)], yb, "dark_metal", "barrel_collar",
                       sides=32, close_start=False, close_end=False))
    P.append(C.lathe_y([(0.020, 0.050), (0.020, 0.300)], yb, "titanium", "barrel", sides=24, close_start=False, close_end=False))
    P.append(C.lathe_y([(0.0215, 0.070), (0.0215, 0.178)], yb, "emissive_orange", "plasma_core", sides=24, close_start=False,
                       close_end=False))
    nf = [8, 10, 12][v]
    for k in range(nf):
        a = 360.0 * k / nf
        d = Vector((math.sin(math.radians(a)), 0, math.cos(math.radians(a))))
        P.append(geo.box((0.0034, 0.104, 0.027), d * 0.0345 + Vector((0, 0.124, yb)), (0, a, 0), "aluminum", bevel=0.0012, seg=1,
                         name="fin"))
    for y in (0.068, 0.180):
        P.append(C.ring_y(y, yb, 0.0390, 0.020, 0.007, "dark_metal", sides=32, name="fin_clamp", bevel=0.0015, seg=1))
    if v >= 1:
        for y in (0.090, 0.158):
            P.append(C.torus_y(y, yb, 0.0425, 0.0026, "copper", sides=28, ring_sides=6, name="coil"))
    P.append(C.torus_y(0.193, yb, 0.0385, 0.0035, glow, sides=32, ring_sides=6, name="ready_ring"))
    shroud = [(0.030, 0.188), (0.040, 0.196), (0.041, 0.248), (0.031, 0.312), (0.021, 0.330), (0.0, 0.330)]
    P.append(C.lathe_y(shroud, yb, accent, "shroud", sides=32, bevel=0.002, seg=1, close_start=False))
    for k in range(4):  # cooling slots on the shroud
        a = 45.0 + 90.0 * k
        d = Vector((math.sin(math.radians(a)), 0, math.cos(math.radians(a))))
        P.append(geo.box((0.008, 0.030, 0.003), d * 0.0405 + Vector((0, 0.222, yb)), (0, a, 0), "paint_charcoal", bevel=0.001,
                         name="shroud_slot"))
    P.append(C.lathe_y([(0.017, 0.326), (0.015, 0.346), (0.010, 0.356), (0.0075, 0.358)], yb, "chrome", "nozzle", sides=24,
                       close_start=False, close_end=False))
    P.append(C.torus_y(0.334, yb, 0.0205, 0.0028, "emissive_orange", sides=24, ring_sides=6, name="tip_glow"))
    P.append(geo.cyl(0.0075, 0.003, (0, 0.3585, yb), (-90, 0, 0), "emissive_orange", sides=16, name="emitter"))

    # ---------------- gas line from the cell to the shroud
    gas = [(0.036, -0.215, yb - 0.026), (0.047, -0.150, yb - 0.044), (0.046, 0.020, yb - 0.040), (0.040, 0.120, yb - 0.046),
           (0.034, 0.200, yb - 0.028)]
    P.append(geo.sweep(gas, 0.0045, "copper", sides=8, smooth=4, name="gas_line"))
    for y in (-0.10, 0.0):
        P.append(geo.box((0.010, 0.008, 0.012), (0.046, y, yb - 0.042), mat="dark_metal", bevel=0.002, name="clamp"))

    # ---------------- grip, trigger, guard, hose
    P.append(C.pistol_grip(0.13, 0.040, 0.058, -12.0, (0, 0, -0.005), "rubber_grip", chassis, name="grip"))
    P.append(geo.box((0.046, 0.068, 0.016), (0, -0.014, -0.073), (-12, 0, 0), accent, bevel=0.006, seg=2, name="grip_cap"))
    P.append(C.trigger(0.045, 0.030, -10.0, "paint_red", 0.011))
    P.append(C.trigger_guard((0, 0.030, 0.038), 0.088, (0, 0.034, -0.024), 0.0052, chassis))
    hose = [(0, -0.018, -0.08), (0, -0.026, -0.15), (-0.01, -0.07, -0.23), (-0.03, -0.16, -0.29)]
    P.append(geo.cyl(0.018, 0.020, (0, -0.019, -0.086), (-8, 0, 0), "dark_metal", sides=16, bevel=0.003, seg=1, name="hose_collar"))
    P += C.hose_with_rings(hose, 0.0125, "rubber", "dark_metal", 4, (1, 2))
    return geo.join(P, "cutter")


# =====================================================================================
# EVA glove + sleeve holding a tool grip (first person, same origin as the tools)
# =====================================================================================

@family("Gear_HandRight", "Tools", "gear:hand_right", variants=1, budget=(3000, 20000), pivot=None, lods=(1.0,),
        views=((60, 12), (300, 22), (150, 30)), render_res=(640, 520), notes="Right EVA glove wrapped around the tool grip.")
def hand_right(v, seed):
    P = []
    # grip axis: tilted -12..-14 deg about X, centred at the origin; the hand wraps it from +X (right side)
    tilt = -13.0

    def grip_space(p):
        """Transform a point from grip space (z along the grip) to model space."""
        a = math.radians(tilt)
        x, y, z = p
        return (x, y * math.cos(a) - z * math.sin(a), y * math.sin(a) + z * math.cos(a))

    # palm: rounded block behind and right of the grip
    palm = geo.box((0.05, 0.075, 0.095), (0, 0, 0), mat="fabric_white", bevel=0.022, seg=3, name="palm")
    geo.transform(palm, loc=(0.028, -0.028, 0.0))
    geo.transform(palm, rot=(tilt, 0, 0))
    P.append(palm)
    P.append(geo.box((0.052, 0.05, 0.06), grip_space((0.034, -0.03, 0.0)), (tilt, 0, 0), "rubber_grip", bevel=0.015, seg=2, name="palm_pad"))
    # four fingers curled around the front of the grip (three segments each)
    for k in range(4):
        z = 0.035 - k * 0.026
        r = 0.0115 - k * 0.0006
        pts = [grip_space((0.03, 0.012, z)), grip_space((0.025, 0.042, z)), grip_space((0.0, 0.052, z - 0.002)),
               grip_space((-0.026, 0.04, z - 0.004)), grip_space((-0.03, 0.015, z - 0.004))]
        P.append(geo.sweep(pts, r, "fabric_white", sides=10, smooth=3, name="finger"))
        P.append(geo.sphere(r * 1.02, pts[-1], mat="rubber", seg_u=10, seg_v=6, name="tip"))
        P.append(geo.box((0.012, 0.004, 0.018), grip_space((0.0, 0.056, z - 0.002)), (tilt, 0, 0), "rubber", bevel=0.002, name="knuckle"))
    # thumb over the top of the grip
    tpts = [grip_space((0.04, -0.01, 0.05)), grip_space((0.03, 0.012, 0.07)), grip_space((0.005, 0.03, 0.075)), grip_space((-0.012, 0.035, 0.068))]
    P.append(geo.sweep(tpts, 0.0125, "fabric_white", sides=10, smooth=3, name="thumb"))
    P.append(geo.sphere(0.0125, tpts[-1], mat="rubber", seg_u=10, seg_v=6))
    # back of hand armour plate with cyan status light (art board)
    back = geo.box((0.012, 0.07, 0.08), grip_space((0.056, -0.025, 0.0)), (tilt, 0, 0), "plastic_white", bevel=0.005, name="back_plate")
    P.append(back)
    P.append(geo.box((0.004, 0.03, 0.012), grip_space((0.063, -0.02, 0.02)), (tilt, 0, 0), "emissive_cyan", name="status"))
    # cuff and sleeve (orange suit sleeve, white cuff ring, cyan band) going back towards the camera
    wrist = Vector(grip_space((0.03, -0.075, -0.035)))
    arm_dir = Vector((0.18, -0.85, -0.5)).normalized()
    rot = C.rot_to(arm_dir)
    P.append(geo.cyl(0.042, 0.05, wrist + arm_dir * 0.01, rot, "rubber_seal", sides=20, bevel=0.008, name="wrist"))
    P.append(geo.cyl(0.052, 0.06, wrist + arm_dir * 0.055, rot, "plastic_white", sides=20, bevel=0.012, seg=2, name="cuff"))
    P.append(geo.torus(0.053, 0.006, wrist + arm_dir * 0.06, rot, "emissive_cyan", sides=20, ring_sides=5, name="cuff_light"))
    sleeve_pts = [wrist + arm_dir * 0.08, wrist + arm_dir * 0.25, wrist + arm_dir * 0.45 + Vector((0.02, 0, -0.02))]
    P.append(geo.sweep(sleeve_pts, 0.058, "fabric_orange", sides=16, smooth=3, radius_end=0.075, name="sleeve"))
    for t in (0.18, 0.32):
        P.append(geo.torus(0.064 + t * 0.03, 0.007, wrist + arm_dir * t, rot, "fabric_white", sides=16, ring_sides=5, name="sleeve_fold"))
    return geo.join(P, "hand_right")


# =====================================================================================
# Jetpack with oxygen tanks, cargo container (displayed in the capsule; menu showcase)
# =====================================================================================

@family("Gear_Jetpack", "Tools", "gear:jetpack", variants=1, budget=(3000, 20000), pivot=None, lods=(1.0, 0.5),
        views=((200, 15), (40, 20)), render_res=(560, 560), notes="Backpack: 0.6 m tall, back plate towards -Y, thrusters at the bottom.")
def jetpack(v, seed):
    P = []
    P.append(geo.box((0.46, 0.2, 0.58), (0, 0, 0), mat="paint_white", bevel=0.05, seg=3, name="shell"))
    P.append(geo.box((0.4, 0.04, 0.5), (0, -0.11, 0), mat="paint_charcoal", bevel=0.015, name="back_plate"))
    for sx in (-1, 1):
        P.append(geo.cyl(0.08, 0.52, (sx * 0.16, 0.12, 0.0), mat="paint_blue" if sx < 0 else "paint_orange", sides=20, bevel=0.03, seg=2, name="o2_tank"))
        P.append(geo.cyl(0.03, 0.06, (sx * 0.16, 0.12, 0.29), mat="steel", sides=10))
        P += C.nozzle((sx * 0.16, 0.06, -0.33), (0, 0, -1), 0.02, 0.05, 0.07, mat="titanium", sides=14)
        P.append(geo.torus(0.05, 0.006, (sx * 0.16, 0.06, -0.4), mat="emissive_cyan", sides=14, ring_sides=4))
    P.append(geo.box((0.12, 0.04, 0.16), (0, 0.11, 0.12), mat="screen_cyan", name="gauge", uv="fit_xz"))
    P.append(geo.box((0.4, 0.02, 0.05), (0, 0.11, -0.2), mat="hazard_stripes", name="stripe"))
    P.append(geo.sweep([(-0.16, 0.12, 0.31), (-0.05, 0.16, 0.35), (0.1, 0.16, 0.33), (0.16, 0.12, 0.31)], 0.012, "aluminum", sides=8))
    for sx in (-1, 1):
        P.append(geo.box((0.06, 0.03, 0.5), (sx * 0.15, -0.14, 0.0), mat="fabric_white", bevel=0.01, name="strap"))
    return geo.join(P, "jetpack")


@family("Gear_CargoContainer", "Tools", "gear:cargo", variants=1, budget=(2000, 16000), pivot=None, lods=(1.0, 0.5),
        views=((35, 30), (200, 20)), render_res=(640, 520), notes="Cargo intake bin from the art board (decor / menu).")
def cargo(v, seed):
    P = []
    outline = geo.chamfer_rect(0.9, 0.6, 0.12)
    shell = geo.prism(outline, 0.45, (0, 0, 0), mat="paint_white", bevel=0.03, seg=2, name="bin")
    cut = geo.prism(geo.chamfer_rect(0.8, 0.5, 0.1), 0.45, (0, 0, 0.06), mat="dark_metal", name="cut")
    geo.boolean_cut(shell, cut)
    P.append(shell)
    P.append(geo.box((0.6, 0.012, 0.035), (0, -0.305, 0.12), mat="emissive_cyan", name="glow"))
    P.append(geo.box((0.5, 0.01, 0.08), (0.1, -0.305, -0.08), mat="marking_chevrons", name="chevrons", uv="fit_xz"))
    P.append(C.handrail((-0.35, -0.3, 0.2), (0.35, -0.3, 0.2), 0.07, 0.016, "paint_yellow", up=(0, -1, 0))[0])
    for k in range(5):  # loose debris inside
        P.append(geo.box((0.12, 0.08, 0.04), (-0.25 + k * 0.12, (k % 2) * 0.1 - 0.05, -0.08), (10 * k, 20, 30 * k), "aluminum_raw", bevel=0.01))
    return geo.join(P, "cargo")


# =====================================================================================
# A5 collector drones (tier variants): ducted fans, magnetic grabber, status lights
# =====================================================================================

@family("Drone_Collector", "Drones", "drone:collector", variants=3, budget=(2000, 12000), max_dim=1.05, lods=(1.0, 0.4),
        views=((35, 25), (200, 10)), render_res=(640, 480), notes="V0..V2 = drone tiers (visual only). Forward = Unity +Z.")
def drone(v, seed):
    P = []
    body_mat = ["paint_white", "paint_white", "paint_charcoal"][v]
    accent = ["paint_orange", "paint_yellow", "paint_orange"][v]
    # central pod
    prof = [(0.0, -0.09), (0.16, -0.09), (0.22, -0.05), (0.23, 0.03), (0.18, 0.08), (0.08, 0.1), (0.0, 0.1)]
    P.append(geo.lathe(prof, mat=body_mat, sides=24, name="pod", bevel=0.006, seg=1))
    P.append(geo.ring(0.236, 0.22, 0.03, (0, 0, -0.01), mat=accent, sides=24, name="belt"))
    P.append(geo.box((0.1, 0.03, 0.025), (0, 0.22, 0.0), mat="emissive_cyan", name="eye"))  # forward light
    P.append(geo.cyl(0.05, 0.02, (0, 0, 0.105), mat="glass_dark", sides=16, name="sensor"))
    # four ducted fans on arms
    for k in range(4):
        a = math.radians(45 + 90 * k)
        d = Vector((math.cos(a), math.sin(a), 0))
        P.append(geo.box((0.26, 0.05, 0.035), d * 0.3, (0, 0, math.degrees(a)), "dark_metal", bevel=0.01, name="arm"))
        c = d * 0.46
        P.append(geo.ring(0.15, 0.125, 0.07, c, mat=body_mat, sides=24, bevel=0.01, seg=1, name="duct"))
        P.append(geo.torus(0.137, 0.006, c + Vector((0, 0, 0.037)), mat="emissive_cyan" if v else "led_strip", sides=24, ring_sides=4))
        P.append(geo.cyl(0.025, 0.04, c, mat="steel", sides=10, name="hub"))
        for b in range(3):
            ba = 2 * math.pi * b / 3 + k
            P.append(geo.box((0.1, 0.025, 0.006), c + Vector((math.cos(ba) * 0.06, math.sin(ba) * 0.06, 0)), (12, 0, math.degrees(ba)), "plastic_dark", name="blade"))
    # magnetic grabber underneath: ring with cyan core and three claws
    P.append(geo.cyl(0.05, 0.08, (0, 0, -0.13), mat="dark_metal", sides=12, name="grab_mast"))
    P.append(geo.ring(0.1, 0.06, 0.03, (0, 0, -0.18), mat=accent, sides=20, name="grab_ring"))
    P.append(geo.cyl(0.055, 0.01, (0, 0, -0.19), mat="emissive_cyan", sides=16, name="grab_core"))
    for k in range(3):
        a = 2 * math.pi * k / 3
        p0 = (math.cos(a) * 0.09, math.sin(a) * 0.09, -0.18)
        p1 = (math.cos(a) * 0.13, math.sin(a) * 0.13, -0.26)
        p2 = (math.cos(a) * 0.08, math.sin(a) * 0.08, -0.32)
        P.append(geo.sweep([p0, p1, p2], 0.012, "steel", sides=6, smooth=2))
    if v >= 1:  # tier 2+: extra battery pods
        for sx in (-1, 1):
            P.append(geo.cyl(0.04, 0.16, (sx * 0.2, -0.1, -0.06), (90, 0, 0), "paint_blue", sides=12, bevel=0.01))
    if v == 2:  # tier 3: antenna + top light bar
        P += C.antenna_rod((0.08, -0.08, 0.1), (0, 0, 1), 0.18, r=0.006, tip="emissive_cyan")
        P.append(geo.box((0.2, 0.03, 0.02), (0, 0, 0.11), mat="emissive_cyan", name="top_bar"))
    return geo.join(P, "drone")
