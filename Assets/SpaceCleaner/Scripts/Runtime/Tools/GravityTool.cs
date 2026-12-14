using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13.3 gravity collector. Hold the trigger: a directional artificial-gravity field opens up in front of the player
    /// (never all around) and draws a steady, rate-limited stream of debris that spirals into the intake one piece after
    /// another. Pieces are reserved for the player while in the stream (drones and beacons leave them) and stay in the world
    /// until they enter the intake. With a full hold the field stops taking new pieces and lets the stream go: nothing vanishes.
    /// </summary>
    public sealed class GravityTool : ToolModule
    {
        private const int MaxHits = 512;
        private const float IntakeDistance = 1.6f;
        private const int RingCount = 3;

        private sealed class Flow
        {
            public DebrisPiece Piece;
            public int Id;
            public Vector3 Velocity;
            public float Angle;
        }

        private readonly Collider[] _hits = new Collider[MaxHits];
        private readonly List<Flow> _stream = new List<Flow>();
        private readonly List<(DebrisPiece piece, float score)> _candidates = new List<(DebrisPiece, float)>();
        private readonly LineRenderer[] _rings = new LineRenderer[RingCount];
        private float _held;
        private float _budget;
        private float _scanTimer;
        private bool _active;
        private bool _blocked;
        private float _messageTimer;
        private int _collectedBurst;
        private float _burstTimer;

        public override ToolKind Kind => ToolKind.GravityCollector;
        public override bool Working => _active && _stream.Count > 0;
        public override bool Trying => _active;
        public override SfxLoop Loop => _active ? SfxLoop.Gravity : SfxLoop.None;

        public bool IsActive => _active;
        public int StreamCount => _stream.Count;

        /// <summary>Pieces that entered the intake in the current burst (the HUD shows one compact counter, not a message per piece).</summary>
        public int CollectedInBurst => _collectedBurst;

        public float FieldAngle => Session != null ? Session.GravityAngleAfter(_held) : 0f;

        public override float HudGauge => _active ? Mathf.Clamp01(_held / Mathf.Max(0.01f, Session != null ? Session.Equip.Gravity.OpenSeconds : 1f)) : -1f;

        public override string HudStatus => _active ? UiText.GravityStatus(_stream.Count, _collectedBurst, _blocked) : null;

        public override void Tick(in PlayerInputFrame frame, float dt)
        {
            var s = Session;
            _active = frame.PrimaryHeld && s.GravityTier > 0;
            _burstTimer -= dt;
            if (_burstTimer <= 0f)
            {
                _collectedBurst = 0;
            }

            if (!_active)
            {
                _held = 0f;
                ReleaseStream();
                return;
            }

            _held += dt;
            _messageTimer -= dt;
            float range = s.GravityRange;
            float half = s.GravityAngleAfter(_held) * 0.5f;
            Vector3 origin = Head.position;
            Vector3 axis = Head.forward;

            // 1. new pieces enter the stream at the throughput rate, nearest to the axis first
            _budget = Mathf.Min(_budget + s.GravityPiecesPerSecond * dt, 3f);
            _scanTimer -= dt;
            if (_budget >= 1f && _stream.Count < s.GravityStreamSlots && _scanTimer <= 0f)
            {
                _scanTimer = 0.08f;
                FindCandidates(s, origin, axis, range, half);
                foreach (var (piece, _) in _candidates)
                {
                    if (_budget < 1f || _stream.Count >= s.GravityStreamSlots)
                    {
                        break;
                    }

                    long units = s.Ledger.GetUnits(piece.DebrisId);
                    if (!s.CanFitRouted(units + PendingUnits(s)))
                    {
                        _blocked = true;
                        break; // a full hold: the field stops taking pieces (they stay where they are)
                    }

                    if (!s.TryReserve(piece.DebrisId, ReservationOwner.Player))
                    {
                        continue;
                    }

                    _blocked = false;
                    _budget -= 1f;
                    _stream.Add(new Flow { Piece = piece, Id = piece.DebrisId, Velocity = Vector3.zero, Angle = Random.value * 6.28f });
                }
            }

            // 2. the stream spirals into the intake; pieces enter one after another
            var g = s.Equip.Gravity;
            Vector3 intake = Ctl.CollectPoint;
            Vector3 playerVel = Ctl.HeadVelocity;
            for (int i = _stream.Count - 1; i >= 0; i--)
            {
                var f = _stream[i];
                if (f.Piece == null || !f.Piece.gameObject.activeInHierarchy || f.Piece.DebrisId != f.Id || s.Ledger.GetLocation(f.Id) != DebrisLocation.World)
                {
                    s.Unreserve(f.Id, ReservationOwner.Player);
                    _stream.RemoveAt(i);
                    continue;
                }

                Vector3 p = f.Piece.transform.position;
                Vector3 to = intake - p;
                float dist = to.magnitude;
                Vector3 dir = dist > 1e-3f ? to / dist : axis;
                // the spiral fades out over the last metres so every piece actually enters the intake (no orbiting)
                Vector3 swirl = Vector3.Cross(axis, dir).normalized * Mathf.Clamp01((dist - 2.5f) / 6f) * g.Swirl * Mathf.Min(dist, 4f);
                Vector3 want = dir * Mathf.Min(g.MaxSpeed, 2.5f + dist * 1.6f) + swirl + playerVel;
                f.Velocity = Vector3.MoveTowards(f.Velocity, want, g.Acceleration * dt * (1f + 0.15f * _stream.Count));
                Vector3 rel = f.Velocity - playerVel;
                if (rel.magnitude > g.MaxSpeed + 6f)
                {
                    f.Velocity = playerVel + rel.normalized * (g.MaxSpeed + 6f);
                }

                p += f.Velocity * dt;
                f.Piece.SetPulled(p, dt * 1.6f);
                if ((p - intake).sqrMagnitude <= IntakeDistance * IntakeDistance)
                {
                    s.Unreserve(f.Id, ReservationOwner.Player);
                    var outcome = Root.TryToolCollect(f.Id);
                    _stream.RemoveAt(i);
                    if (outcome == CollectOutcome.Collected)
                    {
                        _collectedBurst++;
                        _burstTimer = 2.5f;
                        ArtFx.Instance?.Collected(p, Ctl.MuzzlePosition);
                    }
                    else if (outcome == CollectOutcome.InventoryFull)
                    {
                        _blocked = true;
                        ReleaseStream(); // the rest floats where it is
                        if (_messageTimer <= 0f)
                        {
                            Root.PostMessage(UiText.InventoryFull, true, 2.5f);
                            _messageTimer = 4f;
                        }

                        break;
                    }
                }
            }
        }

        private long PendingUnits(GameSession s)
        {
            long u = 0;
            foreach (var f in _stream)
            {
                u += s.Ledger.GetUnits(f.Id);
            }

            return u;
        }

        private void FindCandidates(GameSession s, Vector3 origin, Vector3 axis, float range, float halfAngle)
        {
            _candidates.Clear();
            int n = Physics.OverlapSphereNonAlloc(origin + axis * (range * 0.5f), range * 0.55f, _hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            float cos = Mathf.Cos(halfAngle * Mathf.Deg2Rad);
            for (int i = 0; i < n; i++)
            {
                var piece = _hits[i] != null ? _hits[i].GetComponent<DebrisPiece>() : null;
                if (piece == null || piece.IsBeingCollected || !piece.gameObject.activeInHierarchy || InStream(piece.DebrisId))
                {
                    continue;
                }

                Vector3 to = piece.transform.position - origin;
                float d = to.magnitude;
                if (d > range || d < 0.3f || Vector3.Dot(to / d, axis) < cos)
                {
                    continue; // only ahead, inside the opening field
                }

                if (!s.CanGravityLift(piece.DebrisId) || !Ctl.InSight(origin, piece))
                {
                    continue;
                }

                float off = Vector3.Cross(axis, to).magnitude; // distance from the axis
                _candidates.Add((piece, d + off * 2f));
            }

            _candidates.Sort((a, b) => a.score.CompareTo(b.score));
        }

        private bool InStream(int id)
        {
            foreach (var f in _stream)
            {
                if (f.Id == id)
                {
                    return true;
                }
            }

            return false;
        }

        public override void Release(MagnetReleaseReason reason)
        {
            _active = false;
            _held = 0f;
            ReleaseStream();
        }

        private void ReleaseStream()
        {
            var s = Session;
            foreach (var f in _stream)
            {
                s?.Unreserve(f.Id, ReservationOwner.Player);
            }

            _stream.Clear();
        }

        // ---------------------------------------------------------------- field view

        public override void UpdateEffects(Vector3 muzzle, float dt)
        {
            bool show = _active && Session != null;
            for (int r = 0; r < RingCount; r++)
            {
                if (_rings[r] == null)
                {
                    if (!show)
                    {
                        continue;
                    }

                    var art = ArtLibrary.Active;
                    var mat = art != null && art.FxBeamMagnet != null ? art.FxBeamMagnet : Ctl.MagnetBeamMaterial;
                    var beam = EffectFactory.CreateBeam("GravityRing_" + r, Ctl.transform, mat, 0.02f);
                    beam.positionCount = 33;
                    beam.loop = true;
                    beam.startColor = new Color(0.55f, 0.95f, 1f, 0.55f);
                    beam.endColor = new Color(0.55f, 0.95f, 1f, 0.55f);
                    _rings[r] = beam;
                }

                var ring = _rings[r];
                ring.enabled = show;
                if (!show)
                {
                    continue;
                }

                // three rings travel slowly towards the player along the opening cone: the visible "pull" of the field
                float range = Session.GravityRange;
                float phase = Mathf.Repeat(Time.time * 0.45f + r / (float)RingCount, 1f);
                float d = Mathf.Lerp(range * 0.9f, 2f, phase);
                float radius = Mathf.Tan(FieldAngle * 0.5f * Mathf.Deg2Rad) * d;
                Vector3 center = Head.position + Head.forward * d;
                Vector3 right = Head.right;
                Vector3 up = Head.up;
                float spin = Time.time * 1.7f + r;
                for (int k = 0; k < 33; k++)
                {
                    float a = spin + k / 32f * Mathf.PI * 2f;
                    ring.SetPosition(k, center + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius);
                }

                float fade = Mathf.Sin(phase * Mathf.PI);
                ring.startColor = ring.endColor = new Color(0.55f, 0.95f, 1f, 0.45f * fade);
                ring.widthMultiplier = 0.02f + 0.02f * fade;
            }

            if (show && ArtFx.Instance != null)
            {
                foreach (var f in _stream)
                {
                    if (f.Piece != null && Random.value < 0.25f)
                    {
                        ArtFx.Instance.Motes(f.Piece.transform.position, muzzle, 1);
                    }
                }
            }
        }
    }
}
