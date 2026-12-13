using System;
using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Runs the tool in the player's hands while the left mouse button is held:
    /// the magnet pulls small debris inside a cone into the cargo, the cutter cuts the attachment
    /// point under the crosshair. Rules (what may be pulled, how long a cut takes, what it releases)
    /// live in <see cref="GameSession"/>; this class does the physics queries and the effects.
    /// Tool keys 1вЂ“3 are handled by <see cref="GameRoot"/>.
    /// </summary>
    public sealed class ToolController : MonoBehaviour
    {
        /// <summary>A pulled piece closer than this to the suit is collected.</summary>
        public const float CollectDistance = 1.3f;

        /// <summary>At most this many pieces are pulled at once (keeps the effect readable and cheap).</summary>
        public const int MaxPulledPieces = 12;

        /// <summary>A head jump longer than this in one frame is a teleport, not flight (no sweep through it).</summary>
        public const float TeleportDistance = 40f;

        private const int MaxHits = 256;
        private const float CutterAimRadius = 0.2f;

        [SerializeField] private Transform head;
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private GameRoot root;
        [SerializeField] private Material cutterBeamMaterial;
        [SerializeField] private Material magnetBeamMaterial;
        [SerializeField] private Material sparkMaterial;

        private readonly Collider[] _overlap = new Collider[MaxHits];
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private readonly List<DebrisPiece> _pulled = new List<DebrisPiece>();
        private readonly List<LineRenderer> _magnetBeams = new List<LineRenderer>();
        private static readonly IComparer<RaycastHit> ByDistance = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        private LineRenderer _cutterBeam;
        private ParticleSystem _cutSparks;
        private ToolViewModel _viewModel;

        /// <summary>The first-person tool model (art pass), or null before Start / without a head.</summary>
        public ToolViewModel ViewModel => _viewModel;
        private float _sparkTimer;
        private float _fullMessageTimer;

        /// <summary>The attachment point under the crosshair within cutter range (whatever tool is in hand), or null.</summary>
        public WreckAttachmentPoint AimedPoint { get; private set; }

        /// <summary>True while the cutter is actually cutting this frame.</summary>
        public bool IsCutting { get; private set; }

        /// <summary>True while the magnet is switched on (button held with the magnet in hand).</summary>
        public bool IsMagnetActive { get; private set; }

        /// <summary>Pieces pulled during the last frame.</summary>
        public int PulledCount => _pulled.Count;

        /// <summary>Pieces in the cone the magnet could not take because the cargo is too full.</summary>
        public int BlockedByCargoCount { get; private set; }

        public void Setup(Transform headTransform, PlayerInputHub inputHub, GameRoot gameRoot, Material cutterBeam, Material magnetBeam, Material sparks)
        {
            head = headTransform;
            input = inputHub;
            root = gameRoot;
            cutterBeamMaterial = cutterBeam;
            magnetBeamMaterial = magnetBeam;
            sparkMaterial = sparks;
        }

        private void Start()
        {
            if (head != null && _viewModel == null)
            {
                _viewModel = ToolViewModel.Create(head, root, this);
            }
        }

        private void Update()
        {
            IsCutting = false;
            IsMagnetActive = false;
            _pulled.Clear();
            BlockedByCargoCount = 0;

            var session = root != null ? root.Session : null;
            bool usable = head != null && input != null && session != null && input.GameplayEnabled
                          && !root.IsTraveling && (root.Player == null || !root.Player.IsSeated)
                          && !root.PlayerInOxygenZone; // tools work in open space, not through the cabin walls
            AimedPoint = usable ? FindAttachmentPoint(session.CutterRange) : null;

            TrackHead(Time.deltaTime);
            bool magnetOn = usable && input.Frame.PrimaryHeld && session.SelectedTool == ToolKind.Magnet && session.MagnetTier > 0;
            if (!magnetOn)
            {
                // button up, another tool, death / respawn, travel to another sector, seat, cabin: let go of everything
                ReleaseMagnet(!usable ? MagnetReleaseReason.Unusable : MagnetReleaseReason.ButtonReleased);
            }

            if (usable && input.Frame.PrimaryHeld)
            {
                if (magnetOn)
                {
                    RunMagnet(session, Time.deltaTime);
                }
                else if (session.SelectedTool == ToolKind.Cutter)
                {
                    RunCutter(Time.deltaTime);
                }
            }

            if (head != null)
            {
                _prevHead = head.position;
                _prevForward = head.forward;
                _hasPrev = true;
            }

            UpdateEffects();
            if (root != null)
            {
                root.SetToolLoops(IsCutting, IsMagnetActive && _pulled.Count > 0);
            }

            _fullMessageTimer -= Time.deltaTime;
        }

        private void OnDisable()
        {
            IsCutting = false;
            IsMagnetActive = false;
            _pulled.Clear();
            ReleaseMagnet(MagnetReleaseReason.Unusable);
            _hasPrev = false;
            UpdateEffects();
        }

        // ---------------------------------------------------------------- magnet

        // ---------------------------------------------------------------- lock magnet (data version 7)

        private readonly MagnetLockSet _locks = new MagnetLockSet();
        private readonly Dictionary<int, DebrisPiece> _lockedPieces = new Dictionary<int, DebrisPiece>();
        private readonly RaycastHit[] _sight = new RaycastHit[16];
        private Vector3 _prevHead;
        private Vector3 _prevForward;
        private bool _hasPrev;
        private Vector3 _headVelocity;
        private float _captureSoundTimer;

        /// <summary>The lock bookkeeping (tests read the states, counts and reservations).</summary>
        public MagnetLockSet Locks => _locks;

        /// <summary>Smoothed velocity of the player's head (the pull uses it to catch up), m/s.</summary>
        public Vector3 HeadVelocity => _headVelocity;

        /// <summary>Pieces locked during this frame (for the view model's small kick and tests).</summary>
        public int CapturedThisFrame { get; private set; }

        /// <summary>Where locked pieces are drawn to: the magnet's emitter when it is in hand, else just below the head.</summary>
        public Vector3 CollectPoint
        {
            get
            {
                var emitter = _viewModel != null ? _viewModel.Muzzle : null;
                Vector3 chest = head.position - head.up * 0.35f;
                return emitter != null ? Vector3.Lerp(chest, _viewModel.ToMain(emitter.position), 0.6f) : chest;
            }
        }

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

        /// <summary>Lets every locked piece go where it is (it stays free in the world; nothing is lost or added).</summary>
        public void ReleaseMagnet(MagnetReleaseReason reason)
        {
            if (_locks.Count == 0)
            {
                return;
            }

            _locks.ReleaseAll(reason);
            _lockedPieces.Clear();
            DebrisHighlighter.MagnetLocked.Clear();
        }

        private void RunMagnet(GameSession session, float dt)
        {
            IsMagnetActive = true;
            var stats = session.MagnetLockStats;
            Vector3 origin = head.position;
            Vector3 forward = head.forward;
            Vector3 fromOrigin = _hasPrev ? _prevHead : origin;
            Vector3 fromForward = _hasPrev ? _prevForward : forward;
            if ((origin - fromOrigin).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                fromOrigin = origin; // a teleport (respawn, arrival) is not a sweep through space
                fromForward = forward;
            }

            Vector3 target = CollectPoint;
            _captureSoundTimer -= dt;

            // 1. keep the locked pieces honest: still the same piece, still in the world, within the hold range
            for (int i = _locks.Count - 1; i >= 0; i--)
            {
                int id = _locks[i].Id;
                _lockedPieces.TryGetValue(id, out var piece);
                MagnetReleaseReason reason = MagnetReleaseReason.None;
                if (piece == null || !piece.gameObject.activeInHierarchy || piece.DebrisId != id || piece.IsBeingCollected
                    || !session.Ledger.IsValidId(id) || session.Ledger.GetLocation(id) != DebrisLocation.World)
                {
                    reason = MagnetReleaseReason.NoLongerInWorld; // taken by a drone, streamed out, collected by other means
                }
                else if ((piece.transform.position - origin).sqrMagnitude > stats.HoldRange * stats.HoldRange)
                {
                    reason = MagnetReleaseReason.OutOfHoldRange;
                }

                if (reason != MagnetReleaseReason.None)
                {
                    _locks.Release(id, reason);
                    _lockedPieces.Remove(id);
                }
            }

            // 2. capture: what the cone swept over since the last frame (a capsule query around the head's path;
            //    the physics broadphase, never the sector's logical debris)
            CapturedThisFrame = 0;
            if (_locks.Count < stats.MaxLocked)
            {
                int count = Physics.OverlapCapsuleNonAlloc(fromOrigin, origin, stats.CaptureRange, _overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                for (int i = 0; i < count && _locks.Count < stats.MaxLocked; i++)
                {
                    var piece = _overlap[i] != null ? _overlap[i].GetComponent<DebrisPiece>() : null;
                    if (piece == null || piece.IsBeingCollected || !piece.gameObject.activeInHierarchy || _locks.Contains(piece.DebrisId))
                    {
                        continue;
                    }

                    Vector3 position = piece.transform.position;
                    if (!MagnetSweep.SweptInCone(fromOrigin.ToFloat3(), fromForward.ToFloat3(), origin.ToFloat3(), forward.ToFloat3(), position.ToFloat3(),
                            stats.CaptureRange, stats.HalfAngleDegrees))
                    {
                        continue;
                    }

                    int id = piece.DebrisId;
                    if (!session.Ledger.IsValidId(id) || session.Ledger.GetLocation(id) != DebrisLocation.World || !session.IsSectorUnlocked(session.Ledger.GroupOf(id))
                        || session.MagnetTier <= 0)
                    {
                        continue;
                    }

                    if (!InSight(origin, piece))
                    {
                        continue; // never through a hull or a wall
                    }

                    long units = session.Ledger.GetUnits(id);
                    if (!_locks.TryCapture(id, units, stats.MaxLocked, session.Inventory.CanFit))
                    {
                        BlockedByCargoCount++; // the hold has no room for it next to what is already on its way
                        continue;
                    }

                    _lockedPieces[id] = piece;
                    CapturedThisFrame++;
                }
            }

            if (CapturedThisFrame > 0 && _captureSoundTimer <= 0f && root != null)
            {
                root.PlaySound(SfxKind.ScanPing, 0.35f); // a soft click per burst, never per piece
                _captureSoundTimer = 0.15f;
            }

            // 3. pull: every locked piece chases the collection point, faster than the player moves
            Float3 tgt = target.ToFloat3();
            Float3 tgtVel = _headVelocity.ToFloat3();
            for (int i = _locks.Count - 1; i >= 0; i--)
            {
                var entry = _locks[i];
                var piece = _lockedPieces[entry.Id];
                Float3 pos = piece.transform.position.ToFloat3();
                Float3 vel = entry.Velocity;
                MagnetSweep.PullStep(ref pos, ref vel, tgt, tgtVel, stats, dt);
                _locks.SetVelocity(i, vel);
                Vector3 p = new Vector3(pos.X, pos.Y, pos.Z);
                piece.SetPulled(p, dt);
                _pulled.Add(piece);
                if ((p - target).sqrMagnitude <= stats.CollectDistance * stats.CollectDistance)
                {
                    int id = entry.Id;
                    var outcome = root.TryMagnetCollect(id); // the ledger decides: one piece, one collection
                    if (outcome == CollectOutcome.Collected)
                    {
                        _locks.MarkCollected(id);
                        _lockedPieces.Remove(id);
                        if (ArtFx.Instance != null)
                        {
                            var emitter = _viewModel != null ? _viewModel.Muzzle : null;
                            ArtFx.Instance.Collected(p, emitter != null ? _viewModel.ToMain(emitter.position) : p);
                        }
                    }
                    else
                    {
                        _locks.Release(id, outcome == CollectOutcome.InventoryFull ? MagnetReleaseReason.CargoFull : MagnetReleaseReason.NoLongerInWorld);
                        _lockedPieces.Remove(id);
                    }
                }
            }

            DebrisHighlighter.MagnetLocked.Clear();
            foreach (var e in _locks.Entries)
            {
                DebrisHighlighter.MagnetLocked.Add(e.Id);
            }

            if (_locks.Count == 0 && BlockedByCargoCount > 0 && _fullMessageTimer <= 0f)
            {
                root.PostMessage(UiText.InventoryFull, true, 2.5f);
                _fullMessageTimer = 3f;
            }
        }

        /// <summary>True when nothing solid (a hull, a wall, a wreck body) is between the head and the piece.</summary>
        private bool InSight(Vector3 from, DebrisPiece piece)
        {
            Vector3 to = piece.transform.position - from;
            float dist = to.magnitude;
            if (dist < 0.05f)
            {
                return true;
            }

            int n = Physics.RaycastNonAlloc(new Ray(from, to / dist), _sight, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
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

                if (col.GetComponent<DebrisPiece>() != null)
                {
                    continue; // other debris does not shield a piece from the magnet
                }

                return false;
            }

            return true;
        }

        // ---------------------------------------------------------------- cutter

        private void RunCutter(float dt)
        {
            var point = AimedPoint;
            if (point == null)
            {
                return;
            }

            var outcome = root.TickCut(point.WreckId, point.PointIndex, dt);
            IsCutting = outcome == CutOutcome.Cutting;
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

        // ---------------------------------------------------------------- effects

        private void UpdateEffects()
        {
            if (head == null)
            {
                return;
            }

            var emitter = _viewModel != null ? _viewModel.Muzzle : null;
            Vector3 muzzle = emitter != null ? _viewModel.ToMain(emitter.position) : head.position + head.right * 0.25f - head.up * 0.25f + head.forward * 0.4f;

            var art = ArtLibrary.Active;
            var fx = ArtFx.Instance;
            if (_cutterBeam == null && IsCutting)
            {
                bool artBeam = art != null && art.FxBeamCutter != null;
                _cutterBeam = EffectFactory.CreateBeam("CutterBeam", transform, artBeam ? art.FxBeamCutter : cutterBeamMaterial, artBeam ? 0.09f : 0.05f);
                if (artBeam)
                {
                    _cutterBeam.textureMode = LineTextureMode.Tile;
                    _cutterBeam.numCapVertices = 4;
                }

                _cutSparks = EffectFactory.CreateSparks("CutterSparks", transform, sparkMaterial, new Color(1f, 0.8f, 0.35f));
            }

            if (_cutterBeam != null)
            {
                if (IsCutting && AimedPoint != null)
                {
                    Vector3 hit = AimedPoint.transform.position;
                    EffectFactory.SetBeam(_cutterBeam, muzzle, hit);
                    // plasma flicker (width only; no camera shake)
                    float w = 0.07f + 0.03f * Mathf.PerlinNoise(Time.time * 25f, 0.3f);
                    _cutterBeam.startWidth = w;
                    _cutterBeam.endWidth = w * 0.45f;
                    _sparkTimer -= Time.deltaTime;
                    if (_sparkTimer <= 0f)
                    {
                        if (fx != null)
                        {
                            Vector3 away = (head.position - hit).normalized;
                            fx.Sparks(hit, Vector3.Reflect(-away, UnityEngine.Random.onUnitSphere) + away, 5, ArtFx.Amber, 5f);
                            fx.Flash(hit, ArtFx.Orange, UnityEngine.Random.Range(0.35f, 0.55f), 0.06f);
                        }
                        else
                        {
                            EffectFactory.Burst(_cutSparks, hit, 6);
                        }

                        _sparkTimer = 0.04f;
                    }
                }
                else
                {
                    _cutterBeam.enabled = false;
                }
            }

            bool artMagnet = art != null && art.FxBeamMagnet != null;
            for (int i = 0; i < _magnetBeams.Count || i < _pulled.Count; i++)
            {
                if (i >= _magnetBeams.Count)
                {
                    var beam = EffectFactory.CreateBeam("MagnetBeam_" + i, transform, artMagnet ? art.FxBeamMagnet : magnetBeamMaterial, artMagnet ? 0.032f : 0.018f); // thin energy trails, not ropes
                    if (artMagnet)
                    {
                        beam.textureMode = LineTextureMode.Tile;
                        beam.endWidth = 0.012f;
                        beam.startColor = new Color(1f, 1f, 1f, 0.75f);
                        beam.endColor = new Color(1f, 1f, 1f, 0.25f);
                    }

                    _magnetBeams.Add(beam);
                }

                if (i < _pulled.Count && _pulled[i] != null && _pulled[i].gameObject.activeInHierarchy)
                {
                    Vector3 p = _pulled[i].transform.position;
                    EffectFactory.SetBeam(_magnetBeams[i], muzzle, p);
                    if (fx != null && UnityEngine.Random.value < 0.35f)
                    {
                        fx.Motes(p, muzzle, 1);
                    }
                }
                else
                {
                    _magnetBeams[i].enabled = false;
                }
            }
        }
    }
}
