using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Pressurised volume (capsule interior, ship rooms) where the suit refills with oxygen.
    /// Every enabled zone registers itself, so the game asks "is the player inside any of them".
    /// </summary>
    public sealed class OxygenZone : BoxZone
    {
        private static readonly List<OxygenZone> Enabled = new List<OxygenZone>();

        [SerializeField, Tooltip("Shown on the HUD while the player is inside, e.g. «Капсула».")]
        private string label = "Капсула";

        public string Label => label;

        protected override Color GizmoColor => new Color(0.3f, 0.8f, 1f, 0.5f);

        public void Setup(Vector3 localCenter, Vector3 localSize, string zoneLabel)
        {
            SetBox(localCenter, localSize);
            label = zoneLabel;
        }

        /// <summary>The first enabled zone that contains the point, or null.</summary>
        public static OxygenZone FindContaining(Vector3 worldPosition)
        {
            for (int i = 0; i < Enabled.Count; i++)
            {
                if (Enabled[i] != null && Enabled[i].Contains(worldPosition))
                {
                    return Enabled[i];
                }
            }

            return null;
        }

        private void OnEnable() => Enabled.Add(this);

        private void OnDisable() => Enabled.Remove(this);
    }
}
