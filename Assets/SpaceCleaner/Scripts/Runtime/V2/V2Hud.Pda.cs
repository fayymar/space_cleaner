using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The PDA on the left arm (Tab or Q): the view model raises the left wrist (<see cref="V2ViewModelHost.PdaOpen"/>) and this
    /// panel is projected from it in the V1 hologram style. Left: the state of the suit and the tools; right: the statistics.
    /// The world keeps running, so the oxygen stays in the header.
    /// </summary>
    public sealed partial class V2Hud
    {
        /// <summary>The raised wrist display sits this far left of the screen centre (reference pixels, V1 measurement).</summary>
        private const float WristOffsetFromCentre = 270f;

        private const float PdaLineMax = 42f;
        private float _pdaLine = PdaLineMax;
        private float _pdaOpenedAt = -1f;
        private GUIStyle _pdaHeader, _pdaButton, _pdaValue;

        private void PdaStyles()
        {
            if (_pdaHeader != null)
            {
                return;
            }

            _pdaHeader = UiTheme.Label(GUI.skin.label, 26, true);
            _pdaHeader.normal.textColor = UiTheme.Cyan;
            _pdaHeader.wordWrap = false;
            _pdaValue = UiTheme.Label(GUI.skin.label, 22, true);
            _pdaValue.alignment = TextAnchor.MiddleRight;
            _pdaValue.wordWrap = false;
            _pdaButton = new GUIStyle(_button) { border = UiTheme.HoloSlice, overflow = new RectOffset(6, 6, 6, 6) };
            _pdaButton.normal.background = UiTheme.HoloTabIdle;
            _pdaButton.hover.background = UiTheme.HoloTabHot;
            _pdaButton.focused.background = UiTheme.HoloTabHot;
            _pdaButton.active.background = UiTheme.HoloTabActive;
        }

        private void DrawPda(float w)
        {
            PdaStyles();
            if (_pdaOpenedAt < 0f)
            {
                _pdaOpenedAt = Time.unscaledTime;
            }

            float t = GameSettings.HudAnimations ? Mathf.Clamp01((Time.unscaledTime - _pdaOpenedAt) / 0.18f) : 1f;
            GUI.color = new Color(0f, 0.02f, 0.04f, 0.38f * t);
            GUI.DrawTexture(new Rect(0, 0, w, RefH), Texture2D.whiteTexture);
            var plate = new Rect(w * 0.5f - 620f, 130f, 1240f, 760f);
            var savedMatrix = GUI.matrix;
            if (t < 1f)
            {
                float unfold = Mathf.Lerp(0.9f, 1f, Mathf.SmoothStep(0f, 1f, t)); // unfolds from the wrist
                GUIUtility.ScaleAroundPivot(new Vector2(unfold, unfold), new Vector2(plate.x, plate.yMax));
            }

            GUI.color = new Color(1f, 1f, 1f, t);
            if (Event.current.type == EventType.Repaint)
            {
                float wristX = Mathf.Max(plate.x + 200f, w * 0.5f - WristOffsetFromCentre);
                GUI.DrawTexture(new Rect(wristX - 330f, plate.yMax - 4f, 660f, RefH - plate.yMax + 4f), UiTheme.HoloBeam, ScaleMode.StretchToFill, true, 0f, GUI.color, 0f, 0f);
            }

            UiTheme.DrawHolo(plate, UiTheme.HoloFrame, Color.white);
            UiTheme.DrawScanlines(new Rect(plate.x + 8, plate.y + 8, plate.width - 16, plate.height - 16), 0.045f);

            GUI.Label(new Rect(plate.x + 32, plate.y + 20, 800, 40), UiText.PdaTitle, _pdaHeader);
            var o2 = _root.Oxygen.Status;
            GUI.color = o2 == OxygenStatus.Critical || o2 == OxygenStatus.Depleted ? UiTheme.Red : o2 == OxygenStatus.Warning ? UiTheme.Yellow : GUI.color;
            GUI.Label(new Rect(plate.xMax - 332, plate.y + 20, 300, 40), UiText.PdaOxygen(_root.Oxygen.Current), _pdaValue);
            GUI.color = new Color(1f, 1f, 1f, t);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(new Rect(plate.x + 32, plate.y + 66, 220, 2), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange * GUI.color, 0f, 0f);
            }

            var left = new Rect(plate.x + 32, plate.y + 90, 500, plate.height - 190);
            var right = new Rect(left.xMax + 24, left.y, plate.xMax - 32 - left.xMax - 24, left.height);
            UiTheme.DrawHolo(left, UiTheme.HoloInset, Color.white);
            UiTheme.DrawHolo(right, UiTheme.HoloInset, Color.white);
            DrawPdaState(left);
            DrawPdaStatistics(right);
            DrawPdaAdvice(new Rect(plate.x + 32, plate.yMax - 70, plate.width - 32 - 324, 36));
            if (GUI.Button(new Rect(plate.xMax - 292, plate.yMax - 78, 260, 52), V2Text.PdaClose, _pdaButton))
            {
                _root.SetStatsOpen(false);
            }

            GUI.matrix = savedMatrix;
            GUI.color = Color.white;
        }

        /// <summary>One line of advice from the last five minutes of play; nothing is drawn when nothing stands out.</summary>
        private void DrawPdaAdvice(Rect r)
        {
            var a = _root.Advice;
            var item = a.Cause == V2SlowdownCause.None ? null : _root.Game.Catalog.Find(a.ItemId);
            if (item == null)
            {
                return;
            }

            var saved = GUI.color;
            GUI.color = new Color(UiTheme.Cyan.r, UiTheme.Cyan.g, UiTheme.Cyan.b, saved.a);
            GUI.Label(r, V2Text.Advice(a, item), _label);
            GUI.color = saved;
        }

        private void DrawPdaState(Rect r)
        {
            var g = _root.Game;
            float y = r.y + 14;
            int tools = 0;
            for (int i = 0; i < V2Root.ToolCount; i++)
            {
                tools += _root.Owns((V2Tool)i) ? 1 : 0;
            }

            FitPdaLines(r, 2, 4 + (_root.Fleet.CollectorCount > 0 ? 1 : 0) + tools, 10f);
            PdaHeading(r, ref y, V2Text.PdaStateTitle);
            PdaLine(r, ref y, V2Text.CreditsLabel, V2Text.Credits(g.Wallet.CreditsCents));
            PdaLine(r, ref y, V2Text.BackpackLabel, V2Text.Pieces(_root.BackpackCount, _root.BackpackCapacity));
            PdaLine(r, ref y, V2Text.FuelLabel, V2Text.Fuel(g.Tank.ContentMilli) + " / " + V2Text.Fuel(g.Tank.CapacityMilli));
            PdaLine(r, ref y, V2Text.Drones, _root.Fleet.CollectorCount.ToString());
            if (_root.Fleet.CollectorCount > 0)
            {
                PdaLine(r, ref y, V2Text.DroneChargeName, V2Text.N((long)g.DroneCharge) + " / " + V2Text.N((long)g.DroneChargeCapacity));
            }

            y += 10;
            PdaHeading(r, ref y, V2Text.PdaToolsTitle);
            for (int i = 0; i < V2Root.ToolCount; i++)
            {
                var tool = (V2Tool)i;
                if (_root.Owns(tool))
                {
                    PdaLine(r, ref y, V2Text.ToolFullName(tool), "[" + (i + 1) + "]");
                }
            }
        }

        private void DrawPdaStatistics(Rect r)
        {
            var g = _root.Game;
            float y = r.y + 14;
            FitPdaLines(r, 1, 11 + (g.Sectors != null ? V2SectorMap.Count : 0), 0f);
            PdaHeading(r, ref y, V2Text.StatsTitle.ToUpperInvariant());
            PdaLine(r, ref y, V2Text.PlayTime, V2Text.Duration(g.PlaySeconds));
            PdaLine(r, ref y, V2Text.ProgressLabel, V2Text.Progress(g.Ledger.BurnedOriginals, g.Ledger.OriginalCount));
            for (int s = 0; g.Sectors != null && s < V2SectorMap.Count; s++)
            {
                PdaLine(r, ref y, V2Text.SectorName(s), g.IsSectorOpen(s) ? V2Text.Percent(g.SectorBurned(s), g.Sectors.Size[s]) : V2Text.SectorClosed);
            }

            PdaLine(r, ref y, V2Text.CreditsLabel + V2Text.PerMinute, V2Text.N((long)g.Meter.CreditsPerMinute(g.PlaySeconds)));
            PdaLine(r, ref y, V2Text.IdsPerMinute, V2Text.N((long)g.Meter.IdsPerMinute(g.PlaySeconds)));
            int all = Mathf.Max(1, g.ManualOriginalsBurned + g.AutomatedOriginalsBurned);
            PdaLine(r, ref y, V2Text.ManualShare, (g.ManualOriginalsBurned * 100 / all) + " % / " + (g.AutomatedOriginalsBurned * 100 / all) + " %");
            int h = Mathf.Min(V2Game.HourBuckets - 1, (int)(g.PlaySeconds / 3600));
            int hourAll = Mathf.Max(1, g.ManualByHour[h] + g.AutomatedByHour[h]);
            PdaLine(r, ref y, V2Text.Automation + " (" + (h + 1) + (UiText.En ? " h" : " ч") + ")", (g.AutomatedByHour[h] * 100 / hourAll) + " %");
            PdaLine(r, ref y, V2Text.FurnaceYield, "×" + (g.FurnaceStats.CreditYieldBp / 10000.0).ToString("0.00") + " / ×" + (g.FurnaceStats.FuelYieldBp / 10000.0).ToString("0.00"));
            PdaLine(r, ref y, V2Text.Earned, V2Text.Credits(g.Wallet.TotalEarnedCents));
            PdaLine(r, ref y, V2Text.Spent, V2Text.Credits(g.Wallet.TotalSpentCents));
            PdaLine(r, ref y, V2Text.RareIncome, V2Text.Credits(g.RareBonusPaidCents));
            PdaLine(r, ref y, V2Text.OverflowIncome, V2Text.Credits(g.OverflowCreditsCents));
        }

        /// <summary>Lines move closer together when a column has more of them than its panel holds.</summary>
        private void FitPdaLines(Rect r, int headings, int lines, float gaps) =>
            _pdaLine = Mathf.Min(PdaLineMax, (r.height - 14f - 8f - headings * 44f - gaps) / Mathf.Max(1, lines));

        private void PdaHeading(Rect r, ref float y, string text)
        {
            GUI.Label(new Rect(r.x + 22, y, r.width - 44, 36), text, _pdaHeader);
            y += 44;
        }

        private void PdaLine(Rect r, ref float y, string name, string value)
        {
            GUI.Label(new Rect(r.x + 22, y, r.width - 44, 34), name, _label);
            GUI.Label(new Rect(r.x + 22, y, r.width - 44, 34), value, _pdaValue);
            y += _pdaLine;
        }
    }
}
