using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// The directional lock magnet (data version 7), moved into a module by M13 without behaviour changes except two:
    /// pieces claimed by equipment (drones, beacons, the vessel) are left alone, and while the towed container is feeding,
    /// collected pieces go into it (<see cref="GameSession.TryCollectRouted"/>). Still never 360°: only what the cone swept.
    /// </summary>
    public sealed class MagnetTool : ToolModule
    {
        private const int MaxHits = 256;

        private readonly Collider[] _overlap = new Collider[MaxHits];
        private readonly MagnetLockSet _locks = new MagnetLockSet();
        private readonly Dictionary<int, DebrisPiece> _lockedPieces = new Dictionary<int, DebrisPiece>();
        private readonly List<DebrisPiece> _pulled = new List<DebrisPiece>();
        private readonly List<LineRenderer> _beams = new List<LineRenderer>();
        private float _captureSoundTimer;
        private float _fullMessageTimer;

        public override ToolKind Kind => ToolKind.Magnet;
        public override bool Working => IsActive && _pulled.Count > 0;
        public override bool Trying => IsActive;
        public override SfxLoop Loop => IsActive && _pulled.Count > 0 ? SfxLoop.Magnet : SfxLoop.None;

        public bool IsActive { get; private set; }
        public MagnetLockSet Locks => _locks;
        public int PulledCount => _pulled.Count;
        public int BlockedByCargoCount { get; private set; }
        public int CapturedThisFrame { get; private set; }

        public override string HudStatus => IsActive ? UiText.MagnetStatus(_pulled.Count) : null;

        public override void Tick(in PlayerInputFrame frame, float dt)
        {
            _pulled.Clear();
            BlockedByCargoCount = 0;
            CapturedThisFrame = 0;
            IsActive = false;
            var s = Session;
            bool on = frame.PrimaryHeld && s.MagnetTier > 0;
            if (!on)
            {
                Release(MagnetReleaseReason.ButtonReleased);
                return;
            }

            Run(s, dt);
        }

        public override void Release(MagnetReleaseReason reason)
        {
            if (reason != MagnetReleaseReason.ButtonReleased || Session == null || Session.SelectedTool != ToolKind.Magnet)
            {
                IsActive = false;
                _pulled.Clear();
            }

            if (_locks.Count == 0)
            {
                return;
            }

            _locks.ReleaseAll(reason);
            _lockedPieces.Clear();
            DebrisHighlighter.MagnetLocked.Clear();
        }

        private void Run(GameSession session, float dt)
        {
            IsActive = true;
            var stats = session.MagnetLockStats;
            Vector3 origin = Head.position;
            Vector3 forward = Head.forward;
            Ctl.SweepFrom(out Vector3 fromOrigin, out Vector3 fromForward);
            Vector3 target = Ctl.CollectPoint;
            _captureSoundTimer -= dt;
            _fullMessageTimer -= dt;

            // 1. keep the locked pieces honest: still the same piece, still in the world, within the hold range
            for (int i = _locks.Count - 1; i >= 0; i--)
            {
                int id = _locks[i].Id;
                _lockedPieces.TryGetValue(id, out var piece);
                var reason = MagnetReleaseReason.None;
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
                        || session.MagnetTier <= 0 || session.IsReservedByOther(id, ReservationOwner.Player))
                    {
                        continue;
                    }

                    if (!Ctl.InSight(origin, piece))
                    {
                        continue; // never through a hull or a wall
                    }

                    long units = session.Ledger.GetUnits(id);
                    if (!_locks.TryCapture(id, units, stats.MaxLocked, session.CanFitRouted))
                    {
                        BlockedByCargoCount++; // the hold has no room for it next to what is already on its way
                        continue;
                    }

                    _lockedPieces[id] = piece;
                    CapturedThisFrame++;
                }
            }

            if (CapturedThisFrame > 0 && _captureSoundTimer <= 0f && Root != null)
            {
                Root.PlaySound(SfxKind.ScanPing, 0.35f); // a soft click per burst, never per piece
                _captureSoundTimer = 0.15f;
            }

            // 3. pull: every locked piece chases the collection point, faster than the player moves
            Float3 tgt = target.ToFloat3();
            Float3 tgtVel = Ctl.HeadVelocity.ToFloat3();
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
                    var outcome = Root.TryMagnetCollect(id); // the ledger decides: one piece, one collection
                    if (outcome == CollectOutcome.Collected)
                    {
                        _locks.MarkCollected(id);
                        _lockedPieces.Remove(id);
                        if (ArtFx.Instance != null)
                        {
                            ArtFx.Instance.Collected(p, Ctl.MuzzlePosition);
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
                Root.PostMessage(UiText.InventoryFull, true, 2.5f);
                _fullMessageTimer = 3f;
            }
        }

        public override void UpdateEffects(Vector3 muzzle, float dt)
        {
            var art = ArtLibrary.Active;
            var fx = ArtFx.Instance;
            bool artMagnet = art != null && art.FxBeamMagnet != null;
            for (int i = 0; i < _beams.Count || i < _pulled.Count; i++)
            {
                if (i >= _beams.Count)
                {
                    var beam = EffectFactory.CreateBeam("MagnetBeam_" + i, Ctl.transform, artMagnet ? art.FxBeamMagnet : Ctl.MagnetBeamMaterial, artMagnet ? 0.032f : 0.018f); // thin energy trails, not ropes
                    if (artMagnet)
                    {
                        beam.textureMode = LineTextureMode.Tile;
                        beam.endWidth = 0.012f;
                        beam.startColor = new Color(1f, 1f, 1f, 0.75f);
                        beam.endColor = new Color(1f, 1f, 1f, 0.25f);
                    }

                    _beams.Add(beam);
                }

                if (i < _pulled.Count && _pulled[i] != null && _pulled[i].gameObject.activeInHierarchy)
                {
                    Vector3 p = _pulled[i].transform.position;
                    EffectFactory.SetBeam(_beams[i], muzzle, p);
                    if (fx != null && Random.value < 0.35f)
                    {
                        fx.Motes(p, muzzle, 1);
                    }
                }
                else
                {
                    _beams[i].enabled = false;
                }
            }
        }
    }
}
