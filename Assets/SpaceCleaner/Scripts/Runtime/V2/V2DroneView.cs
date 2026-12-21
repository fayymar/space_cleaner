using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Draws the V2 drone fleet where the Core fleet logic says each drone is (collectors, transporters, dismantlers).
    /// Presentation only: positions, targets and loads come from V2DroneFleet; the existing factory drone model is reused
    /// (one art variant per drone type, procedural fallback), with a type-coloured running light.
    /// </summary>
    public sealed class V2DroneView : MonoBehaviour
    {
        private const string DroneRole = "drone:collector";
        private const float DroneSize = 1.2f;

        private static readonly Color[] KindColor =
        {
            new Color(0.3f, 0.9f, 1f),   // collector
            new Color(1f, 0.75f, 0.25f), // transporter
            new Color(1f, 0.35f, 0.3f),  // dismantler
        };

        private sealed class Visual
        {
            public Transform Root;
            public Light Lamp;
            public Vector3 Last;
        }

        private readonly List<Visual> _visuals = new List<Visual>();
        private Mesh _fallbackMesh;
        private Material _fallbackMaterial;

        private void LateUpdate()
        {
            var root = V2Root.Active;
            if (root == null || root.Fleet == null)
            {
                return;
            }

            int i = 0;
            i = Sync(root.Fleet.Collectors, V2DroneKind.Collector, i);
            i = Sync(root.Fleet.Transporters, V2DroneKind.Transporter, i);
            i = Sync(root.Fleet.Dismantlers, V2DroneKind.Dismantler, i);
            for (int k = i; k < _visuals.Count; k++)
            {
                if (_visuals[k].Root.gameObject.activeSelf)
                {
                    _visuals[k].Root.gameObject.SetActive(false);
                }
            }
        }

        private int Sync(IReadOnlyList<V2Drone> drones, V2DroneKind kind, int index)
        {
            foreach (var d in drones)
            {
                if (index >= _visuals.Count)
                {
                    _visuals.Add(Create(kind));
                }

                var v = _visuals[index++];
                if (!v.Root.gameObject.activeSelf)
                {
                    v.Root.gameObject.SetActive(true);
                }

                var pos = V2Space.ToWorld(d.X, d.Y, d.Z);
                // Idle drones at the field origin hover in a ring beside the airlock instead of overlapping.
                if (d.State == V2DroneState.Idle && d.Load.Count == 0 && pos == V2Space.FieldOrigin)
                {
                    float a = index * 0.9f;
                    pos += new Vector3(Mathf.Cos(a) * 4f, 2f + Mathf.Sin(Time.time + a) * 0.3f, Mathf.Sin(a) * 4f);
                }

                var delta = pos - v.Last;
                v.Root.position = Vector3.Lerp(v.Root.position, pos, 1f - Mathf.Exp(-Time.deltaTime * 10f));
                if (delta.sqrMagnitude > 0.0004f)
                {
                    v.Root.rotation = Quaternion.Slerp(v.Root.rotation, Quaternion.LookRotation(delta.normalized, Vector3.up), Time.deltaTime * 6f);
                }

                v.Last = pos;
                v.Lamp.color = KindColor[(int)kind];
                v.Lamp.intensity = d.State == V2DroneState.Working ? 3f + Mathf.Sin(Time.time * 12f) : 1.4f;
            }

            return index;
        }

        private Visual Create(V2DroneKind kind)
        {
            var go = new GameObject("V2Drone_" + kind);
            go.transform.SetParent(transform, false);
            var body = new GameObject("Body");
            body.transform.SetParent(go.transform, false);
            var mf = body.AddComponent<MeshFilter>();
            var mr = body.AddComponent<MeshRenderer>();
            var art = ArtLibrary.Active;
            string role = kind == V2DroneKind.Transporter ? "drone:hauler" : (kind == V2DroneKind.Dismantler ? "drone:dismantler" : DroneRole);
            if (art != null && art.Find(role) == null)
            {
                role = DroneRole;
            }

            if (art != null && art.Find(role) != null)
            {
                mf.sharedMesh = art.VariantMesh(role, 0, 0);
                mr.sharedMaterials = art.MaterialsFor(mf.sharedMesh);
                // V2.1: every drone type reads at the same size whatever scale its art came in (the overlay collector is 0.5 m)
                var b = mf.sharedMesh.bounds;
                float k = DroneSize / Mathf.Max(0.01f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
                body.transform.localScale = Vector3.one * k;
                body.transform.localPosition = -b.center * k;
            }
            else
            {
                _fallbackMesh ??= ProceduralMeshes.CreateDrone();
                _fallbackMaterial ??= RuntimeMaterials.CreateLit("V2Drone_Mat", new Color(0.85f, 0.88f, 0.92f), new Color(0.1f, 0.6f, 0.9f) * 0.6f, 0.5f);
                mf.sharedMesh = _fallbackMesh;
                mr.sharedMaterial = _fallbackMaterial;
            }

            var lampGo = new GameObject("Lamp");
            lampGo.transform.SetParent(go.transform, false);
            lampGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 6f;
            lamp.shadows = LightShadows.None;
            go.transform.position = V2Space.FieldOrigin;
            return new Visual { Root = go.transform, Lamp = lamp, Last = V2Space.FieldOrigin };
        }
    }
}
