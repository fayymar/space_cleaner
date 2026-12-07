using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Constant slow rotation (Earth, beacon).</summary>
    public sealed class Spinner : MonoBehaviour
    {
        [SerializeField] private Vector3 degreesPerSecond = new Vector3(0f, 1f, 0f);

        public void Setup(Vector3 speed) => degreesPerSecond = speed;

        private void Update() => transform.Rotate(degreesPerSecond * Time.deltaTime, Space.Self);
    }
}
