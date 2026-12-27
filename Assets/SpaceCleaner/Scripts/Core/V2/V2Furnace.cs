using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Molecular recycler stats. One upgrade line; since V2.4 (handoff section 2) each level raises the credit yield AND the fuel yield.
    /// There is no burn speed, no intake capacity and no queue: processing is instant.
    /// </summary>
    public sealed class V2FurnaceStats
    {
        /// <summary>Credit multiplier in basis points (10000 = x1). Scales ordinary credits AND the rare bonus.</summary>
        public int CreditYieldBp = V2Units.BasisPoints;
        /// <summary>Fuel multiplier in basis points (10000 = x1).</summary>
        public int FuelYieldBp = V2Units.BasisPoints;

        public V2FurnaceSnapshot Snapshot => new V2FurnaceSnapshot(CreditYieldBp, FuelYieldBp);
    }

    /// <summary>
    /// The molecular recycler (called "furnace" in the code since V2.0). Whatever a player, drone or container delivers is processed in the same call:
    /// the ledger burns the piece exactly once, credits go to the wallet, fuel fills the tank and any fuel that no longer fits
    /// is converted into credits at the world's fixed rate. Nothing waits, nothing is refused because of volume.
    /// A failed delivery (piece not held by the caller) changes nothing.
    /// </summary>
    public sealed class V2Furnace
    {
        private readonly V2Ledger _ledger;
        private readonly V2FuelTank _tank;
        private readonly V2Wallet _wallet;
        private readonly long _overflowCentsPerFuelMilli;

        public V2Furnace(V2Ledger ledger, V2FuelTank tank, V2Wallet wallet, V2FurnaceStats stats, long overflowCentsPerFuelMilli)
        {
            if (overflowCentsPerFuelMilli < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(overflowCentsPerFuelMilli));
            }

            _ledger = ledger;
            _tank = tank;
            _wallet = wallet;
            _overflowCentsPerFuelMilli = overflowCentsPerFuelMilli;
            Stats = stats;
        }

        public V2FurnaceStats Stats { get; }
        public long TotalCreditsPaidCents { get; private set; }
        public long TotalRareBonusPaidCents { get; private set; }
        public long TotalOverflowCreditsCents { get; private set; }
        public long PiecesProcessed { get; private set; }

        /// <summary>
        /// Instantly processes one piece the owner is holding (state Carried, owner == <paramref name="owner"/>).
        /// Returns false and changes nothing for anything else (already burned, someone else's piece, piece in the field).
        /// </summary>
        public bool TryDeliver(int piece, int owner, out V2BurnReceipt receipt)
        {
            receipt = default;
            if (!_ledger.IsValidPiece(piece))
            {
                return false;
            }

            // One atomic step inside the ledger: piece state, tank, overflow conversion and wallet change together or not at all.
            if (!_ledger.TryBurnHeld(piece, owner, Stats.Snapshot, _tank, _wallet, _overflowCentsPerFuelMilli, out receipt))
            {
                return false;
            }

            TotalCreditsPaidCents += receipt.CreditsCents;
            TotalRareBonusPaidCents += receipt.RareBonusCents;
            TotalOverflowCreditsCents += receipt.OverflowCreditsCents;
            PiecesProcessed++;
            return true;
        }

        /// <summary>
        /// Processes a whole batch (suit, container, drone hold) in one call. Every held piece is burned; pieces the owner
        /// does not hold are skipped and reported back in <paramref name="rejected"/> (never lost). Receipts are appended.
        /// </summary>
        public int DeliverAll(IList<int> pieces, int owner, List<V2BurnReceipt> receipts, List<int> rejected = null)
        {
            int done = 0;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (TryDeliver(pieces[i], owner, out var r))
                {
                    receipts?.Add(r);
                    done++;
                }
                else
                {
                    rejected?.Add(pieces[i]);
                }
            }

            return done;
        }
    }
}
