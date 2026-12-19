using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art V1 wave C (board 08): shows the capsule's development stage on its hull. Stage I is the bare
    /// Capsule_Exterior; stages II-IV add the Asset Factory kits "capsule:stage2..4" (cumulative add-on modules:
    /// containers, tanks, solar wings, processor, dish, winch, drone deck, battery bank, long-stay module).
    ///
    /// Purely visual: the stage is DERIVED by <see cref="GameSession.CapsuleStage"/> from what was bought (M19), nothing
    /// is stored, the kits have no colliders, and without an art library (or without the kit roles) this is a no-op.
    /// Installed at runtime under the capsule's "Art" child, so generated scenes and saves are untouched.
    /// </summary>
    public sealed class CapsuleStageArt : MonoBehaviour
    {
        public const string ChildName = "StageKit";
        public const float PollSeconds = 0.5f;

        /// <summary>Capture/QA override: 1..4 shows that stage regardless of the save; 0 = follow the game.
        /// Honoured only in QA mode (<see cref="QaOverrides.Active"/>).</summary>
        public static int ForcedStage
        {
            get => QaOverrides.CapsuleStage;
            set => QaOverrides.CapsuleStage = value;
        }

        private readonly GameObject[] _kits = new GameObject[3];   // index = stage - 2
        private GameRoot _root;
        private float _nextPoll;

        /// <summary>Stage currently shown (1 = bare capsule).</summary>
        public int ShownStage { get; private set; } = 1;

        public static string KitRole(int stage) => "capsule:stage" + stage;

        /// <summary>Adds (once) the stage kits to a dressed capsule. Returns null when there is nothing to show.</summary>
        public static CapsuleStageArt Install(Transform capsule, GameRoot root)
        {
            var art = ArtLibrary.Active;
            var dressed = capsule != null ? capsule.Find(ArtDressing.ArtChildName) : null;
            if (dressed == null || art == null || art.Find(KitRole(2)) == null)
            {
                return null;
            }

            var existing = dressed.Find(ChildName);
            if (existing != null && existing.TryGetComponent(out CapsuleStageArt installed))
            {
                installed._root = root;
                return installed;
            }

            var holder = new GameObject(ChildName);
            holder.layer = capsule.gameObject.layer;
            holder.transform.SetParent(dressed, false);
            var view = holder.AddComponent<CapsuleStageArt>();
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
                ArtDressing.RegisterWithCulling(capsule, kit);
            }

            view.Refresh();
            return view;
        }

        /// <summary>Shows exactly the kit of <paramref name="stage"/> (kits are cumulative: one active at a time).</summary>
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
            int stage = ForcedStage > 0 ? ForcedStage : _root != null && _root.Session != null ? (int)_root.Session.CapsuleStage : 1;
            if (stage != ShownStage || (stage > 1 && _kits[stage - 2] != null && !_kits[stage - 2].activeSelf))
            {
                Show(stage);
            }
        }

        private void Update()
        {
            // the stage only changes on a purchase or a load: a cheap poll keeps this independent of the shop code
            if (Time.unscaledTime < _nextPoll)
            {
                return;
            }

            _nextPoll = Time.unscaledTime + PollSeconds;
            Refresh();
        }
    }
}
