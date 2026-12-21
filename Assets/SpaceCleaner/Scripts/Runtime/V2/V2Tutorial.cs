using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.2 tutorial: short contextual hints shown in the HUD's hint line while the player plays — no modal window, no pause, no
    /// quest. Each hint appears when its situation first happens and disappears when the player does it (or after a while).
    /// Progress is a bit set saved with the run, so a hint is never repeated after a load.
    /// </summary>
    public sealed class V2Tutorial
    {
        public enum Step
        {
            Move = 0,
            LeaveShip = 1,
            FirstPickup = 2,
            BackpackFull = 3,
            Oxygen = 4,
            FirstUnload = 5,
            Shop = 6,
            FirstPurchase = 7,
            Goal = 8,
            TooBig = 9,
            Magnet = 10,
            Net = 11,
            Gravity = 12,
            Grabber = 13,
            Collector = 14,
            Transporter = 15,
            Heavy = 16,
            Buoy = 17,
            BuoyPlaced = 18,
            Container = 19,
            ContainerUsed = 20,
        }

        private long _flags;
        private Step? _timed;
        private float _timedLeft;
        private Vector3 _spawn;
        private bool _spawnKnown;

        public long Flags => _flags;

        /// <summary>The hint to show now, or null.</summary>
        public string Current { get; private set; }

        /// <summary>Which step the current hint belongs to (tests and screenshots).</summary>
        public Step? CurrentStep { get; private set; }

        public bool Done(Step s) => (_flags & (1L << (int)s)) != 0;

        public void Mark(Step s)
        {
            _flags |= 1L << (int)s;
            if (_timed == s)
            {
                _timed = null;
            }
        }

        public void Restore(long flags)
        {
            _flags = flags;
            _timed = null;
            _spawnKnown = false;
        }

        /// <summary>A purchase opens the matching one-off hint (shown for a few seconds).</summary>
        public void OnPurchase(V2Root root, string itemId)
        {
            if (!Done(Step.FirstPurchase))
            {
                Mark(Step.FirstPurchase);
                Show(Step.Goal, 9f);
                return;
            }

            switch (itemId)
            {
                case "magnet": Show(Step.Magnet, 9f); break;
                case "net": Show(Step.Net, 9f); break;
                case "gravity": Show(Step.Gravity, 9f); break;
                case "grabber": Show(Step.Grabber, 9f); break;
                case "collector_count": Show(Step.Collector, 9f); break;
                case "transporter_count": Show(Step.Transporter, 9f); break;
                case "heavy_count": Show(Step.Heavy, 9f); break;
                case "buoy_count": Show(Step.Buoy, 10f); break;
                case "container_count": Show(Step.Container, 10f); break;
            }
        }

        /// <summary>Shows a one-off hint for a few seconds when its situation first happens (e.g. the first too-big object).</summary>
        public void Trigger(Step s, float seconds) => Show(s, seconds);

        private void Show(Step s, float seconds)
        {
            if (Done(s))
            {
                return;
            }

            _timed = s;
            _timedLeft = seconds;
        }

        public void Tick(V2Root root, float dt)
        {
            Current = null;
            CurrentStep = null;
            if (root.IsModalOpen || root.Player == null)
            {
                if (root.ShopOpen)
                {
                    Mark(Step.Shop);
                }

                return;
            }

            if (_timed.HasValue)
            {
                _timedLeft -= dt;
                if (_timedLeft <= 0f)
                {
                    Mark(_timed.Value);
                }
                else
                {
                    Set(_timed.Value);
                    return;
                }
            }

            var p = root.Player.transform.position;
            if (!_spawnKnown)
            {
                _spawn = p;
                _spawnKnown = true;
            }

            bool inside = root.PlayerInAir;
            if (!Done(Step.Move))
            {
                if ((p - _spawn).sqrMagnitude > 9f || !inside)
                {
                    Mark(Step.Move);
                }
                else
                {
                    Set(Step.Move);
                    return;
                }
            }

            if (!Done(Step.LeaveShip))
            {
                if (!inside)
                {
                    Mark(Step.LeaveShip);
                }
                else
                {
                    return; // the move hint already said where the airlock is
                }
            }

            if (!inside && !Done(Step.FirstPickup))
            {
                Set(Step.FirstPickup);
                return;
            }

            if (!Done(Step.Oxygen) && !inside && root.Oxygen.Fraction < 0.5)
            {
                Show(Step.Oxygen, 7f);
                Set(Step.Oxygen);
                return;
            }

            if (!Done(Step.BackpackFull) && root.BackpackFree == 0 && !inside)
            {
                Set(Step.BackpackFull);
                if (root.FurnaceTargeted)
                {
                    Mark(Step.BackpackFull);
                }

                return;
            }

            if (!Done(Step.FirstUnload) && root.CarriedTotal > 0 && root.FurnaceInReach(out _))
            {
                Set(Step.FirstUnload);
                return;
            }

            if (Done(Step.FirstUnload) && !Done(Step.Shop) && root.Game.Wallet.CreditsCents >= CheapestPriceCents(root))
            {
                Set(Step.Shop);
                return;
            }

            if (!Done(Step.BuoyPlaced) && Done(Step.Buoy) && root.Buoys.Unplaced > 0 && !inside)
            {
                Set(Step.Buoy);
                return;
            }
        }

        private static long CheapestPriceCents(V2Root root)
        {
            long best = long.MaxValue;
            foreach (var it in root.Game.Catalog.Items)
            {
                long c = root.Game.Catalog.NextPriceCents(it, root.Game.Shop);
                if (c > 0 && c < best && root.Game.Catalog.PrerequisiteMet(it, root.Game.Shop))
                {
                    best = c;
                }
            }

            return best;
        }

        private void Set(Step s)
        {
            CurrentStep = s;
            Current = TextOf(s);
        }

        public static string TextOf(Step s)
        {
            switch (s)
            {
                case Step.Move: return V2Text.TutMove;
                case Step.LeaveShip: return V2Text.TutFly;
                case Step.FirstPickup: return V2Text.TutPickup;
                case Step.BackpackFull: return V2Text.TutBackpack;
                case Step.Oxygen: return V2Text.TutOxygen;
                case Step.FirstUnload: return V2Text.TutFurnace;
                case Step.Shop: return V2Text.TutShop;
                case Step.Goal: return V2Text.TutGoal;
                case Step.TooBig: return V2Text.TutTooBig;
                case Step.Magnet: return V2Text.TutMagnet;
                case Step.Net: return V2Text.TutNet;
                case Step.Gravity: return V2Text.TutGravity;
                case Step.Grabber: return V2Text.TutGrabber;
                case Step.Collector: return V2Text.TutCollector;
                case Step.Transporter: return V2Text.TutTransporter;
                case Step.Heavy: return V2Text.TutHeavy;
                case Step.Buoy:
                case Step.BuoyPlaced: return V2Text.TutBuoy;
                case Step.Container:
                case Step.ContainerUsed: return V2Text.TutContainer;
                default: return null;
            }
        }
    }
}
