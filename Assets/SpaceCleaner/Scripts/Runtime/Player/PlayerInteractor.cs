using System;
using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Finds what the player is looking at (thick ray from the camera) and uses it on E, or on the
    /// left mouse button while the hands are selected (with the magnet or cutter the button belongs to the tool). Triggers are hit too because debris uses trigger colliders (so the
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

        /// <summary>A12: how far the crosshair looks for things it can explain ("fly closer", "needs the cutter").</summary>
        public const float LookRange = 45f;

        /// <summary>A12: a collectable piece under the crosshair that is out of reach (beyond the grab range), or null.</summary>
        public DebrisPiece FarDebris { get; private set; }

        /// <summary>A12: a large wreck (body or attached part) under the crosshair within <see cref="LookRange"/>, or null.</summary>
        public WreckTarget LookWreck { get; private set; }

        /// <summary>Distance to <see cref="FarDebris"/> or <see cref="LookWreck"/>.</summary>
        public float LookDistance { get; private set; }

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
                FarDebris = null;
                LookWreck = null;
                return;
            }

            Target = FindTarget();
            Look(Target == null);
            var frame = input.Frame;
            bool handsInUse = root.Session == null || root.Session.SelectedTool == ToolKind.Hands;
            if (frame.InteractPressed || (frame.PrimaryPressed && handsInUse))
            {
                InteractWithTarget();
            }
        }

        /// <summary>
        /// A12: a longer, thin look ray for the crosshair explanations only (never interacts): the first collectable
        /// piece beyond reach, or the first wreck body/part. Solid geometry blocks it like it blocks the grab ray.
        /// </summary>
        private void Look(bool enabled)
        {
            FarDebris = null;
            LookWreck = null;
            LookDistance = 0f;
            if (!enabled)
            {
                return;
            }

            var ray = new Ray(head.position, head.forward);
            int count = Physics.SphereCastNonAlloc(ray, 0.12f, _hits, LookRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == 0)
            {
                return;
            }

            Array.Sort(_hits, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                var col = _hits[i].collider;
                if (col == null || (col.attachedRigidbody != null && col.attachedRigidbody.transform == transform))
                {
                    continue;
                }

                var wreck = col.GetComponent<WreckTarget>();
                if (wreck != null)
                {
                    LookWreck = wreck;
                    LookDistance = _hits[i].distance;
                    return;
                }

                var piece = col.GetComponent<DebrisPiece>();
                if (piece != null && piece.CanInteract(root))
                {
                    FarDebris = piece;
                    LookDistance = _hits[i].distance;
                    return;
                }

                if (!col.isTrigger)
                {
                    return;
                }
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
