using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Volume with artificial gravity (the mother ship). Inside it the player walks and jumps
    /// instead of flying with the jetpack. "Down" is the zone's local −Y.
    /// </summary>
    public sealed class GravityZone : BoxZone
    {
        private static readonly List<GravityZone> Enabled = new List<GravityZone>();

        public Vector3 Up => transform.up;

        protected override Color GizmoColor => new Color(0.6f, 1f, 0.4f, 0.5f);

        /// <summary>The first enabled zone that contains the point, or null.</summary>
        public static GravityZone FindContaining(Vector3 worldPosition)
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
