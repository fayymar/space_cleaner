using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Draws the placed magnetic buoys (Core <see cref="V2BuoyField"/>): the existing beacon model from the art library (procedural
    /// fallback), a ring showing the pull radius, a light whose colour shows how full the hold is, and a short pulse whenever a
    /// piece is captured. Each buoy is an interactable: [E] empties its hold into the suit. Presentation only.
    /// </summary>
    public sealed class V2BuoyView : MonoBehaviour
    {
        private const string Role = "equip:beacon";

        private sealed class Visual
        {
            public Transform Root;
            public Light Lamp;
            public LineRenderer Ring;
            public float Pulse;
            public int LastHold;
            public float LastRadius = -1f;
        }

        private readonly List<Visual> _visuals = new List<Visual>();
        private Mesh _fallbackMesh;
        private Material _fallbackMaterial;
        private Material _ringMaterial;

        private void LateUpdate()
        {
            var root = V2Root.Active;
            if (root == null || root.Buoys == null)
            {
                return;
            }

            var buoys = root.Buoys.Buoys;
            float radius = (float)root.Buoys.RadiusM;
            int cap = Mathf.Max(1, root.Buoys.CapacityLiters);
            for (int i = 0; i < buoys.Count; i++)
            {
                var b = buoys[i];
                while (_visuals.Count <= i)
                {
                    _visuals.Add(Create(_visuals.Count + 1));
                }

                var v = _visuals[i];
                if (v.Root.gameObject.activeSelf != b.Placed)
                {
                    v.Root.gameObject.SetActive(b.Placed);
                }

                if (!b.Placed)
                {
                    continue;
                }

                v.Root.position = V2Space.ToWorld(b.X, b.Y, b.Z);
                v.Root.rotation = Quaternion.Euler(0f, Time.time * 20f, 0f);
                if (b.Hold.Count > v.LastHold)
                {
                    v.Pulse = 1f;
                }

                v.LastHold = b.Hold.Count;
                v.Pulse = Mathf.MoveTowards(v.Pulse, 0f, Time.deltaTime * 2f);
                float fill = Mathf.Clamp01(b.HoldLiters / (float)cap);
                v.Lamp.color = Color.Lerp(new Color(0.3f, 0.85f, 1f), new Color(1f, 0.55f, 0.15f), fill);
                v.Lamp.intensity = 1.6f + v.Pulse * 4f + (fill >= 0.999f ? Mathf.Sin(Time.time * 6f) * 0.8f : 0f);
                if (!Mathf.Approximately(v.LastRadius, radius))
                {
                    v.LastRadius = radius;
                    DrawRing(v.Ring, radius);
                }
            }

            for (int k = buoys.Count; k < _visuals.Count; k++)
            {
                if (_visuals[k].Root.gameObject.activeSelf)
                {
                    _visuals[k].Root.gameObject.SetActive(false);
                }
            }
        }

        private static void DrawRing(LineRenderer ring, float radius)
        {
            ring.positionCount = 64;
            for (int i = 0; i < 64; i++)
            {
                float a = i / 64f * Mathf.PI * 2f;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
        }

        private Visual Create(int index)
        {
            var go = new GameObject("V2Buoy_" + index);
            go.transform.SetParent(transform, false);
            var body = new GameObject("Body");
            body.transform.SetParent(go.transform, false);
            var mf = body.AddComponent<MeshFilter>();
            var mr = body.AddComponent<MeshRenderer>();
            var art = ArtLibrary.Active;
            if (art != null && art.Find(Role) != null)
            {
                mf.sharedMesh = art.VariantMesh(Role, 0, 0);
                mr.sharedMaterials = art.MaterialsFor(mf.sharedMesh);
                float h = Mathf.Max(0.01f, mf.sharedMesh.bounds.size.y);
                body.transform.localScale = Vector3.one * (2.4f / h);
                body.transform.localPosition = -mf.sharedMesh.bounds.center * (2.4f / h);
            }
            else
            {
                _fallbackMesh ??= ProceduralMeshes.CreateDrone();
                _fallbackMaterial ??= RuntimeMaterials.CreateLit("V2Buoy_Mat", new Color(0.75f, 0.78f, 0.82f), new Color(0.2f, 0.7f, 1f) * 0.8f, 0.5f);
                mf.sharedMesh = _fallbackMesh;
                mr.sharedMaterial = _fallbackMaterial;
                body.transform.localScale = new Vector3(1.2f, 2f, 1.2f);
            }

            // a solid collider so the aim ray finds the buoy (triggers are ignored by the interaction ray)
            var col = go.AddComponent<SphereCollider>();
            col.radius = 1.2f;
            go.AddComponent<V2BuoyInteractable>().Index = index;

            var lampGo = new GameObject("Lamp");
            lampGo.transform.SetParent(go.transform, false);
            lampGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 7f;
            lamp.shadows = LightShadows.None;

            var ringGo = new GameObject("Radius");
            ringGo.transform.SetParent(go.transform, false);
            var ring = ringGo.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.widthMultiplier = 0.06f;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            var fx = art != null ? (art.FxRing != null ? art.FxRing : art.FxBeamMagnet) : null;
            if (fx != null)
            {
                ring.sharedMaterial = fx;
            }
            else
            {
                _ringMaterial ??= RuntimeMaterials.CreateLit("V2BuoyRing_Mat", new Color(0.3f, 0.8f, 1f), new Color(0.3f, 0.8f, 1f), 0f);
                ring.sharedMaterial = _ringMaterial;
            }

            ring.startColor = ring.endColor = new Color(0.35f, 0.85f, 1f, 0.6f);
            return new Visual { Root = go.transform, Lamp = lamp, Ring = ring };
        }
    }

    /// <summary>[E] at a buoy: take its hold into the suit (and the towed container when close).</summary>
    public sealed class V2BuoyInteractable : MonoBehaviour, IV2Interactable
    {
        public int Index;

        private V2Buoy Buoy(V2Root root) => root != null && root.Buoys != null ? root.Buoys.Find(Index) : null;

        public bool CanInteract(V2Root root) => Buoy(root) != null && Buoy(root).Placed;

        public string Prompt(V2Root root)
        {
            var b = Buoy(root);
            return b == null ? string.Empty : V2Text.BuoyPrompt(Index, b.Hold.Count, b.HoldLiters, root.Buoys.CapacityLiters);
        }

        public void Interact(V2Root root) => root.EmptyBuoy(Buoy(root));
    }
}
