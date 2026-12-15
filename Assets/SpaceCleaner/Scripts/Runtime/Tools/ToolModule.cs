using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13: one hand tool's behaviour. <see cref="ToolController"/> owns the shared services (head tracking, line of sight,
    /// aiming) and dispatches to the module of the tool in hand; a new tool is a new module registered in
    /// <see cref="ToolModules.CreateAll"/> plus its <see cref="ToolDefinition"/> in the config, nothing else changes.
    /// All rules (what may be taken, limits, ledger moves) are asked from the <see cref="GameSession"/>.
    /// </summary>
    public abstract class ToolModule
    {
        protected ToolController Ctl { get; private set; }
        protected GameRoot Root => Ctl.Root;
        protected GameSession Session => Ctl.Root != null ? Ctl.Root.Session : null;
        protected Transform Head => Ctl.HeadTransform;

        public abstract ToolKind Kind { get; }

        /// <summary>Doing something visible this frame (pulling, cutting, reeling…): the view model hums and recoils.</summary>
        public virtual bool Working => false;

        /// <summary>Trigger held without a result (aiming at nothing, out of range).</summary>
        public virtual bool Trying => false;

        /// <summary>Short status for the HUD next to the hotbar ("Трос 18 м · натяжение 62 %"), or null.</summary>
        public virtual string HudStatus => null;

        /// <summary>0..1 progress / gauge for the HUD (tension, net, shredding), or a negative number when none.</summary>
        public virtual float HudGauge => -1f;

        /// <summary>Seconds of cooldown left (0 = ready).</summary>
        public virtual float CooldownLeft => 0f;

        /// <summary>Loop sound the tool wants now, or <see cref="SfxLoop.None"/>.</summary>
        public virtual SfxLoop Loop => SfxLoop.None;

        internal void Attach(ToolController controller) => Ctl = controller;

        /// <summary>Called every frame while this tool is in hand and the tools are usable.</summary>
        public abstract void Tick(in PlayerInputFrame frame, float dt);

        /// <summary>
        /// True when the tool keeps working while another tool is in hand (the winch keeps towing the container while the
        /// magnet fills it). Such a tool gets <see cref="TickHolstered"/> instead of <see cref="Release"/> on a tool switch.
        /// </summary>
        public virtual bool PersistsWhenHolstered => false;

        /// <summary>Called every frame while the tool is not in hand but <see cref="PersistsWhenHolstered"/> (tools usable).</summary>
        public virtual void TickHolstered(float dt)
        {
        }

        /// <summary>The tool was put away, the player sat down, died, flew off…: let go of everything (nothing is lost).</summary>
        public virtual void Release(MagnetReleaseReason reason)
        {
        }

        /// <summary>Called every frame for every module (in hand or not), after <see cref="Tick"/>: effects, cooldowns.</summary>
        public virtual void UpdateEffects(Vector3 muzzle, float dt)
        {
        }

        /// <summary>Releases owned effect objects.</summary>
        public virtual void Dispose()
        {
        }
    }

    /// <summary>The registry of tool behaviours (M13.1). Adding a tool = one line here + its config entry + art role.</summary>
    public static class ToolModules
    {
        public static ToolModule[] CreateAll()
        {
            return new ToolModule[]
            {
                new MagnetTool(),
                new CutterTool(),
                new WinchTool(),
                new GravityTool(),
                new NetTool(),
                new ShredderTool(),
            };
        }
    }
}
