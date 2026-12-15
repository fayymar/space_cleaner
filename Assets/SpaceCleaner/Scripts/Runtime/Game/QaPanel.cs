#if SC_QA
using System.Collections.Generic;
using System.IO;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M14.1 QA mode — exists only in the QA build (scripting define SC_QA, BuildScript.BuildWindows64QA); the player
    /// build does not contain this code. F9 opens the panel. QA games are saved in their own folder (…/qa), never over the
    /// player's save. A normal game from scratch stays possible: "New ordinary game" starts with no advantage.
    /// </summary>
    public sealed class QaPanel : MonoBehaviour
    {
        private const string PresetKey = "sc_qa_start_zone";
        private const string EndgameKey = "sc_qa_endgame";
        private GameRoot _root;
        private bool _open;
        private bool _fps;
        private Vector2 _scroll;
        private readonly float[] _frames = new float[240];
        private int _frameIndex;
        private GUIStyle _box, _button, _label;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (!string.IsNullOrEmpty(GameRoot.SaveDirectoryOverride))
            {
                return; // capture / measurement runs bring their own sandbox
            }

            string dir = Path.Combine(Application.persistentDataPath, "qa");
            Directory.CreateDirectory(dir);
            GameRoot.SaveDirectoryOverride = dir;
            GameRoot.ForceTitleScreen = true;
            string p = PlayerPrefs.GetString(PresetKey, "A");
            GameRoot.BootStartZone = string.IsNullOrEmpty(p) ? 'A' : p[0];
            GameRoot.BootEndgame = PlayerPrefs.GetInt(EndgameKey, 0) != 0;
            var go = new GameObject("QaPanel");
            DontDestroyOnLoad(go);
            go.AddComponent<QaPanel>();
        }

        private void Update()
        {
            if (_root == null)
            {
                _root = FindFirstObjectByType<GameRoot>();
            }

            _frames[_frameIndex = (_frameIndex + 1) % _frames.Length] = Time.unscaledDeltaTime * 1000f;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame)
            {
                _open = !_open;
                Cursor.lockState = _open ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = _open;
            }
        }

        private void OnGUI()
        {
            if (_box == null)
            {
                _box = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.UpperLeft };
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            }

            GUI.Label(new Rect(12, Screen.height - 30, 700, 24), "QA BUILD " + Application.version + " · F9 — QA panel · start zone " + (_root != null ? _root.StartZonePreset : '?'), _label);
            if (_fps)
            {
                DrawFps();
            }

            if (!_open || _root == null || _root.Session == null)
            {
                return;
            }

            var s = _root.Session;
            GUILayout.BeginArea(new Rect(20, 80, 460, Screen.height - 140), _box);
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label("QA — Space Cleaner (F9 закрыть)", _label);

            GUILayout.Label("Плотность стартовой зоны (новая QA-игра):", _label);
            GUILayout.BeginHorizontal();
            foreach (char p in StartZonePresets.All)
            {
                if (GUILayout.Toggle(_root.StartZonePreset == p, p + " · " + StartZonePresets.PiecesOf(p), _button))
                {
                    if (_root.StartZonePreset != p)
                    {
                        PlayerPrefs.SetString(PresetKey, p.ToString());
                        PlayerPrefs.Save();
                        _root.RestartWithStartZone(p);
                    }
                }
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button("Новая обычная игра (без преимуществ, зона A, без эндгейма)", _button))
            {
                PlayerPrefs.SetString(PresetKey, "A");
                PlayerPrefs.SetInt(EndgameKey, 0);
                PlayerPrefs.Save();
                _root.RestartWith('A', false);
            }

            GUILayout.Space(8);
            if (GUILayout.Button("+1 000 000 кредитов", _button))
            {
                s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            }

            if (GUILayout.Button("Все исследования + по 20 каждого компонента", _button))
            {
                s.DebugCompleteAllResearch();
                foreach (var c in s.Balance.Research.Components)
                {
                    s.DebugAddComponents(c.Id, 20);
                }
            }

            if (GUILayout.Button("Все инструменты (покупка с исследованием)", _button))
            {
                Grant(s, u => u.Effect == UpgradeEffectKind.MagnetTier || u.Effect == UpgradeEffectKind.CutterTier || u.Effect == UpgradeEffectKind.WinchTier
                              || u.Effect == UpgradeEffectKind.GravityTier || u.Effect == UpgradeEffectKind.NetTier || u.Effect == UpgradeEffectKind.ShredderTier);
            }

            if (GUILayout.Button("Открыть все сектора (до перезапуска)", _button))
            {
                _root.DebugUnlockAllSectors();
            }

            GUILayout.Label("Кислород:", _label);
            GUILayout.BeginHorizontal();
            foreach (float f in new[] { 1f, 0.3f, 0.08f })
            {
                if (GUILayout.Button((f * 100f).ToString("0") + " %", _button))
                {
                    s.Oxygen.SetCurrent(s.Oxygen.Capacity * f);
                }
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button("Заполнить груз (ближайший мусор)", _button))
            {
                FillHold(s);
            }

            if (GUILayout.Button("Разместить индустрию в текущем секторе", _button))
            {
                PlaceIndustry(s);
            }

            if (GUILayout.Button("Поздняя стадия: всё куплено, сектора открыты, индустрия", _button))
            {
                s.Wallet.TryAdd(ResourceKind.Credits, 50_000_000);
                s.DebugCompleteAllResearch();
                Grant(s, u => true);
                _root.DebugUnlockAllSectors();
                PlaceIndustry(s);
            }

            GUILayout.Space(8);
            GUILayout.Label("Эксперимент M15: Великая орбитальная свалка", _label);
            if (!_root.EndgameEnabled)
            {
                if (GUILayout.Button("Новая QA-игра с 4-м сектором (флаг эксперимента)", _button))
                {
                    PlayerPrefs.SetInt(EndgameKey, 1);
                    PlayerPrefs.Save();
                    _root.RestartWith(_root.StartZonePreset, true);
                }
            }
            else if (s.Endgame != null)
            {
                var eg = s.Endgame;
                GUILayout.Label($"Агрегатов {eg.Aggregates.Count}, осталось {eg.RemainingUnits:N0} из {eg.TotalUnits:N0} ед., установок {eg.Rigs.Count}/{eg.RigLimit}, этап {eg.Stage}", _label);
                if (GUILayout.Button("Открыть сектора и долететь до свалки", _button))
                {
                    _root.DebugUnlockAllSectors();
                    _root.StartAutopilotTo(_root.Session.FindSector(EndgameExperiment.SectorId));
                }

                GUILayout.BeginHorizontal();
                for (int stage = 0; stage < eg.Settings.RigCountByStage.Length; stage++)
                {
                    if (GUILayout.Toggle(eg.Stage == stage, "Этап " + stage + " (" + eg.Settings.RigCountByStage[stage] + ")", _button))
                    {
                        eg.Stage = stage;
                    }
                }

                GUILayout.EndHorizontal();
                for (int tier = 1; tier <= eg.Settings.RigRateByTier.Length; tier++)
                {
                    if (GUILayout.Button($"Поставить установку Mk {tier} ({eg.Settings.RigRateByTier[tier - 1]:N0} ед/с) на ближайший агрегат", _button))
                    {
                        DeployNearest(eg, tier);
                    }
                }

                if (GUILayout.Button("Перенести простаивающие установки", _button))
                {
                    for (int r = 0; r < eg.Rigs.Count; r++)
                    {
                        if (eg.Rigs[r].Aggregate < 0)
                        {
                            int a = NearestFree(eg);
                            if (a >= 0)
                            {
                                eg.TryRelocateRig(r, a);
                            }
                        }
                    }
                }
            }
            _fps = GUILayout.Toggle(_fps, "  FPS и время кадра", GUILayout.Height(28));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private int NearestFree(EndgameState eg)
        {
            var at = _root.Player.transform.position.ToFloat3();
            int best = -1;
            float bestD = float.MaxValue;
            foreach (var a in eg.Aggregates)
            {
                float d = (a.Center - at).SqrMagnitude;
                if (a.RemainingUnits > 0 && a.ReservedBy == ReservationOwner.None && d < bestD)
                {
                    bestD = d;
                    best = a.Id;
                }
            }

            return best;
        }

        private void DeployNearest(EndgameState eg, int tier)
        {
            int a = NearestFree(eg);
            if (a >= 0)
            {
                eg.TryDeployRig(a, tier);
            }
        }

        private static void Grant(GameSession s, System.Predicate<UpgradeDefinition> which)
        {
            s.DebugCompleteAllResearch();
            foreach (var u in new List<UpgradeDefinition>(s.Balance.Upgrades))
            {
                if (which(u))
                {
                    Buy(s, u);
                }
            }
        }

        private static void Buy(GameSession s, UpgradeDefinition u)
        {
            if (u == null || s.Upgrades.IsOwned(u.Id))
            {
                return;
            }

            if (!string.IsNullOrEmpty(u.RequiresUpgradeId))
            {
                Buy(s, s.Balance.FindUpgrade(u.RequiresUpgradeId));
            }

            s.Wallet.TryAdd(ResourceKind.Credits, u.CostCredits);
            s.TryPurchaseUpgrade(u.Id);
        }

        private void FillHold(GameSession s)
        {
            var pieces = new List<DebrisPiece>();
            if (_root.Field != null)
            {
                pieces.AddRange(_root.Field.Pieces);
            }

            if (_root.Streamer != null)
            {
                pieces.AddRange(_root.Streamer.ActivePieces);
            }

            Vector3 at = _root.Player.transform.position;
            pieces.Sort((a, b) => (a.transform.position - at).sqrMagnitude.CompareTo((b.transform.position - at).sqrMagnitude));
            foreach (var p in pieces)
            {
                if (p != null && p.gameObject.activeInHierarchy && _root.TryCollectDebris(p.DebrisId) == CollectOutcome.InventoryFull)
                {
                    break;
                }
            }
        }

        private void PlaceIndustry(GameSession s)
        {
            int sector = _root.CurrentSector;
            var at = _root.Player.transform.position.ToFloat3();
            s.TryPlaceStation(sector);
            s.TryAssignVessel(sector, at + new Float3(0f, 0f, 40f));
            s.TryDeployBeacon(sector, at + new Float3(-15f, 0f, 10f));
            s.TryDeployBeacon(sector, at + new Float3(15f, 0f, 10f));
            s.TryAssignHaulers(sector, true);
        }

        private void DrawFps()
        {
            float sum = 0f, worst = 0f;
            foreach (float f in _frames)
            {
                sum += f;
                worst = Mathf.Max(worst, f);
            }

            float avg = sum / _frames.Length;
            var st = _root != null ? _root.Streamer : null;
            string extra = st != null ? $" · objects {st.ActivePieceCount} · far {st.FarInstanceCount} · outer {st.OuterInstanceCount} · stream {st.LastStreamMs:0.0} ms · ring {st.LastRebuildMs:0.0} ms" : string.Empty;
            GUI.Label(new Rect(12, 12, 1200, 24), $"FPS {1000f / Mathf.Max(0.01f, avg):0} · frame {avg:0.0} ms · worst (4 s) {worst:0.0} ms{extra}", _label);
        }
    }
}
#endif
