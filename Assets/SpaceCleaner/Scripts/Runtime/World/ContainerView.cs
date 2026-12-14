using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13.6 towable cargo container in space: model, collider, a real Rigidbody (the winch tows it with forces, so it
    /// collides properly), the tow ring, a live fill gauge and E actions: move the suit's cargo in; at the capsule, burn it
    /// in the incinerator (paid like the suit's hold, over a few seconds); at a station intake, hand it to the buffer.
    /// The session owns its state (<see cref="GameSession.Container"/>); this only shows and moves it.
    /// </summary>
    public sealed class ContainerView : MonoBehaviour, IInteractable
    {
        private Rigidbody _body;
        private Transform _gauge;
        private Renderer _gaugeRenderer;
        private MaterialPropertyBlock _block;
        private Vector3 _ringLocal;
        private Vector3 _gaugeFull;
        private int _tier;
        private GameRoot _root;
        private bool _unloading;
        private float _gaugeCenterZ;

        public Vector3 Velocity => _body != null ? _body.linearVelocity : Vector3.zero;

        /// <summary>The harpoon attachment ring at the front end.</summary>
        public Vector3 TowRingWorld => transform.TransformPoint(_ringLocal);

        public bool IsUnloading => _unloading;

        public static ContainerView Create(GameRoot root, Transform parent, int tier)
        {
            var go = new GameObject("TowContainer");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<ContainerView>();
            view._root = root;
            view.Build(tier);
            return view;
        }

        private void Build(int tier)
        {
            _tier = tier;
            foreach (Transform child in transform)
            {
                Destroy(child.gameObject);
            }

            var art = ArtLibrary.Active;
            var mesh = art != null ? art.VariantMesh("equip:tow_container", Mathf.Clamp(tier - 1, 0, 2), 0) : null;
            var model = new GameObject("Model");
            model.transform.SetParent(transform, false);
            Bounds bounds;
            if (mesh != null)
            {
                model.AddComponent<MeshFilter>().sharedMesh = mesh;
                model.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(mesh);
                bounds = mesh.bounds;
            }
            else
            {
                float len = 1.6f + 0.7f * (tier - 1);
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(cube.GetComponent<Collider>());
                cube.transform.SetParent(model.transform, false);
                cube.transform.localScale = new Vector3(len * 0.55f, len * 0.5f, len);
                bounds = new Bounds(Vector3.zero, cube.transform.localScale);
            }

            var box = gameObject.GetComponent<BoxCollider>() ?? gameObject.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            // anchors from tools/AssetFactory/generators/m13_equipment.py (tow ring and fill slot per tier)
            int v = Mathf.Clamp(tier - 1, 0, 2);
            float[] ringZ = { 0.900f, 1.200f, 1.620f };
            Vector3[] slot = { new Vector3(0.482f, 0.170f, -0.036f), new Vector3(0.582f, 0.200f, -0.052f), new Vector3(0.707f, 0.240f, -0.072f) };
            Vector2[] slotSize = { new Vector2(0.744f, 0.080f), new Vector2(1.066f, 0.090f), new Vector2(1.488f, 0.100f) };
            _ringLocal = mesh != null ? new Vector3(0f, 0f, ringZ[v]) : new Vector3(bounds.center.x, bounds.center.y, bounds.max.z + 0.05f);

            _body = gameObject.GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
            _body.useGravity = false;
            _body.linearDamping = 0.04f;
            _body.angularDamping = 0.35f;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // live fill gauge: a thin emissive strip along the right side, scaled by the fill
            var gauge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(gauge.GetComponent<Collider>());
            gauge.name = "FillGauge";
            gauge.transform.SetParent(transform, false);
            _gaugeFull = mesh != null ? new Vector3(0.01f, slotSize[v].y, slotSize[v].x) : new Vector3(0.02f, bounds.size.y * 0.12f, bounds.size.z * 0.7f);
            gauge.transform.localPosition = mesh != null ? slot[v] + new Vector3(0.004f, 0f, 0f) : new Vector3(bounds.max.x + 0.012f, bounds.center.y + bounds.size.y * 0.18f, bounds.center.z);
            _gaugeCenterZ = gauge.transform.localPosition.z;
            _gauge = gauge.transform;
            _gaugeRenderer = gauge.GetComponent<Renderer>();
            var glow = art != null ? art.FxGlow : null;
            if (glow != null)
            {
                _gaugeRenderer.sharedMaterial = glow;
            }

            _block = new MaterialPropertyBlock();
        }

        private void FixedUpdate()
        {
            var s = _root != null ? _root.Session : null;
            if (s == null || s.Container == null)
            {
                return;
            }

            _body.mass = Mathf.Max(20f, s.ContainerMassKg);
            s.SetContainerPose(_root.FindSector(transform.position) >= 0 ? _root.FindSector(transform.position) : s.Container.Sector, transform.position.ToFloat3());
        }

        private void Update()
        {
            var s = _root != null ? _root.Session : null;
            if (s == null || s.Container == null)
            {
                return;
            }

            if (s.Container.Tier != _tier)
            {
                Build(s.Container.Tier);
            }

            float fill = (float)s.Container.Hold.Fill;
            _gauge.localScale = new Vector3(_gaugeFull.x, _gaugeFull.y, Mathf.Max(0.001f, _gaugeFull.z * fill));
            _gauge.localPosition = new Vector3(_gauge.localPosition.x, _gauge.localPosition.y, _gaugeCenterZ - _gaugeFull.z * 0.5f * (1f - fill));
            Color c = fill >= 0.999f ? new Color(1f, 0.45f, 0.1f) : new Color(0.3f, 0.95f, 1f);
            _block.SetColor("_BaseColor", c);
            _block.SetColor("_EmissionColor", c * 3f);
            _gaugeRenderer.SetPropertyBlock(_block);

            if (_unloading)
            {
                if (!NearCapsule() || s.Container.Hold.IsEmpty)
                {
                    _unloading = false;
                }
                else
                {
                    long burned = s.TickContainerUnloadAtCapsule(Time.deltaTime);
                    if (burned > 0)
                    {
                        _root.PlaySound(SfxKind.Recycle, 0.35f);
                    }
                }
            }
        }

        /// <summary>Applies the winch cable's force at the tow ring, caps the speed relative to the player, damps the spin.</summary>
        public void ApplyTow(Vector3 force, Vector3 at, Vector3 playerVelocity, float maxRelative, float stabilise)
        {
            if (_body == null)
            {
                return;
            }

            _body.AddForceAtPosition(force, at, ForceMode.Force);
            Vector3 rel = _body.linearVelocity - playerVelocity;
            if (rel.magnitude > maxRelative)
            {
                _body.linearVelocity = playerVelocity + rel.normalized * maxRelative;
            }

            _body.angularVelocity *= Mathf.Exp(-stabilise * Time.deltaTime);
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            if (_body != null)
            {
                _body.position = position;
                _body.rotation = rotation;
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
            }
        }

        private bool NearCapsule()
        {
            var cap = _root != null ? _root.Capsule : null;
            return cap != null && _root.Session.Container != null
                   && Vector3.Distance(transform.position, cap.transform.position) <= _root.Session.Equip.Container.UnloadRadius;
        }

        private bool NearStation() => _root != null && _root.Industry != null && _root.Industry.IsNearStationIntake(transform.position);

        public bool CanInteract(GameRoot root)
        {
            var s = root != null ? root.Session : null;
            return s != null && s.Container != null && s.Container.Place == ContainerPlace.InSpace && !_unloading;
        }

        public string GetPrompt(GameRoot root)
        {
            var s = root.Session;
            var hold = s.Container.Hold;
            string fill = UiText.ContainerFill(hold.UsedUnits, hold.CapacityUnits);
            if (!hold.IsEmpty && NearStation())
            {
                return UiText.ContainerUnloadStation + "  ·  " + fill;
            }

            if (!hold.IsEmpty && NearCapsule())
            {
                return UiText.ContainerUnloadCapsule + "  ·  " + fill;
            }

            if (!s.Inventory.IsEmpty)
            {
                return UiText.ContainerLoad + "  ·  " + fill;
            }

            return UiText.ContainerName + "  ·  " + fill;
        }

        public void Interact(GameRoot root)
        {
            var s = root.Session;
            if (!s.Container.Hold.IsEmpty && NearStation())
            {
                long moved = s.UnloadContainerToStation();
                root.PostMessage(moved > 0 ? UiText.ContainerToStation(moved) : UiText.StationBufferFull, moved <= 0, 3f);
                root.PlaySound(moved > 0 ? SfxKind.Recycle : SfxKind.Denied);
                return;
            }

            if (!s.Container.Hold.IsEmpty && NearCapsule())
            {
                _unloading = true; // burns over a few seconds, paid as it goes
                root.PostMessage(UiText.ContainerUnloading, false, 3f);
                return;
            }

            if (!s.Inventory.IsEmpty)
            {
                int moved = s.TransferCargoToContainer();
                root.PostMessage(moved > 0 ? UiText.ContainerLoaded(moved) : UiText.ContainerFullMessage, moved <= 0, 2.5f);
                root.PlaySound(moved > 0 ? SfxKind.Pickup : SfxKind.Denied);
            }
        }
    }
}
