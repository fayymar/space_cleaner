using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass C, M22 vertical slice: the escape pod "Kestrel-4" as a WALKABLE derelict. It is a pod of the player's own
    /// capsule series, so its outside and inside are the capsule's art (same roles, same layout, the same cabin box as
    /// <see cref="PrototypeWorldBuilder"/>), dirtied and switched off with per-renderer property blocks (the shared
    /// materials of the player's capsule are untouched). Colliders are plain boxes of the cabin walls with the side
    /// hatch torn open. Weightless inside (no gravity zone), dark until power is back (helmet lamp), red emergency light on
    /// power, white cabin light once the lights are repaired, air only after the pressure repair. Every reward and every
    /// system state lives in the session (saved); this builder only places things.
    /// </summary>
    public static class ExplorationPodBuilder
    {
        public static readonly Color DerelictTint = new Color(0.52f, 0.48f, 0.44f, 1f);

        public static ExplorationSiteView.PodState Build(SiteDefinition site, Transform root)
        {
            var pod = new ExplorationSiteView.PodState { SiteId = site.Id, Root = root.gameObject };
            float w = PrototypeWorldBuilder.CabinHalfWidth, f = PrototypeWorldBuilder.CabinFloorY, top = PrototypeWorldBuilder.CabinCeilingY;
            float l = PrototypeWorldBuilder.CabinHalfLength, t = PrototypeWorldBuilder.Wall;
            float height = top - f, midY = (top + f) * 0.5f, outerL = (l + t) * 2f, outerW = (w + t) * 2f;

            // ---- colliders (the capsule's cabin box; the side hatch is torn open)
            var shell = Child("PodShell", root).transform;
            Solid("Floor", shell, new Vector3(0f, f - t * 0.5f, 0f), new Vector3(outerW, t, outerL));
            Solid("Ceiling", shell, new Vector3(0f, top + t * 0.5f, 0f), new Vector3(outerW, t, outerL));
            Solid("WallLeft", shell, new Vector3(-w - t * 0.5f, midY, 0f), new Vector3(t, height, outerL));
            Solid("Front", shell, new Vector3(0f, midY, l + t * 0.5f), new Vector3(w * 2f, height, t));   // window glass is still in
            Solid("Back", shell, new Vector3(0f, midY, -l - t * 0.5f), new Vector3(w * 2f, height, t));
            float z0 = CapsuleHatch.DoorZMin, z1 = CapsuleHatch.DoorZMax, doorTop = CapsuleHatch.DoorYMax;
            Solid("WallRightBack", shell, new Vector3(w + t * 0.5f, midY, (-l - t + z0) * 0.5f), new Vector3(t, height, z0 + l + t));
            Solid("WallRightFront", shell, new Vector3(w + t * 0.5f, midY, (z1 + l + t) * 0.5f), new Vector3(t, height, l + t - z1));
            Solid("WallRightAboveHatch", shell, new Vector3(w + t * 0.5f, (doorTop + top) * 0.5f, (z0 + z1) * 0.5f), new Vector3(t, top - doorTop, z1 - z0));

            // ---- art: the capsule series (outside and inside agree by construction), dirty and dead
            var art = ArtLibrary.Active;
            var look = Child("PodArt", root).transform;
            if (art != null && art.Find("capsule:interior") != null && art.Find("capsule:exterior") != null)
            {
                var hull = ArtDressing.AddModel(look, art, "capsule:exterior", Vector3.zero, Quaternion.identity, true);
                ArtDressing.AddHullCollider(hull, "capsule:exterior"); // a ready-made hull around the cabin is solid too
                ArtDressing.AddModel(look, art, "capsule:interior", Vector3.zero, Quaternion.identity, false, shadows: false);
                if (art.Find("capsule:console") != null)
                {
                    ArtDressing.AddModel(look, art, "capsule:console", Vector3.zero, Quaternion.identity, false);
                }

                if (art.Find("capsule:seat") != null)
                {
                    ArtDressing.AddModel(look, art, "capsule:seat", Vector3.zero, Quaternion.identity, false);
                }
            }
            else
            {
                // no art library (tests): a visible box of the cabin, nothing more
                foreach (var c in shell.GetComponentsInChildren<BoxCollider>())
                {
                    var r = c.gameObject.AddComponent<MeshRenderer>();
                    c.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                    c.transform.localScale = c.size;
                    c.size = Vector3.one;
                    r.shadowCastingMode = ShadowCastingMode.On;
                }
            }

            Derelict(look);

            // ---- repairs and finds inside the cabin (the session decides every outcome)
            Panel(root, site, SiteSystems.Power, new Vector3(-0.9f, 0.2f, -l + 0.08f), new Vector3(0.45f, 0.35f, 0.1f));          // back wall, left
            Panel(root, site, SiteSystems.Lights, new Vector3(0.95f, f + 1.05f, l - 0.55f), new Vector3(0.3f, 0.2f, 0.1f));       // by the console
            Panel(root, site, SiteSystems.Pressure, new Vector3(w - 0.08f, 0.35f, 0.75f), new Vector3(0.1f, 0.35f, 0.3f));         // next to the torn hatch
            // every find gets its own place (full pass D: several finds of one kind used to share one point)
            int storyIndex = 0, regularIndex = 0;
            foreach (var find in site.Finds)
            {
                bool story = find.StoryItem;
                var pos = FindPosition(story, story ? storyIndex++ : regularIndex++);
                var size = story ? StoryFindSize : RegularFindSize;
                var item = Box("Find_" + find.Id, root, pos, size, story ? new Color(0.9f, 0.75f, 0.2f) : new Color(0.32f, 0.36f, 0.33f));
                item.AddComponent<SiteInteractable>().Setup(site.Id, SiteSystems.None, find.Id);
            }

            // ---- light and air
            for (int i = 0; i < 2; i++)
            {
                var e = PointLight(root, "EmergencyLight" + i, new Vector3(i == 0 ? -1.1f : 1.1f, top - 0.2f, i == 0 ? -1.8f : 1.8f), new Color(1f, 0.18f, 0.12f), 0.9f, 4.5f);
                pod.Emergency.Add(e);
            }

            pod.Cabin.Add(PointLight(root, "CabinLight", new Vector3(0f, top - 0.25f, 0f), new Color(1f, 0.93f, 0.82f), 1.4f, 7f));
            var air = Child("PodAir", root).AddComponent<OxygenZone>();
            air.Setup(new Vector3(0f, midY, 0f), new Vector3(w * 2f, height, l * 2f), UiText.SiteZoneLabel);
            air.enabled = false;
            pod.Air = air;
            return pod;
        }

        public static readonly Vector3 StoryFindSize = new Vector3(0.22f, 0.04f, 0.3f);    // a log / data pad
        public static readonly Vector3 RegularFindSize = new Vector3(0.45f, 1.3f, 0.55f);  // a locker

        // cabin-local places: story items lie on the console top, lockers stand along the left wall (away from the hatch
        // on the right, the window ahead and the repair panels); beyond these, deterministic rows that never overlap
        private static readonly float[] StorySlotX = { -0.35f, -0.85f, 0.3f };
        private static readonly float[] RegularSlotZ = { -1.5f, -2.25f, -0.75f, 0f, 0.75f };

        /// <summary>Where the <paramref name="index"/>-th story (or regular) find of a site goes, cabin-local.</summary>
        public static Vector3 FindPosition(bool story, int index)
        {
            float w = PrototypeWorldBuilder.CabinHalfWidth, f = PrototypeWorldBuilder.CabinFloorY, l = PrototypeWorldBuilder.CabinHalfLength;
            if (story)
            {
                if (index < StorySlotX.Length)
                {
                    return new Vector3(StorySlotX[index], f + 1.08f, l - 0.5f);
                }

                int k = index - StorySlotX.Length;   // on the floor in front of the seat, 5 per row
                return new Vector3(-1.0f + (k % 5) * 0.5f, f + StoryFindSize.y * 0.5f + 0.01f, 1.3f + (k / 5) * 0.45f);
            }

            if (index < RegularSlotZ.Length)
            {
                return new Vector3(-w + 0.3f, f + RegularFindSize.y * 0.5f + 0.05f, RegularSlotZ[index]);
            }

            int j = index - RegularSlotZ.Length;    // rows at the back of the cabin, 3 per row
            return new Vector3(-0.45f + (j % 3) * 0.6f, f + RegularFindSize.y * 0.5f + 0.05f, -2.3f + (j / 3) * 0.7f);
        }

        /// <summary>Darkens every renderer below (property blocks only) and switches its glow off: a dead pod.</summary>
        public static void Derelict(Transform t)
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    r.GetPropertyBlock(block, i);
                    var baseColor = mats[i] != null && mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : Color.white;
                    block.SetColor("_BaseColor", baseColor * DerelictTint);
                    block.SetColor("_EmissionColor", Color.black);
                    r.SetPropertyBlock(block, i);
                }
            }
        }

        private static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Solid(string name, Transform parent, Vector3 pos, Vector3 size)
        {
            var go = Child(name, parent);
            go.transform.localPosition = pos;
            go.AddComponent<BoxCollider>().size = size;
        }

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            if (ArtLibrary.Active != null && ArtLibrary.Active.Atlas != null)
            {
                r.sharedMaterial = ArtLibrary.Active.Atlas;
            }

            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            r.SetPropertyBlock(block);
            return go;
        }

        private static void Panel(Transform root, SiteDefinition site, SiteSystems system, Vector3 pos, Vector3 size)
        {
            if (!site.Repairs.Exists(r => r.System == system))
            {
                return;
            }

            var p = Box("Repair_" + system, root, pos, size, new Color(0.2f, 0.25f, 0.3f));
            p.AddComponent<SiteInteractable>().Setup(site.Id, system, null);
        }

        private static Light PointLight(Transform root, string name, Vector3 pos, Color color, float intensity, float range)
        {
            var go = Child(name, root);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }
    }
}
