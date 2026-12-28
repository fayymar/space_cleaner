using System;
using System.IO;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Who gets the developer menu: the Editor, a game started with <c>-sc-dev</c>, and a computer with the file
    /// <c>developer.txt</c> in the game's data folder (beside the saves, never inside a build). Testers have none of these, so the
    /// same build can go to itch: for them the menu does not exist.
    /// </summary>
    public static class V2DevAccess
    {
        public const string Flag = "-sc-dev";
        public const string FileName = "developer.txt";

        public static bool Allowed => Application.isEditor || V2QaMode.Has(Flag) || File.Exists(Path.Combine(Application.persistentDataPath, FileName));
    }

    /// <summary>Developer menu on F6: speeds the game up and jumps through its stages. All actions live in V2Root.Dev.cs.</summary>
    public sealed class V2DevMenu : MonoBehaviour
    {
        private const float RefH = 1080f;
        private const float Width = 1180f, Height = 850f, Pad = 30f, Gap = 12f, RowH = 50f;
        private static readonly double[] Stages = { 0.10, 0.25, 0.50, 0.75, 0.95, 1.0 };

        private V2Root _root;
        private GUIStyle _label, _small, _title, _button, _box, _badge;
        private float _x, _y, _w;

        public static string SaveFailed => T("Не удалось сохранить обычную игру, поэтому меню ничего не меняет", "Your game could not be saved, so the menu changes nothing");

        private static string T(string ru, string en) => UiText.En ? en : ru;

        public void Setup(V2Root root) => _root = root;

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (_root != null && kb != null && kb.f6Key.wasPressedThisFrame)
            {
                _root.SetDevMenuOpen(!_root.DevMenuOpen);
            }
        }

        private void Styles()
        {
            if (_label != null)
            {
                return;
            }

            UiTheme.Ensure();
            var skin = GUI.skin;
            _label = UiTheme.Label(skin.label, 21, true);
            _small = UiTheme.Label(skin.label, 18);
            _small.normal.textColor = UiTheme.TextMuted;
            _small.wordWrap = true;
            _title = UiTheme.Label(skin.label, 34, true);
            _badge = UiTheme.Label(skin.label, 18, true);
            _badge.alignment = TextAnchor.MiddleCenter;
            _badge.normal.textColor = UiTheme.Orange;
            _button = UiTheme.Button(skin.button, 19);
            _box = UiTheme.Box(skin.box);
        }

        private void OnGUI()
        {
            if (_root == null || _root.Game == null || _root.CutsceneRunning)
            {
                return;
            }

            Styles();
            float scale = Mathf.Min(Screen.height / RefH, Screen.width / (Width + 40f));
            float w = Screen.width / scale, h = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            if (_root.DevMenuOpen)
            {
                Draw(w, h);
            }
            else if (_root.Paused && !_root.SettingsOpen)
            {
                GUI.Label(new Rect(0f, h - 40f, w, 30f), T("F6 в игре — меню разработчика", "F6 in the game: developer menu"), _badge);
            }
            else if (_root.DevRun && !_root.IsModalOpen && !GameSettings.HudHidden)
            {
                string speed = _root.DevSpeed > 1f ? " · ×" + _root.DevSpeed.ToString("0") : string.Empty;
                GUI.Label(new Rect(0f, h - 30f, w, 26f), T("ТЕСТОВАЯ ИГРА", "DEVELOPER RUN") + speed + " · F6", _badge);
            }
        }

        private void Draw(float w, float h)
        {
            var old = GUI.color;
            GUI.color = UiTheme.Dim;
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = old;
            var r = new Rect((w - Width) * 0.5f, (h - Height) * 0.5f, Width, Height);
            GUI.Box(r, GUIContent.none, _box);
            _x = r.x + Pad;
            _y = r.y + 20f;
            _w = r.width - Pad * 2f;

            var game = _root.Game;
            var ledger = game.Ledger;
            GUI.Label(new Rect(_x, _y, _w, 44f), T("Меню разработчика", "Developer menu"), _title);
            _y += 46f;
            GUI.Label(new Rect(_x, _y, _w, 26f), T("Очищено ", "Cleared ") + V2Text.Progress(ledger.BurnedOriginals, ledger.OriginalCount) + "   ·   "
                + T("Кредиты ", "Credits ") + V2Text.Credits(game.Wallet.CreditsCents) + "   ·   " + T("Топливо ", "Fuel ") + (int)(game.Tank.Fraction * 100.0) + "%", _small);
            _y += 28f;
            GUI.Label(new Rect(_x, _y, _w, 26f), _root.DevRun
                ? T("Идёт тестовая игра. Обычная игра сохранена отдельно и не меняется.", "This is a developer run. Your own game is saved separately and does not change.")
                : T("После первого действия начнётся тестовая игра, обычная останется как есть.", "The first action starts a developer run; your own game stays as it is."), _small);
            _y += 34f;

            Header(T("Перейти к этапу: мусор переработан, доход потрачен на улучшения", "Jump to a stage: junk recycled, income spent on upgrades"));
            Row(Stages.Length, i => Percent(Stages[i]), i => ledger.BurnedOriginals < V2DevTools.TargetFor(game, Stages[i]), i => false, i => _root.DevJumpTo(Stages[i]));

            Header(T("Скорость игры", "Game speed"));
            Row(V2Root.DevSpeeds.Length, i => "×" + V2Root.DevSpeeds[i].ToString("0"), i => true, i => Mathf.Approximately(_root.DevSpeed, V2Root.DevSpeeds[i]), i => _root.DevSetSpeed(V2Root.DevSpeeds[i]));

            Header(T("Деньги и снаряжение", "Money and equipment"));
            Row(5, i => new[]
                {
                    "+10 000", "+100 000", "+1 000 000", T("Все инструменты", "All tools"), T("Всё до максимума", "Everything maxed"),
                }[i], i => true, i => false, i =>
                {
                    switch (i)
                    {
                        case 0: _root.DevAddCredits(10_000); break;
                        case 1: _root.DevAddCredits(100_000); break;
                        case 2: _root.DevAddCredits(1_000_000); break;
                        case 3: _root.DevGrantTools(); break;
                        default: _root.DevGrantEverything(); break;
                    }
                });

            Header(T("Игрок", "Player"));
            Row(4, i => new[]
                {
                    T("Кислород не тратится", "Endless oxygen"), T("Полёт ×4", "Flight ×4"), T("Сдать весь груз", "Deliver all cargo"), T("На корабль", "To the ship"),
                }[i], i => i != 2 || _root.HasSomethingForTheFurnace(), i => i == 0 ? _root.DevEndlessOxygen : i == 1 && _root.DevFastFlight, i =>
                {
                    switch (i)
                    {
                        case 0: _root.DevSetEndlessOxygen(!_root.DevEndlessOxygen); break;
                        case 1: _root.DevSetFastFlight(!_root.DevFastFlight); break;
                        case 2: _root.DevUnload(); break;
                        default: _root.DevReturnToShip(); break;
                    }
                });

            Header(T("Графика (как F7, F8, Shift+F8, F10)", "Graphics (same as F7, F8, Shift+F8, F10)"));
            Row(4, GraphicsLabel, i => LookSettings.Live, i => false, i =>
                {
                    switch (i)
                    {
                        case 0: LookSettings.SkyMode = (LookSettings.SkyMode + 1) % 3; break;
                        case 1: LookSettings.Effects = LookSettings.Effects == LookEffects.None ? LookEffects.All : LookEffects.None; break;
                        case 2: LookSettings.HallBoost = LookSettings.NextHallLevel(LookSettings.HallBoost); break;
                        default: LookSettings.NightEarth = !LookSettings.NightEarth; break;
                    }
                });

            Header(T("Партия", "Run"));
            Row(4, i => new[]
                {
                    T("Улететь домой (финал)", "Fly home (ending)"),
                    T("Новая тестовая игра", "New developer run"),
                    _root.DevRun ? T("Вернуться в обычную игру", "Back to your own game") : T("Продолжить тестовую", "Continue developer run"),
                    T("Закрыть (F6)", "Close (F6)"),
                }[i], i => i == 0 ? game.Endgame.State == V2EndState.Ready || V2Endgame.IsWon(ledger, game.Tank) : i != 2 || _root.DevRun || _devSaveExists, i => false, i =>
                {
                    switch (i)
                    {
                        case 0: _root.DevLaunchHome(); break;
                        case 1: _root.DevNewRun(); break;
                        case 2:
                            if (_root.DevRun)
                            {
                                _root.LeaveDevRun();
                            }
                            else
                            {
                                _root.DevContinue();
                            }

                            break;
                        default: _root.SetDevMenuOpen(false); break;
                    }
                });
        }

        private bool _wasOpen, _devSaveExists;

        private void LateUpdate()
        {
            bool open = _root != null && _root.DevMenuOpen;
            if (open && !_wasOpen)
            {
                _devSaveExists = _root.DevSaveExists; // one look at the disk per opening
            }

            _wasOpen = open;
        }

        private static string Percent(double share) => (share * 100.0).ToString("0") + " %";

        private static string GraphicsLabel(int i)
        {
            switch (i)
            {
                case 0:
                    return LookSettings.SkyMode == 0 ? T("Небо: как в игре", "Sky: as in the game")
                        : LookSettings.SkyMode == 1 ? T("Небо: без звёзд", "Sky: no stars") : T("Небо: без звёзд и пыли", "Sky: no stars or dust");
                case 1: return LookSettings.Effects == LookEffects.None ? T("Эффекты: выключены", "Effects: off") : T("Эффекты: включены", "Effects: on");
                case 2: return T("Зал: +", "Hall: +") + Mathf.RoundToInt(LookSettings.HallBoost * 100f) + " %";
                default: return LookSettings.NightEarth ? T("Земля: ночная", "Earth: night") : T("Земля: дневная", "Earth: day");
            }
        }

        private void Header(string text)
        {
            _y += 14f;
            GUI.Label(new Rect(_x, _y, _w, 28f), text, _label);
            _y += 32f;
        }

        private void Row(int count, Func<int, string> label, Func<int, bool> enabled, Func<int, bool> on, Action<int> press)
        {
            float bw = (_w - Gap * (count - 1)) / count;
            for (int i = 0; i < count; i++)
            {
                bool wasEnabled = GUI.enabled;
                var old = GUI.color;
                GUI.enabled = enabled(i);
                if (on(i))
                {
                    GUI.color = UiTheme.Orange;
                }

                bool hit = GUI.Button(new Rect(_x + i * (bw + Gap), _y, bw, RowH), label(i), _button);
                GUI.color = old;
                GUI.enabled = wasEnabled;
                if (hit)
                {
                    press(i);
                }
            }

            _y += RowH;
        }
    }
}
