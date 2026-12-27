using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M17: the mixer buses (AudioMixer groups in a mixer asset would need an editor-only, non-public API to
    /// generate idempotently, so the buses are code: same routing, volumes, ducking and voice limits, testable).</summary>
    public enum AudioBus
    {
        Master = 0,
        Music = 1,
        Ambience = 2,
        Tools = 3,
        Sfx = 4,
        Ui = 5,
        Voice = 6,
        Radio = 7,
    }

    /// <summary>
    /// M17 mix rules, pure (no Unity objects): bus gains from the settings, ducking of music and ambience under radio,
    /// voice and the oxygen alarm (smooth attack and release, on the real clock), and the per-bus voice limits.
    /// Oxygen warnings and important speech are never ducked or stolen.
    /// </summary>
    public static class AudioMix
    {
        public const int BusCount = 8;

        /// <summary>At most this many one-shot voices per bus; a new sound steals the lowest-priority, oldest one.</summary>
        public static readonly int[] VoiceLimit = { 0, 2, 6, 6, 12, 4, 2, 2 };

        /// <summary>Gain (linear) applied to music and ambience while something important speaks.</summary>
        public const float DuckMusic = 0.35f;   // about −9 dB
        public const float DuckAmbience = 0.55f; // about −5 dB
        public const float DuckAttackSeconds = 0.12f;
        public const float DuckReleaseSeconds = 0.8f;

        private static float _duck = 1f;
        private static float _duckHold;

        /// <summary>0..1 how ducked music is right now (1 = not ducked).</summary>
        public static float DuckLevel => _duck;

        /// <summary>Something important plays for <paramref name="seconds"/>: music and ambience step back meanwhile.</summary>
        public static void RequestDuck(float seconds) => _duckHold = Mathf.Max(_duckHold, seconds);

        /// <summary>Advances the duck envelope (real time: the PDA slows the world, not the mix).</summary>
        public static void Tick(float unscaledDt)
        {
            unscaledDt = Mathf.Max(0f, unscaledDt);
            _duckHold = Mathf.Max(0f, _duckHold - unscaledDt);
            bool ducked = _duckHold > 0f;
            float rate = ducked ? 1f / DuckAttackSeconds : 1f / DuckReleaseSeconds;
            _duck = Mathf.MoveTowards(_duck, ducked ? 0f : 1f, rate * unscaledDt);
        }

        public static void Reset()
        {
            _duck = 1f;
            _duckHold = 0f;
        }

        /// <summary>Final linear gain of a bus: master × bus setting × ducking.</summary>
        public static float Gain(AudioBus bus)
        {
            float master = Mathf.Clamp01(GameSettings.MasterVolume);
            switch (bus)
            {
                case AudioBus.Master: return master;
                case AudioBus.Music: return master * Mathf.Clamp01(GameSettings.MusicVolume) * Mathf.Lerp(DuckMusic, 1f, _duck);
                case AudioBus.Ambience: return master * Mathf.Clamp01(GameSettings.AmbienceVolume) * Mathf.Lerp(DuckAmbience, 1f, _duck);
                case AudioBus.Voice:
                case AudioBus.Radio: return master * Mathf.Clamp01(GameSettings.VoiceVolume);
                case AudioBus.Ui: return master * Mathf.Clamp01(GameSettings.UiVolume);
                default: return master * Mathf.Clamp01(GameSettings.EffectsVolume); // tools and effects
            }
        }

        /// <summary>The bus of each effect (one place, so routing never drifts between systems).</summary>
        public static AudioBus BusOf(SfxKind kind)
        {
            switch (kind)
            {
                case SfxKind.Click:
                case SfxKind.Denied:
                case SfxKind.Purchase:
                case SfxKind.PdaOpen:
                case SfxKind.PdaClose:
                case SfxKind.MailChime:
                case SfxKind.BackpackFull:
                    return AudioBus.Ui;
                case SfxKind.Radio:
                    return AudioBus.Radio;
                case SfxKind.WinchFire:
                case SfxKind.WinchAttach:
                case SfxKind.WinchDetach:
                case SfxKind.NetFire:
                case SfxKind.NetCatch:
                case SfxKind.ShredDone:
                case SfxKind.CutDone:
                case SfxKind.ToolStart:
                case SfxKind.ToolStop:
                case SfxKind.ToolMiss:
                case SfxKind.PhaseShot:
                case SfxKind.RelayShot:
                case SfxKind.GravitonStart:
                case SfxKind.GravitonStop:
                    return AudioBus.Tools;
                default:
                    return AudioBus.Sfx;
            }
        }

        /// <summary>Priority 0 (highest) … 255: alarms and speech first, UI clicks last.</summary>
        public static int PriorityOf(SfxKind kind)
        {
            switch (kind)
            {
                case SfxKind.Warning:
                case SfxKind.StormAlarm:
                case SfxKind.Death:
                    return 0;
                case SfxKind.Radio:
                case SfxKind.Ending:
                    return 10;
                case SfxKind.Click:
                    return 200;
                case SfxKind.Geiger:
                    return 160;
                default:
                    return 100;
            }
        }

        /// <summary>Owner requirement 2: a repeat of the same effect sooner than this is merged (no stacked volume spike).</summary>
        public const float MinRepeatSeconds = 0.035f;

        /// <summary>
        /// Owner requirement 2: small deterministic pitch variation (±5 %, never the same step twice in a row) for physical world and
        /// tool sounds, so repeated pickups, hits and cuts do not sound like one sample; UI, radio, alarms and chimes stay exact.
        /// </summary>
        public static float PitchVariation(SfxKind kind, int playIndex)
        {
            var bus = BusOf(kind);
            if (bus == AudioBus.Ui || bus == AudioBus.Radio || Ducks(kind) || kind == SfxKind.ResearchDone || kind == SfxKind.ScanPing)
            {
                return 1f;
            }

            int step = PitchStep(kind, playIndex);
            if (step == PitchStep(kind, playIndex - 1))
            {
                step = (step + 5) % 10;
            }

            return 0.95f + step * (0.10f / 9f);
        }

        private static int PitchStep(SfxKind kind, int playIndex)
        {
            unchecked
            {
                uint h = (uint)playIndex * 2654435761u ^ (uint)kind * 40503u;
                h ^= h >> 13;
                return (int)(h % 10u); // 0..9
            }
        }

        /// <summary>
        /// Owner requirement 7: the sound of an arriving story message. Spoken radio keeps the radio chirp (it ducks the music
        /// for the subtitle); letters, terminal notices and documents get the soft mail chime, which never ducks anything.
        /// </summary>
        public static SfxKind StoryArrival(SpaceCleaner.Core.StoryChannel channel)
            => channel == SpaceCleaner.Core.StoryChannel.Radio || channel == SpaceCleaner.Core.StoryChannel.BlackBox ? SfxKind.Radio : SfxKind.MailChime;

        /// <summary>Sounds that make music and ambience step back while they play.</summary>
        public static bool Ducks(SfxKind kind) => kind == SfxKind.Radio || kind == SfxKind.Warning || kind == SfxKind.StormAlarm || kind == SfxKind.Death || kind == SfxKind.Ending;

        /// <summary>
        /// M17 hybrid realism: in vacuum the helmet only hears what travels through the suit (contact, the tool in the
        /// glove) and its own synthetic reconstruction, so the world's effects are low-passed outside; inside a pressurised
        /// room they are heard plainly. UI, radio and voice come through the helmet's electronics and are never filtered.
        /// </summary>
        public static float CutoffHz(AudioBus bus, bool inAir)
        {
            if (inAir || bus == AudioBus.Ui || bus == AudioBus.Radio || bus == AudioBus.Voice || bus == AudioBus.Music)
            {
                return 22000f;
            }

            return bus == AudioBus.Tools ? 4200f : 2400f; // the tool in the glove is heard through the suit, brighter
        }
    }
}
