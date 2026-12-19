using System;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass C (owner requirement 10): a listening board for the owner. Start the game with <c>-sc-sfx-ab</c>: a panel
    /// lists every sound event with "Синтез" (the designed synthetic sound) and "Запись 1..n" (each recorded CC0 variant),
    /// plus the recorded loops and ambience beds. Arrow keys pick a row, 1 = synthetic, 2..9 = recorded variants, Esc
    /// closes the board. Debug/QA only: never created in normal play.
    /// </summary>
    public sealed class SfxCompareBoard : MonoBehaviour
    {
        private ProceduralSfx _sfx;
        private Vector2 _scroll;
        private int _row;
        private string _last = string.Empty;
        private SfxKind[] _kinds;

        public static bool Requested => Array.Exists(Environment.GetCommandLineArgs(), a => a == "-sc-sfx-ab");

        public static SfxCompareBoard Install(ProceduralSfx sfx)
        {
            if (!Requested || sfx == null)
            {
                return null;
            }

            var b = sfx.gameObject.AddComponent<SfxCompareBoard>();
            b._sfx = sfx;
            b._kinds = (SfxKind[])Enum.GetValues(typeof(SfxKind));
            return b;
        }

        private static readonly UnityEngine.InputSystem.Key[] Digits =
        {
            UnityEngine.InputSystem.Key.Digit1, UnityEngine.InputSystem.Key.Digit2, UnityEngine.InputSystem.Key.Digit3,
            UnityEngine.InputSystem.Key.Digit4, UnityEngine.InputSystem.Key.Digit5, UnityEngine.InputSystem.Key.Digit6,
            UnityEngine.InputSystem.Key.Digit7, UnityEngine.InputSystem.Key.Digit8, UnityEngine.InputSystem.Key.Digit9,
        };

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                enabled = false;
                return;
            }

            if (kb.downArrowKey.wasPressedThisFrame)
            {
                _row = Mathf.Min(_kinds.Length - 1, _row + 1);
            }

            if (kb.upArrowKey.wasPressedThisFrame)
            {
                _row = Mathf.Max(0, _row - 1);
            }

            for (int k = 0; k < Digits.Length; k++)
            {
                if (kb[Digits[k]].wasPressedThisFrame)
                {
                    Play(_kinds[_row], k > 0, k - 1);
                }
            }
        }

        private void OnDisable() => _last = string.Empty;

        private void Play(SfxKind kind, bool recorded, int variant)
        {
            string n = _sfx.PlayForComparison(kind, recorded, variant);
            _last = kind + " — " + (recorded ? "запись " + (variant + 1) : "синтез") + ": " + (n ?? "нет файла");
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(20, 20, 760, Screen.height - 40), GUI.skin.box);
            GUILayout.Label("Сравнение звуков (-sc-sfx-ab). ↑/↓ — строка, 1 — синтез, 2…9 — записи, Esc — закрыть.");
            GUILayout.Label("Последний: " + _last);
            _scroll = GUILayout.BeginScrollView(_scroll);
            for (int i = 0; i < _kinds.Length; i++)
            {
                var kind = _kinds[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label((i == _row ? "▶ " : "   ") + kind, GUILayout.Width(220));
                if (GUILayout.Button("Синтез", GUILayout.Width(90)))
                {
                    _row = i;
                    Play(kind, false, 0);
                }

                int files = ProceduralSfx.RecordedFiles(kind);
                for (int v = 0; v < files; v++)
                {
                    if (GUILayout.Button("Запись " + (v + 1), GUILayout.Width(90)))
                    {
                        _row = i;
                        Play(kind, true, v);
                    }
                }

                if (files == 0)
                {
                    GUILayout.Label("— только синтез (сигнал задуман синтетическим)");
                }

                GUILayout.EndHorizontal();
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
