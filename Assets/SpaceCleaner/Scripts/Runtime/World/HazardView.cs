using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M6: makes the hazards of the sector the player is in visible and audible. The rules (dose,
    /// stream timetable, oxygen loss) live in the session; this component only shows them:
    /// darkness dims the sun and the ambient light; a debris stream is a hail of fast streaks around
    /// the player; radiation clicks like a Geiger counter. Created at runtime by <see cref="GameRoot"/>.
    /// </summary>
    public sealed class HazardView : MonoBehaviour
    {
        private const int StreakCount = 90;
        private const float StreakSpeed = 45f;
        private const float StreakArea = 40f;

        private GameRoot _root;
        private Light _sun;
        private float _sunBase = -1f;
        private Color _ambientBase;
        private bool _ambientCaptured;
        private float _darkness;
        private Transform[] _streaks;
        private Vector3 _streamDirection = new Vector3(0.8f, -0.15f, 0.55f).normalized;
        private float _geigerTimer;
        private float _hitTimer;

        /// <summary>Current light factor (1 = full sun). Tests read it.</summary>
        public float LightFactor => 1f - 0.85f * _darkness;

        /// <summary>M12: where debris streams fly to (the scanner marks where they come from).</summary>
        public Vector3 StreamDirection => _streamDirection;

        /// <summary>Streaks visible now (0 outside streams).</summary>
        public int ActiveStreaks { get; private set; }

        public void Bind(GameRoot root) => _root = root;

        private Mesh _streakMesh;
        private Material _streakMaterial;

        private void OnDestroy()
        {
            // Leave the scene as it was (tests build and destroy worlds many times).
            if (_sun != null && _sunBase >= 0f)
            {
                _sun.intensity = _sunBase;
            }

            if (_ambientCaptured)
            {
                RenderSettings.ambientLight = _ambientBase;
            }

            if (_streakMesh != null)
            {
                Destroy(_streakMesh);
            }

            if (_streakMaterial != null)
            {
                Destroy(_streakMaterial);
            }
        }

        private void Update()
        {
            var s = _root != null ? _root.Session : null;
            if (s == null || _root.Player == null)
            {
                return;
            }

            int sector = _root.CurrentSector;
            bool outside = !_root.PlayerInOxygenZone;
            UpdateDarkness(s.GetDarkness(sector));
            UpdateStream(s.GetStormState(sector), outside && !_root.IsPaused);
            UpdateGeiger(s, sector, outside);
            if (_root.Flashlight != null)
            {
                _root.Flashlight.SetRange(s.FlashlightRange, s.FlashlightTier);
            }
        }

        private void UpdateDarkness(float target)
        {
            if (_sun == null)
            {
                FindSun();
            }

            if (!_ambientCaptured)
            {
                _ambientBase = RenderSettings.ambientLight;
                _ambientCaptured = true;
            }

            _darkness = Mathf.MoveTowards(_darkness, target, Time.deltaTime * 0.35f);
            float k = LightFactor;
            if (_sun != null && _sunBase >= 0f)
            {
                _sun.intensity = _sunBase * k;
            }

            RenderSettings.ambientLight = _ambientBase * Mathf.Lerp(0.35f, 1f, k);
        }

        private void FindSun()
        {
            // The art pass adds extra directional lights (rim, Earth bounce); the sun is the one called "Sun".
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type == LightType.Directional && light.name == "Sun")
                {
                    _sun = light;
                    _sunBase = light.intensity;
                    return;
                }
            }
        }

        private void UpdateStream(StormState storm, bool outside)
        {
            int wanted = storm.Phase == StormPhase.Active ? StreakCount : storm.Phase == StormPhase.Warning ? StreakCount / 10 : 0;
            if (wanted > 0 && _streaks == null)
            {
                CreateStreaks();
            }

            ActiveStreaks = 0;
            if (_streaks == null)
            {
                return;
            }

            Vector3 center = _root.Player.transform.position;
            float dt = Time.deltaTime;
            for (int i = 0; i < _streaks.Length; i++)
            {
                var t = _streaks[i];
                bool on = i < wanted;
                if (t.gameObject.activeSelf != on)
                {
                    t.gameObject.SetActive(on);
                    if (on)
                    {
                        Respawn(t, center, true);
                    }
                }

                if (!on)
                {
                    continue;
                }

                ActiveStreaks++;
                t.position += _streamDirection * (StreakSpeed * dt);
                if (Vector3.Dot(t.position - center, _streamDirection) > StreakArea)
                {
                    Respawn(t, center, false);
                }
            }

            if (storm.Phase == StormPhase.Active && outside)
            {
                _hitTimer -= dt;
                if (_hitTimer <= 0f)
                {
                    _hitTimer = Random.Range(0.6f, 1.6f);
                    _root.PlaySound(SfxKind.SuitHit);
                }
            }
        }

        private void Respawn(Transform t, Vector3 center, bool anywhere)
        {
            Vector3 side = Vector3.Cross(_streamDirection, Vector3.up).normalized;
            Vector3 up = Vector3.Cross(side, _streamDirection);
            float along = anywhere ? Random.Range(-StreakArea, StreakArea) : -StreakArea;
            t.position = center + _streamDirection * along + side * Random.Range(-StreakArea, StreakArea) + up * Random.Range(-StreakArea * 0.6f, StreakArea * 0.6f);
            t.rotation = Quaternion.LookRotation(_streamDirection);
            float size = Random.Range(0.05f, 0.22f);
            t.localScale = new Vector3(size, size, size * Random.Range(8f, 18f));
        }

        private void CreateStreaks()
        {
            var mesh = _streakMesh = ProceduralMeshes.CreateDebris(0);
            var material = _streakMaterial = RuntimeMaterials.CreateLit("Stream_Mat", new Color(0.7f, 0.65f, 0.6f), new Color(1f, 0.45f, 0.2f) * 0.8f, 0.2f);
            _streaks = new Transform[StreakCount];
            for (int i = 0; i < StreakCount; i++)
            {
                var go = new GameObject("StreamStreak_" + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
                _streaks[i] = go.transform;
            }
        }

        private void UpdateGeiger(GameSession s, int sector, bool outside)
        {
            double rate = outside ? s.GetRadiationRate(sector) : 0;
            if (rate <= 0 || _root.IsPaused)
            {
                return;
            }

            // Clicks per second grow with the dose rate (0.008/s unshielded ≈ 10 clicks per second).
            float perSecond = Mathf.Clamp((float)(rate * 1250.0), 0.5f, 25f);
            _geigerTimer -= Time.deltaTime;
            if (_geigerTimer <= 0f)
            {
                _geigerTimer = Random.Range(0.3f, 1.7f) / perSecond;
                _root.PlaySound(SfxKind.Geiger);
            }
        }
    }
}
