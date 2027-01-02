using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The V2.4 tools (every purchased tool stays selectable, keys 1–6 and the mouse wheel):
    /// - Hands: ONE CLICK (left mouse button, or E with any tool selected) = ONE small object, taken instantly into the backpack (the grab animation and sound play alongside,
    ///   never blocking the next click).
    /// - Gravity collector: hold; like the V1 magnet, everything it can lift in a sphere ahead flies into the backpack (then the towed container).
    /// - Impulse net: one press; captures a group around the point it hits, up to its load, into the backpack.
    /// - Graviton: the strong gravity collector (bigger sphere, own bigger container, large objects with power).
    /// - Phase net: the strong net (further, wider, large objects with power).
    /// - Quantum relay: one press sends the group in the beam straight into the recycler, then recharges by time.
    /// Every tool has its own recharge, so switching tools never resets or shares it. An object too big for the tool in hand gives a short hint about the equipment it needs; nothing is ever cut.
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
            /// <summary>Where it is drawn now, and how far it was from the centre of the shot (0..1 of the zone).</summary>
            public Vector3 At;
            public float Share;
        }

        private readonly List<Pull> _pulls = new List<Pull>();
        private readonly HashSet<int> _pulling = new HashSet<int>();
        private readonly List<int> _candidates = new List<int>();
        private readonly float[] _cooldowns = new float[V2ToolRules.ToolCount];
        private readonly List<int> _relayGroup = new List<int>();
        private float _scanTimer;
        private float _messageGate;
        private float _gravityCarry;
        private System.Action<int> _collectCandidate;
        private V2SizeClass _candidateMaxSize;

        /// <summary>Presentation: where the last net shot went and when (the net effect).</summary>
        public Vector3 LastNetPoint { get; private set; }
        public float LastNetAge { get; private set; } = 99f;

        /// <summary>Presentation: where the last relay shot went, when, and how many objects it sent.</summary>
        public Vector3 LastRelayPoint { get; private set; }
        public float LastRelayAge { get; private set; } = 99f;
        public int LastRelayCount { get; private set; }

        public const int ToolCount = V2ToolRules.ToolCount;

        public bool IsPulling(int piece) => _pulling.Contains(piece);
        public int PullCount => _pulls.Count;

        /// <summary>Remaining recharge of the tool in hand, seconds.</summary>
        public float ToolCooldown => CooldownLeft(SelectedTool);

        /// <summary>Seconds until the tool can be used again (the relay's recharge lives in Core and is saved with the run).</summary>
        public float CooldownLeft(V2Tool tool) => tool == V2Tool.Relay ? (float)(Relay?.SecondsLeft ?? 0) : _cooldowns[(int)tool];

        /// <summary>1 right after a use, 0 when ready.</summary>
        public float CooldownFraction(V2Tool tool)
        {
            double full = V2ToolRules.CooldownOf(tool, Game.Stats);
            return full > 0 ? Mathf.Clamp01((float)(CooldownLeft(tool) / full)) : 0f;
        }

        private void StartCooldown(V2Tool tool) => _cooldowns[(int)tool] = (float)V2ToolRules.CooldownOf(tool, Game.Stats);

        public bool Owns(V2Tool tool) => V2ToolRules.Owned(tool, Game.Stats);

        public V2ToolReach ReachOf(V2Tool tool) => V2ToolRules.ReachOf(tool, Game.Stats);

        /// <summary>The largest size class the tool can take whole right now.</summary>
        public V2SizeClass MaxSizeOf(V2Tool tool) => ReachOf(tool).MaxSize;

        /// <summary>The shared rule (V2ToolRules): a free object in the field that this tool can take.</summary>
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
                    SelectTool(t); // the key of a tool that is not bought yet does nothing: the HUD does not show it either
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
            SetToolLoop(SfxLoop.None);
        }

        private void ReleasePull(Pull p)
        {
            if (Game.Ledger.TryRelease(p.Piece, PlayerOwner) && fieldView != null)
            {
                fieldView.SetNearPose(p.Piece, PositionOf(p.Piece), 1f);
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
            for (int i = 0; i < _cooldowns.Length; i++)
            {
                _cooldowns[i] = Mathf.Max(0f, _cooldowns[i] - dt);
            }

            _messageGate -= dt;
            LastNetAge += dt;
            LastRelayAge += dt;
            TickPulls(dt);
            if (PlayerInAir)
            {
                // inside the ship the tools are holstered (as in V1): nothing to take there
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
                case V2Tool.Gravity:
                    TickCollector(frame.PrimaryHeld, dt);
                    break;
                case V2Tool.Graviton:
                    TickGraviton(frame.PrimaryHeld, dt);
                    break;
                case V2Tool.Net:
                case V2Tool.Phase:
                    if (frame.PrimaryPressed)
                    {
                        FireNet(SelectedTool);
                    }

                    SetToolLoop(SfxLoop.None);
                    break;
                case V2Tool.Relay:
                    if (frame.PrimaryPressed)
                    {
                        FireRelay();
                    }

                    SetToolLoop(SfxLoop.None);
                    break;
            }
        }

        // ------------------------------------------------------------------ hints about size and power

        /// <summary>Short hint for an object too big for the tool in hand: which tool or upgrade takes it.</summary>
        private void TooBig(int piece)
        {
            var size = Game.Ledger.SizeOf(piece);
            Play(SfxKind.Denied, 0.4f);
            if (!OwnedToolTakes(size))
            {
                Slowdown.Refused(); // switching tools would not help: power is what is missing
            }

            Hint(V2Text.TooBig(size, BestToolFor(size)));
            Tutorial.Trigger(V2Tutorial.Step.TooBig, 8f);
        }

        private bool OwnedToolTakes(V2SizeClass size)
        {
            for (int i = 0; i < ToolCount; i++)
            {
                if (Owns((V2Tool)i) && MaxSizeOf((V2Tool)i) >= size)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The owned tool that can take a size class, or the one to buy next (for the hint).</summary>
        public V2Tool BestToolFor(V2SizeClass size)
        {
            for (int i = 0; i < ToolCount; i++)
            {
                var t = (V2Tool)i;
                if (Owns(t) && MaxSizeOf(t) >= size)
                {
                    return t;
                }
            }

            return size >= V2SizeClass.Large ? V2Tool.Graviton : Owns(V2Tool.Gravity) ? V2Tool.Net : V2Tool.Gravity;
        }

        // ------------------------------------------------------------------ Robo Hand: one click, one object

        public float HandReach(int piece) => (float)Game.Stats[V2Stat.HandReachM] + RadiusOf(piece);

        /// <summary>One click: the aimed small object within reach is taken instantly (true), or a short hint says why not.</summary>
        public bool HandClick()
        {
            if (CooldownLeft(V2Tool.Hands) > 0f)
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

            if (PickupRoom - PendingPickups() <= 0)
            {
                Play(SfxKind.Denied, 0.4f); // the message came once, when the backpack filled up
                return false;
            }

            if (!Game.Ledger.TryPickUp(piece, PlayerOwner))
            {
                return false;
            }

            StartCooldown(V2Tool.Hands);
            var at = PositionOf(piece);
            if (Stow(piece))
            {
                ArtFx.Instance?.Collected(at, ToolTarget()); // V1 pickup motes, alongside the grab animation (never blocking)
                Game.AddDroneCharge(V2Tool.Hands, 1);
                OnPicked(1, 0.8f);
                Tutorial.Mark(V2Tutorial.Step.FirstPickup);
                return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ impulse net and phase net

        /// <summary>One shot: the net flies along the aim to the first object (or its range) and takes a group around that point.</summary>
        public int FireNet(V2Tool tool = V2Tool.Net)
        {
            bool phase = tool == V2Tool.Phase;
            if (CooldownLeft(tool) > 0f || player == null)
            {
                return 0;
            }

            var head = player.Head;
            float spread = (float)Game.Stats[phase ? V2Stat.PhaseSpreadM : V2Stat.NetSpreadM];
            Vector3 point = AimPoint((float)Game.Stats[phase ? V2Stat.PhaseRangeM : V2Stat.NetRangeM]);

            int room = PickupRoom - PendingPickups();
            if (room <= 0)
            {
                Play(SfxKind.Denied, 0.4f);
                return 0;
            }

            StartCooldown(tool);
            LastNetPoint = point;
            LastNetAge = 0f;
            FindCandidates(point, spread, MaxSizeOf(tool));
            int max = Mathf.Min((int)Game.Stats[phase ? V2Stat.PhaseMaxPieces : V2Stat.NetMaxPieces], room);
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

                StartPull(piece, tool, flight * 2f + 0.25f, Vector3.Distance(PositionOf(piece), point) / Mathf.Max(0.1f, spread));
                n++;
            }

            NetShots++;
            LastNetTool = tool;
            LastNetSpread = spread;
            LastNetHits = n;
            if (n > 0)
            {
                // the shot and the catch are two sounds; the phase net gathers its charge first
                Play(phase ? SfxKind.PhaseShot : SfxKind.NetFire, 0.9f);
                Recoil(phase ? 1f : 0.6f, phase ? PhaseChargeSeconds : 0f);
                if (!phase)
                {
                    PlayLater(SfxKind.NetCatch, 0.8f, 0.1f + flight);
                }
            }
            else
            {
                Recoil(0.3f);
                if (AimPiece >= 0 && Game.Ledger.SizeOf(AimPiece) > MaxSizeOf(tool))
                {
                    TooBig(AimPiece);
                }
                else
                {
                    Play(SfxKind.ToolMiss, 0.8f);
                }
            }

            return n;
        }

        /// <summary>The point a shot goes to: the aimed object within range, else the first solid surface, else the end of the range.</summary>
        private Vector3 AimPoint(float range)
        {
            var head = player.Head;
            if (AimPiece >= 0 && AimDistance <= range)
            {
                return PositionOf(AimPiece);
            }

            return Physics.Raycast(head.position, head.forward, out var hit, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point
                : head.position + head.forward * range;
        }

        // ------------------------------------------------------------------ quantum relay

        /// <summary>
        /// One shot: the free objects in the beam go straight into the recycler (Core: exactly once, never a drone's object).
        /// Without a valid object, out of reach or while recharging nothing happens and no charge is used. Returns objects sent.
        /// </summary>
        public int FireRelay()
        {
            if (Relay == null || player == null)
            {
                return 0;
            }

            var head = player.Head;
            var point = AimPoint((float)Game.Stats[V2Stat.RelayRangeM]);
            V2Space.ToField(head.position, out float px, out float py, out float pz);
            V2Space.ToField(point, out float ax, out float ay, out float az);
            var result = Relay.TryFire(px, py, pz, ax, ay, az, _relayGroup);
            if (result != V2RelayResult.Sent)
            {
                Play(result == V2RelayResult.NothingInBeam ? SfxKind.ToolMiss : SfxKind.Denied, result == V2RelayResult.NothingInBeam ? 0.8f : 0.4f);
                if (result == V2RelayResult.Recharging)
                {
                    Hint(V2Text.RelayRecharging(Relay.SecondsLeft));
                }
                else if (result == V2RelayResult.NothingInBeam)
                {
                    Hint(V2Text.RelayNothing);
                }

                return 0;
            }

            LastRelayPoint = point;
            LastRelayAge = 0f;
            LastRelayCount = _relayGroup.Count;
            // one effect for the whole group, however many objects it had (V2ToolFx)
            RelayShots++;
            _relayMarks.Clear();
            foreach (int sent in _relayGroup)
            {
                var at = PositionOf(sent);
                _relayMarks.Add(new Vector4(at.x, at.y, at.z, RadiusOf(sent)));
            }

            Play(SfxKind.RelayShot, 0.95f);
            Recoil(0.85f, RelayChargeSeconds);
            Tutorial.Mark(V2Tutorial.Step.RelayUsed);
            return _relayGroup.Count;
        }

        // ------------------------------------------------------------------ gravity collector and Graviton

        /// <summary>
        /// Gravity collector: while the button is held, every object it can lift in the sphere ahead is pulled at once (up to the
        /// tool's limit, nearest first) and goes into the backpack, then into the towed container.
        /// </summary>
        private void TickCollector(bool held, float dt)
        {
            HumPitch(SfxLoop.Gravity, 1.2f, 0.45f, (float)CountPulls(V2Tool.Gravity) / Mathf.Max(1, GravityMaxPulled), dt);
            SetToolLoop(held ? SfxLoop.Gravity : SfxLoop.None);
            if (!held)
            {
                ReleaseUnfinished(V2Tool.Gravity);
                return;
            }

            _scanTimer -= dt;
            int slots = GravityMaxPulled - CountPulls(V2Tool.Gravity);
            if (_scanTimer > 0f || slots <= 0)
            {
                return;
            }

            _scanTimer = 0.1f;
            float radius = (float)Game.Stats[V2Stat.GravityRadiusM];
            var head = player.Head;
            FindCandidates(head.position + head.forward * radius * 0.8f, radius, MaxSizeOf(V2Tool.Gravity));
            int room = PickupRoom - PendingPickups();
            foreach (int piece in _candidates)
            {
                if (slots <= 0)
                {
                    break;
                }

                if (room <= 0)
                {
                    break;
                }

                var at = PositionOf(piece);
                if (!LineOfSight(head.position, at))
                {
                    continue; // never through the hull, the recycler or a wall
                }

                StartPull(piece, V2Tool.Gravity, (float)V2ToolRules.GravityPullSeconds(Vector3.Distance(at, head.position), Game.Stats));
                slots--;
                room--;
            }

            if (_candidates.Count == 0 && AimPiece >= 0 && Game.Ledger.SizeOf(AimPiece) > MaxSizeOf(V2Tool.Gravity))
            {
                TooBig(AimPiece);
            }
        }

        private int GravitonFree => GravitonCapacity - _graviton.Count;

        private void TickGraviton(bool held, float dt)
        {
            const V2Tool tool = V2Tool.Graviton;
            HumPitch(SfxLoop.Graviton, 0.62f, 0.16f, CountPulls(tool) / 12f, dt);
            SetToolLoop(held ? SfxLoop.Graviton : SfxLoop.None);
            if (!held)
            {
                ReleaseUnfinished(tool);
                _gravityCarry = 0f;
                return;
            }

            _gravityCarry = Mathf.Min(_gravityCarry + (float)Game.Stats[V2Stat.GravitonRatePps] * dt, 8f);
            _scanTimer -= dt;
            if (_scanTimer > 0f || _gravityCarry < 1f)
            {
                return;
            }

            _scanTimer = 0.1f;
            float radius = (float)Game.Stats[V2Stat.GravitonRadiusM];
            var head = player.Head;
            // the field is projected ahead of the suit so the whole sphere is in front of the player
            FindCandidates(head.position + head.forward * radius * 0.8f, radius, MaxSizeOf(tool));
            foreach (int piece in _candidates)
            {
                if (_gravityCarry < 1f)
                {
                    break;
                }

                if (CountPulls(tool) >= GravitonFree)
                {
                    Hint(V2Text.GravityFull);
                    break;
                }

                if (!LineOfSight(head.position, PositionOf(piece)))
                {
                    continue; // V2.3: never through the hull, the furnace or a wall
                }

                StartPull(piece, tool, 0.35f + Vector3.Distance(PositionOf(piece), head.position) / 14f);
                _gravityCarry -= 1f;
            }

            if (_candidates.Count == 0 && AimPiece >= 0 && Game.Ledger.SizeOf(AimPiece) > MaxSizeOf(tool))
            {
                TooBig(AimPiece);
            }
        }

        // ------------------------------------------------------------------ pulls (nets and gravity collectors)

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

        /// <summary>Pulls still in flight that will land in the backpack (nets, gravity collector).</summary>
        private int PendingPickups()
        {
            int n = 0;
            foreach (var p in _pulls)
            {
                if (p.Tool != V2Tool.Graviton)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Free pieces up to <paramref name="maxSize"/> within a sphere, nearest first.</summary>
        private void FindCandidates(Vector3 center, float radius, V2SizeClass maxSize)
        {
            _candidates.Clear();
            _candidateMaxSize = maxSize;
            _collectCandidate ??= TryAddCandidate;
            V2Space.ToField(center, out float fx, out float fy, out float fz);
            Field.QuerySphere(fx, fy, fz, radius, _collectCandidate);
            var c = center;
            _candidates.Sort((a, b) => (PositionOf(a) - c).sqrMagnitude.CompareTo((PositionOf(b) - c).sqrMagnitude));
        }

        private void TryAddCandidate(int piece)
        {
            var ledger = Game.Ledger;
            if (ledger.StateOf(piece) != V2PieceState.InWorld || ledger.SizeOf(piece) > _candidateMaxSize || _pulling.Contains(piece))
            {
                return;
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

        private void StartPull(int piece, V2Tool tool, float duration, float share = 0f)
        {
            if (!Game.Ledger.TryReserve(piece, PlayerOwner))
            {
                return;
            }

            var p = new Pull { Piece = piece, From = PositionOf(piece), Duration = Mathf.Max(0.15f, duration), Tool = tool, Share = share };
            p.At = p.From;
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
                PosePull(p, k, target);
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

                if (p.Tool == V2Tool.Graviton)
                {
                    if (GravitonFree > 0 && ledger.TryStoreInContainer(p.Piece, PlayerOwner, GravitonContainerId))
                    {
                        _graviton.Add(p.Piece);
                        PickedThisFrame++;
                        Game.AddDroneCharge(p.Tool, 1);
                        OnPicked(1, 0.5f);
                    }
                    else
                    {
                        ledger.TryDrop(p.Piece, PlayerOwner);
                        fieldView?.SetNearPose(p.Piece, PositionOf(p.Piece), 1f);
                        fieldView?.OnPieceChanged(p.Piece);
                    }
                }
                else if (!Stow(p.Piece))
                {
                    fieldView?.SetNearPose(p.Piece, PositionOf(p.Piece), 1f);
                    fieldView?.OnPieceChanged(p.Piece);
                }
                else
                {
                    Game.AddDroneCharge(p.Tool, 1);
                    OnPicked(1, 0.5f);
                }
            }
        }
    }
}
