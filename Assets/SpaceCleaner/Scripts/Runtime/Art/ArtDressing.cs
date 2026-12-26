using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A3: puts the factory models on the capsule and the mother ship. Purely visual and reversible:
    /// the prototype objects keep their colliders, oxygen/gravity zones, interaction components and names;
    /// only their MeshRenderers are switched off, and the art lives under a child called "Art".
    /// Called by <see cref="PrototypeWorldBuilder"/> and again by <see cref="GameRoot"/> at start, so scenes
    /// generated before the art pass are dressed too (no-op when already dressed or without an art library).
    /// </summary>
    public static class ArtDressing
    {
        public const string ArtChildName = "Art";

        public static bool IsDressed(Transform t) => t != null && t.Find(ArtChildName) != null;

        public static void DressCapsule(Transform capsule)
        {
            var art = ArtLibrary.Active;
            if (capsule == null || art == null || IsDressed(capsule) || art.Find("capsule:exterior") == null)
            {
                return;
            }

            var root = NewChild(ArtChildName, capsule).transform;
            var hull = AddModel(root, art, "capsule:exterior", Vector3.zero, Quaternion.identity, true);
            var cabin = AddModel(root, art, "capsule:interior", Vector3.zero, Quaternion.identity, false, shadows: false);
            if (HullHidesFromInside("capsule:exterior"))
            {
                ExteriorCulling.Attach(capsule, hull, new[] { ExteriorCulling.LocalBounds(capsule, cabin.transform, 0.35f) });
            }

            AddHullCollider(hull, "capsule:exterior");
            AddModel(root, art, "capsule:console", Vector3.zero, Quaternion.identity, false);
            AddModel(root, art, "capsule:seat", Vector3.zero, Quaternion.identity, false);
            // Spare EVA gear on the left wall and a cargo bin by the hatch: decoration only, out of the walkway.
            if (art.Find("gear:jetpack") != null)
            {
                AddModel(root, art, "gear:jetpack", new Vector3(-1.36f, 0.3f, 0.9f), Quaternion.Euler(0f, 90f, 0f), false);
            }

            if (art.Find("gear:cargo") != null)
            {
                AddModel(root, art, "gear:cargo", new Vector3(-1.12f, -0.97f, -2.55f), Quaternion.Euler(0f, 90f, 0f), false);
            }

            Hide(capsule, "Shell");
            Hide(capsule, "Lining");
            Hide(capsule, "Exterior");
            Hide(capsule, "PilotSeat");
            Hide(capsule, "PilotConsole");
            Hide(capsule, "ConsoleScreen");
            var incinerator = capsule.Find("Incinerator");
            if (incinerator != null && art.Find("capsule:incinerator") != null)
            {
                // The gameplay box is scaled to its size, so the art goes next to it with the same pose, unscaled.
                AddModel(root, art, "capsule:incinerator", incinerator.localPosition, incinerator.localRotation, false);
                Hide(capsule, "Incinerator");
            }
        }

        public static void DressShip(Transform ship)
        {
            var art = ArtLibrary.Active;
            if (ship == null || art == null || IsDressed(ship) || art.Find("ship:interior") == null)
            {
                return;
            }

            var root = NewChild(ArtChildName, ship).transform;
            var hallArt = AddModel(root, art, "ship:interior", Vector3.zero, Quaternion.identity, false, shadows: false);
            var hull = AddModel(root, art, "ship:exterior", Vector3.zero, Quaternion.identity, true);
            if (HullHidesFromInside("ship:exterior"))
            {
                // the ready-made hull has no docking tube: keep the prototype corridor visible and treat it as interior too
                // the compact V2 hall is smaller than the prototype hall art (which V24HallArt replaces): its own room counts
                var layout = ShipLayout.Of(ship);
                var room = new Bounds(layout.HallCenter, layout.HallSize + Vector3.one);
                var volumes = new List<Bounds> { layout.Compact ? room : ExteriorCulling.LocalBounds(ship, hallArt.transform, 0.5f) };
                var corridor = ship.Find("Corridor");
                if (corridor != null)
                {
                    volumes.Add(ExteriorCulling.LocalBounds(ship, corridor, 0.5f));
                }

                ExteriorCulling.Attach(ship, hull, volumes);
                var entry = ExternalEntry("ship:exterior");
                if (entry != null && !entry.collider)
                {
                    // V2.3: the approved ready-made hull (closed model) collides where it is seen; the interior stays walkable
                    V23ShipArt.AddCarvedHullCollider(ship, hull, entry, volumes);
                    V23ShipArt.InteriorOnlyFromInside(ship, root, hull, entry);
                }
            }
            else
            {
                Hide(ship, "Corridor");
            }

            Hide(ship, "Exterior");
            var hall = ship.Find("Hall");
            if (hall != null)
            {
                foreach (Transform child in hall)
                {
                    if (child.name.StartsWith("Crate"))
                    {
                        if (art.Find("ship:crate") != null)
                        {
                            var crate = AddModel(child, art, "ship:crate", Vector3.zero, Quaternion.identity, false, variantSeed: StableHash(child.name));
                            crate.name = ArtChildName;
                        }
                    }
                    else if (child.name == "ShopTerminal" || child.name == "ShopScreen" || child.name == "ShopSign")
                    {
                        // replaced by ship:terminal below
                    }
                    else if (child.name.StartsWith("HallVolume"))
                    {
                        continue;
                    }

                    SetRenderers(child, false, skipChild: ArtChildName);
                }

                if (art.Find("ship:terminal") != null)
                {
                    AddModel(root, art, "ship:terminal", Vector3.zero, Quaternion.identity, false);
                }
            }
        }

        /// <summary>Does this role's art come from the external overlay (ready-made third-party model)?</summary>
        public static bool IsExternal(string role) => ExternalEntry(role) != null;

        /// <summary>The overlay entry that supplies this role (null = Asset Factory art).</summary>
        public static ExternalArtOverlay.Entry ExternalEntry(string role)
        {
            var ov = ExternalArtOverlay.Active;
            if (ov == null || ov.entries == null)
            {
                return null;
            }

            foreach (var e in ov.entries)
            {
                if (e != null && e.role == role && ExternalArtOverlay.Allows(e))
                {
                    return e;
                }
            }

            return null;
        }

        /// <summary>
        /// A hull that crosses the interior hides from inside (ExteriorCulling); a hull fitted around the interior
        /// (hideFromInside false) is drawn normally everywhere: from inside only its back faces would face the camera.
        /// </summary>
        public static bool HullHidesFromInside(string role)
        {
            var e = ExternalEntry(role);
            return e != null && e.hideFromInside;
        }

        public const string HullColliderName = "HullCollider";

        /// <summary>
        /// Full pass D: a ready-made hull fitted around the interior (entry.collider) also collides with its LOD0 mesh,
        /// so the player, tools and debris cannot pass through the visible hull into the void around the cabin / hall.
        /// The vessels' rigidbodies are kinematic, so a non-convex MeshCollider is allowed. Returns the collider or null.
        /// </summary>
        public static MeshCollider AddHullCollider(GameObject hull, string role)
        {
            var e = ExternalEntry(role);
            if (hull == null || e == null || !e.collider || e.variants.Length == 0 || e.variants[0].lods.Length == 0)
            {
                return null;
            }

            var existing = hull.transform.Find(HullColliderName);
            if (existing != null)
            {
                return existing.GetComponent<MeshCollider>();
            }

            var go = NewChild(HullColliderName, hull.transform);
            var mc = go.AddComponent<MeshCollider>();
            mc.convex = false;
            mc.sharedMesh = e.variants[0].lods[0];
            return mc;
        }

        /// <summary>
        /// Stage art (capsule / ship stages II–IV) joins the hull's ExteriorCulling, so a stage module never shows
        /// inside the cabin or the hall either (AI review 87c9ff8, P1).
        /// </summary>
        public static void RegisterWithCulling(Transform vessel, GameObject stageArt)
        {
            var c = vessel != null ? vessel.GetComponent<ExteriorCulling>() : null;
            if (c != null && stageArt != null)
            {
                c.AddRenderers(stageArt.GetComponentsInChildren<Renderer>(true));
            }
        }

        internal static GameObject AddModel(Transform parent, ArtLibrary art, string role, Vector3 localPos, Quaternion localRot, bool lods,
            bool shadows = true, int variantSeed = 0)
        {
            var go = NewChild(role.Replace(':', '_'), parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            if (lods && art.Find(role).Variants[0].Lods.Length > 1)
            {
                WreckField.AddLodGroup(go, art, role, variantSeed);
            }
            else
            {
                var mesh = art.MeshFor(role, variantSeed);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = art.MaterialsFor(mesh);
            }

            if (!shadows)
            {
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            return go;
        }

        private static int StableHash(string s)
        {
            int h = 17;
            foreach (char c in s)
            {
                h = unchecked(h * 31 + c);
            }

            return h & 0x7FFFFFFF;
        }

        private static GameObject NewChild(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Hide(Transform parent, string childName)
        {
            var t = parent.Find(childName);
            if (t != null)
            {
                SetRenderers(t, false, skipChild: ArtChildName);
            }
        }

        private static void SetRenderers(Transform t, bool enabled, string skipChild)
        {
            if (t.name == skipChild)
            {
                return;
            }

            var r = t.GetComponent<MeshRenderer>();
            if (r != null)
            {
                r.enabled = enabled;
            }

            foreach (Transform c in t)
            {
                SetRenderers(c, enabled, skipChild);
            }
        }
    }
}
