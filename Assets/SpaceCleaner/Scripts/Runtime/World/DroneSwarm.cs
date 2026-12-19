using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M5: shows the collector drones of the <see cref="GameSession"/>. The session decides where each
    /// drone is (straight legs between the capsule and a piece); this component only draws them and the
    /// piece they carry. Drones that are docked are hidden inside the capsule. Created at runtime by
    /// <see cref="GameRoot"/>, so older generated scenes get it without regeneration.
    /// </summary>
    public sealed class DroneSwarm : MonoBehaviour
    {
        private const float CruiseHeight = 1.5f;

        private sealed class Visual
        {
            public GameObject Root;
            public Transform Body;
            public Transform Cargo;
            public MeshFilter CargoMesh;
            public MeshRenderer CargoRenderer;
            public int CargoId = -1;
        }

        private readonly List<Visual> _visuals = new List<Visual>();
        private readonly Dictionary<int, Mesh> _debrisMeshes = new Dictionary<int, Mesh>();
        private GameRoot _root;
        private Mesh _droneMesh;
        private Material _droneMaterial;

        /// <summary>Drones currently visible (tests and the debug overlay).</summary>
        public int VisibleCount { get; private set; }

        public void Bind(GameRoot root) => _root = root;

        /// <summary>World position of a drone's body (for effects such as the pickup flight).</summary>
        public Transform GetDroneTransform(int index) => index >= 0 && index < _visuals.Count ? _visuals[index].Body : null;

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.DroneSwarm.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            var s = _root != null ? _root.Session : null;
            int count = s != null ? s.DroneCount : 0;
            EnsureVisuals(count);
            VisibleCount = 0;
            if (count == 0)
            {
                // e.g. after "New game": drones of the previous run must not stay frozen in the air.
                foreach (var v in _visuals)
                {
                    v.Root.SetActive(false);
                }

                return;
            }

            Vector3 home = _root.Capsule != null ? _root.Capsule.transform.position : Vector3.zero;
            for (int i = 0; i < _visuals.Count; i++)
            {
                var v = _visuals[i];
                if (i >= count)
                {
                    v.Root.SetActive(false);
                    continue;
                }

                var d = s.GetDrone(i);
                bool visible = d.Phase != DronePhase.Idle && !_root.IsTraveling;
                v.Root.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                VisibleCount++;
                Vector3 target = new Vector3(d.Target.X, d.Target.Y, d.Target.Z);
                Vector3 from, to;
                float t = d.Progress;
                if (d.Phase == DronePhase.Returning)
                {
                    from = target;
                    to = home;
                }
                else
                {
                    from = home;
                    to = target;
                    t = d.Phase == DronePhase.Pickup ? 1f : t;
                }

                // A gentle arc above the straight line, so drones do not look like rails.
                float smooth = Mathf.SmoothStep(0f, 1f, t);
                Vector3 pos = Vector3.Lerp(from, to, smooth) + Vector3.up * (Mathf.Sin(smooth * Mathf.PI) * CruiseHeight);
                if (d.Phase == DronePhase.Pickup)
                {
                    pos = target + Vector3.up * (0.6f + 0.1f * Mathf.Sin(Time.time * 6f + i));
                }

                Vector3 dir = to - from;
                var body = v.Root.transform;
                body.position = pos;
                if (dir.sqrMagnitude > 1e-4f)
                {
                    body.rotation = Quaternion.Slerp(body.rotation, Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(12f, 0f, 0f), 0.2f);
                }

                if (_shownTier >= 0)
                {
                    // Art drones fly level with a gentle hover wobble (a ducted-fan drone does not spin).
                    float tt = Time.time;
                    v.Body.localRotation = Quaternion.Euler(Mathf.Sin(tt * 2.1f + i) * 4f, 0f, Mathf.Cos(tt * 1.7f + i * 0.7f) * 4f);
                }
                else
                {
                    v.Body.localRotation = Quaternion.Euler(0f, Time.time * 40f, 0f) * Quaternion.identity;
                }
                UpdateCargo(s, v, d);
            }
        }

        private void UpdateCargo(GameSession s, Visual v, DroneView d)
        {
            bool carrying = d.Carrying;
            v.Cargo.gameObject.SetActive(carrying);
            if (!carrying || v.CargoId == d.TargetId)
            {
                return;
            }

            v.CargoId = d.TargetId;
            int type = s.GetDebrisTypeIndex(d.TargetId);
            var field = _root.Field;
            if (field != null && ArtLibrary.Active != null)
            {
                // Art pass: the drone carries the very variant that floated in space.
                var artMesh = field.MeshFor(Mathf.Max(0, type), d.TargetId);
                v.CargoMesh.sharedMesh = artMesh;
                v.CargoRenderer.sharedMaterials = field.MaterialsFor(Mathf.Max(0, type), artMesh);
            }
            else
            {
                if (!_debrisMeshes.TryGetValue(type, out var mesh) || mesh == null)
                {
                    mesh = ProceduralMeshes.CreateDebris(Mathf.Max(0, type));
                    _debrisMeshes[type] = mesh;
                }

                v.CargoMesh.sharedMesh = mesh;
                v.CargoRenderer.sharedMaterial = RuntimeMaterials.Debris(Mathf.Max(0, type));
            }
            float scale = Mathf.Clamp(s.GetSpawn(d.TargetId).Scale, 0.2f, 0.7f);
            v.Cargo.localScale = Vector3.one * scale;
        }

        private void OnDestroy()
        {
            // Meshes and the material are created at runtime: free them with the swarm.
            if (_droneMesh != null)
            {
                Destroy(_droneMesh);
            }

            if (_droneMaterial != null)
            {
                Destroy(_droneMaterial);
            }

            foreach (var mesh in _debrisMeshes.Values)
            {
                if (mesh != null)
                {
                    Destroy(mesh);
                }
            }

            _debrisMeshes.Clear();
        }

        private const string DroneRole = "drone:collector";
        private int _shownTier = -1;

        private int DroneVariant()
        {
            var s = _root != null ? _root.Session : null;
            return Mathf.Clamp((s != null ? s.DroneTier : 1) - 1, 0, 2);
        }

        /// <summary>Upgraded drones change their look (art variants per tier).</summary>
        private void RefreshTierLook()
        {
            var art = ArtLibrary.Active;
            int tier = DroneVariant();
            if (art == null || tier == _shownTier || art.Find(DroneRole) == null)
            {
                return;
            }

            _shownTier = tier;
            var mesh = art.VariantMesh(DroneRole, tier, 0);
            foreach (var v in _visuals)
            {
                v.Body.GetComponent<MeshFilter>().sharedMesh = mesh;
            }
        }

        private void EnsureVisuals(int count)
        {
            RefreshTierLook();
            if (_visuals.Count >= count)
            {
                return;
            }

            var art = ArtLibrary.Active;
            bool useArt = art != null && art.Find(DroneRole) != null;
            if (_droneMesh == null && !useArt)
            {
                _droneMesh = ProceduralMeshes.CreateDrone();
                _droneMaterial = RuntimeMaterials.CreateLit("Drone_Mat", new Color(0.85f, 0.88f, 0.92f), new Color(0.1f, 0.6f, 0.9f) * 0.6f, 0.5f);
            }

            while (_visuals.Count < count)
            {
                var root = new GameObject("Drone_" + _visuals.Count);
                root.transform.SetParent(transform, false);
                var body = new GameObject("Body");
                body.transform.SetParent(root.transform, false);
                var bodyFilter = body.AddComponent<MeshFilter>();
                var bodyRenderer = body.AddComponent<MeshRenderer>();
                if (useArt)
                {
                    // Art pass A5: factory drone, variant = drone tier (visual only).
                    bodyFilter.sharedMesh = art.VariantMesh(DroneRole, DroneVariant(), 0);
                    bodyRenderer.sharedMaterials = art.MaterialsFor(bodyFilter.sharedMesh);
                }
                else
                {
                    bodyFilter.sharedMesh = _droneMesh;
                    bodyRenderer.sharedMaterial = _droneMaterial;
                }

                SpatialHum.Attach(body, "Sfx/Loop_Drone", 0.32f, 1.55f + 0.05f * (_visuals.Count % 4), 28f); // full pass C: 3D rotor hum

                var cargo = new GameObject("Cargo");
                cargo.transform.SetParent(root.transform, false);
                cargo.transform.localPosition = new Vector3(0f, -0.45f, 0f);
                var filter = cargo.AddComponent<MeshFilter>();
                var renderer = cargo.AddComponent<MeshRenderer>();
                cargo.SetActive(false);
                root.SetActive(false);
                _visuals.Add(new Visual { Root = root, Body = body.transform, Cargo = cargo.transform, CargoMesh = filter, CargoRenderer = renderer });
            }
        }
    }
}
