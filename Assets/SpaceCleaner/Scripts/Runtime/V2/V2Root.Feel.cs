using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// How the V2 tools feel: sounds that follow a shot, recoil of the model in the hands, the "+N" of a pickup series, one clear
    /// "backpack full" signal and the advice line of the PDA. Nothing here changes what a tool takes, when, or what it pays.
    /// </summary>
    public sealed partial class V2Root
    {
        /// <summary>The relay shoots this long after the press (charge, a moment of silence); the objects are already on their way.</summary>
        public const float RelayChargeSeconds = 0.22f;
        /// <summary>The phase net charges this long before its low blow.</summary>
        public const float PhaseChargeSeconds = 0.14f;

        private struct Later
        {
            public float Left;
            public SfxKind Sound;
            public float Volume;
            /// <summary>&gt; 0: a recoil of this strength instead of a sound.</summary>
            public float Kick;
        }

        private readonly List<Later> _later = new List<Later>();

        public V2PickupFeel Feel { get; } = new V2PickupFeel();
        public V2SlowdownMeter Slowdown { get; } = new V2SlowdownMeter();

        /// <summary>Counts shots (the view model answers each with one recoil) and how strong the last one was, 0..1.</summary>
        public int ShotCount { get; private set; }
        public float ShotStrength { get; private set; }

        /// <summary>The tool's emitter as the player sees it; the effects set it (null without the view model).</summary>
        public System.Func<Vector3> Emitter { get; set; }

        private bool _stowed;
        private float _loopPitch = 1f;

        private void PlayLater(SfxKind kind, float volume, float seconds) => _later.Add(new Later { Left = seconds, Sound = kind, Volume = volume });

        private void Recoil(float strength, float seconds = 0f)
        {
            if (seconds > 0f)
            {
                _later.Add(new Later { Left = seconds, Kick = strength });
                return;
            }

            ShotStrength = strength;
            ShotCount++;
        }

        /// <summary>Objects reached the player: one sound and one number however many arrive together.</summary>
        private void OnPicked(int count, float volume)
        {
            if (Feel.Pickup(count, out double pitch) && sfx != null)
            {
                sfx.PlayExact(SfxKind.Pickup, volume, (float)pitch);
            }
        }

        /// <summary>The hum of the tool in hand: base tone, rising with the load; smooth, so it never steps.</summary>
        private void HumPitch(SfxLoop loop, float basePitch, float rise, float load, float dt)
        {
            float target = basePitch + rise * Mathf.Clamp01(load);
            _loopPitch = _loop != loop ? basePitch : Mathf.MoveTowards(_loopPitch, target, dt * 1.2f);
            if (sfx != null)
            {
                sfx.SetLoopPitch(loop, _loopPitch);
            }
        }

        private void TickFeel(float dt)
        {
            for (int i = _later.Count - 1; i >= 0; i--)
            {
                var l = _later[i];
                l.Left -= dt;
                if (l.Left > 0f)
                {
                    _later[i] = l;
                    continue;
                }

                _later.RemoveAt(i);
                if (l.Kick > 0f)
                {
                    Recoil(l.Kick);
                }
                else
                {
                    Play(l.Sound, l.Volume);
                }
            }

            Feel.Tick(dt);
            if (PickupRoom > 0)
            {
                Feel.BecameFull(PickupRoom); // armed again
            }
            else if (_stowed && Feel.BecameFull(0))
            {
                Play(SfxKind.BackpackFull, 0.8f);
                _messages.Post(V2Text.BackpackFull, false, 3.5f); // once; the HUD keeps its own line while the backpack is full
                _messageGate = 2.5f;
            }

            _stowed = false;
            Slowdown.Tick(dt, new V2SlowdownSample
            {
                InAir = PlayerInAir,
                Carried = CarriedTotal,
                Room = SelectedTool == V2Tool.Graviton ? GravitonFree : PickupRoom,
                OxygenFraction = Oxygen.Fraction,
                Manual = Game.ManualOriginalsBurned,
                Automated = Game.AutomatedOriginalsBurned,
                DronesWaiting = Fleet.CollectorCount > 0 && !Game.DronesCharged,
            });
        }

        private V2SlowdownAdvice _advice;
        private float _adviceUntil = -1f;

        /// <summary>What slowed the cleaning most in the last five minutes (measured again every few seconds while the PDA is open).</summary>
        public V2SlowdownAdvice Advice
        {
            get
            {
                if (Time.unscaledTime > _adviceUntil)
                {
                    _adviceUntil = Time.unscaledTime + 5f;
                    _advice = Slowdown.Evaluate(Game.Catalog, Game.Shop);
                }

                return _advice;
            }
        }

        /// <summary>QA only: empties what the player carries back into the field, so that the next shot has room.</summary>
        public void QaEmptyHolds()
        {
            if (V2QaMode.Enabled)
            {
                DropAll();
                fieldView?.MarkAllDirty();
            }
        }

        // ---- what the tool effects draw (V2ToolFx)

        /// <summary>Counts net and phase net shots; the last one's tool, zone and catch.</summary>
        public int NetShots { get; private set; }
        public V2Tool LastNetTool { get; private set; }
        public float LastNetSpread { get; private set; }
        public int LastNetHits { get; private set; }

        /// <summary>Counts relay shots; places (xyz) and radii (w) of the objects the last one sent.</summary>
        public int RelayShots { get; private set; }
        public IReadOnlyList<Vector4> RelayMarks => _relayMarks;
        private readonly List<Vector4> _relayMarks = new List<Vector4>();

        public bool GravitonRunning => _loop == SfxLoop.Graviton;

        /// <summary>An object in flight: its tool, where it is drawn and how far along it is (0..1).</summary>
        public void PullAt(int i, out V2Tool tool, out Vector3 position, out float progress)
        {
            var p = _pulls[i];
            tool = p.Tool;
            position = p.At;
            progress = Mathf.Clamp01(p.T / p.Duration);
        }

        /// <summary>Draws an object on its way to the tool: each tool moves its catch in its own way, the time is the same.</summary>
        private void PosePull(Pull p, float k, Vector3 hand)
        {
            float scale = 1f;
            if (p.Tool == V2Tool.Phase)
            {
                // stays where it was, shimmers, and goes out in a wave from the centre of the dome
                p.At = p.From;
                scale = (float)V2PickupFeel.PhaseWave(k, p.Share) * (0.93f + 0.07f * Mathf.Sin(p.T * 18f + p.Piece));
            }
            else
            {
                bool field = p.Tool == V2Tool.Gravity || p.Tool == V2Tool.Graviton;
                var end = field && Emitter != null ? Emitter() : hand;
                p.At = Vector3.Lerp(p.From, end, (float)V2PickupFeel.PullCurve(k));
                if (p.Tool == V2Tool.Graviton)
                {
                    // a spiral into the bell, shrinking at its mouth
                    var way = end - p.From;
                    float len = way.magnitude;
                    if (len > 0.1f)
                    {
                        way /= len;
                        var side = Vector3.Cross(way, Mathf.Abs(way.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                        float angle = k * k * 9f + p.Piece;
                        float radius = Mathf.Min(1.5f, len * 0.12f) * 4f * k * (1f - k);
                        p.At += (side * Mathf.Cos(angle) + Vector3.Cross(way, side) * Mathf.Sin(angle)) * radius;
                    }

                    scale = 1f - 0.85f * Mathf.SmoothStep(0f, 1f, (k - 0.7f) / 0.3f);
                }
            }

            fieldView?.SetNearPose(p.Piece, p.At, scale);
        }
    }
}
