using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A glowing attachment point of a large wreck: the cutter's target. Holds only ids; whether it
    /// is already cut is decided by the <see cref="SpaceCleaner.Core.GameSession"/>.
    /// </summary>
    public sealed class WreckAttachmentPoint : MonoBehaviour
    {
        [SerializeField] private int wreckId = -1;
        [SerializeField] private int pointIndex = -1;

        public int WreckId => wreckId;
        public int PointIndex => pointIndex;

        public void Setup(int wreck, int point)
        {
            wreckId = wreck;
            pointIndex = point;
        }
    }
}
