using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>The capsule's burn chamber: unloads the whole cargo hold for credits and fuel.</summary>
    public sealed class IncineratorStation : MonoBehaviour, IInteractable
    {
        [SerializeField] private Light glow;
        [SerializeField] private float pulseSeconds = 0.6f;

        private float _pulseTimer;
        private float _baseIntensity;

        public void Setup(Light glowLight)
        {
            glow = glowLight;
            _baseIntensity = glow != null ? glow.intensity : 0f;
        }

        public bool CanInteract(GameRoot root) => root != null && root.Session != null;

        public string GetPrompt(GameRoot root)
        {
            if (root.Session.Inventory.IsEmpty)
            {
                return UiText.IncineratorEmptyPrompt;
            }

            return UiText.IncineratorPrompt(root.Session.Inventory.UsedUnits);
        }

        public void Interact(GameRoot root)
        {
            if (root.RecycleCarried().Success)
            {
                _pulseTimer = pulseSeconds;
                // Art pass A7: flash, embers and smoke out of the mouth (local -Z).
                ArtFx.Instance?.Incinerate(transform.position - transform.forward * 0.4f, -transform.forward);
            }
        }

        private void Awake()
        {
            if (glow != null)
            {
                _baseIntensity = glow.intensity;
            }
        }

        private void Update()
        {
            if (glow == null)
            {
                return;
            }

            if (_pulseTimer > 0f)
            {
                _pulseTimer -= Time.deltaTime;
                float k = Mathf.Clamp01(_pulseTimer / pulseSeconds);
                glow.intensity = _baseIntensity * (1f + 6f * k);
            }
            else
            {
                glow.intensity = _baseIntensity * (0.85f + 0.15f * Mathf.Sin(Time.time * 3f));
            }
        }
    }
}
