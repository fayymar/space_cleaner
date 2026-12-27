using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass C (owner requirement 10): room acoustics. Unity reverb zones follow the listener: a small hard-walled
    /// cabin (short, bright early reflections), the ship's corridor (narrow metal tube) and its hall (a larger metal room).
    /// Open space and the vacuum stay dry (the vacuum low-pass of <see cref="AudioMix"/> still applies there). Sizes are
    /// the gameplay rooms of <see cref="PrototypeWorldBuilder"/>. Purely audio.
    /// </summary>
    public static class RoomAcoustics
    {
        public const string ZoneName = "ReverbZone";

        public static void Install(Transform capsule, Transform ship)
        {
            if (capsule != null)
            {
                Zone(capsule, "Cabin", new Vector3(0f, 0.1f, 0f), 2.2f, 3.6f, AudioReverbPreset.Bathroom, -900);
            }

            if (ship != null)
            {
                Zone(ship, "Corridor", new Vector3(0f, 1.5f, -4f), 2.5f, 4.5f, AudioReverbPreset.StoneCorridor, -600);
                var hall = ShipLayout.Of(ship);
                float k = hall.Length / PrototypeWorldBuilder.HallLength;
                Zone(ship, "Hall", hall.HallCenter, 7f * k, 11f * k, AudioReverbPreset.Hangar, -1100);
            }
        }

        private static void Zone(Transform parent, string name, Vector3 local, float min, float max, AudioReverbPreset preset, int room)
        {
            string n = ZoneName + "_" + name;
            if (parent.Find(n) != null)
            {
                return;
            }

            var go = new GameObject(n);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var z = go.AddComponent<AudioReverbZone>();
            z.reverbPreset = preset;
            if (preset != AudioReverbPreset.User)
            {
                z.reverbPreset = AudioReverbPreset.User;
                ApplyPreset(z, preset);
            }

            z.room = room;   // keep the reverb under the dry sound: it colours, it must not wash the effects out
            z.minDistance = min;
            z.maxDistance = max;
        }

        // the documented FMOD preset values the built-in presets use, so the level can be lowered on top of them
        private static void ApplyPreset(AudioReverbZone z, AudioReverbPreset p)
        {
            switch (p)
            {
                case AudioReverbPreset.Bathroom:
                    z.decayTime = 1.49f; z.decayHFRatio = 0.54f; z.reflections = -370; z.reflectionsDelay = 0.007f; z.reverb = 1030; z.reverbDelay = 0.011f; z.diffusion = 100f; z.density = 60f; z.roomHF = -1200;
                    break;
                case AudioReverbPreset.StoneCorridor:
                    z.decayTime = 2.7f; z.decayHFRatio = 0.79f; z.reflections = -1214; z.reflectionsDelay = 0.013f; z.reverb = 395; z.reverbDelay = 0.02f; z.diffusion = 100f; z.density = 100f; z.roomHF = -237;
                    break;
                default: // Hangar
                    z.decayTime = 10.05f * 0.25f; z.decayHFRatio = 0.23f; z.reflections = -602; z.reflectionsDelay = 0.02f; z.reverb = 198; z.reverbDelay = 0.03f; z.diffusion = 100f; z.density = 100f; z.roomHF = -1000;
                    break;
            }
        }
    }
}
