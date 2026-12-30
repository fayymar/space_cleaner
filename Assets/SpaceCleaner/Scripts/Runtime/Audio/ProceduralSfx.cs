using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    public enum SfxKind
    {
        Pickup = 0,
        Recycle = 1,
        Purchase = 2,
        Warning = 3,
        Click = 4,
        Death = 5,
        Denied = 6,

        /// <summary>An attachment point is cut through.</summary>
        CutDone = 7,

        /// <summary>A large wreck falls apart.</summary>
        WreckBreak = 8,

        /// <summary>M6: one Geiger counter click (radiation).</summary>
        Geiger = 9,

        /// <summary>M6: a debris stream is coming.</summary>
        StormAlarm = 10,

        /// <summary>M6: a debris fragment hits the suit.</summary>
        SuitHit = 11,

        /// <summary>M7: an incoming radio message (two-tone chirp with static).</summary>
        Radio = 12,

        /// <summary>M7: a black box was taken.</summary>
        BlackBox = 13,

        /// <summary>M7: the ending screen opens (slow rising chord).</summary>
        Ending = 14,

        /// <summary>A12: the side hatch motor (bolts retract, servo whirr).</summary>
        HatchMotor = 15,

        /// <summary>A12: the side hatch locks (heavy seal clunk + hiss).</summary>
        HatchLock = 16,

        /// <summary>M12: scanner pulse (soft rising sweep with a short shimmer).</summary>
        ScanPulse = 17,

        /// <summary>M12: the pulse reached a valuable find (quiet high ping).</summary>
        ScanPing = 18,

        /// <summary>M12: research components taken (container opened, wreck salvaged).</summary>
        ComponentFound = 19,

        /// <summary>M12: a research is complete (bright three-note chime).</summary>
        ResearchDone = 20,

        /// <summary>M13: the harpoon launches (pneumatic thump + cable whip).</summary>
        WinchFire = 21,

        /// <summary>M13: the harpoon bites (metal clank).</summary>
        WinchAttach = 22,

        /// <summary>M13: the cable is released or snaps (spring twang).</summary>
        WinchDetach = 23,

        /// <summary>M13: the capture net launches (soft double pop).</summary>
        NetFire = 24,

        /// <summary>M13: the net closes on its catch (rustling zip).</summary>
        NetCatch = 25,

        /// <summary>M13: a fragment is shredded and pressed (crunch + press thud).</summary>
        ShredDone = 26,

        /// <summary>M13: a beacon / equipment is deployed or picked up (servo + magnetic hum swell).</summary>
        Deploy = 27,

        /// <summary>M16: the wrist projector starts (soft servo tick, rising holographic shimmer).</summary>
        PdaOpen = 28,

        /// <summary>M16: the projector folds away (falling shimmer, small latch click).</summary>
        PdaClose = 29,

        /// <summary>M19: the capsule launch lever (ratchet clicks, a heavy latch).</summary>
        LeverPull = 30,

        /// <summary>Owner requirement 7: a new letter arrived (two soft bell tones, quieter than the radio; never ducks the music).</summary>
        MailChime = 31,

        /// <summary>Owner requirement 2: a tool spins up (start phase before its working loop).</summary>
        ToolStart = 32,

        /// <summary>Owner requirement 2: a tool winds down (stop phase after its working loop).</summary>
        ToolStop = 33,

        /// <summary>Full pass C: one footstep on the ship's deck (recorded: Resources/Sfx/Footstep).</summary>
        Footstep = 34,

        /// <summary>A net or the relay found nothing: a dry, thin click of the empty mechanism.</summary>
        ToolMiss = 35,

        /// <summary>Phase net: a short charge, then a wide low blow.</summary>
        PhaseShot = 36,

        /// <summary>Quantum relay: a charge, a moment of silence, the shot.</summary>
        RelayShot = 37,

        /// <summary>Graviton: the heavy wheel spins up.</summary>
        GravitonStart = 38,

        /// <summary>Graviton: the heavy wheel runs down.</summary>
        GravitonStop = 39,

        /// <summary>The backpack has just filled up (once, two falling tones).</summary>
        BackpackFull = 40,

        /// <summary>The player hands a load to the recycler: the hatch thumps, rollers pull the load in, two rising notes confirm it.</summary>
        Deposit = 41,
    }

    /// <summary>Sounds that play while a tool is working.</summary>
    public enum SfxLoop
    {
        None = -1,
        Cutter = 0,
        Magnet = 1,

        /// <summary>M13: winch drum reeling in (geared motor whine).</summary>
        WinchReel = 2,

        /// <summary>M13: gravity field (deep pulsing hum with a rising shimmer).</summary>
        Gravity = 3,

        /// <summary>M13: shredder rollers grinding.</summary>
        Shredder = 4,

        /// <summary>Graviton: the gravity collector's voice, lower and heavier.</summary>
        Graviton = 5,
    }

    /// <summary>
    /// Temporary sound effects synthesised in code (no audio files, no licences to track).
    /// They will be replaced by real sounds in M8.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class ProceduralSfx : MonoBehaviour
    {
        private const int SampleRate = 44100;

        [SerializeField, Range(0f, 1f)] private float volume = 0.5f;

        private AudioSource _source;
        private AudioClip[] _clips;
        private AudioClip[] _loopClips;
        private AudioSource[] _loops;
        private float _scale = 1f;

        /// <summary>M8: the "sound effects" volume from the settings (0–1), on top of the component's own volume.</summary>
        public void SetVolumeScale(float scale)
        {
            _scale = Mathf.Clamp01(scale);
            if (_loops != null)
            {
                foreach (var src in _loops)
                {
                    src.volume = volume * 0.5f * _scale;
                }
            }
        }

        public void Play(SfxKind kind) => Play(kind, 1f);

        /// <summary>
        /// M12: plays with an extra volume factor (the scanner has its own volume setting).
        /// M17: through the bus of the effect: pooled voices, a per-bus limit (a new sound steals the lowest-priority,
        /// oldest voice of its bus, never an alarm), the bus gain, the vacuum low-pass, and ducking for alarms and radio.
        /// </summary>
        public void Play(SfxKind kind, float extraVolume) => PlayExact(kind, extraVolume, 0f);

        /// <summary>Like <see cref="Play(SfxKind, float)"/> with a pitch of the caller's choice (a rising series); 0 = the usual small variation.</summary>
        public void PlayExact(SfxKind kind, float extraVolume, float pitch)
        {
            EnsureClips();
            var rec = _recorded[(int)kind];
            var clip = rec != null && rec.Length > 0 ? rec[_plays % rec.Length] : _clips[(int)kind];
            if (clip == null)
            {
                return;
            }

            // owner requirement 2: the same sound started again within a few milliseconds would only stack into a volume spike
            _lastStart ??= new float[_clips.Length];
            float now = Time.unscaledTime;
            if (now - _lastStart[(int)kind] < AudioMix.MinRepeatSeconds && _lastStart[(int)kind] > 0f)
            {
                Merged++;
                if (AudioMix.Ducks(kind))
                {
                    AudioMix.RequestDuck(clip.length); // the merged repeat still keeps the music down for its whole length
                }

                return;
            }

            _lastStart[(int)kind] = now;
            var bus = AudioMix.BusOf(kind);
            int priority = AudioMix.PriorityOf(kind);
            var voice = TakeVoice(bus, priority);
            if (voice < 0)
            {
                Dropped++;
                return; // the bus is full of more important sounds
            }

            var v = _voices[voice];
            v.Bus = bus;
            v.Priority = priority;
            v.Started = Time.unscaledTime;
            v.Base = volume * Mathf.Clamp01(extraVolume);
            v.Source.clip = clip;
            _plays++;
            v.Source.pitch = pitch > 0f ? pitch : AudioMix.PitchVariation(kind, _plays); // owner requirement 2: no machine-gun repetition
            v.Source.volume = v.Base * AudioMix.Gain(bus);
            v.Filter.cutoffFrequency = AudioMix.CutoffHz(bus, InAir);
            v.Source.Play();
            LastBus = bus;
            if (AudioMix.Ducks(kind))
            {
                AudioMix.RequestDuck(clip.length);
            }
        }

        private sealed class Voice
        {
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public AudioBus Bus;
            public int Priority;
            public float Started;
            public float Base;
        }

        private float[] _lastStart;
        private int _plays;

        /// <summary>Tests: repeats merged into the sound already playing (started within <see cref="AudioMix.MinRepeatSeconds"/>).</summary>
        public int Merged { get; private set; }

        private const int VoiceCount = 24;
        private Voice[] _voices;

        /// <summary>M17: the listener is in a pressurised room (capsule, ship): no vacuum low-pass.</summary>
        public bool InAir { get; set; } = true;

        /// <summary>Tests: sounds refused because their bus was full of more important ones.</summary>
        public int Dropped { get; private set; }

        public AudioBus LastBus { get; private set; }

        /// <summary>Tests: voices playing on a bus right now.</summary>
        public int Playing(AudioBus bus)
        {
            int n = 0;
            if (_voices != null)
            {
                foreach (var v in _voices)
                {
                    n += v.Source.isPlaying && v.Bus == bus ? 1 : 0;
                }
            }

            return n;
        }

        private int TakeVoice(AudioBus bus, int priority)
        {
            EnsureVoices();
            int free = -1, onBus = 0, victim = -1;
            for (int i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                if (!v.Source.isPlaying)
                {
                    free = free < 0 ? i : free;
                    continue;
                }

                if (v.Bus != bus)
                {
                    continue;
                }

                onBus++;
                // the victim: the least important, then the oldest
                if (victim < 0 || v.Priority > _voices[victim].Priority || (v.Priority == _voices[victim].Priority && v.Started < _voices[victim].Started))
                {
                    victim = i;
                }
            }

            int limit = AudioMix.VoiceLimit[(int)bus];
            if (onBus < limit && free >= 0)
            {
                return free;
            }

            if (victim >= 0 && _voices[victim].Priority >= priority && _voices[victim].Priority > 0)
            {
                _voices[victim].Source.Stop();
                return victim;
            }

            return -1;
        }

        private void EnsureVoices()
        {
            if (_voices != null)
            {
                return;
            }

            _voices = new Voice[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                var go = new GameObject("Voice" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                var lp = go.AddComponent<AudioLowPassFilter>();
                lp.cutoffFrequency = 22000f;
                _voices[i] = new Voice { Source = src, Filter = lp };
            }
        }

        private void Update()
        {
            AudioMix.Tick(Time.unscaledDeltaTime);
            UpdateBreath();
            if (_voices != null)
            {
                foreach (var v in _voices)
                {
                    if (v.Source.isPlaying)
                    {
                        v.Source.volume = v.Base * AudioMix.Gain(v.Bus);
                    }
                }
            }

            if (_loops != null)
            {
                float g = volume * 0.5f * AudioMix.Gain(AudioBus.Tools);
                float cut = AudioMix.CutoffHz(AudioBus.Tools, InAir);
                for (int i = 0; i < _loops.Length; i++)
                {
                    _loops[i].volume = g;
                    if (_loopFilters != null)
                    {
                        _loopFilters[i].cutoffFrequency = cut;
                    }
                }
            }
        }

        private AudioLowPassFilter[] _loopFilters;

        // ------------------------------------------------------------------ M17 suit: breathing

        private AudioSource _breath;

        /// <summary>M17: 0 calm … 1 laboured (oxygen warning): the breath in the helmet speeds up and gets louder.</summary>
        public float Strain { get; set; }

        /// <summary>Tests: the current breathing volume (0 inside a pressurised room).</summary>
        public float BreathVolume => _breath != null ? _breath.volume : 0f;

        private void UpdateBreath()
        {
            if (_breath == null)
            {
                var go = new GameObject("SuitBreath");
                go.transform.SetParent(transform, false);
                _breath = go.AddComponent<AudioSource>();
                _breath.playOnAwake = false;
                _breath.loop = true;
                _breath.spatialBlend = 0f;
                _breath.clip = Make("loop_suit_breath", 4f, t =>
                {
                    // inhale 0–1.4 s, short pause, exhale 1.8–3.4 s: filtered noise shaped by a soft envelope
                    float inhale = t < 1.4f ? Mathf.Sin(Mathf.PI * t / 1.4f) : 0f;
                    float exhale = t > 1.8f && t < 3.4f ? Mathf.Sin(Mathf.PI * (t - 1.8f) / 1.6f) : 0f;
                    float n = (Noise(t) + Noise(t + 0.00002f) + Noise(t + 0.00004f)) / 3f; // a crude low-pass
                    return n * (0.5f * inhale * inhale + 0.65f * exhale * exhale);
                });
                _breath.volume = 0f;
            }

            float strain = Mathf.Clamp01(Strain);
            float target = InAir ? 0f : volume * 0.22f * (0.7f + 0.6f * strain) * AudioMix.Gain(AudioBus.Ambience);
            _breath.volume = Mathf.MoveTowards(_breath.volume, target, Time.unscaledDeltaTime * 0.6f);
            _breath.pitch = Mathf.Lerp(1f, 1.45f, strain); // faster breathing when the oxygen runs low
            if (_breath.volume > 0.0005f && !_breath.isPlaying)
            {
                _breath.Play();
            }
            else if (_breath.volume <= 0.0005f && _breath.isPlaying)
            {
                _breath.Stop();
            }
        }

        /// <summary>Starts or stops a looping tool sound. Cheap to call every frame.</summary>
        public void SetLoop(SfxLoop loop, bool playing)
        {
            if (loop == SfxLoop.None)
            {
                return;
            }

            EnsureClips();
            if (_loops == null)
            {
                if (!playing)
                {
                    return;
                }

                _loops = new AudioSource[_loopClips.Length];
                _loopFilters = new AudioLowPassFilter[_loopClips.Length];
                for (int i = 0; i < _loops.Length; i++)
                {
                    var loopGo = new GameObject("Loop" + i);
                    loopGo.transform.SetParent(transform, false);
                    var src = loopGo.AddComponent<AudioSource>();
                    _loopFilters[i] = loopGo.AddComponent<AudioLowPassFilter>();
                    src.playOnAwake = false;
                    src.loop = true;
                    src.spatialBlend = 0f;
                    src.volume = volume * 0.5f * _scale;
                    src.clip = _recordedLoops != null && _recordedLoops[i] != null ? _recordedLoops[i] : _loopClips[i];
                    _loops[i] = src;
                }
            }

            var source = _loops[(int)loop];
            if (playing && !source.isPlaying)
            {
                Play(loop == SfxLoop.Graviton ? SfxKind.GravitonStart : SfxKind.ToolStart); // owner requirement 2: start → working loop → stop
                source.Play();
            }
            else if (!playing && source.isPlaying)
            {
                source.Stop();
                Play(loop == SfxLoop.Graviton ? SfxKind.GravitonStop : SfxKind.ToolStop);
            }
        }

        /// <summary>Tone of a working loop (1 = as recorded). Cheap to call every frame.</summary>
        public void SetLoopPitch(SfxLoop loop, float pitch)
        {
            if (loop != SfxLoop.None && _loops != null)
            {
                _loops[(int)loop].pitch = Mathf.Clamp(pitch, 0.3f, 2f);
            }
        }

        public float LoopPitch(SfxLoop loop) => loop != SfxLoop.None && _loops != null ? _loops[(int)loop].pitch : 1f;

        /// <summary>QA: the clip a kind plays (its first recording, else the synthesised one).</summary>
        public AudioClip ClipOf(SfxKind kind)
        {
            EnsureClips();
            var rec = _recorded[(int)kind];
            return rec != null && rec.Length > 0 ? rec[0] : _clips[(int)kind];
        }

        public bool IsLoopPlaying(SfxLoop loop) => loop != SfxLoop.None && _loops != null && _loops[(int)loop].isPlaying;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            EnsureClips();
        }

        private void EnsureClips()
        {
            if (_clips != null)
            {
                return;
            }

            // One clip per SfxKind (M1–M3, M6, M7); the looping tool sounds are kept apart.
            _clips = new AudioClip[System.Enum.GetValues(typeof(SfxKind)).Length];
            _clips[(int)SfxKind.Pickup] = Make("sfx_pickup", 0.14f, t => Tone(t, Mathf.Lerp(520f, 1040f, t / 0.14f)) * Env(t, 0.14f, 0.005f));
            _clips[(int)SfxKind.Recycle] = Make("sfx_recycle", 0.8f, t => (Noise(t) * 0.6f + Tone(t, Mathf.Lerp(180f, 60f, t / 0.8f)) * 0.4f) * Env(t, 0.8f, 0.02f));
            _clips[(int)SfxKind.Purchase] = Make("sfx_purchase", 0.45f, t => (Tone(t, 660f) + Tone(t, t < 0.15f ? 880f : 1320f)) * 0.5f * Env(t, 0.45f, 0.01f));
            _clips[(int)SfxKind.Warning] = Make("sfx_warning", 0.5f, t => Square(t, 440f) * 0.35f * (t % 0.25f < 0.12f ? 1f : 0f));
            _clips[(int)SfxKind.Click] = Make("sfx_click", 0.05f, t => Noise(t) * Env(t, 0.05f, 0.001f));
            _clips[(int)SfxKind.Death] = Make("sfx_death", 1.2f, t => Tone(t, Mathf.Lerp(300f, 50f, t / 1.2f)) * Env(t, 1.2f, 0.02f));
            _clips[(int)SfxKind.Denied] = Make("sfx_denied", 0.2f, t => Square(t, 140f) * 0.4f * Env(t, 0.2f, 0.005f));
            _clips[(int)SfxKind.CutDone] = Make("sfx_cut_done", 0.35f, t => (Noise(t) * 0.7f + Tone(t, Mathf.Lerp(900f, 300f, t / 0.35f)) * 0.3f) * Env(t, 0.35f, 0.002f));
            _clips[(int)SfxKind.WreckBreak] = Make("sfx_wreck_break", 1.4f, t => (Noise(t) * 0.5f + Tone(t, Mathf.Lerp(120f, 35f, t / 1.4f)) * 0.6f) * Env(t, 1.4f, 0.01f));
            _clips[(int)SfxKind.Geiger] = Make("sfx_geiger", 0.012f, t => Noise(t) * Env(t, 0.012f, 0.0005f));
            _clips[(int)SfxKind.StormAlarm] = Make("sfx_storm_alarm", 1.2f, t => Tone(t, t % 0.6f < 0.3f ? 620f : 470f) * 0.4f * Env(t, 1.2f, 0.01f));
            _clips[(int)SfxKind.SuitHit] = Make("sfx_suit_hit", 0.18f, t => (Noise(t) * 0.6f + Tone(t, 95f) * 0.5f) * Env(t, 0.18f, 0.002f));

            _clips[(int)SfxKind.Radio] = Make("sfx_radio", 0.55f, t => (Tone(t, t < 0.12f ? 1250f : t < 0.24f ? 1650f : 0f) * 0.35f + Noise(t) * 0.12f) * Env(t, 0.55f, 0.004f));
            _clips[(int)SfxKind.BlackBox] = Make("sfx_black_box", 0.9f, t => (Tone(t, 523f) * 0.3f + Tone(t, t < 0.3f ? 659f : 784f) * 0.3f + Noise(t) * 0.05f) * Env(t, 0.9f, 0.01f));
            _clips[(int)SfxKind.Ending] = Make("sfx_ending", 3f, t => (Tone(t, 262f) + Tone(t, 330f) * Mathf.Clamp01(t - 0.5f) + Tone(t, 392f) * Mathf.Clamp01(t - 1f) + Tone(t, 523f) * Mathf.Clamp01(t - 1.5f)) * 0.18f * Env(t, 3f, 0.2f));

            // A12 hatch: a short clack of the bolts, then a filtered servo whirr that rises and settles; the lock is a
            // low thump with a short air hiss (same synthetic palette as the other effects).
            _clips[(int)SfxKind.HatchMotor] = Make("sfx_hatch_motor", 1.15f, t =>
                (t < 0.06f ? Noise(t) * 0.6f * Env(t, 0.06f, 0.001f) : 0f)
                + (Square(t, Mathf.Lerp(95f, 140f, Mathf.Clamp01(t / 0.6f))) * 0.1f + Tone(t, Mathf.Lerp(190f, 280f, Mathf.Clamp01(t / 0.6f))) * 0.18f)
                  * Mathf.Clamp01((t - 0.12f) / 0.1f) * Mathf.Clamp01((1.15f - t) / 0.25f));
            _clips[(int)SfxKind.HatchLock] = Make("sfx_hatch_lock", 0.6f, t =>
                Tone(t, Mathf.Lerp(90f, 45f, t / 0.25f)) * 0.7f * Env(t, 0.25f, 0.002f)
                + Noise(t) * 0.35f * Env(t, 0.05f, 0.001f)
                + Noise(t) * 0.12f * Mathf.Clamp01((t - 0.12f) / 0.05f) * Mathf.Clamp01((0.6f - t) / 0.4f));

            // M12: scanner and lab. The pulse is a filtered rising sweep with a shimmer on top, not a beep.
            _clips[(int)SfxKind.ScanPulse] = Make("sfx_scan_pulse", 1.1f, t =>
                (Tone(t, Mathf.Lerp(220f, 660f, Mathf.Sqrt(t / 1.1f))) * 0.28f + Tone(t, Mathf.Lerp(440f, 1320f, Mathf.Sqrt(t / 1.1f))) * 0.12f * Tone(t, 9f)
                 + Noise(t) * 0.04f) * Mathf.Clamp01(t / 0.04f) * Mathf.Pow(Mathf.Clamp01(1f - t / 1.1f), 1.6f));
            _clips[(int)SfxKind.ScanPing] = Make("sfx_scan_ping", 0.35f, t => (Tone(t, 1760f) * 0.25f + Tone(t, 2637f) * 0.1f) * Env(t, 0.35f, 0.003f));
            _clips[(int)SfxKind.ComponentFound] = Make("sfx_component_found", 0.6f, t => (Tone(t, t < 0.1f ? 784f : 1046f) * 0.3f + Tone(t, 1568f) * 0.08f + Noise(t) * 0.03f) * Env(t, 0.6f, 0.004f));
            _clips[(int)SfxKind.ResearchDone] = Make("sfx_research_done", 1.1f, t =>
                (Tone(t, 523f) * 0.25f + Tone(t, 659f) * 0.25f * Mathf.Clamp01((t - 0.12f) * 30f) + Tone(t, 988f) * 0.22f * Mathf.Clamp01((t - 0.26f) * 30f)) * Env(t, 1.1f, 0.01f));

            // M13: equipment. Mechanical, never weapon-like: pneumatic thumps, clanks, motor whines, rustles.
            _clips[(int)SfxKind.WinchFire] = Make("sfx_winch_fire", 0.45f, t =>
                (Noise(t) * 0.5f * Env(t, 0.08f, 0.001f) + Tone(t, Mathf.Lerp(160f, 70f, t / 0.12f)) * 0.5f * Env(t, 0.14f, 0.002f)
                 + Tone(t, Mathf.Lerp(1800f, 600f, t / 0.45f)) * 0.06f * Env(t, 0.45f, 0.01f)));
            _clips[(int)SfxKind.WinchAttach] = Make("sfx_winch_attach", 0.3f, t => (Tone(t, 1240f) * 0.2f + Tone(t, 1860f) * 0.12f + Noise(t) * 0.25f) * Env(t, 0.3f, 0.001f));
            _clips[(int)SfxKind.WinchDetach] = Make("sfx_winch_detach", 0.5f, t => (Tone(t, Mathf.Lerp(420f, 180f, t / 0.5f)) * 0.35f * (0.6f + 0.4f * Tone(t, 23f)) + Noise(t) * 0.08f) * Env(t, 0.5f, 0.002f));
            _clips[(int)SfxKind.NetFire] = Make("sfx_net_fire", 0.4f, t =>
                (Noise(t) * 0.4f * Env(t, 0.06f, 0.001f) + Noise(t) * 0.3f * Env(Mathf.Max(0f, t - 0.09f), 0.06f, 0.001f) * (t > 0.09f ? 1f : 0f)
                 + Tone(t, 95f) * 0.3f * Env(t, 0.2f, 0.003f)));
            _clips[(int)SfxKind.NetCatch] = Make("sfx_net_catch", 0.5f, t => Noise(t) * 0.35f * (0.5f + 0.5f * Tone(t, 31f)) * Env(t, 0.5f, 0.02f));
            _clips[(int)SfxKind.ShredDone] = Make("sfx_shred_done", 0.6f, t =>
                (Noise(t) * 0.5f * Env(t, 0.3f, 0.003f) + Tone(t, Mathf.Lerp(80f, 45f, t / 0.6f)) * 0.55f * Env(Mathf.Max(0f, t - 0.25f), 0.35f, 0.005f) * (t > 0.25f ? 1f : 0f)));
            _clips[(int)SfxKind.Deploy] = Make("sfx_deploy", 0.9f, t =>
                (Square(t, Mathf.Lerp(110f, 160f, Mathf.Clamp01(t / 0.4f))) * 0.08f + Tone(t, 220f) * 0.25f * Mathf.Clamp01((t - 0.3f) / 0.3f)) * Env(t, 0.9f, 0.02f));

            // M16: the PDA projector. Quiet and short: it is opened often, it must never tire the ear.
            _clips[(int)SfxKind.PdaOpen] = Make("sfx_pda_open", 0.42f, t =>
                (Noise(t) * 0.25f * Env(t, 0.03f, 0.001f)
                 + (Tone(t, Mathf.Lerp(520f, 1180f, Mathf.Sqrt(t / 0.42f))) * 0.16f + Tone(t, Mathf.Lerp(1040f, 2360f, Mathf.Sqrt(t / 0.42f))) * 0.05f)
                 * Mathf.Clamp01((t - 0.04f) / 0.06f)) * Mathf.Pow(Mathf.Clamp01(1f - t / 0.42f), 1.3f));
            _clips[(int)SfxKind.PdaClose] = Make("sfx_pda_close", 0.32f, t =>
                (Tone(t, Mathf.Lerp(1100f, 480f, t / 0.26f)) * 0.14f * Mathf.Clamp01(1f - t / 0.26f)
                 + (t > 0.24f ? Noise(t) * 0.22f * Env(t - 0.24f, 0.05f, 0.001f) : 0f)) * Mathf.Clamp01(t / 0.01f));

            _clips[(int)SfxKind.LeverPull] = Make("sfx_lever_pull", 0.7f, t =>
                (t < 0.45f && (t * 22f) % 1f < 0.12f ? Noise(t) * 0.35f : 0f)
                + (t > 0.48f ? (Tone(t, Mathf.Lerp(110f, 60f, (t - 0.48f) / 0.2f)) * 0.6f + Noise(t) * 0.3f) * Env(t - 0.48f, 0.22f, 0.002f) : 0f));

            // owner requirement 2: tool phases — a short motor spin-up and a falling wind-down with a relay click
            _clips[(int)SfxKind.ToolStart] = Make("sfx_tool_start", 0.22f, t =>
                (Square(t, Mathf.Lerp(70f, 220f, t / 0.22f)) * 0.08f + Tone(t, Mathf.Lerp(140f, 440f, t / 0.22f)) * 0.14f) * Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((0.22f - t) / 0.05f));
            _clips[(int)SfxKind.ToolStop] = Make("sfx_tool_stop", 0.3f, t =>
                Tone(t, Mathf.Lerp(420f, 90f, t / 0.26f)) * 0.12f * Mathf.Clamp01(1f - t / 0.26f)
                + (t > 0.26f ? Noise(t) * 0.18f * Env(t - 0.26f, 0.04f, 0.001f) : 0f));
            // full pass C: a soft boot thud on metal (fallback when the recorded steps are absent or -sc-sfx-synth)
            _clips[(int)SfxKind.Footstep] = Make("sfx_footstep", 0.14f, t =>
                (Tone(t, Mathf.Lerp(150f, 70f, t / 0.12f)) * 0.3f + Noise(t) * 0.12f) * Env(t, 0.1f, 0.003f));
            _clips[(int)SfxKind.MailChime] = Make("sfx_mail_chime", 0.6f, t =>
                Tone(t, 988f) * 0.12f * Env(t, 0.28f, 0.006f)
                + (t > 0.16f ? Tone(t, 1319f) * 0.10f * Env(t - 0.16f, 0.42f, 0.006f) : 0f));

            // V2 tools: each one is recognised with closed eyes. Low bodies, because outside only what the suit carries is heard (4.2 kHz).
            _clips[(int)SfxKind.ToolMiss] = Make("sfx_tool_miss", 0.16f, t =>
                (Noise(t) * 0.30f * Env(t, 0.03f, 0.001f) + Tone(t, 1150f) * 0.10f * Env(t, 0.05f, 0.001f)
                 + (t > 0.07f ? Noise(t) * 0.14f * Env(t - 0.07f, 0.05f, 0.001f) : 0f)));
            _clips[(int)SfxKind.PhaseShot] = Make("sfx_phase_shot", 1.15f, t =>
            {
                const float charge = 0.14f; // V2Root.PhaseChargeSeconds
                if (t < charge)
                {
                    float c = t / charge;
                    return (Sweep(t, 180f, 900f, charge) * 0.22f + Noise(t) * 0.06f) * c * c;
                }

                float u = t - charge;
                return Sweep(u, 95f, 34f, 0.5f) * 0.75f * Env(u, 1f, 0.004f) + Tone(u, 142f) * 0.16f * Env(u, 0.6f, 0.004f) + Noise(t) * 0.18f * Env(u, 0.12f, 0.002f);
            });
            _clips[(int)SfxKind.RelayShot] = Make("sfx_relay_shot", 0.95f, t =>
            {
                const float charge = 0.16f, shot = 0.22f; // V2Root.RelayChargeSeconds: 0.06 s of silence before the shot
                if (t < charge)
                {
                    float c = t / charge;
                    return (Sweep(t, 300f, 1500f, charge) * 0.24f + Sweep(t, 450f, 2250f, charge) * 0.10f) * c * Mathf.Clamp01((charge - t) / 0.01f);
                }

                if (t < shot)
                {
                    return 0f;
                }

                float u = t - shot;
                return Sweep(u, 1700f, 210f, 0.22f) * 0.42f * Env(u, 0.5f, 0.001f) + Tone(u, 70f) * 0.35f * Env(u, 0.3f, 0.002f)
                       + Noise(t) * 0.25f * Env(u, 0.05f, 0.001f) + Tone(u, 420f) * 0.05f * Env(u, 0.7f, 0.02f);
            });
            _clips[(int)SfxKind.GravitonStart] = Make("sfx_graviton_start", 0.55f, t =>
                (Sweep(t, 28f, 74f, 0.55f) * 0.5f + Sweep(t, 56f, 148f, 0.55f) * 0.22f + Noise(t) * 0.04f) * Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((0.55f - t) / 0.12f));
            _clips[(int)SfxKind.GravitonStop] = Make("sfx_graviton_stop", 0.9f, t =>
                (Sweep(t, 78f, 24f, 0.9f) * 0.5f + Sweep(t, 156f, 48f, 0.9f) * 0.2f) * Mathf.Clamp01(t / 0.02f) * Mathf.Pow(Mathf.Clamp01(1f - t / 0.9f), 1.4f));
            _clips[(int)SfxKind.BackpackFull] = Make("sfx_backpack_full", 0.42f, t =>
                Tone(t, 660f) * 0.22f * Env(t, 0.2f, 0.004f) + (t > 0.15f ? Tone(t, 440f) * 0.26f * Env(t - 0.15f, 0.27f, 0.004f) : 0f));

            _clips[(int)SfxKind.Deposit] = Make("sfx_deposit", 1.25f, t =>
            {
                float rollers = Mathf.Clamp01((t - 0.08f) / 0.12f) * Mathf.Clamp01((0.72f - t) / 0.22f) * (0.7f + 0.3f * Tone(t, 24f));
                return Sweep(t, 130f, 48f, 0.18f) * 0.55f * Env(t, 0.26f, 0.003f) + Noise(t) * 0.16f * Env(t, 0.05f, 0.001f)
                       + (Sweep(t, 150f, 430f, 0.7f) * 0.16f + Sweep(t, 300f, 860f, 0.7f) * 0.07f + Noise(t) * 0.07f) * rollers
                       + (t > 0.58f ? (Tone(t, 659f) * 0.20f + Tone(t, 1318f) * 0.05f) * Env(t - 0.58f, 0.4f, 0.006f) : 0f)
                       + (t > 0.72f ? (Tone(t, 988f) * 0.22f + Tone(t, 1976f) * 0.04f) * Env(t - 0.72f, 0.53f, 0.006f) : 0f);
            });

            // Loops: whole number of periods so they repeat without clicks.
            _loopClips = new AudioClip[6];
            _loopClips[(int)SfxLoop.Cutter] = Make("loop_cutter", 0.5f, t => (Noise(t) * 0.35f + Square(t, 220f) * 0.12f) * (0.8f + 0.2f * Tone(t, 16f)));
            _loopClips[(int)SfxLoop.Magnet] = Make("loop_magnet", 0.5f, t => (Tone(t, 110f) * 0.4f + Tone(t, 220f) * 0.15f) * (0.75f + 0.25f * Tone(t, 4f)));
            _loopClips[(int)SfxLoop.WinchReel] = Make("loop_winch_reel", 0.5f, t => (Square(t, 180f) * 0.08f + Tone(t, 360f) * 0.18f + Noise(t) * 0.05f) * (0.8f + 0.2f * Tone(t, 12f)));
            _loopClips[(int)SfxLoop.Gravity] = Make("loop_gravity", 1f, t => (Tone(t, 55f) * 0.45f + Tone(t, 110f) * 0.2f + Tone(t, 880f) * 0.04f * Tone(t, 3f)) * (0.7f + 0.3f * Tone(t, 2f)));
            _loopClips[(int)SfxLoop.Shredder] = Make("loop_shredder", 0.5f, t => (Noise(t) * 0.4f * (0.6f + 0.4f * Square(t, 18f)) + Square(t, 70f) * 0.1f) * 0.8f);
            _loopClips[(int)SfxLoop.Graviton] = Make("loop_graviton", 1f, t => (Tone(t, 55f) * 0.5f + Tone(t, 110f) * 0.28f + Tone(t, 165f) * 0.1f) * (0.75f + 0.25f * Tone(t, 3f)));
            LoadRecorded();
        }

        /// <summary>Full pass B: the command line flag <c>-sc-sfx-synth</c> keeps the synthesised sounds only (A/B listening).</summary>
        public static bool RecordedEnabled = !System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-sc-sfx-synth");

        private AudioClip[][] _recorded;
        private AudioClip[] _recordedLoops;

        private AudioSource _vent;
        private AudioSource _engine;

        /// <summary>Tests: the ambience beds that are playing right now.</summary>
        public bool VentPlaying => _vent != null && _vent.isPlaying;

        public bool EnginePlaying => _engine != null && _engine.isPlaying;

        /// <summary>
        /// Owner requirement 2 (full pass B): recorded ambience beds — the ventilation hum of a pressurised room (capsule
        /// cabin, ship) and the capsule engine while the autopilot flies. Quiet, on the effects volume; silent without the
        /// recorded files (Resources/Sfx/Amb_Vent, Amb_Engine). Cheap to call every frame.
        /// </summary>
        public void SetAmbience(bool inAir, bool traveling)
        {
            EnsureClips();
            _vent = Bed(_vent, "Amb_Vent", inAir, 0.22f);
            _engine = Bed(_engine, "Amb_Engine", traveling, 0.35f);
        }

        private AudioSource Bed(AudioSource src, string folder, bool on, float level)
        {
            if (src == null)
            {
                if (!on || !RecordedEnabled)
                {
                    return null;
                }

                var clips = Resources.LoadAll<AudioClip>("Sfx/" + folder);
                if (clips == null || clips.Length == 0)
                {
                    return null;
                }

                var go = new GameObject(folder);
                go.transform.SetParent(transform, false);
                src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = true;
                src.spatialBlend = 0f;
                src.clip = clips[0];
            }

            src.volume = volume * level * _scale;
            if (on && !src.isPlaying)
            {
                src.Play();
            }
            else if (!on && src.isPlaying)
            {
                src.Stop();
            }

            return src;
        }

        /// <summary>
        /// Full pass C: the owner's A/B listening board (-sc-sfx-ab): plays the synthesised clip or the recorded variant
        /// <paramref name="variant"/> of a kind directly (no bus limits, no merging). Returns the clip name, or null.
        /// </summary>
        public string PlayForComparison(SfxKind kind, bool recorded, int variant)
        {
            EnsureClips();
            AudioClip clip;
            if (recorded)
            {
                var set = Resources.LoadAll<AudioClip>("Sfx/" + kind);
                if (set == null || set.Length == 0)
                {
                    return null;
                }

                System.Array.Sort(set, (a, b) => string.CompareOrdinal(a.name, b.name));
                clip = set[Mathf.Abs(variant) % set.Length];
            }
            else
            {
                clip = _clips[(int)kind];
            }

            if (clip == null)
            {
                return null;
            }

            _source = _source != null ? _source : GetComponent<AudioSource>();
            _source.PlayOneShot(clip, volume * AudioMix.Gain(AudioMix.BusOf(kind)));
            return clip.name;
        }

        /// <summary>Recorded files available for a kind in Resources (whatever -sc-sfx-synth says).</summary>
        public static int RecordedFiles(SfxKind kind) => Resources.LoadAll<AudioClip>("Sfx/" + kind).Length;

        /// <summary>Tests: recorded variants loaded for a kind (0 = the synthesised clip is used).</summary>
        public int RecordedCount(SfxKind kind)
        {
            EnsureClips();
            return _recorded[(int)kind]?.Length ?? 0;
        }

        /// <summary>
        /// Full pass B: recorded CC0 sounds (Kenney "Sci-Fi Sounds" and "Interface Sounds", Resources/Sfx/&lt;SfxKind&gt;/ and
        /// Resources/Sfx/Loop_&lt;SfxLoop&gt;/) replace the synthesised clip of their kind; several files = variants played in turn.
        /// Kinds without files (alarms, radio, mail chime, ending, scan ping) keep their designed synthetic signal. The
        /// recorded clips are assets: they are never destroyed with the component (only the generated ones are).
        /// </summary>
        private void LoadRecorded()
        {
            _recorded = new AudioClip[_clips.Length][];
            _recordedLoops = new AudioClip[_loopClips.Length];
            if (!RecordedEnabled)
            {
                return;
            }

            foreach (SfxKind k in System.Enum.GetValues(typeof(SfxKind)))
            {
                var found = Resources.LoadAll<AudioClip>("Sfx/" + k);
                if (found != null && found.Length > 0)
                {
                    System.Array.Sort(found, (a, b) => string.CompareOrdinal(a.name, b.name));
                    _recorded[(int)k] = found;
                }
            }

            foreach (SfxLoop l in System.Enum.GetValues(typeof(SfxLoop)))
            {
                if (l == SfxLoop.None)
                {
                    continue;
                }

                var found = Resources.LoadAll<AudioClip>("Sfx/Loop_" + l);
                if (found != null && found.Length > 0)
                {
                    _recordedLoops[(int)l] = found[0];
                }
            }

            // the same character, played lower and heavier (V2Root.HumPitch)
            _recordedLoops[(int)SfxLoop.Graviton] ??= _recordedLoops[(int)SfxLoop.Gravity];
        }

        /// <summary>M11: the generated clips (about 2 MB) are freed with the component (every PlayMode test made new ones).</summary>
        private void OnDestroy()
        {
            foreach (var set in new[] { _clips, _loopClips })
            {
                if (set == null)
                {
                    continue;
                }

                foreach (var clip in set)
                {
                    if (clip != null)
                    {
                        Destroy(clip);
                    }
                }
            }

            _clips = null;
            _loopClips = null;
        }

        private static AudioClip Make(string name, float seconds, System.Func<float, float> wave)
        {
            int samples = Mathf.CeilToInt(seconds * SampleRate);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                data[i] = Mathf.Clamp(wave(i / (float)SampleRate), -1f, 1f);
            }

            var clip = AudioClip.Create(name, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float Tone(float t, float freq) => Mathf.Sin(2f * Mathf.PI * freq * t);
        /// <summary>A tone gliding evenly from one frequency to another (phase summed, so the end frequency is the one asked for).</summary>
        private static float Sweep(float t, float from, float to, float seconds)
        {
            float u = Mathf.Min(t, seconds);
            float phase = from * u + (to - from) * u * u / (2f * seconds) + to * (t - u);
            return Mathf.Sin(2f * Mathf.PI * phase);
        }

        private static float Square(float t, float freq) => Mathf.Sign(Mathf.Sin(2f * Mathf.PI * freq * t));

        private static float Noise(float t)
        {
            unchecked
            {
                uint x = (uint)(t * SampleRate) * 747796405u + 2891336453u;
                x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
                return ((x >> 22) ^ x) / (float)uint.MaxValue * 2f - 1f;
            }
        }

        private static float Env(float t, float length, float attack)
        {
            float a = Mathf.Clamp01(t / attack);
            float r = Mathf.Clamp01(1f - t / length);
            return a * r * r;
        }
    }
}
