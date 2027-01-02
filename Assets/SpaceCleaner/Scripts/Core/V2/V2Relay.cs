using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    public enum V2RelayResult
    {
        Sent = 0,
        /// <summary>The relay has not been bought.</summary>
        NotOwned = 1,
        Recharging = 2,
        /// <summary>The aim point is further away than the relay reaches.</summary>
        OutOfRange = 3,
        /// <summary>No free object the relay can take inside the beam; the charge is kept.</summary>
        NothingInBeam = 4,
    }

    /// <summary>
    /// V2.4 quantum relay: one press sends the free objects around the aim point straight into the recycler, past the backpack.
    /// Every object goes through the ledger like any other delivery (pick up, then burn, one owner), so an object a drone has
    /// reserved or somebody holds is never taken and nothing is ever paid twice. The recharge runs on the game clock, starts only
    /// after objects were really sent, and is saved with the run (loading cannot refill the relay).
    /// </summary>
    public sealed class V2Relay
    {
        /// <summary>Ledger owner while the objects are in transit; below the automation range, so the work counts as the player's.</summary>
        public const int Owner = 2;

        private readonly V2Game _game;
        private readonly V2FieldLayout _field;
        private readonly List<int> _group = new List<int>();
        private readonly List<float> _distance = new List<float>();
        private readonly List<int> _order = new List<int>();

        public V2Relay(V2Game game, V2FieldLayout field)
        {
            _game = game;
            _field = field;
        }

        public bool Owned => _game.Stats[V2Stat.RelayUnlocked] > 0;
        public double CooldownSec => Math.Max(0.1, _game.Stats[V2Stat.RelayCooldownSec]);
        public double SecondsLeft => Math.Max(0, _game.RelayReadyAt - _game.PlaySeconds);
        public bool Ready => SecondsLeft <= 0;
        /// <summary>1 right after a shot, 0 when charged (HUD ring).</summary>
        public double CooldownFraction => Math.Min(1.0, SecondsLeft / CooldownSec);

        /// <summary>The objects a shot at this point would send now, nearest first. Changes nothing.</summary>
        public void Select(float ax, float ay, float az, List<int> into)
        {
            into.Clear();
            _group.Clear();
            _distance.Clear();
            _order.Clear();
            var ledger = _game.Ledger;
            var reach = V2ToolRules.ReachOf(V2Tool.Relay, _game.Stats);
            _field.QuerySphere(ax, ay, az, (float)_game.Stats[V2Stat.RelayRadiusM], id =>
            {
                if (V2ToolRules.CanTake(reach, ledger, id))
                {
                    float dx = _field.X[id] - ax, dy = _field.Y[id] - ay, dz = _field.Z[id] - az;
                    _order.Add(_group.Count);
                    _group.Add(id);
                    _distance.Add(dx * dx + dy * dy + dz * dz);
                }
            });
            _order.Sort((a, b) =>
            {
                int c = _distance[a].CompareTo(_distance[b]);
                return c != 0 ? c : _group[a].CompareTo(_group[b]);
            });
            int max = Math.Min(_order.Count, Math.Max(0, (int)_game.Stats[V2Stat.RelayMaxPieces]));
            for (int i = 0; i < max; i++)
            {
                into.Add(_group[_order[i]]);
            }
        }

        /// <summary>
        /// Fires at (ax, ay, az) from (px, py, pz), field coordinates. <paramref name="sent"/> receives the objects that were recycled.
        /// </summary>
        public V2RelayResult TryFire(float px, float py, float pz, float ax, float ay, float az, List<int> sent)
        {
            sent.Clear();
            if (!Owned)
            {
                return V2RelayResult.NotOwned;
            }

            if (!Ready)
            {
                return V2RelayResult.Recharging;
            }

            double range = _game.Stats[V2Stat.RelayRangeM] + 0.01;
            double dx = ax - px, dy = ay - py, dz = az - pz;
            if (!(dx * dx + dy * dy + dz * dz <= range * range)) // also refuses NaN
            {
                return V2RelayResult.OutOfRange;
            }

            Select(ax, ay, az, sent);
            for (int i = sent.Count - 1; i >= 0; i--)
            {
                int piece = sent[i];
                if (_game.Ledger.TryPickUp(piece, Owner))
                {
                    if (_game.Deliver(piece, Owner))
                    {
                        continue;
                    }

                    _game.Ledger.TryDrop(piece, Owner);
                }

                sent.RemoveAt(i);
            }

            if (sent.Count == 0)
            {
                return V2RelayResult.NothingInBeam;
            }

            _game.Endgame.Update(_game);
            _game.AddDroneCharge(V2Tool.Relay, sent.Count);
            _game.RelayReadyAt = _game.PlaySeconds + CooldownSec;
            return V2RelayResult.Sent;
        }
    }
}
