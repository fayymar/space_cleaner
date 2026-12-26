using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Entry point of the V2 scene: builds the world from code at start (the scene file holds only this object and the
    /// config reference, so regenerating it never destroys anything and the build always matches the tested code path).
    /// </summary>
    public sealed class V2Boot : MonoBehaviour
    {
        [SerializeField] private SpaceCleanerConfig config;

        public SpaceCleanerConfig Config => config;

        public void SetConfig(SpaceCleanerConfig cfg) => config = cfg;

        private void Awake()
        {
            V2WorldBuilder.Build(PrototypeAssets.CreateRuntime(config));
        }
    }
}
