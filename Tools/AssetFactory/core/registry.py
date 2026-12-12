"""Registry of asset families. Generators register themselves with @family(...)."""

FAMILIES = {}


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
