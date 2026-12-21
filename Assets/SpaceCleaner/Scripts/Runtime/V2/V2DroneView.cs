using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Draws the V2 drone fleet where the Core fleet logic says each drone is (collectors, transporters, heavy collectors).
    /// Presentation only: positions, targets and loads come from V2DroneFleet; the existing factory drone models are reused
    /// (one art role per type, procedural fallback), with a type-coloured running light. A heavy collector carrying a large
    /// object shows it hanging below (the whole object: there is no cutting).
    /// </summary>
    public sealed class V2DroneView : MonoBehaviour
    {
        private const string CollectorRole = "drone:collector";

        private static readonly Color[] KindColor =
        {
            new Color(0.3f, 0.9f, 1f),   // collector
            new Color(1f, 0.75f, 0.25f), // transporter
            new Color(1f, 0.45f, 0.25f), // heavy collector
        };

        /// <summary>Longest side of each drone type, metres (the heavy drone is visibly bigger).</summary>
        private static readonly float[] KindSize = { 1.2f, 1.6f, 2.4f };

        private static readonly string[][] KindRoles =
        {
            new[] { CollectorRole },
            new[] { "drone:hauler", CollectorRole },
            new[] { "drone:heavy", "drone:dismantler", "drone:hauler", CollectorRole },
        };

        private sealed class Visual
        {
            public Transform Root;
            public Light Lamp;
            public Vector3 Last;
        }

        private readonly List<Visual>[] _pools = { new List<Visual>(), new List<Visual>(), new List<Visual>() };
        private Mesh _fallbackMesh;
        private Material _fallbackMaterial;

        private void LateUpdate()
        {
            var root = V2Root.Active;
            if (root == null || root.Fleet == null)
            {
                return;
            }

            Sync(root.Fleet.Collectors, V2DroneKind.Collector);
            Sync(root.Fleet.Transporters, V2DroneKind.Transporter);
            Sync(root.Fleet.Heavies, V2DroneKind.Heavy);
        }

        private void Sync(IReadOnlyList<V2Drone> drones, V2DroneKind kind)
        {
            var pool = _pools[(int)kind];
            for (int i = 0; i < drones.Count; i++)
            {
                if (i >= pool.Count)
                {
                    pool.Add(Create(kind));
                }

                var d = drones[i];
                var v = pool[i];
                if (!v.Root.gameObject.activeSelf)
                {
                    v.Root.gameObject.SetActive(true);
                    v.Root.position = V2Space.ToWorld(d.X, d.Y, d.Z);
                }

                var pos = V2Space.ToWorld(d.X, d.Y, d.Z);
                // idle drones without work hover around their spot instead of freezing
                if (d.State == V2DroneState.Idle && d.Load.Count == 0)
                {
                    float a = i * 0.9f + (int)kind * 2.1f;
                    pos += new Vector3(Mathf.Cos(Time.time * 0.3f + a) * 1.5f, Mathf.Sin(Time.time * 0.7f + a) * 0.4f, Mathf.Sin(Time.time * 0.3f + a) * 1.5f);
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

            for (int k = drones.Count; k < pool.Count; k++)
            {
                if (pool[k].Root.gameObject.activeSelf)
                {
                    pool[k].Root.gameObject.SetActive(false);
                }
            }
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
            string role = null;
            if (art != null)
            {
                foreach (var r in KindRoles[(int)kind])
                {
                    if (art.Find(r) != null)
                    {
                        role = r;
                        break;
                    }
                }
            }

            float size = KindSize[(int)kind];
            if (role != null)
            {
                mf.sharedMesh = art.VariantMesh(role, 0, 0);
                mr.sharedMaterials = art.MaterialsFor(mf.sharedMesh);
                // every drone type reads at its own size whatever scale its art came in
                var b = mf.sharedMesh.bounds;
                float k = size / Mathf.Max(0.01f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
                body.transform.localScale = Vector3.one * k;
                body.transform.localPosition = -b.center * k;
            }
            else
            {
                _fallbackMesh ??= ProceduralMeshes.CreateDrone();
                _fallbackMaterial ??= RuntimeMaterials.CreateLit("V2Drone_Mat", new Color(0.85f, 0.88f, 0.92f), new Color(0.1f, 0.6f, 0.9f) * 0.6f, 0.5f);
                mf.sharedMesh = _fallbackMesh;
                mr.sharedMaterial = _fallbackMaterial;
                body.transform.localScale = Vector3.one * size;
            }

            var lampGo = new GameObject("Lamp");
            lampGo.transform.SetParent(go.transform, false);
            lampGo.transform.localPosition = new Vector3(0f, 0.4f * size, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 6f;
            lamp.shadows = LightShadows.None;
            return new Visual { Root = go.transform, Lamp = lamp, Last = go.transform.position };
        }
    }
}
