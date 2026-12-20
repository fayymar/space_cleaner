using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// World placement of the V2 scene. The mother ship sits at the world origin with its airlock corridor opening towards -Z;
    /// the single junk field starts a short safety gap beyond the corridor end and extends away from the ship.
    /// Field coordinates (Core): x = depth away from the ship, y = lateral, z = vertical (see V2FieldLayout).
    /// </summary>
    public static class V2Space
    {
        public static readonly Vector3 ShipPosition = Vector3.zero;

        /// <summary>The corridor's open end (ship local z = -CorridorLength): the airlock to open space.</summary>
        public static readonly Vector3 AirlockPosition = new Vector3(0f, 1.5f, -8f);

        /// <summary>Safety gap between the airlock and the first debris cell, metres (no debris near the entrance and the furnace).</summary>
        public const float SafetyGapM = 18f;

        /// <summary>Field origin in world space (field x = 0 plane, centre of its cross-section).</summary>
        public static readonly Vector3 FieldOrigin = new Vector3(0f, 1.5f, -8f - SafetyGapM);

        public static Vector3 ToWorld(float fx, float fy, float fz) => new Vector3(FieldOrigin.x + fy, FieldOrigin.y + fz, FieldOrigin.z - fx);

        public static void ToField(Vector3 w, out float fx, out float fy, out float fz)
        {
            fx = FieldOrigin.z - w.z;
            fy = w.x - FieldOrigin.x;
            fz = w.y - FieldOrigin.y;
        }

        /// <summary>Stable pseudo-random value in [0, 1) from an id and a salt (visual variety only, never gameplay).</summary>
        public static float Hash01(int id, int salt)
        {
            unchecked
            {
                uint h = (uint)id * 0x9E3779B1u ^ (uint)salt * 0x85EBCA77u;
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                h *= 0x297A2D39u;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }
    }
}
