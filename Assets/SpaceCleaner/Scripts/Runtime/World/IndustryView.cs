using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13 view of the industrial equipment: the towed container, magnetic beacons (with their radius and the debris
    /// visibly drifting in), the recycling station (working conveyor, glowing furnaces, rotating ring), the salvage vessel,
    /// hauler and dismantler drones. Everything here only shows what <see cref="GameSession"/> decides; far equipment
    /// keeps working in the session without any objects (aggregated simulation).
    /// </summary>
    public sealed class IndustryView : MonoBehaviour
    {
        private const float StationIntakeRadius = 14f;

        private GameRoot _root;
        private ContainerView _container;
        private readonly List<GameObject> _beacons = new List<GameObject>();
        private readonly List<LineRenderer> _beaconRings = new List<LineRenderer>();
        private GameObject _station;
        private Transform _stationRing;
        private readonly List<Transform> _conveyorParcels = new List<Transform>();
        private readonly List<Light> _furnaceLights = new List<Light>();
        private GameObject _vessel;
        private Light _vesselEngine;
        private readonly List<GameObject> _haulers = new List<GameObject>();
        private readonly List<GameObject> _dismantlers = new List<GameObject>();
        private readonly HashSet<int> _drifting = new HashSet<int>();
        private float _sparkTimer;
        private float _farTimer;
        private int _stationPlacedSector = -2;

        /// <summary>The towed container's view (null while it is in the ship's bay).</summary>
        public ContainerView Container => _container;

        public GameObject StationObject => _station;
        public GameObject VesselObject => _vessel;

        public static IndustryView Create(GameRoot root)
        {
            var go = new GameObject("Industry");
            var view = go.AddComponent<IndustryView>();
            view._root = root;
            return view;
        }

        /// <summary>Station intake: within reach of the station's intake bays.</summary>
        public bool IsNearStationIntake(Vector3 position)
        {
            var s = _root != null ? _root.Session : null;
            return s != null && s.Station != null && s.Station.Placed && Vector3.Distance(position, StationIntakePoint) <= StationIntakeRadius;
        }

        public Vector3 StationIntakePoint
        {
            get
            {
                var s = _root.Session;
                return _station != null ? _station.transform.TransformPoint(new Vector3(0f, 0f, 33f)) : s.Station.Position.ToVector3() + new Vector3(0f, 0f, 33f); // front bay mouth (0,0,31)
            }
        }

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.IndustryView.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            var s = _root != null ? _root.Session : null;
            if (s == null)
            {
                return;
            }

            UpdateContainer(s);
            UpdateBeacons(s);
            UpdateStation(s);
            UpdateVessel(s);
            UpdateDrones(s);
            AnimateDrifting(s);

            // gathered pieces leave the far instanced ring; redraw it now and then, not every piece
            _farTimer -= Time.deltaTime;
            if (_farTimer <= 0f && (s.Beacons.Count > 0 || (s.Vessel != null && s.Vessel.Status == VesselStatus.Working)))
            {
                _farTimer = 1f;
                _root.MarkFarDebrisDirty();
            }
        }

        // ---------------------------------------------------------------- container

        private void UpdateContainer(GameSession s)
        {
            bool inSpace = s.Container != null && s.Container.Place == ContainerPlace.InSpace;
            if (!inSpace)
            {
                if (_container != null)
                {
                    Destroy(_container.gameObject);
                    _container = null;
                }

                return;
            }

            if (_container == null)
            {
                _container = ContainerView.Create(_root, transform, s.Container.Tier);
                _container.Teleport(s.Container.Position.ToVector3(), Quaternion.identity);
            }
        }

        /// <summary>The container came along with the capsule: put it next to where the capsule parked.</summary>
        public void PlaceContainer(Vector3 position)
        {
            var s = _root.Session;
            if (s.Container == null)
            {
                return;
            }

            if (_container == null)
            {
                _container = ContainerView.Create(_root, transform, s.Container.Tier);
            }

            _container.Teleport(position, Quaternion.identity);
        }

        // ---------------------------------------------------------------- beacons

        private void UpdateBeacons(GameSession s)
        {
            while (_beacons.Count < s.Beacons.Count)
            {
                var go = MakeModel("equip:beacon", Mathf.Clamp(s.BeaconTier - 1, 0, 2), "Beacon_" + _beacons.Count, new Vector3(0.9f, 2.4f, 0.9f));
                go.AddComponent<BeaconInteractable>().Setup(_root, _beacons.Count);
                var col = go.AddComponent<SphereCollider>();
                col.isTrigger = true;
                col.radius = 1.6f;
                _beacons.Add(go);
                var art = ArtLibrary.Active;
                var ring = EffectFactory.CreateBeam("BeaconRadius", go.transform, art != null && art.FxRing != null ? art.FxRing : (art != null ? art.FxBeamMagnet : null), 0.06f);
                ring.positionCount = 64;
                ring.loop = true;
                _beaconRings.Add(ring);
            }

            while (_beacons.Count > s.Beacons.Count)
            {
                Destroy(_beacons[_beacons.Count - 1]);
                _beacons.RemoveAt(_beacons.Count - 1);
                _beaconRings.RemoveAt(_beaconRings.Count - 1);
            }

            Vector3 viewer = _root.Player != null ? _root.Player.transform.position : Vector3.zero;
            for (int i = 0; i < _beacons.Count; i++)
            {
                var b = s.Beacons[i];
                var go = _beacons[i];
                go.transform.position = b.Position.ToVector3();
                go.transform.Rotate(0f, 12f * Time.deltaTime, 0f, Space.Self);
                var ring = _beaconRings[i];
                bool near = (viewer - go.transform.position).sqrMagnitude < 160f * 160f;
                ring.enabled = near;
                if (near)
                {
                    float r = b.Gatherer.Radius;
                    Color c = b.Store.IsFull ? new Color(1f, 0.5f, 0.15f, 0.35f) : new Color(0.35f, 0.9f, 1f, 0.25f);
                    ring.startColor = ring.endColor = c;
                    float phase = Time.time * 0.15f;
                    for (int k = 0; k < 64; k++)
                    {
                        float a = phase + k / 64f * Mathf.PI * 2f;
                        ring.SetPosition(k, go.transform.position + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a * 3f) * 0.4f, Mathf.Sin(a) * r));
                    }
                }
            }
        }

        // ---------------------------------------------------------------- station

        private void UpdateStation(GameSession s)
        {
            var st = s.Station;
            bool placed = st != null && st.Placed;
            if (!placed)
            {
                if (_station != null)
                {
                    Destroy(_station);
                    _station = null;
                }

                return;
            }

            if (_station == null || _stationPlacedSector != st.Sector)
            {
                if (_station != null)
                {
                    Destroy(_station);
                }

                BuildStation(st);
                _stationPlacedSector = st.Sector;
            }

            // working: the ring turns, the furnaces glow with the processing rate, parcels ride the conveyor
            float work = Mathf.Clamp01((float)(st.RecentRate / Mathf.Max(0.01f, s.StationRate)));
            if (_stationRing != null)
            {
                _stationRing.Rotate(0f, 0f, (4f + 10f * work) * Time.deltaTime, Space.Self); // the ring turns about the spine (Z)
            }

            foreach (var l in _furnaceLights)
            {
                l.intensity = Mathf.Lerp(0.6f, 6f, work) * (0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 3f, l.GetInstanceID() * 0.01f));
            }

            bool busy = !st.Buffer.IsEmpty;
            for (int i = 0; i < _conveyorParcels.Count; i++)
            {
                var p = _conveyorParcels[i];
                p.gameObject.SetActive(busy);
                if (!busy)
                {
                    continue;
                }

                float t = Mathf.Repeat(Time.time * (0.08f + 0.12f * work) + i / (float)_conveyorParcels.Count, 1f);
                p.localPosition = ConveyorPoint(t); // front bay conveyor: (0,0,24) → (0,4.2,24) → (0,4.2,10)
                p.Rotate(30f * Time.deltaTime, 45f * Time.deltaTime, 0f, Space.Self);
            }
        }

        private void BuildStation(StationState st)
        {
            _station = MakeModel("station:recycler", 0, "RecyclingStation", new Vector3(40f, 18f, 40f), collider: true);
            _station.transform.position = st.Position.ToVector3();
            _station.AddComponent<StationIntake>().Setup(_root);
            SpatialHum.Attach(_station, "Sfx/Loop_Station", 0.5f, 0.85f, 120f); // full pass C: furnace and pumps at work
            var ringModel = MakeModel("station:recycler_ring", 0, "Ring", Vector3.zero, parent: _station.transform, fallback: false);
            _stationRing = ringModel != null ? ringModel.transform : null;
            _furnaceLights.Clear();
            foreach (var pos in new[] { new Vector3(-7.6f, 0f, 6f), new Vector3(7.6f, 0f, 6f), new Vector3(-7.6f, 0f, -6f), new Vector3(7.6f, 0f, -6f) }) // furnace windows (±6.32, 0, ±6)
            {
                var lgo = new GameObject("FurnaceGlow");
                lgo.transform.SetParent(_station.transform, false);
                lgo.transform.localPosition = pos;
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.55f, 0.2f);
                l.range = 16f;
                l.intensity = 1f;
                _furnaceLights.Add(l);
            }

            _conveyorParcels.Clear();
            var art = ArtLibrary.Active;
            for (int i = 0; i < 8; i++)
            {
                var mesh = art != null ? art.MeshFor(ArtLibrary.DebrisRole(3 + i % 2), i) : null;
                var parcel = new GameObject("Parcel_" + i);
                parcel.transform.SetParent(_station.transform, false);
                parcel.transform.localScale = Vector3.one * 0.9f;
                if (mesh != null)
                {
                    parcel.AddComponent<MeshFilter>().sharedMesh = mesh;
                    parcel.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(mesh);
                }

                _conveyorParcels.Add(parcel.transform);
            }
        }

        private static Vector3 ConveyorPoint(float t)
        {
            var a = new Vector3(0f, 0f, 24f);
            var b = new Vector3(0f, 4.2f, 24f);
            var c = new Vector3(0f, 4.2f, 10f);
            const float ab = 4.2f, bc = 14f;
            float d = t * (ab + bc);
            return d < ab ? Vector3.Lerp(a, b, d / ab) : Vector3.Lerp(b, c, (d - ab) / bc);
        }

        // ---------------------------------------------------------------- vessel

        private void UpdateVessel(GameSession s)
        {
            var v = s.Vessel;
            bool visible = v != null && v.Sector >= 0 && v.Status != VesselStatus.Docked && v.Status != VesselStatus.Transit;
            if (!visible)
            {
                if (_vessel != null)
                {
                    _vessel.SetActive(false);
                }

                return;
            }

            if (_vessel == null)
            {
                _vessel = MakeModel("vessel:salvage", 0, "SalvageVessel", new Vector3(24f, 14f, 70f), collider: true);
                SpatialHum.Attach(_vessel, "Sfx/Amb_Engine", 0.45f, 0.7f, 150f); // full pass C: the vessel's engines
                var lgo = new GameObject("EngineGlow");
                lgo.transform.SetParent(_vessel.transform, false);
                lgo.transform.localPosition = new Vector3(0f, 0f, -44f); // engine nozzles at z -41
                _vesselEngine = lgo.AddComponent<Light>();
                _vesselEngine.type = LightType.Point;
                _vesselEngine.color = new Color(0.4f, 0.85f, 1f);
                _vesselEngine.range = 30f;
            }

            _vessel.SetActive(true);
            Vector3 target = v.Position.ToVector3();
            _vessel.transform.position = Vector3.Lerp(_vessel.transform.position == Vector3.zero ? target : _vessel.transform.position, target, 1f - Mathf.Exp(-Time.deltaTime * 0.5f));
            Vector3 face = v.WorkCenter.ToVector3() - _vessel.transform.position;
            face.y = 0f;
            if (face.sqrMagnitude > 1f)
            {
                _vessel.transform.rotation = Quaternion.Slerp(_vessel.transform.rotation, Quaternion.LookRotation(face.normalized, Vector3.up), Time.deltaTime * 0.2f);
            }

            _vesselEngine.intensity = v.Status == VesselStatus.Working ? 4f + Mathf.Sin(Time.time * 5f) : 1f;
        }

        /// <summary>Intake of the vessel (front maw), where gathered pieces drift in.</summary>
        private Vector3 VesselIntake => _vessel != null ? _vessel.transform.TransformPoint(new Vector3(0f, 0f, 37.5f)) : Vector3.zero; // intake maw

        // ---------------------------------------------------------------- drones

        private void UpdateDrones(GameSession s)
        {
            Sync(_haulers, s.Haulers.Count, "drone:hauler", "Hauler", new Vector3(1.2f, 0.6f, 1.2f));
            Sync(_dismantlers, s.Dismantlers.Count, "drone:dismantler", "Dismantler", new Vector3(1f, 0.6f, 1f));
            for (int i = 0; i < _haulers.Count; i++)
            {
                var h = s.Haulers[i];
                bool shown = h.Phase != HaulerPhase.Idle || h.To.SqrMagnitude > 0f;
                _haulers[i].SetActive(shown && s.HaulerWorkSector >= 0);
                if (!_haulers[i].activeSelf)
                {
                    continue;
                }

                Vector3 p = h.Position.ToVector3() + new Vector3(0f, 1.5f + 0.2f * Mathf.Sin(Time.time * 2f + i), 0f);
                MoveDrone(_haulers[i].transform, p, (h.To - h.From).ToVector3());
            }

            _sparkTimer -= Time.deltaTime;
            for (int i = 0; i < _dismantlers.Count; i++)
            {
                var d = s.Dismantlers[i];
                bool shown = d.Phase != DismantlerPhase.Idle;
                _dismantlers[i].SetActive(shown);
                if (!shown)
                {
                    continue;
                }

                Vector3 p = d.Position.ToVector3();
                MoveDrone(_dismantlers[i].transform, p + (d.Phase == DismantlerPhase.Cutting ? Vector3.up * 0.8f : Vector3.zero), (d.To - d.From).ToVector3());
                if (d.Phase == DismantlerPhase.Cutting && _sparkTimer <= 0f && ArtFx.Instance != null)
                {
                    ArtFx.Instance.Sparks(p, Random.onUnitSphere, 4, ArtFx.Amber, 4f);
                    ArtFx.Instance.Flash(p, ArtFx.Orange, 0.4f, 0.05f);
                }
            }

            if (_sparkTimer <= 0f)
            {
                _sparkTimer = 0.06f;
            }
        }

        private static void MoveDrone(Transform t, Vector3 p, Vector3 heading)
        {
            t.position = Vector3.Lerp(t.position, p, 1f - Mathf.Exp(-Time.deltaTime * 10f));
            if (heading.sqrMagnitude > 0.01f)
            {
                t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(heading.normalized, Vector3.up), Time.deltaTime * 4f);
            }
        }

        private void Sync(List<GameObject> list, int count, string role, string name, Vector3 fallbackSize)
        {
            while (list.Count < count)
            {
                list.Add(MakeModel(role, 0, name + "_" + list.Count, fallbackSize));
            }

            while (list.Count > count)
            {
                Destroy(list[list.Count - 1]);
                list.RemoveAt(list.Count - 1);
            }
        }

        // ---------------------------------------------------------------- drifting debris (beacons, vessel)

        private void AnimateDrifting(GameSession s)
        {
            _drifting.Clear();
            for (int i = 0; i < s.Beacons.Count; i++)
            {
                AnimateGatherer(s.Beacons[i].Gatherer, s.Beacons[i].Position.ToVector3() + Vector3.up * 0.3f);
            }

            if (s.Vessel != null && _vessel != null && _vessel.activeSelf)
            {
                AnimateGatherer(s.Vessel.Gatherer, VesselIntake);
            }
        }

        private void AnimateGatherer(AreaGatherer g, Vector3 to)
        {
            foreach (var d in g.InFlight)
            {
                var piece = _root.FindPiece(d.Id);
                if (piece == null || !piece.gameObject.activeInHierarchy || piece.DebrisId != d.Id)
                {
                    continue; // far away: no object, the numbers alone run (aggregated)
                }

                _drifting.Add(d.Id);
                float t = d.Progress;
                float eased = t * t * (3f - 2f * t);
                Vector3 from = d.From.ToVector3();
                Vector3 p = Vector3.Lerp(from, to, eased) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.6f;
                piece.SetPulled(p, Time.deltaTime * 2f); // hidden on arrival by OnGathered, only if the store really took it
            }
        }

        /// <summary>A gathered piece arrived in a store: hide its object if it is shown.</summary>
        public void OnGathered(int id)
        {
            var piece = _root.FindPiece(id);
            if (piece != null && piece.gameObject.activeInHierarchy && piece.DebrisId == id)
            {
                piece.PlayCollected(null, 0f);
            }
        }

        // ---------------------------------------------------------------- helpers

        private GameObject MakeModel(string role, int variant, string name, Vector3 fallbackSize, bool collider = false, Transform parent = null, bool fallback = true)
        {
            var art = ArtLibrary.Active;
            var mesh = art != null && art.Find(role) != null ? art.VariantMesh(role, variant, 0) : null;
            if (mesh == null && !fallback)
            {
                return null;
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : transform, false);
            if (mesh != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(mesh);
                if (collider)
                {
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = art.VariantMesh(role, variant, 1) ?? mesh;
                }
            }
            else
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                if (!collider)
                {
                    Destroy(cube.GetComponent<Collider>());
                }

                cube.transform.SetParent(go.transform, false);
                cube.transform.localScale = fallbackSize;
            }

            return go;
        }
    }

    /// <summary>E at a magnetic beacon: take its cargo into the hold, or pick an empty beacon up again.</summary>
    public sealed class BeaconInteractable : MonoBehaviour, IInteractable
    {
        private GameRoot _root;
        private int _index;

        public void Setup(GameRoot root, int index)
        {
            _root = root;
            _index = index;
        }

        public bool CanInteract(GameRoot root) => root.Session != null && _index < root.Session.Beacons.Count;

        public string GetPrompt(GameRoot root)
        {
            var b = root.Session.Beacons[_index];
            return b.Store.IsEmpty ? UiText.BeaconRetrievePrompt : UiText.BeaconTakePrompt(b.Store.UsedUnits, b.Store.CapacityUnits);
        }

        public void Interact(GameRoot root)
        {
            var s = root.Session;
            if (s.Beacons[_index].Store.IsEmpty)
            {
                if (s.TryRetrieveBeacon(_index) == EquipmentOutcome.Ok)
                {
                    root.PlaySound(SfxKind.Deploy, 0.8f);
                    root.PostMessage(UiText.BeaconRetrieved, false, 2.5f);
                }

                return;
            }

            int moved = s.TakeFromBeacon(_index);
            root.PostMessage(moved > 0 ? UiText.BeaconTaken(moved) : UiText.InventoryFull, moved <= 0, 2.5f);
            root.PlaySound(moved > 0 ? SfxKind.Pickup : SfxKind.Denied);
        }
    }

    /// <summary>E at the station intake: deliver the suit's cargo into the station's buffer.</summary>
    public sealed class StationIntake : MonoBehaviour, IInteractable
    {
        private GameRoot _root;

        public void Setup(GameRoot root) => _root = root;

        public bool CanInteract(GameRoot root) => root.Session?.Station != null && root.Session.Station.Placed;

        public string GetPrompt(GameRoot root)
        {
            var st = root.Session.Station;
            return root.Session.Inventory.IsEmpty
                ? UiText.StationStatus(st.Buffer.UsedUnits, st.Buffer.CapacityUnits, root.Session.StationRate)
                : UiText.StationDeliverPrompt;
        }

        public void Interact(GameRoot root)
        {
            int moved = root.Session.DeliverCargoToStation();
            root.PostMessage(moved > 0 ? UiText.StationDelivered(moved) : UiText.StationBufferFull, moved <= 0, 2.5f);
            root.PlaySound(moved > 0 ? SfxKind.Recycle : SfxKind.Denied);
        }
    }
}
