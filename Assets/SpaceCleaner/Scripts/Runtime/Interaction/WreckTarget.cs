using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A12: marks the body of a large wreck (<see cref="Point"/> = -1) or one of its still-attached parts
    /// (<see cref="Point"/> = attachment index). Lets the crosshair explain what the player looks at
    /// ("large wreck: cut the mounts with the plasma cutter") and lets the cutter aim at a part directly
    /// (it cuts that part's own mount, same cut time). Holds ids only; the session decides everything.
    /// </summary>
    public sealed class WreckTarget : MonoBehaviour
    {
        [SerializeField] private int wreckId = -1;
        [SerializeField] private int point = -1;

        public int WreckId => wreckId;

        /// <summary>Attachment index of the part, or -1 for the wreck body.</summary>
        public int Point => point;

        public void Setup(int wreck, int pointIndex)
        {
            wreckId = wreck;
            point = pointIndex;
        }
    }
}
