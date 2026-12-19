using System.Collections;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass D acceptance frames (-sc-scenario fpd): every frame of the pass C set (capsule and ship outside at
    /// stages I–IV, cabin, docking, processing bay, "Kestrel-4"), then the airlock and docking junction, the corridor
    /// from both ends and the hall seen from its far wall. Real frames of the build.
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator PassD(GameRoot root, string tag)
        {
            yield return PassC(root, tag);
            var ship = root.Ship.transform;
            var cap = root.Capsule.transform;

            // the capsule docked at the corridor end: the airlock portal meets the corridor
            // (the capsule's own portal, undocked, is fpc_02; here the docked pose, outside the corridor tube)
            LookFrom(root, ship.TransformPoint(new Vector3(10f, 5f, -17f)), ship.TransformPoint(new Vector3(0f, 1f, -8.5f)));
            yield return Frames(20);
            yield return Shot("fpd_20_docking_junction_" + tag);
            LookFrom(root, ship.TransformPoint(new Vector3(-5f, 9f, -9f)), ship.TransformPoint(new Vector3(0f, 0.5f, -9f)));
            yield return Frames(15);
            yield return Shot("fpd_21_docking_from_above_" + tag);

            // inside: the corridor from the hall towards the capsule, and back; the hall from its front wall
            LookFrom(root, ship.TransformPoint(new Vector3(0f, 1.7f, -0.6f)), ship.TransformPoint(new Vector3(0f, 1.4f, -8f)));
            yield return Frames(20);
            yield return Shot("fpd_22_corridor_to_capsule_" + tag);
            LookFrom(root, ship.TransformPoint(new Vector3(0f, 1.7f, -7.2f)), ship.TransformPoint(new Vector3(0f, 1.7f, 2f)));
            yield return Frames(15);
            yield return Shot("fpd_23_corridor_to_hall_" + tag);
            LookFrom(root, ship.TransformPoint(new Vector3(0.5f, 2.4f, 15f)), ship.TransformPoint(new Vector3(0f, 2.4f, 0f)));
            yield return Frames(15);
            yield return Shot("fpd_24_hall_back_wall_" + tag);
            LookFrom(root, ship.TransformPoint(new Vector3(-6.5f, 1.7f, 1.5f)), ship.TransformPoint(new Vector3(5f, 2.2f, 14f)));
            yield return Frames(15);
            yield return Shot("fpd_25_hall_cargo_" + tag);

            // the ship from below (processing bay side) and from the front
            LookFrom(root, ship.TransformPoint(new Vector3(30f, -16f, 36f)), ship.TransformPoint(new Vector3(0f, 0f, 8f)));
            yield return Frames(15);
            yield return Shot("fpd_26_ship_front_below_" + tag);
        }
    }
}
