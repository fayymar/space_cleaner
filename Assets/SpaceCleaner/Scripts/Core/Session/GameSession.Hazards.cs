using System;

namespace SpaceCleaner.Core
{
    /// <summary>Why the player died last.</summary>
    public enum DeathCause
    {
        None = 0,
        Oxygen = 1,
        Radiation = 2,
    }

    /// <summary>Debris-stream phase of a sector.</summary>
    public enum StormPhase
    {
        Calm = 0,

        /// <summary>A stream is coming: the HUD counts down, the player should head for the capsule.</summary>
        Warning = 1,

        /// <summary>The stream crosses the sector: outside the capsule the suit loses oxygen.</summary>
        Active = 2,
    }

    public readonly struct StormState
    {
        public readonly StormPhase Phase;

        /// <summary>Warning: seconds until the stream; Active: seconds until it ends; Calm: seconds until the warning.</summary>
        public readonly float SecondsLeft;

        public StormState(StormPhase phase, float secondsLeft)
        {
            Phase = phase;
            SecondsLeft = secondsLeft;
        }
    }

    /// <summary>
    /// M6 hazards: radiation dose, debris streams and darkness per sector, and the protection that
    /// softens them. No combat and no enemies. Death from a hazard works like running out of oxygen:
    /// respawn in the capsule, carried debris goes back, money and upgrades stay.
    /// The stream timetable follows the play time (saved), so it needs no save data of its own;
    /// the radiation dose is not saved (after loading it is 0).
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>Seconds by which the stream timetables of neighbouring sectors are shifted.</summary>
        private const double StormOffsetPerSector = 47.0;

        /// <summary>Share of the lethal dose, 0..1. At 1 the player dies.</summary>
        public double RadiationDose { get; private set; }

        public int RadiationShieldTier { get; private set; }
        public int ArmorTier { get; private set; }
        public int FlashlightTier { get; private set; }

        public DeathCause LastDeathCause { get; private set; }

        /// <summary>Share of the dose rate blocked by the owned shielding (0 without).</summary>
        public float RadiationShield => TierValue(_balance.Protection?.RadiationShieldByTier, RadiationShieldTier);

        /// <summary>Share of the stream damage blocked by the owned armour (0 without).</summary>
        public float Armor => TierValue(_balance.Protection?.ArmorByTier, ArmorTier);

        public float FlashlightRange => FlashlightTier > 0
            ? TierValue(_balance.Protection?.FlashlightRangeByTier, FlashlightTier)
            : _balance.Protection?.BaseFlashlightRange ?? 28f;

        public bool RadiationWarning => RadiationDose >= (_balance.Protection?.RadiationWarningFraction ?? 0.6);

        /// <summary>Hazard numbers of a sector (null for the landing zone and invalid indices: safe).</summary>
        public SectorDefinition GetSectorHazards(int sector) => sector > 0 && sector < _layouts.Length ? _layouts[sector].Definition : null;

        public double GetRadiationRate(int sector)
        {
            var def = GetSectorHazards(sector);
            return def == null ? 0 : def.RadiationPerSecond * (1.0 - RadiationShield);
        }

        public float GetDarkness(int sector) => GetSectorHazards(sector)?.Darkness ?? 0f;

        /// <summary>Stream state of a sector at the current play time.</summary>
        public StormState GetStormState(int sector) => GetStormState(sector, PlayTimeSeconds);

        public StormState GetStormState(int sector, double playTime)
        {
            var def = GetSectorHazards(sector);
            if (def == null || !def.HasStorms)
            {
                return new StormState(StormPhase.Calm, float.PositiveInfinity);
            }

            double period = def.StormEverySeconds;
            double t = (playTime + sector * StormOffsetPerSector) % period;
            double activeFrom = period - def.StormSeconds;
            double warnFrom = activeFrom - def.StormWarningSeconds;
            if (t >= activeFrom)
            {
                return new StormState(StormPhase.Active, (float)(period - t));
            }

            if (t >= warnFrom)
            {
                return new StormState(StormPhase.Warning, (float)(activeFrom - t));
            }

            return new StormState(StormPhase.Calm, (float)(warnFrom - t));
        }

        /// <summary>Test/debug aid: sets the dose directly (clamped to 0..1).</summary>
        public void SetRadiationDose(double dose) => RadiationDose = SafeMath.ClampFinite(dose, 0.0, 1.0);

        private void TickHazards(double dt, bool inOxygenZone, int sector)
        {
            var p = _balance.Protection;
            double recovery = p?.RadiationRecoveryPerSecond ?? 0.05;
            if (inOxygenZone)
            {
                RadiationDose = Math.Max(0, RadiationDose - recovery * dt);
                return;
            }

            double rate = GetRadiationRate(sector);
            if (rate > 0)
            {
                RadiationDose = Math.Min(1.0, RadiationDose + rate * dt);
            }
            else
            {
                // Out of the radiation the body recovers slowly; in the capsule four times faster.
                RadiationDose = Math.Max(0, RadiationDose - recovery * 0.25 * dt);
            }

            var def = GetSectorHazards(sector);
            if (def != null && def.HasStorms && def.StormOxygenDamagePerSecond > 0)
            {
                // The stream is checked at the end of the step; a step is a frame, so this is exact enough.
                if (GetStormState(sector).Phase == StormPhase.Active)
                {
                    Oxygen.Drain(dt, def.StormOxygenDamagePerSecond * (1.0 - Armor));
                }
            }
        }
    }
}
