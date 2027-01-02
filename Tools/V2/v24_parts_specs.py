"""Packs for build_v24_parts.py. Source axes are Blender's (Z up); after the yaw +Y is the game's forward (+Z)."""

FIELD = [1.0, 0.5, 0.25]  # three levels for anything repeated in the field; the far proxies are the game's own boxes


def junk(*objs, lods=None):
    return dict(group="Debris", lods=lods or FIELD, variants=[dict(objs=[o], center=True, fit=1.0) for o in objs])


PACKS = {
    # AIRLOCK-01 B, closed pose. V0 = ring and plate, V1 = leaf on the +X side with the centre lock, V2 = leaf on the -X side.
    # The ring is 4.4 m across, its opening 3.3 m: the 3 x 3 m corridor stays free.
    "Airlock_Door": dict(src="AIRLOCK-01-B/free-airlock-door.glb", tex="Airlock_Door", scale=0.0086, origin=(-2.0, 0.0, 247.3), emission=0.6, families={
        "Airlock_Door": dict(group="Ship", lods=[1.0], variants=[
            dict(objs=["."], skip=["^(Left|Right)_([Dd]oor|[Hh]ydrolic|[Ll]ower|[Uu]pper)", "^Center_Lock"]),
            dict(objs=["^Left_([Dd]oor|[Hh]ydrolic|[Ll]ower|[Uu]pper)", "^Center_Lock"]),
            dict(objs=["^Right_([Dd]oor|[Hh]ydrolic|[Ll]ower|[Uu]pper)"])])}),

    # RECYCLE-01 A: the portal shell (ring), 4.2 m. Its floor boxes and the walkway have no place on a hull in space.
    "Recycler_Gateway": dict(src="RECYCLE-01-A/sci-fi-portal-gateway.glb", tex="Recycler_Gateway", tile=1024, families={
        "Recycler_Gateway": dict(group="Station", lods=[1.0, 0.5], variants=[dict(objs=["^Object_(8|10)$"], center=True, fit=4.2)])}),
    # RECYCLE-01 B: the inner ring with light strips, without its concrete pedestal.
    "Recycler_Portal": dict(src="RECYCLE-01-B/sci-fi-portal-asset.glb", tex="Recycler_Portal", hue=(0.35, 0.75, 1.0), emission=0.5, families={
        "Recycler_Portal": dict(group="Station", lods=[1.0, 0.5], variants=[dict(objs=["^Object_8$"], center=True, fit=3.1)])}),
    # RECYCLE-01 C: the rotor, its axis turned along the furnace.
    "Recycler_Rotor": dict(src="RECYCLE-01-C/sci-fi-space-station-rotor-nexus.glb", tex="Recycler_Rotor", axes=(90.0, 0.0, 0.0), families={
        "Recycler_Rotor": dict(group="Station", lods=[0.5, 0.2], variants=[dict(objs=["."], center=True, fit=3.6)])}),
    # RECYCLE-01 E: the face of the round portal (its housing and stairs are replaced by the furnace); the swirl is also rendered to a
    # grey picture for the pulsing disc of the intake (V2FurnaceIntake), radius in metres.
    "Recycler_Gate": dict(src="RECYCLE-01-E/sci-fi-portal-gate.glb", tex="Recycler_Gate", tile=2048, glow=0.4, snapshot=("V24_RecyclerVortex", 0.93), families={
        "Recycler_Gate": dict(group="Station", lods=[0.6, 0.25], variants=[dict(objs=["."], center=True, fit=2.7,
                              cut=lambda c: (c.x * c.x + (c.z - 0.1) ** 2) ** 0.5 < 0.68 and -0.25 < c.y < 0.3)])}),

    # STATION-01 A: 6.6 m wide, screens towards +Y (yaw 180 turns them to the hall).
    "Station_WallConsole": dict(src="STATION-01-A/large-wall-mounted-computer-console.glb", tex="Station_WallConsole", yaw=180.0, scale=0.2493, emission=0.35, families={
        "Station_WallConsole": dict(group="Interior", lods=[1.0], variants=[dict(objs=["."], center=True)])}),
    # STATION-01 C without its transparent glass panes: they are opaque in a one-material model and would hide the display.
    "Station_Terminal": dict(src="STATION-01-C/spacecraft-control-terminal-console-red.glb", tex="Station_Terminal", tile=512, emission=0.35, families={
        "Station_Terminal": dict(group="Interior", lods=[0.35, 0.12], variants=[dict(objs=["."], skip=[r"^defaultMaterial$", r"\.(001|009|010)$"], center=True)])}),

    "Oxygen_Tank": dict(src="OXYGEN-01-A/sci-fi-oxygen-tank.glb", tex="Oxygen_Tank", tile=1024, glow=0.4, families={
        "Oxygen_Tank": dict(group="Interior", lods=[0.4, 0.15], variants=[dict(objs=["."], center=True, fit=1.05)])}),

    "Light_Caged": dict(src="LIGHT-01-A/caged_hanging_light_1k.gltf", tex="Light_Caged", yaw=90.0, lamp=(1.0, 0.92, 0.8), families={
        "Light_Caged": dict(group="Interior", lods=[0.35, 0.12], variants=[dict(objs=["."])])}, origin=(0.0, 0.0, 0.0)),
    # LIGHT-01 C: opaque glass (one draw call), lit from inside.
    "Light_Security": dict(src="LIGHT-01-C/security_light_1k.gltf", tex="Light_Security", tile=512, emit={"security_light_glass": 0.55, "security_light_bulb": 0.8}, families={
        "Light_Security": dict(group="Interior", lods=[1.0, 0.4], variants=[dict(objs=["."])])}, origin=(0.0, 0.0292, 0.0)),

    # INT-04 A: straight 1.95 m, straight 0.86 m, valve, elbow, tee. Pipe axis = up.
    "Pipes_Industrial": dict(src="INT-04-A/modular_industrial_pipes_01_1k.gltf", tex="Pipes_Industrial", tile=1024, families={
        "Pipes_Industrial": dict(group="Interior", lods=[1.0, 0.4], variants=[dict(objs=["_pipe0%d$" % n], center=True) for n in (2, 1, 8, 4, 6)])}),
    # INT-04 B: the sources are 1 cm house cables; three times larger they read as ship wiring. Back plane at y = 0 faces the wall.
    "Cables_Electric": dict(src="INT-04-B/modular_electric_cables_1k.gltf", tex="Cables_Electric", tile=512, scale=3.0, families={
        "Cables_Electric": dict(group="Interior", lods=[0.7, 0.3], variants=[dict(objs=["^%s$" % n], center=True) for n in
                                                                              ("cable_double_alt_long", "cable_box_4way", "cable_straight_long", "cable_box_3way")])}),

    # INTERIOR-01 B: the technical wall (all parts left of x = -3, without the end column). Height 10.06 -> 4.7 m, the hall's visible ceiling.
    "Corridor_Wall": dict(src="INTERIOR-01-B/sci-fi-corridor.glb", tex="Corridor_Wall", tile=1024, yaw=90.0, scale=0.4672, origin=(-7.1736, -0.628, 0.0), emission=0.8, families={
        "Corridor_Wall": dict(group="Interior", lods=[1.0, 0.4], variants=[
            dict(objs=[r"^Object_(4|6|8|9|11|13|15|25|27|29|31|33|39|41|43|56|58|60|62|64)$"])])}),

    "Rare_CargoCrate": dict(src="RARE-01-A/sci-fi-cargo-crate.glb", tex="Rare_CargoCrate", tile=1024, glow=0.4, weld=40.0, families={
        "Rare_CargoCrate": dict(group="Components", lods=[0.2, 0.08, 0.03], variants=[dict(objs=["."], center=True, fit=1.0)])}),
    "Rare_Container": dict(src="RARE-01-B/sci-fi_container.gltf", tex="Rare_Container", tile=1024, families={
        "Rare_Container": dict(group="Components", lods=[1.0, 0.45, 0.45], variants=[dict(objs=["."], center=True, fit=1.0)])}),
    "Rare_FlightRecorder": dict(src="RARE-02-A/flight-data-recorder.glb", tex="Rare_FlightRecorder", tile=1024, weld=40.0, families={
        "Rare_FlightRecorder": dict(group="Components", lods=[0.2, 0.08, 0.03], variants=[dict(objs=["."], center=True, fit=1.0)])}),

    # DEBRIS-01 A and B split into single pieces; each pack is one shared atlas (the author's).
    "Junk_A": dict(src="DEBRIS-01-A/spaceships-junk-yard-asset-part1.glb", tex="Junk_A", metal_scale=0.35, emission_scale=0.1, families={
        "Debris_JunkPanel": junk("^Panel01a 000", "^Panel01b 000", "^PentagonPlatform01 000", lods=[1.0, 1.0, 1.0]),
        "Debris_JunkTank": junk("^Tank01 000"),
        "Debris_JunkTechbox": junk("^Techbox01 000", "^Techbox02 000"),
        "Debris_JunkFrame": junk("^Scaffold01 000", "^Ring01d 000", "^Ring00c 000", lods=[1.0, 1.0, 0.6])}),
    "Junk_B": dict(src="DEBRIS-01-B/spaceships-junk-yard-asset-part2.glb", tex="Junk_B", metal_scale=0.35, emission_scale=0.1, families={
        "Debris_JunkEngine": junk("^Engine01 001", "^U_Enginesmodule01 001"),
        "Debris_JunkAntenna": junk("^U_Antenna01 001", lods=[0.6, 0.3, 0.12]),
        "Debris_JunkHead": junk("^U_Headmodule01 001"),
        "Debris_JunkTankSmall": junk("^Tank01v3 001")}),
}
