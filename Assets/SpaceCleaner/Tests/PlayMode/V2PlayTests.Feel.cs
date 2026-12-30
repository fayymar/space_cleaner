using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>The feel of the V2 tools: recoil, misses, the pickup number, the full backpack, the recycler's flash, the effects.</summary>
    public sealed partial class V2PlayTests
    {
        private void BuyAll(params string[] ids)
        {
            Assert.IsTrue(_root.Game.Wallet.TryAdd(50_000_000 * V2Units.CreditCentsPerCredit));
            foreach (string id in ids)
            {
                Assert.IsTrue(_root.TryBuy(id), id);
            }
        }

        private int Small() => Nearest(id => _root.Game.Ledger.SizeOf(id) == V2SizeClass.Small && _root.Game.Ledger.StateOf(id) == V2PieceState.InWorld);

        [UnityTest]
        public IEnumerator Feel_AShotKicksTheTool_ByTheHandMotionSetting_AndNeverTheCamera()
        {
            yield return Build();
            BuyAll("net");
            var hands = _root.transform.root.GetComponentInChildren<ToolViewModel>();
            foreach (int motion in new[] { 0, 2 })
            {
                GameSettings.HandMotion = motion;
                _root.SelectTool(V2Tool.Net);
                yield return AimAt(Small(), 6f);
                yield return Until(() => _root.CooldownLeft(V2Tool.Net) <= 0f, 10f, "the net's recharge");
                var before = _root.ViewCamera.transform.localPosition;
                int shots = _root.ShotCount;
                Assert.Greater(_root.FireNet(), 0);
                Assert.AreEqual(shots + 1, _root.ShotCount);
                float peak = 0f;
                for (float end = Time.time + 0.6f; Time.time < end;)
                {
                    yield return null;
                    peak = Mathf.Max(peak, hands.Recoil);
                    Assert.AreEqual(before, _root.ViewCamera.transform.localPosition, "no camera shake");
                }

                if (motion == 0)
                {
                    Assert.AreEqual(0f, peak, "hand motion off: no recoil");
                }
                else
                {
                    Assert.Greater(peak, 0.1f);
                }

                Assert.AreEqual(0f, hands.Recoil, 1e-3f, "back at rest");
            }
        }

        [UnityTest]
        public IEnumerator Feel_UpgradesShowOnTheTool_InThreeSteps_OnTheHandLayerOnly()
        {
            yield return Build();
            BuyAll("net");
            var hands = _root.transform.root.GetComponentInChildren<ToolViewModel>();
            Assert.AreEqual(0, hands.Upgrades.Stage, "bare hands");
            _root.SelectTool(V2Tool.Net);
            yield return AimAt(Small(), 6f);
            if (ArtLibrary.Active == null)
            {
                Assert.Ignore("no art library: the tools have no models to add details to");
            }

            yield return Until(() => hands.Upgrades.Tool == "net", 5f, "the net in the hands");
            Assert.AreEqual(V2ToolStage.Bought, hands.Upgrades.Stage);
            float dim = hands.Upgrades.Glow;

            foreach (string id in new[] { "net", "net_spread", "net_capacity", "net_power" })
            {
                while (_root.Game.Shop.LevelOf(id) < _root.Game.Catalog.Find(id).MaxLevel)
                {
                    Assert.IsTrue(_root.TryBuy(id), id);
                }
            }

            yield return Until(() => hands.Upgrades.Stage == V2ToolStage.Full, 5f, "the finished net");
            Assert.Greater(hands.Upgrades.Glow, dim);
            int shown = 0;
            foreach (var r in hands.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name.StartsWith("Upgrade") && r.enabled)
                {
                    Assert.AreEqual(ToolViewModel.ViewModelLayer, r.gameObject.layer);
                    Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode);
                    shown++;
                }
            }

            Assert.AreEqual(5, shown, "details, lenses and three groups of lights");
            _root.SelectTool(V2Tool.Hands);
            yield return Until(() => hands.Upgrades.Stage == 0, 5f, "bare hands again");
        }

        [UnityTest]
        public IEnumerator Feel_ThePickupNumber_CountsAndCanBeSwitchedOff()
        {
            yield return Build();
            var hud = _root.transform.root.GetComponentInChildren<V2HudCanvas>();
            yield return AimAt(Small(), 2.2f);
            Assert.IsTrue(_root.HandClick());
            yield return null;
            yield return null;
            Assert.AreEqual("+1", hud.PickupNumber);
            yield return new WaitForSeconds(1.1f);
            Assert.IsNull(hud.PickupNumber);

            GameSettings.PickupNumbers = false;
            yield return AimAt(Small(), 2.2f);
            Assert.IsTrue(_root.HandClick());
            yield return null;
            yield return null;
            Assert.IsNull(hud.PickupNumber);
        }

        [UnityTest]
        public IEnumerator Feel_TheEffectsShow_StayWithinTheirBudget_AndEnd()
        {
            yield return Build();
            var fx = _root.transform.root.GetComponentInChildren<V2ToolFx>();
            if (fx == null)
            {
                Assert.Ignore("no art library: the effects have no material");
            }

            BuyAll("backpack", "backpack", "gravity", "net", "graviton", "phase", "relay");
            foreach (var tool in new[] { V2Tool.Net, V2Tool.Phase, V2Tool.Relay })
            {
                _root.SelectTool(tool);
                yield return AimAt(Small(), 7f);
                int hit = tool == V2Tool.Relay ? _root.FireRelay() : _root.FireNet(tool);
                Assert.Greater(hit, 0, tool.ToString());
                int most = 0;
                for (float end = Time.time + 0.5f; Time.time < end;)
                {
                    yield return null;
                    most = Mathf.Max(most, fx.Quads);
                }

                Assert.That(most, Is.InRange(1, V2ToolFx.MaxQuads), tool.ToString());
                yield return Until(() => _root.PullCount == 0, 10f, "the catch arriving");
                yield return new WaitForSeconds(1.3f);
                Assert.AreEqual(0, fx.Quads, tool + " leaves nothing behind");
            }
        }

        [UnityTest]
        public IEnumerator Feel_APieceLetGoOnTheWay_IsBackInItsPlaceAndSize()
        {
            yield return Build();
            BuyAll("gravity", "net", "graviton");
            _root.SelectTool(V2Tool.Graviton);
            int piece = Small();
            yield return AimAt(piece, 8f);
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            yield return Until(() => _root.PullCount > 0, 5f, "the Graviton pulling");
            yield return new WaitForSeconds(0.25f);
            _input.Held = default;
            yield return Until(() => _root.PullCount == 0, 5f, "letting go");
            foreach (var tag in _root.transform.root.GetComponentsInChildren<V2PieceTag>())
            {
                if (tag.Piece >= 0 && _root.IsVisible(tag.Piece))
                {
                    Assert.Less((tag.transform.position - _root.PositionOf(tag.Piece)).magnitude, 0.01f, "piece " + tag.Piece);
                    Assert.Greater(tag.transform.localScale.x, 0.001f);
                }
            }
        }

        [UnityTest]
        public IEnumerator Feel_ABigDelivery_FlashesStrongerThanASmallOne()
        {
            var before = LookSettings.Effects;
            LookSettings.Effects = LookEffects.Recycler;
            yield return Build();
            try
            {
                var batch = new System.Collections.Generic.List<int>();
                for (int id = 0; batch.Count < 30; id++)
                {
                    if (_root.Game.Ledger.TryPickUp(id, 97))
                    {
                        batch.Add(id);
                    }
                }

                _root.Game.DeliverAll(batch, 97);
                yield return null;
                Assert.AreEqual(30, _root.LastBurstPieces);
                Assert.Greater(_root.Furnace.FlashLevel, 0.7f, "one object gives about 0.5: the batch must count");
            }
            finally
            {
                LookSettings.Effects = before;
            }
        }
    }
}
