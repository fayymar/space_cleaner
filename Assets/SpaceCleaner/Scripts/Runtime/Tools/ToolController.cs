using System;
using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13: dispatcher of the hand tools. Owns the services every tool shares (head tracking and velocity, the swept cone
    /// origin, line of sight, aiming at debris and attachment points, the emitter position) and runs the
    /// <see cref="ToolModule"/> of the tool in hand. The behaviours live in the modules (<see cref="ToolModules"/>); the
    /// rules live in <see cref="GameSession"/>. Tool keys and the mouse wheel are handled by <see cref="GameRoot"/>.
    /// </summary>
    public sealed class ToolController : MonoBehaviour
    {
        /// <summary>A pulled piece closer than this to the suit is collected.</summary>
        public const float CollectDistance = 1.3f;

        /// <summary>At most this many pieces are pulled at once (keeps the effect readable and cheap).</summary>
        public const int MaxPulledPieces = 12;

        /// <summary>A head jump longer than this in one frame is a teleport, not flight (no sweep through it).</summary>
        public const float TeleportDistance = 40f;

        private const float CutterAimRadius = 0.2f;

        [SerializeField] private Transform head;
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private GameRoot root;
        [SerializeField] private Material cutterBeamMaterial;
        [SerializeField] private Material magnetBeamMaterial;
        [SerializeField] private Material sparkMaterial;

        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private readonly RaycastHit[] _sight = new RaycastHit[16];
        private static readonly IComparer<RaycastHit> ByDistance = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        private ToolModule[] _modules;
        private MagnetTool _magnet;
        private CutterTool _cutter;
        private ToolViewModel _viewModel;
        private Vector3 _prevHead;
        private Vector3 _prevForward;
        private bool _hasPrev;
        private Vector3 _headVelocity;

        public GameRoot Root => root;
        public Transform HeadTransform => head;
        public Material CutterBeamMaterial => cutterBeamMaterial;
        public Material MagnetBeamMaterial => magnetBeamMaterial;
        public Material SparkMaterial => sparkMaterial;

        /// <summary>The first-person tool model (art pass), or null before Start / without a head.</summary>
        public ToolViewModel ViewModel => _viewModel;

        /// <summary>All tool behaviours (M13 registry).</summary>
        public IReadOnlyList<ToolModule> Modules => EnsureModules();

        /// <summary>The module of the tool in hand (null for the hands).</summary>
        public ToolModule Current { get; private set; }

        public T Module<T>() where T : ToolModule
        {
            foreach (var m in EnsureModules())
            {
                if (m is T t)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>The attachment point under the crosshair within cutter range (whatever tool is in hand), or null.</summary>
        public WreckAttachmentPoint AimedPoint { get; private set; }

        /// <summary>True while the cutter is actually cutting this frame.</summary>
        public bool IsCutting => _cutter != null && _cutter.IsCutting;

        /// <summary>True while the magnet is switched on (button held with the magnet in hand).</summary>
        public bool IsMagnetActive => _magnet != null && _magnet.IsActive;

        /// <summary>Pieces pulled during the last frame.</summary>
        public int PulledCount => _magnet != null ? _magnet.PulledCount : 0;

        /// <summary>Pieces in the cone the magnet could not take because the cargo is too full.</summary>
        public int BlockedByCargoCount => _magnet != null ? _magnet.BlockedByCargoCount : 0;

        /// <summary>The lock bookkeeping (tests read the states, counts and reservations).</summary>
        public MagnetLockSet Locks => EnsureModules() != null ? _magnet.Locks : null;

        /// <summary>Pieces locked during this frame (for the view model's small kick and tests).</summary>
        public int CapturedThisFrame => _magnet != null ? _magnet.CapturedThisFrame : 0;

        /// <summary>The tool in hand does something visible now (view model hum / recoil).</summary>
        public bool IsWorking => Current != null && Current.Working;

        /// <summary>The trigger is held with a tool in hand.</summary>
        public bool IsTrying => Current != null && (Current.Trying || Current.Working);

        /// <summary>Smoothed velocity of the player's head (the pull uses it to catch up), m/s.</summary>
        public Vector3 HeadVelocity => _headVelocity;

        /// <summary>Where locked pieces are drawn to: the tool's emitter when it is in hand, else just below the head.</summary>
        public Vector3 CollectPoint
        {
            get
            {
                var emitter = _viewModel != null ? _viewModel.Muzzle : null;
                Vector3 chest = head.position - head.up * 0.35f;
                return emitter != null ? Vector3.Lerp(chest, _viewModel.ToMain(emitter.position), 0.6f) : chest;
            }
        }

        /// <summary>The tool's emitter in the main camera's space (or a point in front of the right shoulder).</summary>
        public Vector3 MuzzlePosition
        {
            get
            {
                var emitter = _viewModel != null ? _viewModel.Muzzle : null;
                return emitter != null ? _viewModel.ToMain(emitter.position) : head.position + head.right * 0.25f - head.up * 0.25f + head.forward * 0.4f;
            }
        }

        public void Setup(Transform headTransform, PlayerInputHub inputHub, GameRoot gameRoot, Material cutterBeam, Material magnetBeam, Material sparks)
        {
            head = headTransform;
            input = inputHub;
            root = gameRoot;
            cutterBeamMaterial = cutterBeam;
            magnetBeamMaterial = magnetBeam;
            sparkMaterial = sparks;
        }

        private ToolModule[] EnsureModules()
        {
            if (_modules == null)
            {
                _modules = ToolModules.CreateAll();
                foreach (var m in _modules)
                {
                    m.Attach(this);
                    _magnet = _magnet ?? m as MagnetTool;
                    _cutter = _cutter ?? m as CutterTool;
                }
            }

            return _modules;
        }

        private void Start()
        {
            EnsureModules();
            if (head != null && _viewModel == null)
            {
                _viewModel = ToolViewModel.Create(head, root, this);
            }
        }

        private void Update()
        {
            EnsureModules();
            var session = root != null ? root.Session : null;
            bool usable = head != null && input != null && session != null && input.GameplayEnabled
                          && !root.IsTraveling && (root.Player == null || !root.Player.IsSeated)
                          && !root.PlayerInOxygenZone; // tools work in open space, not through the cabin walls
            AimedPoint = usable ? FindAttachmentPoint(session.CutterRange) : null;
            TrackHead(Time.deltaTime);

            var selected = session != null ? session.SelectedTool : ToolKind.Hands;
            Current = null;
            foreach (var m in _modules)
            {
                if (!usable)
                {
                    m.Release(MagnetReleaseReason.Unusable); // sat down, flew off, died, cabin: let go of everything
                }
                else if (m.Kind != selected)
                {
                    if (m.PersistsWhenHolstered)
                    {
                        m.TickHolstered(Time.deltaTime); // the winch keeps towing while another tool is in hand
                    }
                    else
                    {
                        m.Release(MagnetReleaseReason.ButtonReleased);
                    }
                }
                else
                {
                    Current = m;
                }
            }

            if (usable && Current != null)
            {
                Current.Tick(input.Frame, Time.deltaTime);
            }

            if (head != null)
            {
                _prevHead = head.position;
                _prevForward = head.forward;
                _hasPrev = true;
            }

            if (head != null)
            {
                Vector3 muzzle = MuzzlePosition;
                foreach (var m in _modules)
                {
                    m.UpdateEffects(muzzle, Time.deltaTime);
                }
            }

            if (root != null)
            {
                root.SetToolLoop(Current != null ? Current.Loop : SfxLoop.None);
            }
        }

        private void OnDisable()
        {
            if (_modules != null)
            {
                foreach (var m in _modules)
                {
                    m.Release(MagnetReleaseReason.Unusable);
                    if (head != null)
                    {
                        m.UpdateEffects(MuzzlePosition, 0f);
                    }
                }
            }

            _hasPrev = false;
        }

        private void OnDestroy()
        {
            if (_modules != null)
            {
                foreach (var m in _modules)
                {
                    m.Dispose();
                }
            }
        }

        /// <summary>Lets every locked piece go where it is (it stays free in the world; nothing is lost or added).</summary>
        public void ReleaseMagnet(MagnetReleaseReason reason) => _magnet?.Release(reason);

        // ---------------------------------------------------------------- shared services

        private void TrackHead(float dt)
        {
            if (head == null)
            {
                return;
            }

            Vector3 p = head.position;
            if (_hasPrev && dt > 0f)
            {
                Vector3 v = (p - _prevHead) / dt;
                if (v.sqrMagnitude > 400f * 400f)
                {
                    v = Vector3.zero; // a teleport (respawn, autopilot arrival), not flight
                }

                _headVelocity = Vector3.Lerp(_headVelocity, v, 1f - Mathf.Exp(-dt * 12f));
            }
        }

        /// <summary>Where the swept cone of this frame starts: last frame's head pose (or now after a teleport).</summary>
        public void SweepFrom(out Vector3 fromOrigin, out Vector3 fromForward)
        {
            Vector3 origin = head.position;
            fromOrigin = _hasPrev ? _prevHead : origin;
            fromForward = _hasPrev ? _prevForward : head.forward;
            if ((origin - fromOrigin).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                fromOrigin = origin; // a teleport (respawn, arrival) is not a sweep through space
                fromForward = head.forward;
            }
        }

        /// <summary>True when nothing solid (a hull, a wall, a wreck body) is between the head and the piece.</summary>
        public bool InSight(Vector3 from, DebrisPiece piece) => InSight(from, piece.transform.position, piece.transform);

        public bool InSight(Vector3 from, Vector3 to, Transform ignore)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 0.05f)
            {
                return true;
            }

            int n = Physics.RaycastNonAlloc(new Ray(from, d / dist), _sight, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = _sight[i].collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                if (col.attachedRigidbody != null && col.attachedRigidbody.transform == transform)
                {
                    continue; // the player's own body
                }

                if (ignore != null && (col.transform == ignore || col.transform.IsChildOf(ignore)))
                {
                    continue;
                }

                if (col.GetComponent<DebrisPiece>() != null)
                {
                    continue; // other debris does not shield a piece from the field
                }

                return false;
            }

            return true;
        }

        /// <summary>
        /// The first thing along the crosshair within <paramref name="range"/>: a debris piece, the container, or a solid
        /// obstacle (then null). <paramref name="radius"/> widens the ray a little so small pieces are easy to hit.
        /// </summary>
        public Component AimAt(float range, float radius, out Vector3 point) => AimAt(range, radius, null, out point);

        /// <summary>Like <see cref="AimAt(float, float, out Vector3)"/>; pieces the filter rejects are passed through (small debris for the harpoon).</summary>
        public Component AimAt(float range, float radius, Func<DebrisPiece, bool> accept, out Vector3 point)
        {
            point = head.position + head.forward * range;
            var ray = new Ray(head.position, head.forward);
            int count = Physics.SphereCastNonAlloc(ray, radius, _hits, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == 0)
            {
                return null;
            }

            Array.Sort(_hits, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                var col = _hits[i].collider;
                if (col == null || (col.attachedRigidbody != null && col.attachedRigidbody.transform == transform))
                {
                    continue;
                }

                var piece = col.GetComponent<DebrisPiece>();
                if (piece != null && accept != null && !accept(piece))
                {
                    continue; // e.g. a bolt in front of the hull section the harpoon is aimed at
                }

                if (piece != null && piece.gameObject.activeInHierarchy && !piece.IsBeingCollected)
                {
                    point = _hits[i].point.sqrMagnitude > 0f ? _hits[i].point : piece.transform.position;
                    return piece;
                }

                var container = col.GetComponentInParent<ContainerView>();
                if (container != null)
                {
                    point = _hits[i].point;
                    return container;
                }

                if (!col.isTrigger)
                {
                    point = _hits[i].point;
                    return null; // a wall, a hull or a wreck body is in the way
                }
            }

            return null;
        }

        private WreckAttachmentPoint FindAttachmentPoint(float range)
        {
            if (!(range > 0f))
            {
                range = 7f;
            }

            var ray = new Ray(head.position, head.forward);
            int count = Physics.SphereCastNonAlloc(ray, CutterAimRadius, _hits, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == 0)
            {
                return null;
            }

            Array.Sort(_hits, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                var col = _hits[i].collider;
                if (col == null || (col.attachedRigidbody != null && col.attachedRigidbody.transform == transform))
                {
                    continue; // the player's own body
                }

                var point = col.GetComponent<WreckAttachmentPoint>();
                if (point != null)
                {
                    return point;
                }

                // A12: aiming at an attached part targets that part's own mount (same cut, same time).
                var part = col.GetComponent<WreckTarget>();
                if (part != null && part.Point >= 0 && root != null && root.Wrecks != null)
                {
                    var mount = root.Wrecks.GetPoint(part.WreckId, part.Point);
                    if (mount != null && mount.gameObject.activeInHierarchy)
                    {
                        return mount;
                    }
                }

                if (!col.isTrigger)
                {
                    return null; // the wreck body or a wall is in the way
                }
            }

            return null;
        }
    }
}
