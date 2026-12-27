"""
V2.4 tools assembled on the V1 bodies. Approved by the owner on 2026-12-25 (GRAVITON-01 B, PHASE-01 B).

Graviton  = V1 shredder body, enlarged, + gravity nozzle + reinforced power block; both grips kept.
Phase net = V1 winch body, energy reactor instead of the drum + unfolding phase emitters instead of the harpoon.

Conventions as in m13_equipment.py: grip centre at the origin, forward = Blender +Y = Unity +Z.
"""
import math

from mathutils import Vector

from core import geo
from core.registry import family
from generators import common as C
from generators import m13_equipment as M

GLOW = "emissive_cyan"
GRAVITON_SCALE = 1.12
GRAVITON_MOUTH = (0.0, 0.330, 0.112)   # field origin (Blender coordinates)
PHASE_MOUTH = (0.0, 0.300, M.WINCH_YB)     # between the unfolded emitters
BODY_TIER = 1                             # visual tier of the V1 body the tools are built on


def v1_parts(builder, v, drop):
    """Runs a V1 tool builder and returns its separate parts without the ones named in `drop`."""
    got, real = [], geo.join
    M.geo.join = lambda parts, name: got.extend(parts)
    try:
        builder(v, 0)
    finally:
        M.geo.join = real
    keep, gone = [], []
    for p in got:
        (gone if p.name.split(".")[0] in drop else keep).append(p)
    geo.delete(gone)
    return keep


HANDLE = {"grip", "grip_cap", "trigger", "guard", "trigger_housing", "hose_collar", "hose", "hose_ring"}


@family("Tool_Graviton", "Tools", "tool:graviton", budget=(3000, 30000), pivot=None, lods=(1.0, 0.5),
        views=((62, 14), (135, 12), (300, 20)), render_res=(640, 520),
        notes="V2.4 Graviton on the enlarged V1 shredder body, tool convention. Emitter at Unity %s." % M.uf(GRAVITON_MOUTH))
