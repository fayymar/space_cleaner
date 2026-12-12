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
    /// Tool keys 1–3 are handled by <see cref="GameRoot"/>.
    /// </summary>
    public sealed class ToolController : MonoBehaviour
    {
        /// <summary>A pulled piece closer than this to the suit is collected.</summary>
        public const float CollectDistance = 1.3f;

        /// <summary>At most this many pieces are pulled at once (keeps the effect readable and cheap).</summary>
        public const int MaxPulledPieces = 12;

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

            if (usable && input.Frame.PrimaryHeld)
            {
                if (session.SelectedTool == ToolKind.Magnet)
                {
                    RunMagnet(session, Time.deltaTime);
                }
                else if (session.SelectedTool == ToolKind.Cutter)
                {
                    RunCutter(Time.deltaTime);
                }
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
            UpdateEffects();
        }

        // ---------------------------------------------------------------- magnet

        private void RunMagnet(GameSession session, float dt)
        {
            IsMagnetActive = true;
            float range = session.MagnetRange;
            float angle = session.MagnetConeHalfAngle;
            float speed = session.MagnetPullSpeed;
            Vector3 origin = head.position;
            Vector3 forward = head.forward;
            Vector3 target = origin - head.up * 0.35f;

            int count = Physics.OverlapSphereNonAlloc(origin, range, _overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count && _pulled.Count < MaxPulledPieces; i++)
            {
                var piece = _overlap[i] != null ? _overlap[i].GetComponent<DebrisPiece>() : null;
                if (piece == null || piece.IsBeingCollected || !piece.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 position = piece.transform.position;
                if (!MagnetMath.InCone(origin.ToFloat3(), forward.ToFloat3(), position.ToFloat3(), range, angle))
                {
                    continue;
                }

                if (!session.CanMagnetPull(piece.DebrisId))
                {
                    if (session.Ledger.IsValidId(piece.DebrisId) && session.Ledger.GetLocation(piece.DebrisId) == DebrisLocation.World)
                    {
                        BlockedByCargoCount++;
                    }

                    continue;
                }

                _pulled.Add(piece);
                piece.PullTowards(target, speed * dt);
                if (Vector3.Distance(piece.transform.position, target) <= CollectDistance)
                {
                    root.TryMagnetCollect(piece.DebrisId);
                }
            }

            if (_pulled.Count == 0 && BlockedByCargoCount > 0 && _fullMessageTimer <= 0f)
            {
                root.PostMessage(UiText.InventoryFull, true, 2.5f);
                _fullMessageTimer = 3f;
            }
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
            Vector3 muzzle = emitter != null ? emitter.position : head.position + head.right * 0.25f - head.up * 0.25f + head.forward * 0.4f;

            if (_cutterBeam == null && IsCutting)
            {
                _cutterBeam = EffectFactory.CreateBeam("CutterBeam", transform, cutterBeamMaterial, 0.05f);
                _cutSparks = EffectFactory.CreateSparks("CutterSparks", transform, sparkMaterial, new Color(1f, 0.8f, 0.35f));
            }

            if (_cutterBeam != null)
            {
                if (IsCutting && AimedPoint != null)
                {
                    Vector3 hit = AimedPoint.transform.position;
                    EffectFactory.SetBeam(_cutterBeam, muzzle, hit);
                    _sparkTimer -= Time.deltaTime;
                    if (_sparkTimer <= 0f)
                    {
                        EffectFactory.Burst(_cutSparks, hit, 6);
                        _sparkTimer = 0.04f;
                    }
                }
                else
                {
                    _cutterBeam.enabled = false;
                }
            }

            for (int i = 0; i < _magnetBeams.Count || i < _pulled.Count; i++)
            {
                if (i >= _magnetBeams.Count)
                {
                    _magnetBeams.Add(EffectFactory.CreateBeam("MagnetBeam_" + i, transform, magnetBeamMaterial, 0.025f));
                }

                if (i < _pulled.Count && _pulled[i] != null && _pulled[i].gameObject.activeInHierarchy)
                {
                    EffectFactory.SetBeam(_magnetBeams[i], muzzle, _pulled[i].transform.position);
                }
                else
                {
                    _magnetBeams[i].enabled = false;
                }
            }
        }
    }
}
