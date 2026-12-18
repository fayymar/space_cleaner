using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M18: the "Processing" tab of the ship's equipment terminal. Each module shows what it does in plain numbers
    /// (+N % credits, +N % fuel, +N % station speed), its price and what it needs; the install rule is the session's
    /// <see cref="GameSession.CheckModule"/>, the same the PDA shows.
    /// </summary>
    public sealed partial class HudView
    {
        private void DrawModules(GameSession s)
        {
            GUILayout.Label(UiText.ModulesHint, _label);
            GUI.color = UiTheme.Cyan;
            GUILayout.Label(UiText.ModulesTotals(s.ModuleCreditsPercent, s.ModuleFuelPercent, s.ModuleThroughputPercent), _labelBold);
            GUI.color = Color.white;
            GUILayout.Space(8);
            foreach (var m in s.ModuleCatalog.Modules)
            {
                var state = s.CheckModule(m.Id);
                GUILayout.BeginHorizontal(_box);
                GUILayout.BeginVertical();
                GUILayout.Label(UiText.ModuleName(m.Kind), _labelBold);
                GUILayout.Label(UiText.ModuleDescription(m.Kind), _labelSmallShop);
                GUI.color = UiTheme.Cyan;
                GUILayout.Label(UiText.ModuleEffect(m), _labelSmallShop);
                GUI.color = new Color(0.75f, 0.78f, 0.82f);
                GUILayout.Label(UiText.ModulePayback(m, s.Balance.CreditsPerUnit), _labelSmallShop); // owner requirement 15
                GUI.color = state == ModuleOutcome.AlreadyInstalled ? UiTheme.Green : state == ModuleOutcome.Installed ? Color.white : UiTheme.Yellow;
                GUILayout.Label(UiText.ModuleState(state, m, s), _labelSmallShop);
                GUI.color = Color.white;
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                if (state != ModuleOutcome.AlreadyInstalled)
                {
                    GUILayout.Label(UiText.PdaCost(m.CostCredits), _labelBold, GUILayout.Width(170));
                    GUI.enabled = state == ModuleOutcome.Installed;
                    if (GUILayout.Button(UiText.ModuleInstall, _button, GUILayout.Width(220), GUILayout.Height(48)))
                    {
                        root.TryInstallModule(m.Id);
                        GUIUtility.ExitGUI();
                    }

                    GUI.enabled = true;
                }

                GUILayout.EndHorizontal();
            }
        }
    }
}