def graviton(v, seed):
    accent, chassis = M.tier_mats(BODY_TIER)
    P = v1_parts(M.shredder, BODY_TIER, {
        "throat", "frame_h", "frame_v", "frame_hazard", "lip_h", "lip_v", "cheek_plate", "cheek_hazard", "cheek_bolt", "cheek_led",
        "bearing", "roller_core", "cutter_disc", "ram_lug", "ram_end", "piston_eye", "piston_body", "piston_rod", "side_hazard",
        "chute", "chute_mouth", "chute_hazard", "bale", "comp_plate", "motor", "motor_fin", "motor_cap", "motor_glow", "motor_saddle",
        "belt_cover", "carry", "carry_grip", "carry_foot", "vent"} | HANDLE)
    s, z0 = GRAVITON_SCALE, M.SHRED_YB - 0.068          # enlarge the body, keep its underside on the grip
    for p in P:
        geo.transform(p, loc=(0, 0.050, -z0))
        geo.transform(p, scale=(s, s, s))
        geo.transform(p, loc=(0, -0.050, z0))
    yb = GRAVITON_MOUTH[2]

    # ---------------- gravity nozzle: throat, flared bell, field rings, four pole shoes
    P.append(C.lathe_y([(0.060, 0.100), (0.078, 0.112), (0.078, 0.150), (0.066, 0.162)], yb, chassis, "throat", sides=40))
    P.append(C.lathe_y([(0.064, 0.155), (0.070, 0.190), (0.094, 0.232), (0.128, 0.268), (0.140, 0.290), (0.140, 0.302),
                        (0.132, 0.306)], yb, "paint_white", "bell", sides=48, close_start=False, close_end=False))
    P.append(C.lathe_y([(0.132, 0.306), (0.120, 0.284), (0.086, 0.246), (0.062, 0.205), (0.054, 0.170)], yb, "dark_metal",
                       "bell_in", sides=48, close_start=False, close_end=False, flip=False))
    P.append(C.torus_y(0.302, yb, 0.1365, 0.0050, GLOW, sides=56, name="mouth_ring"))
    for y, r in ((0.268, 0.1040), (0.238, 0.0800), (0.210, 0.0640)):
        P.append(C.torus_y(y, yb, r, 0.0032, GLOW, sides=48, ring_sides=6, name="field_ring"))
    P.append(geo.sphere(0.034, (0, 0.196, yb), mat=GLOW, name="core"))
    for y, r in ((0.176, 0.071), (0.128, 0.081)):
        P.append(C.ring_y(y, yb, r + 0.006, r - 0.004, 0.010, accent, sides=40, name="collar", bevel=0.002, seg=1))
    for k in range(4):
        a = math.radians(45 + 90 * k)
        d = Vector((math.cos(a), 0, math.sin(a)))
        c = Vector((0, 0, yb))
        P.append(M.plank(c + d * 0.088 + Vector((0, 0.118, 0)), c + d * 0.158 + Vector((0, 0.262, 0)), 0.030, 0.014, accent, d,
                         bevel=0.004, seg=2, name="shoe"))
        P.append(M.plank(c + d * 0.158 + Vector((0, 0.256, 0)), c + d * 0.150 + Vector((0, 0.330, 0)), 0.026, 0.014, "dark_metal", d,
                         bevel=0.004, seg=2, name="shoe_tip"))
        P.append(M.plank(c + d * 0.1500 + Vector((0, 0.274, 0)), c + d * 0.1425 + Vector((0, 0.326, 0)), 0.014, 0.006, GLOW, d,
                         name="shoe_glow"))
        P.append(M.rod(c + d * 0.084 + Vector((0, 0.150, 0)), c + d * 0.122 + Vector((0, 0.246, 0)), 0.0055, "chrome", name="shoe_rod"))

    # ---------------- reinforced power block on top: caged core between two armoured ends, side cells, power leads
    pz = 0.105 + 0.136
    P.append(geo.box((0.120, 0.230, 0.022), (0, -0.085, pz - 0.044), mat=chassis, bevel=0.006, seg=2, name="block_base"))
    P.append(M.cyl_ax((0, -0.085, pz), (0, 1, 0), 0.030, 0.150, GLOW, sides=28, name="block_core"))
    for k in range(6):
        P.append(M.ring_ax((0, -0.140 + 0.022 * k, pz), (0, 1, 0), 0.041, 0.031, 0.008, "aluminum", sides=28, name="block_fin"))
    for y in (-0.180, 0.010):
        P.append(M.cyl_ax((0, y, pz), (0, 1, 0), 0.047, 0.036, accent, sides=32, bevel=0.005, seg=2, name="block_end"))
        P.append(geo.box((0.078, 0.034, 0.050), (0, y, pz - 0.028), mat=chassis, bevel=0.005, seg=2, name="block_foot"))
    P.append(M.torus_ax((0, -0.199, pz), (0, 1, 0), 0.026, 0.0034, GLOW, sides=28, name="block_light"))
    for sx in (-1, 1):
        P.append(M.rod((sx * 0.047, -0.170, pz + 0.016), (sx * 0.047, 0.004, pz + 0.016), 0.0060, "dark_metal", name="block_bar"))
        P.append(M.cyl_ax((sx * 0.062, -0.085, pz - 0.022), (0, 1, 0), 0.0155, 0.140, "paint_blue", sides=20, bevel=0.003, name="cell"))
        for y in (-0.158, -0.012):
            P.append(M.cyl_ax((sx * 0.062, y, pz - 0.022), (0, 1, 0), 0.0170, 0.012, "steel", sides=20, bevel=0.002, name="cell_cap"))
        P.append(geo.sweep([(sx * 0.040, 0.022, pz), (sx * 0.055, 0.070, pz + 0.006), (sx * 0.066, 0.105, pz - 0.030),
                            (sx * 0.056, 0.128, yb + 0.062)], 0.0062, "rubber", name="lead"))
        P.append(geo.box((0.004, 0.090, 0.036), (sx * 0.1030, 0.030, 0.118), mat="vent_grille", bevel=0.001, name="vent"))
    M.tool_handle(P, accent, chassis, z0)
    return geo.join(P, "graviton")


@family("Tool_PhaseNet", "Tools", "tool:phase_net", budget=(3000, 30000), pivot=None, lods=(1.0, 0.5),
        views=((62, 14), (135, 12), (300, 20)), render_res=(640, 520),
        notes="V2.4 phase net on the V1 winch body, tool convention. Emitter at Unity %s." % M.uf(PHASE_MOUTH))
