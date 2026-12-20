using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>The four independent furnace upgrade branches (master plan 4.2). Each is bought separately.</summary>
    public enum V2FurnaceBranch
    {
        Yield = 0,
        Fuel = 1,
        Speed = 2,
        Capacity = 3,
    }

    /// <summary>Current furnace stats derived from the four branch levels (data-driven; the numbers come from the shop catalog).</summary>
    public sealed class V2FurnaceStats
    {
        public int CreditYieldBp = V2Units.BasisPoints;
        public int FuelYieldBp = V2Units.BasisPoints;
        /// <summary>Burn speed: liters of debris processed per second.</summary>
        public double LitersPerSecond = 40.0;
        /// <summary>Fixed handling time per piece, seconds (limits pieces per minute for tiny pieces).</summary>
        public double SecondsPerPiece = 2.0;
        /// <summary>Intake queue capacity in liters. Anything above is refused (and stays with the sender), never lost.</summary>
        public int QueueCapacityLiters = 600;

        public V2FurnaceSnapshot Snapshot => new V2FurnaceSnapshot(CreditYieldBp, FuelYieldBp);
    }

    /// <summary>
    /// The external furnace. Pieces enter through <see cref="TryEnqueue"/> (owner must hold the piece), the multipliers are frozen
    /// at that moment, <see cref="Advance"/> burns them FIFO at the current speed and pays credits to the wallet and fuel to the tank.
    /// A piece is only ever paid once: the ledger state machine refuses everything else.
    /// </summary>
    public sealed class V2Furnace
    {
        private struct Entry
        {
            public int Piece;
            public V2FurnaceSnapshot Snapshot;
        }

        private readonly V2Ledger _ledger;
        private readonly V2FuelTank _tank;
        private readonly V2Wallet _wallet;
        private readonly Queue<Entry> _queue = new Queue<Entry>();
        private int _queuedLiters;
        private double _carrySeconds;

        public V2Furnace(V2Ledger ledger, V2FuelTank tank, V2Wallet wallet, V2FurnaceStats stats)
        {
            _ledger = ledger;
            _tank = tank;
            _wallet = wallet;
            Stats = stats;
        }

        public V2FurnaceStats Stats { get; }
        public int QueueLength => _queue.Count;
        public int QueuedLiters => _queuedLiters;
        public long TotalCreditsPaidCents { get; private set; }
        public long TotalRareBonusPaidCents { get; private set; }

        /// <summary>Accepts a piece the owner is holding. Refuses (without side effects) when the queue is full or the piece is not a held debris piece.</summary>
        public bool TryEnqueue(int piece, int owner)
        {
            if (!_ledger.IsValidPiece(piece))
            {
                return false;
            }

            int liters = _ledger.VolumeLitersOf(piece);
            // An empty queue always takes one piece (even a piece larger than the whole queue) so nothing is ever unprocessable.
            if (_queue.Count > 0 && _queuedLiters + liters > Stats.QueueCapacityLiters)
            {
                return false;
            }

            if (!_ledger.TryMarkQueued(piece, owner))
            {
                return false;
            }

            _queue.Enqueue(new Entry { Piece = piece, Snapshot = Stats.Snapshot });
            _queuedLiters += liters;
            return true;
        }

        /// <summary>Burns queued pieces for <paramref name="dtSeconds"/> of game time. Returns the receipts of everything finished.</summary>
        public int Advance(double dtSeconds, List<V2BurnReceipt> receipts)
        {
            if (!(dtSeconds > 0) || !SafeMath.IsFinite(dtSeconds))
            {
                return 0;
            }

            _carrySeconds += dtSeconds;
            int done = 0;
            while (_queue.Count > 0)
            {
                var head = _queue.Peek();
                int liters = _ledger.VolumeLitersOf(head.Piece);
                double need = Stats.SecondsPerPiece + liters / Stats.LitersPerSecond;
                if (_carrySeconds < need)
                {
                    break;
                }

                if (!_ledger.TryCompleteBurn(head.Piece, head.Snapshot, _tank, out V2BurnReceipt receipt))
                {
                    throw new InvalidOperationException("Furnace queue holds a piece the ledger cannot burn: " + head.Piece);
                }

                if (!_wallet.TryAdd(receipt.TotalCreditsCents))
                {
                    throw new InvalidOperationException("Wallet overflow while paying a burn.");
                }

                _carrySeconds -= need;
                _queue.Dequeue();
                _queuedLiters -= liters;
                TotalCreditsPaidCents += receipt.CreditsCents;
                TotalRareBonusPaidCents += receipt.RareBonusCents;
                receipts?.Add(receipt);
                done++;
            }

            if (_queue.Count == 0)
            {
                _carrySeconds = 0.0; // idle furnace does not bank time
            }

            return done;
        }

        public IEnumerable<int> QueuedPieces()
        {
            foreach (var e in _queue)
            {
                yield return e.Piece;
            }
        }
    }
}
