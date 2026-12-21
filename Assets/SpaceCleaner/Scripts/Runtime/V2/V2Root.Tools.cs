using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2 tools. Every purchased tool stays selectable (keys 1-4, mouse wheel). Harpoon and winch do not exist in V2.
    /// - Robo Hand: the universal slow path. Any piece of any size can be taken; a piece larger than the free suit volume is
    ///   broken off in suit-sized loads (ledger cut: value, fuel and volume are conserved). Time = grab + volume / hand rate +
    ///   category difficulty (pro rata), the same formula as the economy model.
    /// - Magnet: pulls up to max(1, pull) eligible pieces at once into the suit cargo.
    /// - Cutter: one click instantly splits a piece up to the max cut size; cooldown between cuts. No mini-game.
    /// - Gravity collector: pulls a whole group around the aim point into its own container, unloaded at the furnace.
    /// </summary>
    public sealed partial class V2Root
    {
        private sealed class Pull
        {
            public int Piece;
            public Vector3 From;
            public float T;
            public float Duration;
            public bool ToGravity;
        }

        private readonly List<Pull> _pulls = new List<Pull>();
        private readonly HashSet<int> _pulling = new HashSet<int>();
        private readonly List<int> _candidates = new List<int>();
        private float _cutterCooldown;
        private float _scanTimer;
        private float _messageGate;
        private System.Action<int> _collectCandidate;
        private Vector3 _candidateCenter;
        private float _candidateRadius, _candidateMaxLiters;
        private Vector3 _candidateDir;
        private float _candidateCos;

        public const int ToolCount = 5;

        public bool IsPulling(int piece) => _pulling.Contains(piece);
        public int PullCount => _pulls.Count;
        public float CutterCooldown => _cutterCooldown;

        public bool Owns(V2Tool tool)
        {
            switch (tool)
            {
                case V2Tool.Hands: return true;
                case V2Tool.Magnet: return Game.Stats[V2Stat.MagnetUnlocked] > 0;
                case V2Tool.Cutter: return Game.Stats[V2Stat.CutterUnlocked] > 0;
                case V2Tool.Gravity: return Game.Stats[V2Stat.GravityUnlocked] > 0;
                case V2Tool.Buoy: return Game.Stats[V2Stat.BuoyCount] > 0;
                default: return false;
            }
        }

        public void SelectTool(V2Tool tool)
        {
            if (!Owns(tool) || tool == SelectedTool)
            {
                return;
            }

            StopTools();
            SelectedTool = tool;
            Play(SfxKind.Click, 0.5f);
        }

        private void HandleToolKeys(PlayerInputFrame frame)
        {
            if (frame.ToolSlotPressed >= 1 && frame.ToolSlotPressed <= ToolCount)
            {
                SelectTool((V2Tool)(frame.ToolSlotPressed - 1));
            }

            if (frame.ToolScroll != 0)
            {
                int t = (int)SelectedTool;
                for (int i = 0; i < ToolCount; i++)
                {
                    t = (t + (frame.ToolScroll > 0 ? 1 : ToolCount - 1)) % ToolCount;
                    if (Owns((V2Tool)t))
                    {
                        SelectTool((V2Tool)t);
                        break;
                    }
                }
            }
        }

        private void ResetWork()
        {
            WorkPiece = -1;
            WorkProgress = 0f;
            WorkNeeded = 0f;
            _workTake = 0;
        }

        /// <summary>Lets go of everything a tool holds: pulled pieces stay where they are (ledger: reserved → in world).</summary>
        private void StopTools()
        {
            ResetWork();
            foreach (var p in _pulls)
            {
                ReleasePull(p);
            }

            _pulls.Clear();
            _pulling.Clear();
            SetToolLoop(SfxLoop.None);
        }

        private void ReleasePull(Pull p)
        {
            if (Game.Ledger.TryRelease(p.Piece, PlayerOwner) && fieldView != null)
            {
                var pos = Vector3.Lerp(p.From, ToolTarget(), Mathf.Clamp01(p.T / p.Duration));
                _loosePos[p.Piece] = pos;
                if (p.Piece < Field.Count)
                {
                    // originals stay in their cell (the far tier draws them there)
                    _loosePos.Remove(p.Piece);
                }

                fieldView.SetNearPosition(p.Piece, PositionOf(p.Piece));
                fieldView.OnPieceChanged(p.Piece);
            }
        }

        private SfxLoop _loop = SfxLoop.None;

        private void SetToolLoop(SfxLoop loop)
        {
            if (loop == _loop || sfx == null)
            {
                return;
            }

            if (_loop != SfxLoop.None)
            {
                sfx.SetLoop(_loop, false);
            }

            _loop = loop;
            if (_loop != SfxLoop.None)
            {
                sfx.SetLoop(_loop, true);
            }
        }

        private Vector3 ToolTarget() => player != null ? player.Head.position + player.Head.forward * 0.6f - player.Head.up * 0.25f : Vector3.zero;

        private void Hint(string text)
        {
            if (_messageGate <= 0f)
            {
                _messages.Post(text, false, 3f);
                _messageGate = 2.5f;
            }
        }

        private void TickTools(PlayerInputFrame frame, float dt)
        {
            _cutterCooldown = Mathf.Max(0f, _cutterCooldown - dt);
            _messageGate -= dt;
            TickPulls(dt);
            if (PlayerInAir)
            {
                // inside the ship tools are holstered (as before V2): nothing to grab there
                ResetWork();
                SetToolLoop(SfxLoop.None);
                return;
            }

            switch (SelectedTool)
            {
                case V2Tool.Hands:
                    TickHand(frame.PrimaryHeld, dt);
                    SetToolLoop(SfxLoop.None);
                    break;
                case V2Tool.Magnet:
                    TickMagnet(frame.PrimaryHeld, dt);
                    break;
                case V2Tool.Cutter:
                    if (frame.PrimaryPressed)
                    {
                        TryCutAimed();
                    }

                    SetToolLoop(SfxLoop.None);
                    break;
                case V2Tool.Gravity:
                    TickGravity(frame.PrimaryHeld, dt);
                    break;
                case V2Tool.Buoy:
                    if (frame.PrimaryPressed)
                    {
                        PlaceBuoyAhead();
                    }

                    SetToolLoop(SfxLoop.None);
                    break;
            }
        }

        // ------------------------------------------------------------------ buoys

        /// <summary>Metres in front of the player where a buoy is placed.</summary>
        public const float BuoyPlaceDistance = 6f;

        /// <summary>
        /// Places the next unplaced buoy in front of the player; when every buoy is out already, moves the one with the emptiest
        /// hold (the patch it worked is used up; its hold travels with it). Buoys stay inside the field box.
        /// </summary>
        public bool PlaceBuoyAhead()
        {
            if (Buoys == null || player == null || Buoys.Owned <= 0)
            {
                return false;
            }

            var pos = player.Head.position + player.Head.forward * BuoyPlaceDistance;
            V2Space.ToField(pos, out float fx, out float fy, out float fz);
            var cfg = Field.Config;
            fx = Mathf.Clamp(fx, 0f, cfg.LengthM);
            fy = Mathf.Clamp(fy, -cfg.WidthM * 0.5f, cfg.WidthM * 0.5f);
            fz = Mathf.Clamp(fz, -cfg.HeightM * 0.5f, cfg.HeightM * 0.5f);
            int prefer = -1;
            if (Buoys.Unplaced == 0)
            {
                int least = int.MaxValue;
                float far = -1f;
                foreach (var b in Buoys.Buoys)
                {
                    float d = (V2Space.ToWorld(b.X, b.Y, b.Z) - pos).sqrMagnitude;
                    if (b.HoldLiters < least || (b.HoldLiters == least && d > far))
                    {
                        least = b.HoldLiters;
                        far = d;
                        prefer = b.Index;
                    }
                }
            }

            var placed = Buoys.Place(fx, fy, fz, prefer);
            if (placed == null)
            {
                return false;
            }

            Play(SfxKind.Purchase, 0.5f);
            Hint(V2Text.BuoyPlaced(placed.Index));
            return true;
        }

        /// <summary>Takes a buoy's hold into the suit (and the towed container when it is close), as much as fits.</summary>
        public int EmptyBuoy(V2Buoy b)
        {
            if (b == null || Buoys == null)
            {
                return 0;
            }

            _buoyTake.Clear();
            int free = CargoFreeLiters + ContainerFreeLiters;
            Buoys.TakeFrom(b, PlayerOwner, free, _buoyTake);
            foreach (int p in _buoyTake)
            {
                AddToCargo(p);
            }

            if (_buoyTake.Count > 0)
            {
                Play(SfxKind.Pickup);
            }
            else
            {
                Hint(V2Text.CargoFull);
            }

            return _buoyTake.Count;
        }

        private readonly List<int> _buoyTake = new List<int>();

        // ------------------------------------------------------------------ hand

        public float HandReach(int piece) => (float)Game.Stats[V2Stat.HandReachM] + RadiusOf(piece);

        private void TickHand(bool held, float dt)
        {
            if (!held || AimPiece < 0 || AimDistance > HandReach(AimPiece))
            {
                ResetWork();
                return;
            }

            if (WorkPiece != AimPiece && !BeginWork(AimPiece))
            {
                return;
            }

            WorkProgress += dt;
            if (WorkProgress >= WorkNeeded)
            {
                CompleteWork();
            }
        }

        /// <summary>Time for the hand to take <paramref name="take"/> litres of a piece (economy model formula, difficulty pro rata).</summary>
        public float HandSeconds(int piece, int take)
        {
            var st = Game.Stats;
            int liters = Mathf.Max(1, Game.Ledger.VolumeLitersOf(piece));
            var cat = Game.Specs[Game.Ledger.RootOf(piece)].Category;
            double t = st[V2Stat.HandGrabSec] + take / st[V2Stat.HandRateLps] + V2Balance.HandDifficultySec(cat) * take / liters;
            return (float)t;
        }

        private bool BeginWork(int piece)
        {
            ResetWork();
            int liters = Game.Ledger.VolumeLitersOf(piece);
            int take = Mathf.Min(liters, FreeForOnePiece);
            if (take <= 0)
            {
                Hint(V2Text.CargoFull);
                return false;
            }

            if (take < liters && Game.Ledger.MaxParts(piece) < 2)
            {
                Hint(V2Text.CargoFull);
                return false;
            }

            WorkPiece = piece;
            _workTake = take;
            WorkNeeded = HandSeconds(piece, take);
            return true;
        }

        private void CompleteWork()
        {
            int piece = WorkPiece;
            int take = _workTake;
            ResetWork();
            var ledger = Game.Ledger;
            int liters = ledger.VolumeLitersOf(piece);
            if (take >= liters)
            {
                if (ledger.TryPickUp(piece, PlayerOwner))
                {
                    AddToCargo(piece);
                    Play(SfxKind.Pickup);
                }

                return;
            }

            // Slow path: break a suit-sized load off a big piece. The rest stays where it is.
            var pos = PositionOf(piece);
            if (ledger.TryCut(piece, new long[] { take, liters - take }, out int[] parts))
            {
                _loosePos[parts[1]] = pos;
                if (ledger.TryPickUp(parts[0], PlayerOwner))
                {
                    AddToCargo(parts[0]);
                }

                Play(SfxKind.CutDone, 0.6f);
            }
        }

        // ------------------------------------------------------------------ cutter

        private void TryCutAimed()
        {
            if (_cutterCooldown > 0f)
            {
                return;
            }

            int piece = AimPiece;
            if (piece < 0 || AimDistance > V2Balance.CutterRange + RadiusOf(piece))
            {
                return;
            }

            var ledger = Game.Ledger;
            int liters = ledger.VolumeLitersOf(piece);
            if (liters > Game.Stats[V2Stat.CutterMaxLiters])
            {
                Hint(V2Text.CutterTooBig((int)Game.Stats[V2Stat.CutterMaxLiters]));
                Play(SfxKind.Denied, 0.6f);
                return;
            }

            int maxParts = Mathf.Min(8, ledger.MaxParts(piece));
            int want = Mathf.CeilToInt(liters / Mathf.Max(1f, CarryCapacityLiters * 0.5f));
            int k = Mathf.Clamp(want, 2, maxParts);
            if (maxParts < 2)
            {
                Hint(V2Text.CutterTooSmall);
                return;
            }

            var weights = new long[k];
            for (int i = 0; i < k; i++)
            {
                weights[i] = 1;
            }

            var pos = PositionOf(piece);
            float r = RadiusOf(piece);
            if (ledger.TryCut(piece, weights, out int[] parts))
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    var dir = new Vector3(V2Space.Hash01(parts[i], 11) - 0.5f, V2Space.Hash01(parts[i], 12) - 0.5f, V2Space.Hash01(parts[i], 13) - 0.5f).normalized;
                    _loosePos[parts[i]] = pos + dir * (r * 0.8f + 0.25f);
                    fieldView?.OnPieceChanged(parts[i]);
                }

                _cutterCooldown = (float)Game.Stats[V2Stat.CutterCooldownSec];
                Play(SfxKind.CutDone);
            }
        }

        // ------------------------------------------------------------------ magnet and gravity

        private void TickMagnet(bool held, float dt)
        {
            SetToolLoop(held ? SfxLoop.Magnet : SfxLoop.None);
            if (!held)
            {
                ReleaseUnfinished(false);
                return;
            }

            int slots = Mathf.Max(1, (int)Game.Stats[V2Stat.MagnetPull]);
            _scanTimer -= dt;
            if (CountPulls(false) >= slots || _scanTimer > 0f)
            {
                return;
            }

            _scanTimer = 0.25f;
            float radius = (float)Game.Stats[V2Stat.MagnetRadiusM];
            float maxL = (float)Game.Stats[V2Stat.MagnetMaxLiters];
            var head = player.Head;
            FindCandidates(head.position, head.forward, radius, 0.82f, maxL);
            foreach (int piece in _candidates)
            {
                if (CountPulls(false) >= slots)
                {
                    break;
                }

                int liters = Game.Ledger.VolumeLitersOf(piece);
                if (PendingLiters(false) + liters > CargoFreeLiters + ContainerFreeLiters)
                {
                    Hint(V2Text.CargoFull);
                    break;
                }

                StartPull(piece, false, (float)(V2Balance.MagnetActSec + liters / V2Balance.MagnetLps));
            }
        }

        private void TickGravity(bool held, float dt)
        {
            SetToolLoop(held ? SfxLoop.Gravity : SfxLoop.None);
            if (!held)
            {
                ReleaseUnfinished(true);
                return;
            }

            _scanTimer -= dt;
            if (_scanTimer > 0f)
            {
                return;
            }

            _scanTimer = 0.5f;
            float radius = (float)Game.Stats[V2Stat.GravityRadiusM];
            float maxL = (float)Game.Stats[V2Stat.GravityMaxLiters];
            var head = player.Head;
            // the field is projected a little ahead of the suit so the whole sphere is in front of the player
            FindCandidates(head.position + head.forward * radius * 0.6f, Vector3.zero, radius, -2f, maxL);
            foreach (int piece in _candidates)
            {
                int liters = Game.Ledger.VolumeLitersOf(piece);
                if (GravityLiters + PendingLiters(true) + liters > GravityCapacityLiters)
                {
                    Hint(V2Text.GravityFull);
                    break;
                }

                StartPull(piece, true, (float)(V2Balance.GravityActSec + liters / V2Balance.GravityLps));
            }
        }

        private int CountPulls(bool gravity)
        {
            int n = 0;
            foreach (var p in _pulls)
            {
                if (p.ToGravity == gravity)
                {
                    n++;
                }
            }

            return n;
        }

        private int PendingLiters(bool gravity)
        {
            int n = 0;
            foreach (var p in _pulls)
            {
                if (p.ToGravity == gravity)
                {
                    n += Game.Ledger.VolumeLitersOf(p.Piece);
                }
            }

            return n;
        }

        /// <summary>Free pieces up to <paramref name="maxLiters"/> within a sphere (and cone when cosLimit &gt; -1), nearest first.</summary>
        private void FindCandidates(Vector3 center, Vector3 dir, float radius, float cosLimit, float maxLiters)
        {
            _candidates.Clear();
            _candidateCenter = center;
            _candidateDir = dir;
            _candidateRadius = radius;
            _candidateCos = cosLimit;
            _candidateMaxLiters = maxLiters;
            _collectCandidate ??= TryAddCandidate;
            V2Space.ToField(center, out float fx, out float fy, out float fz);
            Field.QuerySphere(fx, fy, fz, radius, _collectCandidate);
            foreach (int loose in _looseVisible)
            {
                if ((PositionOf(loose) - center).sqrMagnitude <= radius * radius)
                {
                    TryAddCandidate(loose);
                }
            }

            var c = center;
            _candidates.Sort((a, b) => (PositionOf(a) - c).sqrMagnitude.CompareTo((PositionOf(b) - c).sqrMagnitude));
        }

        private void TryAddCandidate(int piece)
        {
            var ledger = Game.Ledger;
            if (ledger.StateOf(piece) != V2PieceState.InWorld || ledger.VolumeLitersOf(piece) > _candidateMaxLiters || _pulling.Contains(piece))
            {
                return;
            }

            if (_candidateCos > -1f)
            {
                var to = PositionOf(piece) - _candidateCenter;
                float d = to.magnitude;
                if (d > 0.01f && Vector3.Dot(to / d, _candidateDir) < _candidateCos)
                {
                    return;
                }
            }

            _candidates.Add(piece);
        }

        private void StartPull(int piece, bool toGravity, float duration)
        {
            if (!Game.Ledger.TryReserve(piece, PlayerOwner))
            {
                return;
            }

            var p = new Pull { Piece = piece, From = PositionOf(piece), Duration = Mathf.Max(0.2f, duration), ToGravity = toGravity };
            _pulls.Add(p);
            _pulling.Add(piece);
            fieldView?.EnsureNear(piece);
        }

        private void ReleaseUnfinished(bool gravity)
        {
            for (int i = _pulls.Count - 1; i >= 0; i--)
            {
                if (_pulls[i].ToGravity == gravity)
                {
                    ReleasePull(_pulls[i]);
                    _pulling.Remove(_pulls[i].Piece);
                    _pulls.RemoveAt(i);
                }
            }
        }

        private void TickPulls(float dt)
        {
            var target = ToolTarget();
            for (int i = _pulls.Count - 1; i >= 0; i--)
            {
                var p = _pulls[i];
                p.T += dt;
                float k = Mathf.Clamp01(p.T / p.Duration);
                fieldView?.SetNearPosition(p.Piece, Vector3.Lerp(p.From, target, k * k));
                if (k < 1f)
                {
                    continue;
                }

                _pulls.RemoveAt(i);
                _pulling.Remove(p.Piece);
                var ledger = Game.Ledger;
                if (!ledger.TryPickUp(p.Piece, PlayerOwner))
                {
                    continue;
                }

                if (p.ToGravity)
                {
                    if (ledger.TryStoreInContainer(p.Piece, PlayerOwner, GravityContainerId))
                    {
                        _gravity.Add(p.Piece);
                        GravityLiters += ledger.VolumeLitersOf(p.Piece);
                        _manualPieces.Add(p.Piece);
                        _loosePos.Remove(p.Piece);
                    }
                }
                else
                {
                    AddToCargo(p.Piece);
                }

                Play(SfxKind.Pickup, 0.5f);
            }
        }
    }
}
