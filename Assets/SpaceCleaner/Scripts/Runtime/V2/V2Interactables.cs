using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>Something in the V2 world the player can use with the interact key (E).</summary>
    public interface IV2Interactable
    {
        bool CanInteract(V2Root root);
        string Prompt(V2Root root);
        void Interact(V2Root root);
    }

    /// <summary>
    /// Intake of the external furnace module. The player unloads the suit cargo and the gravity container here;
    /// the furnace queue (ledger) is the only place that pays credits and fuel. The glow follows the queue.
    /// </summary>
    public sealed class V2FurnaceIntake : MonoBehaviour, IV2Interactable
    {
        [SerializeField] private Light glow;
        [SerializeField] private Renderer mouth;
        private float _flash;
        private MaterialPropertyBlock _mpb;

        public void Setup(Light glowLight, Renderer mouthRenderer)
        {
            glow = glowLight;
            mouth = mouthRenderer;
        }

        public bool CanInteract(V2Root root) => root != null && root.Game != null;

        public string Prompt(V2Root root)
        {
            if (root.CargoCount == 0 && root.GravityCount == 0)
            {
                return V2Text.FurnaceEmptyHands(root.Game.Furnace.QueueLength);
            }

            return V2Text.FurnaceUnload(root.CargoCount + root.GravityCount);
        }

        public void Interact(V2Root root) => root.UnloadToFurnace();

        public void Flash() => _flash = 1f;

        private void Update()
        {
            var root = V2Root.Active;
            bool busy = root != null && root.Game != null && root.Game.Furnace.QueueLength > 0;
            _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 2.5f);
            float target = (busy ? 2.2f : 0.6f) + _flash * 3f;
            if (glow != null)
            {
                glow.intensity = Mathf.Lerp(glow.intensity, target, Time.deltaTime * 6f);
            }

            if (mouth != null)
            {
                _mpb ??= new MaterialPropertyBlock();
                mouth.GetPropertyBlock(_mpb);
                float k = busy ? 1f + 0.25f * Mathf.Sin(Time.time * 9f) + _flash : 0.35f;
                _mpb.SetColor("_EmissionColor", new Color(3f, 1.1f, 0.2f) * k);
                mouth.SetPropertyBlock(_mpb);
            }
        }
    }

    /// <summary>The shop terminal inside the ship (also offers "Return home" once both victory conditions hold).</summary>
    public sealed class V2ShopTerminal : MonoBehaviour, IV2Interactable
    {
        public bool CanInteract(V2Root root) => root != null && root.Game != null;

        public string Prompt(V2Root root) => root.Game.Endgame.State == V2EndState.Ready ? V2Text.TerminalReady : V2Text.TerminalShop;

        public void Interact(V2Root root) => root.SetShopOpen(true);
    }
}
