using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>M13: checks of the equipment block. A config without it (older data version) is valid: no M13 equipment.</summary>
    public static class EquipmentValidation
    {
        public static void Validate(GameBalance b, List<string> errors)
        {
            var e = b.Equipment;
            bool sellsEquipment = false;
            foreach (var u in b.Upgrades ?? new List<UpgradeDefinition>())
            {
                sellsEquipment |= u != null && EquipmentDefaults.IsEquipmentEffect(u.Effect);
            }

            if (e == null || e.IsEmpty)
            {
                if (sellsEquipment)
                {
                    errors.Add("Equipment upgrades are sold but the Equipment block is missing.");
                }

                return;
            }

            if (e.LoadoutSlots < 1 || e.LoadoutSlots > 3)
            {
                errors.Add("Equipment.LoadoutSlots must be 1–3 (keys 2–4 next to the hands).");
            }

            var kinds = new HashSet<ToolKind>();
            var ids = new HashSet<string>();
            foreach (var t in e.Tools)
            {
                if (t == null || string.IsNullOrEmpty(t.Id))
                {
                    errors.Add("Equipment tool with an empty id.");
                    continue;
                }

                if (!ids.Add(t.Id) || !kinds.Add(t.Kind))
                {
                    errors.Add($"Equipment tool '{t.Id}' is listed twice.");
                }

                if (!Enum.IsDefined(typeof(ToolKind), t.Kind) || ToolIds.Of(t.Kind) != t.Id)
                {
                    errors.Add($"Equipment tool '{t.Id}' does not match its kind (ids are fixed: {string.Join(", ", Array.ConvertAll(ToolIds.All, ToolIds.Of))}).");
                }

                if (!AllFinite(t.CooldownSecondsByTier, 0f, 600f) || !AllFinite(t.ChargeSecondsByTier, 0f, 30f))
                {
                    errors.Add($"Equipment tool '{t.Id}': cooldown 0–600 s and charge 0–30 s per tier.");
                }
            }

            if (!kinds.Contains(ToolKind.Hands))
            {
                errors.Add("Equipment must list the hands (always available).");
            }

            var w = e.Winch;
            if (w == null || !Positive(w.CableLengthByTier) || !Positive(w.ReelSpeedByTier) || !Positive(w.MaxForceByTier) || !Positive(w.MaxMassUnitsByTier)
                || !(w.LaunchSpeed > 0) || !(w.Stiffness > 0) || !(w.Damping >= 0) || !(w.MaxRelativeSpeed > 0) || !(w.BreakStretch > 1f)
                || !(w.KgPerUnit > 0) || !(w.PlayerMassKg > 0) || w.MinTargetUnits < 1 || !(w.StabiliseRate >= 0))
            {
                errors.Add("Equipment.Winch: lengths, speeds, forces, masses must be positive; BreakStretch > 1.");
            }

            var g = e.Gravity;
            if (g == null || !Positive(g.RangeByTier) || !Positive(g.PiecesPerSecondByTier) || !Positive(g.StreamSlotsByTier) || !Positive(g.MaxPieceUnitsByTier)
                || !AllFinite(g.FieldAngleByTier, 1f, 120f) || !(g.StartAngleDegrees > 0) || !(g.OpenSeconds >= 0) || !(g.Acceleration > 0) || !(g.MaxSpeed > 0))
            {
                errors.Add("Equipment.Gravity: positive numbers; the field is at most 120° wide (never all around the player).");
            }

            var n = e.Net;
            if (n == null || !Positive(n.RangeByTier) || !Positive(n.RadiusByTier) || !Positive(n.MaxPiecesByTier) || !Positive(n.MaxMassUnitsByTier)
                || !(n.FlightSpeed > 0) || !(n.OpenSeconds >= 0) || !(n.ReturnSpeed > 0))
            {
                errors.Add("Equipment.Net: ranges, radii, limits and speeds must be positive.");
            }

            var s = e.Shredder;
            if (s == null || !(s.RangeMeters > 0) || s.MinPieceUnits < 1 || !Positive(s.UnitsPerSecondByTier) || !AllFinite(s.CompactRatioByTier, 1f, 20f))
            {
                errors.Add("Equipment.Shredder: positive range and speed, compact ratio 1–20.");
            }

            var c = e.Container;
            if (c == null || !Positive(c.CapacityByTier) || !Positive(c.FrameMassUnitsByTier) || !(c.FeedRadius > 0) || !(c.UnloadRadius > 0) || !(c.UnloadUnitsPerSecond > 0))
            {
                errors.Add("Equipment.Container: capacities, masses, radii and unloading speed must be positive.");
            }

            var k = e.Compactor;
            if (k == null || !AllFinite(k.RatioByTier, 1f, 20f) || !Positive(k.UnitsPerSecondByTier))
            {
                errors.Add("Equipment.Compactor: ratio 1–20, positive speed.");
            }

            var bc = e.Beacon;
            if (bc == null || !Positive(bc.RadiusByTier) || !Positive(bc.UnitsPerSecondByTier) || !Positive(bc.CapacityByTier) || !(bc.DriftSeconds > 0) || !(bc.InteractRadius > 0))
            {
                errors.Add("Equipment.Beacon: radius, speed, capacity and drift time must be positive (a beacon must have a limited store).");
            }

            var d = e.DroneRoles;
            if (d == null || !Positive(d.CollectorHoldPiecesByTier) || !Positive(d.HaulerCapacityByTier) || !Positive(d.HaulerSpeedByTier)
                || !Positive(d.DismantlerCutSpeedByTier) || !Positive(d.DismantlerSpeedByTier) || !(d.DismantlerRange > 0) || !(d.HaulerDockSeconds >= 0))
            {
                errors.Add("Equipment.DroneRoles: all numbers must be positive.");
            }

            var st = e.Station;
            if (st == null || !Positive(st.BufferByTier) || !Positive(st.UnitsPerSecondByTier) || !Positive(st.IntakeBaysByTier)
                || st.BonusCreditsPercentByTier == null || Array.Exists(st.BonusCreditsPercentByTier, x => x < 0 || x > 50) || !(st.AnchorOffsetMeters >= 0))
            {
                errors.Add("Equipment.Station: positive buffer, speed and bays; bonus 0–50 % per tier.");
            }

            var v = e.Vessel;
            if (v == null || !Positive(v.UnitsPerSecondByTier) || !Positive(v.HoldByTier) || !(v.WorkRadius > 0) || !Positive(v.DismantleSpeedByTier) || !(v.UnloadUnitsPerSecond > 0))
            {
                errors.Add("Equipment.Vessel: all numbers must be positive.");
            }

            // Tier upgrades must not point past the configured tiers.
            foreach (var u in b.Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u == null || !EquipmentDefaults.IsEquipmentEffect(u.Effect))
                {
                    continue;
                }

                int tiers = TierCount(e, u.Effect);
                if (tiers > 0 && u.EffectValue > tiers)
                {
                    errors.Add($"Upgrade '{u.Id}' sets tier {u.EffectValue}, but only {tiers} tiers are configured.");
                }
            }
        }

        /// <summary>Configured tiers for a tier effect (0 = a count effect, not limited here).</summary>
        public static int TierCount(EquipmentSettings e, UpgradeEffectKind effect)
        {
            switch (effect)
            {
                case UpgradeEffectKind.WinchTier: return e.Winch?.CableLengthByTier?.Length ?? 0;
                case UpgradeEffectKind.GravityTier: return e.Gravity?.RangeByTier?.Length ?? 0;
                case UpgradeEffectKind.NetTier: return e.Net?.RangeByTier?.Length ?? 0;
                case UpgradeEffectKind.ShredderTier: return e.Shredder?.UnitsPerSecondByTier?.Length ?? 0;
                case UpgradeEffectKind.ContainerTier: return e.Container?.CapacityByTier?.Length ?? 0;
                case UpgradeEffectKind.CompactorTier: return e.Compactor?.RatioByTier?.Length ?? 0;
                case UpgradeEffectKind.BeaconTier: return e.Beacon?.RadiusByTier?.Length ?? 0;
                case UpgradeEffectKind.StationTier: return e.Station?.BufferByTier?.Length ?? 0;
                case UpgradeEffectKind.VesselTier: return e.Vessel?.HoldByTier?.Length ?? 0;
                default: return 0;
            }
        }

        private static bool Positive(float[] a) => a != null && a.Length > 0 && Array.TrueForAll(a, x => x > 0 && !float.IsInfinity(x));

        private static bool Positive(long[] a) => a != null && a.Length > 0 && Array.TrueForAll(a, x => x > 0);

        private static bool Positive(int[] a) => a != null && a.Length > 0 && Array.TrueForAll(a, x => x > 0);

        private static bool AllFinite(float[] a, float min, float max)
            => a != null && a.Length > 0 && Array.TrueForAll(a, x => x >= min && x <= max && !float.IsNaN(x));
    }
}
