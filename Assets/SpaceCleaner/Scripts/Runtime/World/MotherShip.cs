using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// The big ship: an airlock corridor leading to a hall with artificial gravity, air, a window
    /// and the upgrade shop. The capsule docks with its back hatch against the corridor.
    /// </summary>
    public sealed class MotherShip : MonoBehaviour
    {
        [SerializeField] private Transform dockPoint;
        [SerializeField] private Transform hallCenter;
        [SerializeField] private ShopTerminal shop;

        /// <summary>Pose of the capsule root while docked.</summary>
        public Transform DockPoint => dockPoint;

        /// <summary>A point in the middle of the hall, one metre above the floor.</summary>
        public Transform HallCenter => hallCenter;

        public ShopTerminal Shop => shop;

        public void Setup(Transform dock, Transform hall, ShopTerminal shopTerminal)
        {
            dockPoint = dock;
            hallCenter = hall;
            shop = shopTerminal;
        }
    }
}
