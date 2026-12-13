using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Keeps a centred rect at the parent's width, but never wider than <see cref="MaxAspect"/> × its height.</summary>
    public sealed class AspectBand : MonoBehaviour
    {
        /// <summary>Same limit as the helmet HUD (2.4 ≈ 21:9).</summary>
        public const float MaxAspect = 2.4f;

        private RectTransform _rect;
        private Vector2 _lastParent = new Vector2(-1f, -1f);

        private void OnEnable()
        {
            _rect = (RectTransform)transform;
            Apply();
        }

        private void LateUpdate() => Apply();

        private void Apply()
        {
            var parent = _rect != null ? _rect.parent as RectTransform : null;
            if (parent == null)
            {
                return;
            }

            var size = parent.rect.size;
            if (size == _lastParent)
            {
                return;
            }

            _lastParent = size;
            _rect.sizeDelta = new Vector2(Mathf.Min(size.x, size.y * MaxAspect), 0f);
        }
    }
}