def phase_net(v, seed):
    accent, chassis = M.tier_mats(BODY_TIER)
    P = v1_parts(M.winch, BODY_TIER, {
        "drum_core", "drum_flange", "flange_rim", "flange_bolt", "cable_wind", "axle_cap", "gearbox", "motor", "motor_fin",
        "motor_cap", "motor_glow", "motor_hub", "brake_disc", "disc_bolt", "caliper", "lead_cheek", "v_roller", "h_roller", "lead_cap",
        "cable_run", "cable_slot", "prong_slot", "muzzle", "bore", "bore_end", "ready_ring", "ready_ring2",
        "drum_plate", "plate_stripe", "plate_bolt", "prong", "prong_pin", "barb_cap", "head_groove", "head_bolt",
        "eye", "eye_shank", "head_body", "head_band", "head_glow", "prong_hub", "penetrator", "tip_glow"} | HANDLE)
    yb = M.WINCH_YB

    # ---------------- energy reactor in the drum's place (axis X): glowing core, coils, armoured ends, saddle
    c = Vector((0, -0.066, yb + 0.084))
    P.append(geo.sphere(0.034, c, mat=GLOW, name="reactor_core"))
    P.append(M.cyl_ax(c, (1, 0, 0), 0.016, 0.110, GLOW, sides=20, name="reactor_axis"))
    for k in range(8):
        a = 2 * math.pi * k / 8
        d = Vector((0, math.cos(a), math.sin(a)))
        P.append(M.rod(c + d * 0.043 + Vector((-0.040, 0, 0)), c + d * 0.043 + Vector((0.040, 0, 0)), 0.0036, "dark_metal", sides=8,
                       name="cage"))
    P.append(M.ring_ax(c, (1, 0, 0), 0.049, 0.040, 0.010, accent, sides=36, bevel=0.002, name="reactor_band"))
    for sx in (-1, 1):
        P.append(M.torus_ax(c + Vector((sx * 0.021, 0, 0)), (1, 0, 0), 0.039, 0.0042, "copper", sides=36, name="coil"))
        P.append(M.cyl_ax(c + Vector((sx * 0.047, 0, 0)), (1, 0, 0), 0.050, 0.016, "paint_white", sides=36, bevel=0.004, seg=2,
                          name="reactor_end"))
        P.append(M.cyl_ax(c + Vector((sx * 0.058, 0, 0)), (1, 0, 0), 0.034, 0.010, chassis, sides=32, bevel=0.003, name="reactor_cap"))
        P.append(M.torus_ax(c + Vector((sx * 0.0635, 0, 0)), (1, 0, 0), 0.024, 0.0030, GLOW, sides=28, name="reactor_light"))
        P.append(geo.prism([(-0.122, yb + 0.030), (-0.010, yb + 0.030), (-0.034, yb + 0.074), (-0.098, yb + 0.074)], 0.010,
                           (sx * 0.044, 0, 0), mat=chassis, plane="YZ", bevel=0.003, seg=2, name="saddle"))
        P.append(geo.sweep([(sx * 0.030, -0.018, yb + 0.070), (sx * 0.034, 0.014, yb + 0.068), (sx * 0.030, 0.050, yb + 0.048),
                            (sx * 0.020, 0.074, yb + 0.030)], 0.0062, "rubber", name="lead"))

    # ---------------- phase head: glowing bore, collar, four unfolded emitter arms with field plates
    P.append(C.lathe_y([(0.0355, 0.222), (0.0480, 0.232), (0.0500, 0.262), (0.0440, 0.274), (0.0310, 0.276)], yb, accent, "collar",
                       sides=36, close_start=False, close_end=False))
    P.append(C.torus_y(0.277, yb, 0.0330, 0.0036, GLOW, sides=36, name="mouth_ring"))
    P.append(C.torus_y(0.218, yb, 0.0375, 0.0030, GLOW, sides=36, name="ready_ring"))
    P.append(M.cyl_ax((0, 0.262, yb), (0, 1, 0), 0.030, 0.006, "dark_metal", sides=28, name="bore_end"))
    P.append(geo.sphere(0.019, (0, 0.268, yb), mat=GLOW, name="emitter_core"))
    for k in range(4):
        a = math.radians(45 + 90 * k)
        d = Vector((math.cos(a), 0, math.sin(a)))
        t = Vector((-math.sin(a), 0, math.cos(a)))
        o = Vector((0, 0, yb))
        hinge, knee, tip = o + d * 0.050 + Vector((0, 0.250, 0)), o + d * 0.104 + Vector((0, 0.292, 0)), o + d * 0.116 + Vector((0, 0.372, 0))
        P.append(M.rod(hinge - t * 0.014, hinge + t * 0.014, 0.0085, "steel", name="hinge"))
        P.append(M.plank(hinge, knee, 0.018, 0.011, "dark_metal", d, bevel=0.003, seg=2, name="arm"))
        P.append(M.rod(knee - t * 0.013, knee + t * 0.013, 0.0080, "steel", name="knee"))
        P.append(M.plank(knee, tip, 0.030, 0.011, "paint_white", d, bevel=0.004, seg=2, name="petal"))
        P.append(M.plank(knee.lerp(tip, 0.18) - d * 0.0060, knee.lerp(tip, 0.88) - d * 0.0060, 0.018, 0.005, GLOW, d, name="field_plate"))
        P.append(geo.sphere(0.0085, tip, mat=GLOW, name="node"))
        P.append(M.rod(o + d * 0.040 + Vector((0, 0.205, 0)), hinge.lerp(knee, 0.62), 0.0036, "chrome", name="actuator"))
    M.tool_handle(P, accent, chassis, yb - 0.038)
    return geo.join(P, "phase_net")

