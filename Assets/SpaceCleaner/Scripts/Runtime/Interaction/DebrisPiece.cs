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

        // ------------------------------------------------------------------ M15.3 near-tier detail LOD

        private MeshRenderer _main;
        private Renderer[] _fragments;
        private int _detail = -1;
        private MeshFilter _filter;

        /// <summary>Full pass D (CPU): the piece's MeshFilter, cached (the highlighter reads it for every nearby piece
        /// every frame). Pooled pieces keep their component, only its mesh changes.</summary>
        public MeshFilter Filter => _filter != null ? _filter : (_filter = GetComponent<MeshFilter>());

        /// <summary>M15.3: 2 = model + fragments + shadow, 1 = model + shadow, 0 = model only (projected size decides).</summary>
        public int DetailLevel => _detail;

        /// <summary>
        /// Switches what a small piece costs to draw, never what it is: the model stays, so it can always be seen and
        /// picked up; only its tiny fragments and its shadow go when they would cover a few pixels. No allocation.
        /// </summary>
        public void SetDetail(int level)
        {
            if (level == _detail)
            {
                return;
            }

            if (_main == null)
            {
                _main = GetComponent<MeshRenderer>();
            }

            var cluster = transform.Find(DebrisCluster.ChildName);
            if (_fragments == null || (_fragments.Length == 0 && cluster != null))
            {
                _fragments = cluster != null ? cluster.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            }

            _detail = level;
            if (_main != null)
            {
                _main.shadowCastingMode = level >= 1 ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            if (cluster != null && cluster.gameObject.activeSelf != (level >= 2))
            {
                cluster.gameObject.SetActive(level >= 2);
            }
        }

        /// <summary>Pooled reuse: the next <see cref="SetDetail"/> re-reads the renderers and re-applies everything.</summary>
        public void ResetDetail()
        {
            _detail = -1;
            _fragments = null;
            var cluster = transform.Find(DebrisCluster.ChildName);
            if (cluster != null && !cluster.gameObject.activeSelf)
            {
                cluster.gameObject.SetActive(true);
            }
        }

        /// <summary>True while the piece is flying into the suit.</summary>
        public bool IsBeingCollected => _flight != null;

        /// <summary>True while a freshly cut-off wreck part drifts away from its wreck.</summary>
        public bool IsDrifting { get; private set; }

        /// <summary>Position the piece was generated at (and returns to after a death).</summary>
        public Vector3 HomeWorldPosition => transform.parent != null ? transform.parent.TransformPoint(_homePosition) : _homePosition;

        /// <summary>
        /// (Re)initialises the piece at its current transform, which becomes its home. Pooled pieces of
        /// streamed sectors call this every time they are reused, so any leftover flight is cancelled.
        /// </summary>
        public void Setup(int id, Vector3 spinDegreesPerSecond)
        {
            StopAllCoroutines();
            _flight = null;
            IsDrifting = false;
            debrisId = id;
            _spin = spinDegreesPerSecond;
            var t = transform;
            _homePosition = t.localPosition;
            _homeRotation = t.localRotation;
            _homeScale = t.localScale;
            _collider = GetComponent<Collider>();
            if (_collider != null)
            {
                _collider.enabled = true;
            }
        }

        public bool CanInteract(GameRoot root)
        {
            return root != null && root.Session != null && !IsBeingCollected && gameObject.activeInHierarchy
                && root.Session.Ledger.IsValidId(debrisId)
                && root.Session.Ledger.GetLocation(debrisId) == DebrisLocation.World;
        }

        public string GetPrompt(GameRoot root)
        {
            string name = root != null ? root.GetDebrisDisplayName(debrisId) : string.Empty;
            long units = root != null && root.Session != null ? root.Session.Ledger.GetUnits(debrisId) : 0;
            if (root != null && root.Session != null && !root.Session.Inventory.CanFit(units))
            {
                return UiText.InventoryFullPrompt(name, units, units > root.Session.Inventory.CapacityUnits);
            }

            return UiText.CollectPrompt(name, units);
        }

        public void Interact(GameRoot root) => root.TryCollectDebris(debrisId);

        /// <summary>Tumbles slowly in place. Called by <see cref="DebrisField"/> for all visible pieces.</summary>
        public void Spin(float deltaTime)
        {
            if (!IsBeingCollected && !IsDrifting)
            {
                transform.Rotate(_spin * deltaTime, Space.Self);
            }
        }

        /// <summary>
        /// Magnet pull: moves the piece up to <paramref name="maxDistance"/> towards the target.
        /// Only the visual moves; the ledger changes when the piece is collected.
        /// </summary>
        public void PullTowards(Vector3 target, float maxDistance)
        {
            if (IsBeingCollected)
            {
                return;
            }

            StopDrift();
            transform.position = Vector3.MoveTowards(transform.position, target, maxDistance);
        }

        /// <summary>
        /// Lock magnet: puts the piece where the pull moved it and tumbles it a little (visual only; the ledger changes
        /// when it is collected). Ignored while it already flies into the suit.
        /// </summary>
        public void SetPulled(Vector3 position, float deltaTime)
        {
            if (IsBeingCollected)
            {
                return;
            }

            StopDrift();
            var t = transform;
            t.position = position;
            t.Rotate(_spin * (deltaTime * 2.5f), Space.Self);
        }

        /// <summary>A wreck part was cut off: appears where it was attached and drifts out to its home position.</summary>
        public void PlayReleased(Vector3 fromWorld, Quaternion fromRotation, float seconds)
        {
            ResetToHome();
            if (seconds <= 0f || !gameObject.activeInHierarchy)
            {
                return;
            }

            _flight = null;
            StartCoroutine(Drift(fromWorld, fromRotation, seconds));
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

            StopDrift();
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

            StopDrift();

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

        private void StopDrift()
        {
            if (IsDrifting)
            {
                StopAllCoroutines();
                IsDrifting = false;
            }
        }

        private IEnumerator Drift(Vector3 fromWorld, Quaternion fromRotation, float seconds)
        {
            IsDrifting = true;
            var t = transform;
            Vector3 home = t.position;
            Quaternion homeRotation = t.rotation;
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / seconds);
                float eased = 1f - (1f - k) * (1f - k);
                t.position = Vector3.LerpUnclamped(fromWorld, home, eased);
                t.rotation = Quaternion.Slerp(fromRotation, homeRotation, eased);
                yield return null;
            }

            IsDrifting = false;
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
