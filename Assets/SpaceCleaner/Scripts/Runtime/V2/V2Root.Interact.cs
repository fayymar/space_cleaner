using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Aim and the interact key (E). V2.2 audit fix (P1): the furnace is usable from its intake zone whatever debris floats nearby —
    /// the aimed debris (left mouse button) and the interaction target (E) are chosen independently; the furnace takes priority
    /// in its zone while the player carries something, needs the line of sight to the intake (never through a wall) and is
    /// highlighted while it is the target. Drones have no colliders and never block it.
    /// </summary>
    public sealed partial class V2Root
    {
        /// <summary>Distance from the intake within which E unloads into the furnace (metres).</summary>
        public const float FurnaceUseRadius = 7f;

        /// <summary>Metres in front of the player where a buoy is placed.</summary>
        public const float BuoyPlaceDistance = 6f;

        private readonly List<int> _take = new List<int>();

        /// <summary>The furnace is the E target right now (presentation: highlight, prompt).</summary>
        public bool FurnaceTargeted { get; private set; }

        private void UpdateAim()
        {
            AimPiece = -1;
            AimInteractable = null;
            AimDistance = 0f;
            FurnaceTargeted = false;
            if (player == null || IsModalOpen)
            {
                furnace?.SetHighlighted(false);
                fieldView?.SetHover(-1);
                return;
            }

            var head = player.Head;
            // Solid geometry (hull, furnace, terminal) blocks the view; triggers (oxygen and gravity volumes) do not.
            float wall = V2Balance.AimRange;
            IV2Interactable hitInteractable = null;
            if (Physics.Raycast(head.position, head.forward, out var hit, V2Balance.AimRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                wall = hit.distance;
                hitInteractable = hit.collider.GetComponentInParent<IV2Interactable>();
            }

            // the debris under the crosshair (for the tools), never through a wall
            int piece = fieldView != null ? fieldView.RaycastPieces(head.position, head.forward, wall, 0.12f, out float _) : -1;
            if (piece >= 0 && IsVisible(piece))
            {
                AimPiece = piece;
                AimDistance = Vector3.Distance(head.position, PositionOf(piece));
            }

            // V2.3: a soft tint on the hovered object when the tool in hand can take it (the prompt explains the rest)
            fieldView?.SetHover(AimPiece >= 0 && !PlayerInAir && CanTake(SelectedTool, AimPiece) ? AimPiece : -1);

            // the E target, independent of the debris
            if (hitInteractable != null && wall <= V2Balance.InteractRange && hitInteractable.CanInteract(this))
            {
                AimInteractable = hitInteractable;
            }

            if (furnace != null && (AimInteractable == null || AimInteractable == (IV2Interactable)furnace) && FurnaceInReach(out float _))
            {
                AimInteractable = furnace;
            }

            FurnaceTargeted = AimInteractable != null && AimInteractable == (IV2Interactable)furnace;
            furnace?.SetHighlighted(FurnaceTargeted);
            if (AimInteractable != null && AimPiece < 0)
            {
                AimDistance = wall;
            }
        }

        /// <summary>
        /// True when the player is in the furnace's intake zone (distance) with a clear line to the intake (no hull or wall between)
        /// and something to unload.
        /// </summary>
        public bool FurnaceInReach(out float distance)
        {
            distance = float.MaxValue;
            if (furnace == null || player == null || PlayerInAir)
            {
                return false;
            }

            var head = player.Head.position;
            var intake = furnace.IntakePoint;
            distance = Vector3.Distance(head, intake);
            if (distance > FurnaceUseRadius || !HasSomethingForTheFurnace())
            {
                return false;
            }

            return LineOfSight(head, intake);
        }

        /// <summary>The backpack, a tool hold, the towed container or a container parked at the furnace holds something.</summary>
        public bool HasSomethingForTheFurnace()
        {
            if (CarriedTotal > 0)
            {
                return true;
            }

            foreach (var c in Containers.Items)
            {
                if (c.Mode == V2ContainerMode.Parked && c.Count > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Instant furnace delivery through the real interaction: only from the intake zone with a clear line of sight. Everything the
        /// player carries is processed in the same frame (backpack, gravity container, grabber hold, the towed container) together
        /// with containers parked beside the furnace. Returns the number of objects processed.
        /// </summary>
        public int UnloadToFurnace()
        {
            if (!FurnaceInReach(out _))
            {
                Play(SfxKind.Denied, 0.5f);
                return 0;
            }

            _unloadBatch.Clear();
            var l = Game.Ledger;
            foreach (int p in _gravity)
            {
                if (l.TryTakeFromContainer(p, GravityContainerId, PlayerOwner))
                {
                    _unloadBatch.Add(p);
                }
            }

            foreach (int p in _grabber)
            {
                if (l.TryTakeFromContainer(p, GrabberContainerId, PlayerOwner))
                {
                    _unloadBatch.Add(p);
                }
            }

            foreach (var c in Containers.Items)
            {
                if (c.Mode == V2ContainerMode.Towed || c.Mode == V2ContainerMode.Parked)
                {
                    Containers.TakeFrom(c, PlayerOwner, int.MaxValue, _unloadBatch);
                }
            }

            _unloadBatch.AddRange(_backpack);
            _gravity.Clear();
            _grabber.Clear();
            _backpack.Clear();
            _unloadRejected.Clear();
            int moved = Game.DeliverAll(_unloadBatch, PlayerOwner, _unloadRejected);
            foreach (int p in _unloadRejected)
            {
                // cannot happen through normal play (the player holds every piece); defensive: never keep an untracked piece
                l.TryDrop(p, PlayerOwner);
            }

            if (moved > 0)
            {
                ArtFx.Instance?.Incinerate(furnace.IntakePoint, (furnace.IntakePoint - furnace.transform.position).normalized);
                Tutorial.Mark(V2Tutorial.Step.FirstUnload);
            }
            else
            {
                Play(SfxKind.Denied, 0.5f);
            }

            return moved;
        }

        // ------------------------------------------------------------------ storage containers

        /// <summary>
        /// E at a container: towed → anchored here; anchored or parked with a full backpack → the backpack is unloaded into it;
        /// otherwise it is taken on the tow line. Returns what happened (for the prompt and tests).
        /// </summary>
        public V2ContainerAction UseContainer(V2StorageContainer c)
        {
            if (c == null)
            {
                return V2ContainerAction.None;
            }

            if (c.Mode == V2ContainerMode.Towed)
            {
                Containers.SetMode(c, PlayerInAir ? V2ContainerMode.Parked : V2ContainerMode.Anchored);
                Play(SfxKind.Click, 0.7f);
                Hint(V2Text.ContainerAnchored(c.Index));
                return V2ContainerAction.Anchored;
            }

            if (_backpack.Count > 0 && Containers.Free(c) > 0)
            {
                int moved = 0;
                for (int i = _backpack.Count - 1; i >= 0; i--)
                {
                    if (Containers.TryStore(c, _backpack[i], PlayerOwner))
                    {
                        _backpack.RemoveAt(i);
                        moved++;
                    }
                }

                Play(SfxKind.Pickup, 0.6f);
                Hint(V2Text.ContainerUnloaded(moved, c.Count, Containers.Capacity));
                Tutorial.Mark(V2Tutorial.Step.ContainerUsed);
                return V2ContainerAction.Unloaded;
            }

            Containers.SetMode(c, V2ContainerMode.Towed);
            Play(SfxKind.Click, 0.7f);
            Hint(V2Text.ContainerTowed(c.Index));
            Tutorial.Mark(V2Tutorial.Step.ContainerUsed);
            return V2ContainerAction.Towed;
        }

        /// <summary>The towed container's Core position follows its view (drones and the save read the Core position).</summary>
        private void SyncTowedContainer()
        {
            var tow = TowedContainer;
            if (tow != null && V2ContainerView.Instance != null)
            {
                var w = V2ContainerView.Instance.WorldPositionOf(tow.Index);
                V2Space.ToField(w, out float fx, out float fy, out float fz);
                Containers.SetPosition(tow, fx, fy, fz);
            }
        }

        // ------------------------------------------------------------------ buoys

        /// <summary>
        /// B: places the next unplaced buoy in front of the player; when every buoy is out already, moves the one with the emptiest
        /// hold (its patch is used up; its hold travels with it). Buoys stay inside the field box and outside the ship's clear zone.
        /// </summary>
        public bool PlaceBuoyAhead()
        {
            if (Buoys == null || player == null || Buoys.Owned <= 0)
            {
                Hint(V2Text.NoBuoys);
                return false;
            }

            if (PlayerInAir)
            {
                return false;
            }

            var pos = player.Head.position + player.Head.forward * BuoyPlaceDistance;
            V2Space.ToField(pos, out float fx, out float fy, out float fz);
            var cfg = Field.Config;
            fx = Mathf.Clamp(fx, cfg.MinX, cfg.MinX + cfg.LengthM);
            fy = Mathf.Clamp(fy, cfg.MinY, cfg.MinY + cfg.WidthM);
            fz = Mathf.Clamp(fz, cfg.MinZ, cfg.MinZ + cfg.HeightM);
            float d = Mathf.Sqrt(fx * fx + fy * fy + fz * fz);
            if (d < cfg.HullRadiusM + 3f)
            {
                Hint(V2Text.BuoyTooClose);
                return false;
            }

            int prefer = -1;
            if (Buoys.Unplaced == 0)
            {
                int least = int.MaxValue;
                float far = -1f;
                foreach (var b in Buoys.Buoys)
                {
                    float dd = (V2Space.ToWorld(b.X, b.Y, b.Z) - pos).sqrMagnitude;
                    if (b.Count < least || (b.Count == least && dd > far))
                    {
                        least = b.Count;
                        far = dd;
                        prefer = b.Index;
                    }
                }
            }

            var placed = Buoys.Place(fx, fy, fz, prefer);
            if (placed == null)
            {
                return false;
            }

            Play(SfxKind.Purchase, 0.5f);
            Hint(V2Text.BuoyPlaced(placed.Index));
            Tutorial.Mark(V2Tutorial.Step.BuoyPlaced);
            return true;
        }

        /// <summary>E at a buoy: its hold goes into the backpack (then the towed container), as much as fits.</summary>
        public int EmptyBuoy(V2Buoy b)
        {
            if (b == null || Buoys == null)
            {
                return 0;
            }

            _take.Clear();
            Buoys.TakeFrom(b, PlayerOwner, PickupRoom, _take);
            foreach (int p in _take)
            {
                Stow(p);
            }

            if (_take.Count > 0)
            {
                Play(SfxKind.Pickup);
            }
            else
            {
                Hint(b.Count > 0 ? V2Text.BackpackFull : V2Text.BuoyEmpty);
            }

            return _take.Count;
        }
    }

    public enum V2ContainerAction
    {
        None = 0,
        Unloaded,
        Towed,
        Anchored,
    }
}
