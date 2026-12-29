using System.IO;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Actions of the developer menu (<see cref="V2DevMenu"/>). The first one saves the player's run and turns the current session
    /// into a developer run with its own save folder; from then on the player's save is not written until
    /// <see cref="LeaveDevRun"/> loads it again.
    /// </summary>
    public sealed partial class V2Root
    {
        public const float DevFlightFactor = 4f;
        public static readonly float[] DevSpeeds = { 1f, 2f, 4f, 8f };

        private static string DevSaveDirectory => Path.Combine(NormalSaveDirectory, "dev");

        public bool DevMenuOpen { get; private set; }

        /// <summary>This run was changed by the developer menu; it is saved to its own folder.</summary>
        public bool DevRun { get; private set; }

        public float DevSpeed { get; private set; } = 1f;
        public bool DevEndlessOxygen { get; private set; }
        public bool DevFastFlight { get; private set; }
        public bool DevSaveExists => File.Exists(Path.Combine(DevSaveDirectory, V2SaveStore.DefaultFileName));

        /// <summary>Opens over the game only (not over the title, a shop, the result…). Opening it changes nothing in the run.</summary>
        public void SetDevMenuOpen(bool open)
        {
            if (open == DevMenuOpen || (open && (IsModalOpen || Game == null)))
            {
                return;
            }

            DevMenuOpen = open;
            ApplyTimeScale();
        }

        /// <summary>Must succeed before anything is changed: the player's run is safe on disk first.</summary>
        private bool EnterDevRun()
        {
            if (DevRun)
            {
                return true;
            }

            if (!Save())
            {
                _messages.Post(V2DevMenu.SaveFailed, true, 8f);
                Play(SfxKind.Denied);
                return false;
            }

            DevRun = true;
            return true;
        }

        public void DevSetSpeed(float speed)
        {
            if (EnterDevRun())
            {
                DevSpeed = Mathf.Clamp(speed, 1f, DevSpeeds[DevSpeeds.Length - 1]);
                ApplyTimeScale();
            }
        }

        public void DevSetEndlessOxygen(bool on)
        {
            if (EnterDevRun())
            {
                DevEndlessOxygen = on;
            }
        }

        public void DevSetFastFlight(bool on)
        {
            if (EnterDevRun())
            {
                DevFastFlight = on;
            }
        }

        public void DevAddCredits(long credits)
        {
            if (EnterDevRun())
            {
                Play(V2DevTools.AddCredits(Game, credits) ? SfxKind.Purchase : SfxKind.Denied);
                Save();
            }
        }

        public void DevGrantTools() => DevGrant(false);

        public void DevGrantEverything() => DevGrant(true);

        private void DevGrant(bool everything)
        {
            if (!EnterDevRun())
            {
                return;
            }

            int levels = everything ? V2DevTools.GrantEverything(Game) : V2DevTools.GrantTools(Game);
            Oxygen.SetCapacity(Game.Stats[V2Stat.OxygenSec]);
            Play(levels > 0 ? SfxKind.Purchase : SfxKind.Denied);
            Save();
        }

        /// <summary>
        /// Jumps the run forward to a share of the cleared field. Works on a restored copy, which is then bound to the scene like a
        /// loaded save: cargo of the player, the containers and the drones is back in the field first, so nothing is lost or stuck.
        /// </summary>
        public bool DevJumpTo(double share)
        {
            if (Game.Ledger.BurnedOriginals >= V2DevTools.TargetFor(Game, share) || !EnterDevRun())
            {
                return false;
            }

            StopTools();
            StoreSceneState();
            var next = V2DevTools.WithoutCargo(Game, out string error);
            if (next == null)
            {
                Debug.LogWarning("[V2Dev] jump failed: " + error);
                Play(SfxKind.Denied);
                return false;
            }

            V2DevTools.JumpTo(next, Field, share, PlayerOwner);
            StartRun(next, true);
            Save();
            Play(SfxKind.Purchase);
            return true;
        }

        public int DevUnload()
        {
            return EnterDevRun() ? UnloadEverything() : 0;
        }

        public void DevReturnToShip()
        {
            if (EnterDevRun())
            {
                StopTools();
                RespawnInShip();
            }
        }

        /// <summary>The flight home from anywhere; only when the run is won (see the 100 % jump).</summary>
        public bool DevLaunchHome()
        {
            if (!EnterDevRun())
            {
                return false;
            }

            Game.Endgame.Update(Game);
            if (Game.Endgame.State != V2EndState.Ready)
            {
                Play(SfxKind.Denied);
                return false;
            }

            StopTools();
            DevSpeed = 1f;
            DevMenuOpen = false;
            return TryLaunchHome();
        }

        /// <summary>A new developer run from zero.</summary>
        public void DevNewRun()
        {
            if (EnterDevRun())
            {
                DevMenuOpen = false;
                StartFreshRun();
            }
        }

        /// <summary>Continues the developer run saved earlier.</summary>
        public bool DevContinue()
        {
            if (DevRun || !TryRead(DevSaveDirectory, out var game) || !EnterDevRun())
            {
                Play(SfxKind.Denied);
                return false;
            }

            StartRun(game, true);
            return true;
        }

        /// <summary>Back to the player's own run, exactly as it was before the first action of the menu.</summary>
        public bool LeaveDevRun()
        {
            if (!DevRun || !TryRead(NormalSaveDirectory, out var game))
            {
                Play(SfxKind.Denied);
                return false;
            }

            Save();
            DevRun = false;
            DevSpeed = 1f;
            DevEndlessOxygen = false;
            DevFastFlight = false;
            StartRun(game, true);
            ApplyTimeScale();
            return true;
        }

        private static bool TryRead(string directory, out V2Game game)
        {
            game = null;
            if (!V2SaveStore.TryLoad(directory, out var data, out string error))
            {
                Debug.LogWarning("[V2Dev] no usable save in " + directory + ": " + error);
                return false;
            }

            game = V2Game.TryRestore(data, out error);
            if (game == null)
            {
                Debug.LogWarning("[V2Dev] save refused: " + error);
            }

            return game != null;
        }
    }
}
