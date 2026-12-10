using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Finds what the player is looking at (thick ray from the camera) and uses it on E or the
    /// left mouse button. Triggers are hit too because debris uses trigger colliders (so the
    /// player does not bump into every bolt); the oxygen zone has no <see cref="IInteractable"/>
    /// and is skipped.
    /// </summary>
    public sealed class PlayerInteractor : MonoBehaviour
    {
        private const int MaxHits = 16;

        [SerializeField] private Transform head;
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private GameRoot root;

        private readonly RaycastHit[] _hits = new RaycastHit[MaxHits];
        private static readonly IComparer<RaycastHit> ByDistance = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        /// <summary>The interactable under the crosshair, or null.</summary>
        public IInteractable Target { get; private set; }

        public void Setup(Transform headTransform, PlayerInputHub inputHub, GameRoot gameRoot)
        {
            head = headTransform;
            input = inputHub;
            root = gameRoot;
        }

        /// <summary>Uses the current target, if any. Returns true when something was used.</summary>
        public bool InteractWithTarget()
        {
            var target = Target;
            if (target == null || root == null || !target.CanInteract(root))
            {
                return false;
            }

            target.Interact(root);
            return true;
        }

        private void Update()
        {
            if (head == null || root == null || input == null || !input.GameplayEnabled)
            {
                Target = null;
                return;
            }

            Target = FindTarget();
            var frame = input.Frame;
            if (frame.InteractPressed || frame.PrimaryPressed)
            {
                InteractWithTarget();
            }
        }

        private IInteractable FindTarget()
        {
            var config = root.Config;
            float range = config != null ? config.InteractRange : 5f;
            float radius = config != null ? config.InteractAimRadius : 0.3f;
            var ray = new Ray(head.position, head.forward);
            int count = Physics.SphereCastNonAlloc(ray, radius, _hits, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == 0)
            {
                return null;
            }

            Array.Sort(_hits, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                var col = _hits[i].collider;
                if (col == null || (col.attachedRigidbody != null && col.attachedRigidbody.transform == transform))
                {
                    continue; // the player's own body
                }

                var interactable = col.GetComponentInParent<IInteractable>();
                if (interactable != null && interactable.CanInteract(root))
                {
                    return interactable;
                }

                if (!col.isTrigger)
                {
                    return null; // solid geometry blocks the view
                }
            }

            return null;
        }
    }
}
