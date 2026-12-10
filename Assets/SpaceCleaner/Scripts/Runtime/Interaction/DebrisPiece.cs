using System.Collections;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Visual for one piece of debris. Holds only its id; whether it is collectable is decided by
    /// the <see cref="GameSession"/> ledger, never by this component.
    /// </summary>
    public sealed class DebrisPiece : MonoBehaviour, IInteractable
    {
        [SerializeField] private int debrisId = -1;

        private Collider _collider;
        private Coroutine _flight;
        private Vector3 _homePosition;
        private Quaternion _homeRotation;
        private Vector3 _homeScale;
        private Vector3 _spin;

        public int DebrisId => debrisId;

        /// <summary>True while the piece is flying into the suit.</summary>
        public bool IsBeingCollected => _flight != null;

        public void Setup(int id, Vector3 spinDegreesPerSecond)
        {
            debrisId = id;
            _spin = spinDegreesPerSecond;
            var t = transform;
            _homePosition = t.localPosition;
            _homeRotation = t.localRotation;
            _homeScale = t.localScale;
            _collider = GetComponent<Collider>();
        }

        public bool CanInteract(GameRoot root)
        {
            return root != null && root.Session != null && !IsBeingCollected
                && root.Session.Ledger.IsValidId(debrisId)
                && root.Session.Ledger.GetLocation(debrisId) == DebrisLocation.World;
        }

        public string GetPrompt(GameRoot root)
        {
            string name = root != null ? root.GetDebrisDisplayName(debrisId) : string.Empty;
            if (root != null && root.Session != null && !root.Session.Inventory.CanFit(root.Session.Ledger.GetUnits(debrisId)))
            {
                return UiText.InventoryFullPrompt(name);
            }

            return UiText.CollectPrompt(name);
        }

        public void Interact(GameRoot root) => root.TryCollectDebris(debrisId);

        /// <summary>Tumbles slowly in place. Called by <see cref="DebrisField"/> for all visible pieces.</summary>
        public void Spin(float deltaTime)
        {
            if (!IsBeingCollected)
            {
                transform.Rotate(_spin * deltaTime, Space.Self);
            }
        }

        /// <summary>Flies the piece into the player and hides it.</summary>
        public void PlayCollected(Transform target, float seconds)
        {
            if (_collider != null)
            {
                _collider.enabled = false;
            }

            if (!gameObject.activeInHierarchy || seconds <= 0f || target == null)
            {
                gameObject.SetActive(false);
                return;
            }

            _flight = StartCoroutine(FlyTo(target, seconds));
        }

        /// <summary>Puts the piece back where it was generated (death returns carried debris).</summary>
        public void ResetToHome()
        {
            if (_flight != null)
            {
                StopCoroutine(_flight);
                _flight = null;
            }

            var t = transform;
            t.localPosition = _homePosition;
            t.localRotation = _homeRotation;
            t.localScale = _homeScale;
            if (_collider != null)
            {
                _collider.enabled = true;
            }

            gameObject.SetActive(true);
        }

        private IEnumerator FlyTo(Transform target, float seconds)
        {
            var t = transform;
            Vector3 start = t.position;
            Vector3 startScale = t.localScale;
            float elapsed = 0f;
            while (elapsed < seconds && target != null)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / seconds);
                float eased = k * k * (3f - 2f * k);
                Vector3 end = target.position - target.up * 0.35f;
                t.position = Vector3.LerpUnclamped(start, end, eased);
                t.localScale = startScale * Mathf.Lerp(1f, 0.1f, eased);
                t.Rotate(_spin * (Time.deltaTime * 8f), Space.Self);
                yield return null;
            }

            _flight = null;
            gameObject.SetActive(false);
        }
    }
}
