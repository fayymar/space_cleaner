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
            if (IsExternal("capsule:exterior"))
            {
                ExteriorCulling.Attach(capsule, hull, new[] { ExteriorCulling.LocalBounds(capsule, cabin.transform, 0.35f) });
            }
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
            if (IsExternal("ship:exterior"))
            {
                // the ready-made hull has no docking tube: keep the prototype corridor visible and treat it as interior too
                var volumes = new List<Bounds> { ExteriorCulling.LocalBounds(ship, hallArt.transform, 0.5f) };
                var corridor = ship.Find("Corridor");
                if (corridor != null)
                {
                    volumes.Add(ExteriorCulling.LocalBounds(ship, corridor, 0.5f));
                }

                ExteriorCulling.Attach(ship, hull, volumes);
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
        public static bool IsExternal(string role)
        {
            var ov = ExternalArtOverlay.Active;
            if (ov == null || ov.entries == null)
            {
                return false;
            }

            foreach (var e in ov.entries)
            {
                if (e != null && e.role == role && ExternalArtOverlay.Allows(e))
                {
                    return true;
                }
            }

            return false;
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
