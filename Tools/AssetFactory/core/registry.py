"""Registry of asset families. Generators register themselves with @family(...)."""

FAMILIES = {}

# Hero families: unique UVs + their own baked PBR texture set (textures/hero_bake.py) instead of the
# shared atlas. Value = texture size. Kept here (not in the @family decorators) so the generator
# files stay independent of the texturing decision.
#   4096 only for the capsule exterior (the home base seen at every dock, up close during EVA): at
#   2048 it would get ~90 px/m, at 4096 ~175 px/m (after hidden-face island shrinking).
#   Close-up micro detail on every hero comes from the tiling URP detail maps (Textures/Detail).
#
#   NOT hero (measured 2026-12-13, visible texel density of a unique 4K bake):
#     Ship_Exterior 25 px/m, Ship_Interior 31 px/m, Capsule_Interior (2K) 76 px/m - far below the
#     tiling atlas (~250-400 px/m) and very blurry in first person. Architecture-scale meshes keep
#     the atlas (tiling, re-painted in art pass 2) until a trim-sheet / tiling-material + unique
#     AO-mask (UV1) path exists. hero_bake warns when a bake drops below MIN_DENSITY.
HERO = {
    "Capsule_Exterior": 4096,
    "Capsule_HatchDoor": 2048,      # side hatch leaf, seen up close at every entry/exit
    "Capsule_Console": 1024,
    "Tool_Magnet": 2048,
    "Tool_Cutter": 2048,
    "Wreck_Satellite": 2048,
    "Wreck_FuelTank": 2048,
    "Wreck_RocketStage": 2048,
    "Drone_Collector": 1024,
    "Gear_Jetpack": 1024,
    "Gear_CargoContainer": 1024,
    "Ship_HoloTable": 2048,         # strategic holo table (M12), hero prop in the hall
    # M13 equipment: first-person hand tools match Tool_Magnet / Tool_Cutter; drones match Drone_Collector.
    # Container, compactor, beacon, station, vessel and the small projectiles stay on the tiling atlas.
    "Tool_Winch": 2048,
    "Tool_GravityCollector": 2048,
    "Tool_NetLauncher": 2048,
    "Tool_Shredder": 2048,
    "Tool_Graviton": 2048,          # V2.4
    "Tool_PhaseNet": 2048,          # V2.4
    "Drone_Hauler": 1024,
    "Drone_Dismantler": 1024,
}


def family(name, category, role, variants=1, lods=(1.0, 0.45, 0.18), budget=(50, 2000), max_dim=None,
           pivot="center", views=((35, 22), (215, 18)), render_res=(720, 540), notes=""):
    """
    name      - FBX file / mesh name prefix (Unity finds meshes as <name>_V<i>_LOD<k>)
    category  - output sub-folder under Assets/SpaceCleaner/Art/Models
    role      - what the game uses it for (read by the Unity ArtLibrary builder), e.g. "debris:0"
    variants  - number of visual variants; the builder is called as fn(variant_index, seed)
    max_dim   - if set, each variant is centred and scaled so its largest side equals this (game units)
    pivot     - "center", "base" or None (keep authored coordinates)
    """
    def deco(fn):
        FAMILIES[name] = dict(name=name, category=category, role=role, variants=variants, lods=lods,
                              budget=budget, max_dim=max_dim, pivot=pivot, views=views, render_res=render_res,
                              build=fn, notes=notes)
        return fn
    return deco
