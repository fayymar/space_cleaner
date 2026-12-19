using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass B (owner requirement 16): the mother ship's development stage on its hull. Stage I is the bare hull;
    /// stages II-IV add the kits "ship:stage2..4" (cumulative, one active at a time) assembled from ready-made parts of the
    /// owner's packs (containers, dish, industrial tanks, scaffold, solar wings, station module) by Tools/ExternalAssets.
    /// Purely visual: the stage is DERIVED by <see cref="GameSession.MothershipStage"/>, nothing is stored, the kits have no
    /// colliders, and without the kit roles this is a no-op. Mirrors <see cref="CapsuleStageArt"/>.
    /// </summary>
    public sealed class ShipStageArt : MonoBehaviour
    {
        public const string ChildName = "ShipStageKit";
        public const float PollSeconds = 0.5f;

        /// <summary>Capture/QA override: 1..4 shows that stage regardless of the save; 0 = follow the game.
        /// Honoured only in QA mode (<see cref="QaOverrides.Active"/>).</summary>
        public static int ForcedStage
        {
            get => QaOverrides.ShipStage;
            set => QaOverrides.ShipStage = value;
        }

        private readonly GameObject[] _kits = new GameObject[3];
        private GameRoot _root;
        private float _nextPoll;

        public int ShownStage { get; private set; } = 1;

        public static string KitRole(int stage) => "ship:stage" + stage;

        public static ShipStageArt Install(Transform ship, GameRoot root)
        {
            var art = ArtLibrary.Active;
            var dressed = ship != null ? ship.Find(ArtDressing.ArtChildName) : null;
            if (dressed == null || art == null || art.Find(KitRole(2)) == null)
            {
                return null;
            }

            var existing = dressed.Find(ChildName);
            if (existing != null && existing.TryGetComponent(out ShipStageArt installed))
            {
                installed._root = root;
                return installed;
            }

            var holder = new GameObject(ChildName);
            holder.layer = ship.gameObject.layer;
            holder.transform.SetParent(dressed, false);
            var view = holder.AddComponent<ShipStageArt>();
            view._root = root;
            for (int stage = 2; stage <= 4; stage++)
            {
                if (art.Find(KitRole(stage)) == null)
                {
                    continue;
                }

                var kit = ArtDressing.AddModel(holder.transform, art, KitRole(stage), Vector3.zero, Quaternion.identity, true);
                kit.SetActive(false);
                view._kits[stage - 2] = kit;
                ArtDressing.RegisterWithCulling(ship, kit);
            }

            view.Refresh();
            return view;
        }

        public void Show(int stage)
        {
            stage = Mathf.Clamp(stage, 1, 4);
            ShownStage = stage;
            for (int i = 0; i < _kits.Length; i++)
            {
                if (_kits[i] != null && _kits[i].activeSelf != (i == stage - 2))
                {
                    _kits[i].SetActive(i == stage - 2);
                }
            }
        }

        public void Refresh()
        {
            int stage = ForcedStage > 0 ? ForcedStage : _root != null && _root.Session != null ? (int)_root.Session.MothershipStage : 1;
            if (stage != ShownStage || (stage > 1 && _kits[stage - 2] != null && !_kits[stage - 2].activeSelf))
            {
                Show(stage);
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextPoll)
            {
                return;
            }

            _nextPoll = Time.unscaledTime + PollSeconds;
            Refresh();
        }
    }
}
