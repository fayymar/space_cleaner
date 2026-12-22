using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.2 tools. Five tools with their own mechanics (every purchased tool stays selectable, keys 1–5 and the mouse wheel):
    /// - Robo Hand: ONE CLICK = ONE small object, taken instantly into the backpack (the grab animation and sound play alongside,
    ///   never blocking the next click).
    /// - Electromagnet: hold; pulls several METAL objects from a cone ahead into the backpack.
    /// - Impulse net: one press; the net captures a group (any material) around the point it hits, up to its load.
    /// - Gravity collector: hold; continuous pull of a sphere ahead into its own container (small, medium, large with power).
    /// - Industrial grabber: one press on a large object; after a short latch it is taken WHOLE into the grabber hold.
    /// An object too big for the tool in hand gives a short hint about the equipment it needs; nothing is ever cut.
    /// </summary>
    public sealed partial class V2Root
    {
        private sealed class Pull
        {
            public int Piece;
            public Vector3 From;
            public float T;
            public float Duration;
            public V2Tool Tool;
        }

        private readonly List<Pull> _pulls = new List<Pull>();
        private readonly HashSet<int> _pulling = new HashSet<int>();
        private readonly List<int> _candidates = new List<int>();
        private float _toolCooldown;
        private float _scanTimer;
        private float _messageGate;
        private float _gravityCarry;
        private System.Action<int> _collectCandidate;
        private Vector3 _candidateCenter;
        private float _candidateRadius;
        private V2SizeClass _candidateMaxSize;
        private bool _candidateMetal;
        private Vector3 _candidateDir;
        private float _candidateCos;

        /// <summary>The grabber's latch in progress (presentation: beam and hum).</summary>
        public int GrabTarget { get; private set; } = -1;
        public float GrabProgress { get; private set; }
        public float GrabNeeded { get; private set; }

        /// <summary>Presentation: where the last net shot went and when (the net effect).</summary>
        public Vector3 LastNetPoint { get; private set; }
        public float LastNetAge { get; private set; } = 99f;

        public const int ToolCount = 5;

        public bool IsPulling(int piece) => _pulling.Contains(piece);
        public int PullCount => _pulls.Count;

        /// <summary>Remaining cooldown of the tool in hand (net reload), seconds.</summary>
        public float ToolCooldown => _toolCooldown;

        public bool Owns(V2Tool tool)
        {
            switch (tool)
            {
                case V2Tool.Hands: return true;
                case V2Tool.Magnet: return Game.Stats[V2Stat.MagnetUnlocked] > 0;
                case V2Tool.Net: return Game.Stats[V2Stat.NetUnlocked] > 0;
                case V2Tool.Gravity: return Game.Stats[V2Stat.GravityUnlocked] > 0;
                case V2Tool.Grabber: return Game.Stats[V2Stat.GrabberUnlocked] > 0;
                default: return false;
            }
        }

        /// <summary>The largest size class the tool can take whole right now.</summary>
        public V2SizeClass MaxSizeOf(V2Tool tool)
        {
            var s = Game.Stats;
            switch (tool)
            {
                case V2Tool.Magnet: return s.Size(V2Stat.MagnetMaxSize);
                case V2Tool.Net: return s.Size(V2Stat.NetMaxSize);
                case V2Tool.Gravity: return s.Size(V2Stat.GravityMaxSize);
                case V2Tool.Grabber: return s.Size(V2Stat.GrabberMaxSize);
                default: return s.Size(V2Stat.HandMaxSize);
            }
        }

        /// <summary>V2.3: what the tool takes right now (size limits, metal only for the magnet, large-only for the grabber).</summary>
        public V2ToolReach ReachOf(V2Tool tool) => new V2ToolReach(
            tool == V2Tool.Grabber ? V2SizeClass.Large : V2SizeClass.Small, MaxSizeOf(tool), tool == V2Tool.Magnet);

        /// <summary>V2.3: the shared rule (V2ToolRules) — a free object in the field that this tool can take.</summary>
        public bool CanTake(V2Tool tool, int piece) => piece >= 0 && V2ToolRules.CanTake(ReachOf(tool), Game.Ledger, piece);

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
                var t = (V2Tool)(frame.ToolSlotPressed - 1);
                if (Owns(t))
                {
                    SelectTool(t);
                }
                else
                {
                    Hint(V2Text.ToolNotOwned(t));
                }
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

        /// <summary>Lets go of everything a tool is pulling: pulled pieces stay where they are (ledger: reserved → in world).</summary>
        private void StopTools()
        {
            foreach (var p in _pulls)
            {
                ReleasePull(p);
            }

            _pulls.Clear();
            _pulling.Clear();
            CancelGrab();
            SetToolLoop(SfxLoop.None);
        }

        private void ReleasePull(Pull p)
        {
            if (Game.Ledger.TryRelease(p.Piece, PlayerOwner) && fieldView != null)
            {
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
            _toolCooldown = Mathf.Max(0f, _toolCooldown - dt);
            _messageGate -= dt;
            LastNetAge += dt;
            TickPulls(dt);
            if (PlayerInAir)
            {
                // inside the ship the tools are holstered (as in V1): nothing to take there
                CancelGrab();
                SetToolLoop(SfxLoop.None);
                return;
            }

            switch (SelectedTool)
            {
                case V2Tool.Hands:
                    if (frame.PrimaryPressed)
                    {
                        HandClick();
                    }

                    SetToolLoop(SfxLoop.None);
                    break;
                case V2Tool.Magnet:
                    TickMagnet(frame.PrimaryHeld, dt);
                    break;
                case V2Tool.Net:
                    if (frame.PrimaryPressed)
                    {
                        FireNet();
                    }

                    SetToolLoop(SfxLoop.None);
                    break;
                case V2Tool.Gravity:
                    TickGravity(frame.PrimaryHeld, dt);
                    break;
                case V2Tool.Grabber:
                    TickGrabber(frame.PrimaryPressed, dt);
                    break;
            }
        }

        // ------------------------------------------------------------------ hints about size and power

        /// <summary>Short hint for an object too big for the tool in hand: which tool or upgrade takes it.</summary>
        private void TooBig(int piece)
        {
            var size = Game.Ledger.SizeOf(piece);
            Play(SfxKind.Denied, 0.4f);
            Hint(V2Text.TooBig(size, BestToolFor(size)));
            Tutorial.Trigger(V2Tutorial.Step.TooBig, 8f);
        }

        /// <summary>The owned tool that can take a size class, or the one to buy next (for the hint).</summary>
        public V2Tool BestToolFor(V2SizeClass size)
        {
            foreach (var t in new[] { V2Tool.Hands, V2Tool.Magnet, V2Tool.Net, V2Tool.Gravity, V2Tool.Grabber })
            {
                if (Owns(t) && MaxSizeOf(t) >= size && (t != V2Tool.Grabber || size >= V2SizeClass.Large))
                {
                    return t;
                }
            }

            return size >= V2SizeClass.Large ? (size == V2SizeClass.Huge ? V2Tool.Grabber : V2Tool.Gravity) : V2Tool.Net;
        }

        // ------------------------------------------------------------------ Robo Hand: one click, one object

        public float HandReach(int piece) => (float)Game.Stats[V2Stat.HandReachM] + RadiusOf(piece);

        /// <summary>One click: the aimed small object within reach is taken instantly (true), or a short hint says why not.</summary>
        public bool HandClick()
        {
            if (_toolCooldown > 0f)
            {
                return false;
            }

            int piece = AimPiece;
            if (piece < 0 || AimDistance > HandReach(piece))
            {
                return false;
            }

            if (Game.Ledger.SizeOf(piece) > MaxSizeOf(V2Tool.Hands))
            {
                TooBig(piece);
                return false;
            }

            if (PickupRoom <= 0)
            {
                Play(SfxKind.Denied, 0.4f);
                Hint(V2Text.BackpackFull);
                return false;
            }

            if (!Game.Ledger.TryPickUp(piece, PlayerOwner))
            {
                return false;
            }

            _toolCooldown = (float)Game.Stats[V2Stat.HandCooldownSec];
            var at = PositionOf(piece);
            if (Stow(piece))
            {
                ArtFx.Instance?.Collected(at, ToolTarget()); // V1 pickup motes, alongside the grab animation (never blocking)
                Play(SfxKind.Pickup, 0.8f);
                Tutorial.Mark(V2Tutorial.Step.FirstPickup);
                return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ electromagnet

        private void TickMagnet(bool held, float dt)
        {
            SetToolLoop(held ? SfxLoop.Magnet : SfxLoop.None);
            if (!held)
            {
                ReleaseUnfinished(V2Tool.Magnet);
                return;
            }

            int slots = Mathf.Max(1, (int)Game.Stats[V2Stat.MagnetPullCount]);
            _scanTimer -= dt;
            if (CountPulls(V2Tool.Magnet) >= slots || _scanTimer > 0f)
            {
                return;
            }

            _scanTimer = 0.15f;
            float range = (float)Game.Stats[V2Stat.MagnetRangeM];
            var head = player.Head;
            FindCandidates(head.position, head.forward, range, 0.906f, MaxSizeOf(V2Tool.Magnet), true); // cone of 25 degrees
            if (_candidates.Count == 0 && AimPiece >= 0 && AimDistance <= range && Game.Ledger.IsMetal(AimPiece)
                && Game.Ledger.SizeOf(AimPiece) > MaxSizeOf(V2Tool.Magnet))
            {
                TooBig(AimPiece);
            }

            float speed = (float)Game.Stats[V2Stat.MagnetPullSpeedMps];
            foreach (int piece in _candidates)
            {
                if (CountPulls(V2Tool.Magnet) >= slots)
                {
                    break;
                }

                if (PendingPickups() >= PickupRoom)
                {
                    Hint(V2Text.BackpackFull);
                    break;
                }

                if (!LineOfSight(head.position, PositionOf(piece)))
                {
                    continue; // V2.3: never through the hull, the furnace or a wall (like the net)
                }

                float dist = Vector3.Distance(PositionOf(piece), head.position);
                StartPull(piece, V2Tool.Magnet, 0.15f + dist / Mathf.Max(0.5f, speed));
            }
        }

        // ------------------------------------------------------------------ impulse net

        /// <summary>One shot: the net flies along the aim to the first object (or its range) and takes a group around that point.</summary>
        public int FireNet()
        {
            if (_toolCooldown > 0f || player == null)
            {
                return 0;
            }

            float range = (float)Game.Stats[V2Stat.NetRangeM];
            var head = player.Head;
            Vector3 point = head.position + head.forward * range;
            if (AimPiece >= 0 && AimDistance <= range)
            {
                point = PositionOf(AimPiece);
            }
            else if (Physics.Raycast(head.position, head.forward, out var hit, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
            }

            int room = PickupRoom - PendingPickups();
            if (room <= 0)
            {
                Play(SfxKind.Denied, 0.4f);
                Hint(V2Text.BackpackFull);
                return 0;
            }

            _toolCooldown = (float)Game.Stats[V2Stat.NetCooldownSec];
            LastNetPoint = point;
            LastNetAge = 0f;
            Play(SfxKind.Click, 0.9f);
            ArtFx.Instance?.Ring(point, ArtFx.Cyan, (float)Game.Stats[V2Stat.NetSpreadM] * 0.8f);
            ArtFx.Instance?.Sparks(point, (head.position - point).normalized, 10, ArtFx.Cyan, 4f);
            FindCandidates(point, Vector3.zero, (float)Game.Stats[V2Stat.NetSpreadM], -2f, MaxSizeOf(V2Tool.Net), false);
            int max = Mathf.Min((int)Game.Stats[V2Stat.NetMaxPieces], room);
            int n = 0;
            float flight = Vector3.Distance(head.position, point) / 30f;
            foreach (int piece in _candidates)
            {
                if (n >= max)
                {
                    break;
                }

                if (!LineOfSight(head.position, PositionOf(piece)))
                {
                    continue;
                }

                StartPull(piece, V2Tool.Net, flight * 2f + 0.25f);
                n++;
            }

            if (n == 0 && AimPiece >= 0 && Game.Ledger.SizeOf(AimPiece) > MaxSizeOf(V2Tool.Net))
            {
                TooBig(AimPiece);
            }

            return n;
        }

        // ------------------------------------------------------------------ gravity collector

        private void TickGravity(bool held, float dt)
        {
            SetToolLoop(held ? SfxLoop.Gravity : SfxLoop.None);
            if (!held)
            {
                ReleaseUnfinished(V2Tool.Gravity);
                _gravityCarry = 0f;
                return;
            }

            _gravityCarry = Mathf.Min(_gravityCarry + (float)Game.Stats[V2Stat.GravityRatePps] * dt, 8f);
            _scanTimer -= dt;
            if (_scanTimer > 0f || _gravityCarry < 1f)
            {
                return;
            }

            _scanTimer = 0.1f;
            float radius = (float)Game.Stats[V2Stat.GravityRadiusM];
            var head = player.Head;
            // the field is projected ahead of the suit so the whole sphere is in front of the player
            FindCandidates(head.position + head.forward * radius * 0.8f, Vector3.zero, radius, -2f, MaxSizeOf(V2Tool.Gravity), false);
            foreach (int piece in _candidates)
            {
                if (_gravityCarry < 1f)
                {
                    break;
                }

                if (_gravity.Count + CountPulls(V2Tool.Gravity) >= GravityCapacity)
                {
                    Hint(V2Text.GravityFull);
                    break;
                }

                if (!LineOfSight(head.position, PositionOf(piece)))
                {
                    continue; // V2.3: never through the hull, the furnace or a wall
                }

                StartPull(piece, V2Tool.Gravity, 0.35f + Vector3.Distance(PositionOf(piece), head.position) / 14f);
                _gravityCarry -= 1f;
            }

            if (_candidates.Count == 0 && AimPiece >= 0 && Game.Ledger.SizeOf(AimPiece) > MaxSizeOf(V2Tool.Gravity))
            {
                TooBig(AimPiece);
            }
        }

        // ------------------------------------------------------------------ industrial grabber

        private void TickGrabber(bool pressed, float dt)
        {
            if (GrabTarget >= 0)
            {
                // the latch holds while the target stays reserved by the player
                if (Game.Ledger.StateOf(GrabTarget) != V2PieceState.Reserved || Game.Ledger.OwnerOf(GrabTarget) != PlayerOwner)
                {
                    CancelGrab();
                    return;
                }

                GrabProgress += dt;
                fieldView?.SetNearPosition(GrabTarget, Vector3.Lerp(PositionOf(GrabTarget), ToolTarget() + player.Head.forward * 4f, Mathf.SmoothStep(0f, 1f, GrabProgress / GrabNeeded)));
                if (GrabProgress >= GrabNeeded)
                {
                    int piece = GrabTarget;
                    GrabTarget = -1;
                    SetToolLoop(SfxLoop.None);
                    if (Game.Ledger.TryPickUp(piece, PlayerOwner) && Game.Ledger.TryStoreInContainer(piece, PlayerOwner, GrabberContainerId))
                    {
                        _grabber.Add(piece);
                        PickedThisFrame++;
                        Play(SfxKind.Pickup, 1f);
                        ArtFx.Instance?.Flash(ToolTarget() + player.Head.forward * 3f, ArtFx.Amber, 1.6f, 0.25f);
                    }
                    else
                    {
                        Game.Ledger.TryDrop(piece, PlayerOwner);
                    }
                }

                return;
            }

            if (!pressed)
            {
                return;
            }

            int aim = AimPiece;
            if (aim < 0 || AimDistance > Game.Stats[V2Stat.GrabberRangeM] + RadiusOf(aim))
            {
                return;
            }

            var size = Game.Ledger.SizeOf(aim);
            if (size < V2SizeClass.Large)
            {
                Hint(V2Text.GrabberForLarge);
                return;
            }

            if (size > MaxSizeOf(V2Tool.Grabber))
            {
                TooBig(aim);
                return;
            }

            if (_grabber.Count >= GrabberCapacity)
            {
                Play(SfxKind.Denied, 0.4f);
                Hint(V2Text.GrabberFull);
                return;
            }

            if (!Game.Ledger.TryReserve(aim, PlayerOwner))
            {
                return;
            }

            GrabTarget = aim;
            GrabProgress = 0f;
            GrabNeeded = Mathf.Max(0.3f, (float)Game.Stats[V2Stat.GrabberCycleSec]);
            fieldView?.EnsureNear(aim);
            SetToolLoop(SfxLoop.Gravity);
            Play(SfxKind.Click, 0.8f);
        }

        private void CancelGrab()
        {
            if (GrabTarget >= 0)
            {
                if (Game.Ledger.TryRelease(GrabTarget, PlayerOwner) && fieldView != null)
                {
                    fieldView.SetNearPosition(GrabTarget, PositionOf(GrabTarget));
                    fieldView.OnPieceChanged(GrabTarget);
                }

                GrabTarget = -1;
            }
        }

        // ------------------------------------------------------------------ pulls (magnet, net, gravity)

        private int CountPulls(V2Tool tool)
        {
            int n = 0;
            foreach (var p in _pulls)
            {
                if (p.Tool == tool)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Pulls still in flight that will land in the backpack (magnet and net).</summary>
        private int PendingPickups()
        {
            int n = 0;
            foreach (var p in _pulls)
            {
                if (p.Tool != V2Tool.Gravity)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Free pieces up to <paramref name="maxSize"/> within a sphere (and cone when cosLimit &gt; -1), nearest first.</summary>
        private void FindCandidates(Vector3 center, Vector3 dir, float radius, float cosLimit, V2SizeClass maxSize, bool metalOnly)
        {
            _candidates.Clear();
            _candidateCenter = center;
            _candidateDir = dir;
            _candidateRadius = radius;
            _candidateCos = cosLimit;
            _candidateMaxSize = maxSize;
            _candidateMetal = metalOnly;
            _collectCandidate ??= TryAddCandidate;
            V2Space.ToField(center, out float fx, out float fy, out float fz);
            Field.QuerySphere(fx, fy, fz, radius, _collectCandidate);
            var c = center;
            _candidates.Sort((a, b) => (PositionOf(a) - c).sqrMagnitude.CompareTo((PositionOf(b) - c).sqrMagnitude));
        }

        private void TryAddCandidate(int piece)
        {
            var ledger = Game.Ledger;
            if (ledger.StateOf(piece) != V2PieceState.InWorld || ledger.SizeOf(piece) > _candidateMaxSize || _pulling.Contains(piece)
                || (_candidateMetal && !ledger.IsMetal(piece)))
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

        private readonly RaycastHit[] _sightHits = new RaycastHit[8];

        /// <summary>Nothing solid (the hull, the furnace, a wall) between two points: tools never take through walls.</summary>
        public bool LineOfSight(Vector3 from, Vector3 to)
        {
            var d = to - from;
            float len = d.magnitude;
            if (len < 0.05f)
            {
                return true;
            }

            int n = Physics.RaycastNonAlloc(new Ray(from, d / len), _sightHits, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = _sightHits[i].collider;
                if (col != null && (player == null || col.attachedRigidbody == null || col.attachedRigidbody.transform != player.transform))
                {
                    return false;
                }
            }

            return true;
        }

        private void StartPull(int piece, V2Tool tool, float duration)
        {
            if (!Game.Ledger.TryReserve(piece, PlayerOwner))
            {
                return;
            }

            var p = new Pull { Piece = piece, From = PositionOf(piece), Duration = Mathf.Max(0.15f, duration), Tool = tool };
            _pulls.Add(p);
            _pulling.Add(piece);
            fieldView?.EnsureNear(piece);
        }

        private void ReleaseUnfinished(V2Tool tool)
        {
            for (int i = _pulls.Count - 1; i >= 0; i--)
            {
                if (_pulls[i].Tool == tool)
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

                if (p.Tool == V2Tool.Gravity)
                {
                    if (_gravity.Count < GravityCapacity && ledger.TryStoreInContainer(p.Piece, PlayerOwner, GravityContainerId))
                    {
                        _gravity.Add(p.Piece);
                        PickedThisFrame++;
                    }
                    else
                    {
                        ledger.TryDrop(p.Piece, PlayerOwner);
                        fieldView?.OnPieceChanged(p.Piece);
                    }
                }
                else if (!Stow(p.Piece))
                {
                    fieldView?.OnPieceChanged(p.Piece);
                }

                if (_pulls.Count % 3 == 0)
                {
                    ArtFx.Instance?.Collected(target + player.Head.forward * 0.6f, target); // a small burst, not one per piece in a stream
                }

                Play(SfxKind.Pickup, 0.5f);
            }
        }
    }
}
