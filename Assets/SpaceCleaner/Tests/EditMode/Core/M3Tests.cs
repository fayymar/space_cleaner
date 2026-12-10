using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M3: large wrecks in a ring, parts released by cutting, volume conservation.</summary>
    public class WreckLayoutTests
    {
        [Test]
        public void TenWrecks_ThreeKindsInTurn_InARingOutsideTheSmallField()
        {
            var b = TestBalances.Prototype();
            var layout = WreckFieldGenerator.Generate(b, b.DebrisCount);
            Assert.That(layout.Wrecks.Length, Is.EqualTo(10));
            var kinds = new HashSet<string>();
            for (int w = 0; w < layout.Wrecks.Length; w++)
            {
                var wreck = layout.Wrecks[w];
                Assert.That(wreck.TypeIndex, Is.EqualTo(w % 3));
                kinds.Add(b.WreckTypes[wreck.TypeIndex].Id);

                var p = wreck.Position;
                float horizontal = (float)Math.Sqrt(p.X * p.X + p.Z * p.Z);
                Assert.That(horizontal, Is.InRange(b.Wrecks.MinDistance - 1e-3f, b.Wrecks.MaxDistance + 1e-3f));
                Assert.That(Math.Abs(p.Y), Is.LessThanOrEqualTo(b.Wrecks.MaxHeight + 1e-3f));
                Assert.That(p.Magnitude, Is.GreaterThan(b.Field.OuterRadius), "Wrecks lie farther than the small debris.");

                double azimuth = Math.Atan2(p.X, p.Z) * 180.0 / Math.PI;
                Assert.That(Math.Abs(azimuth), Is.GreaterThanOrEqualTo(b.Wrecks.RouteClearanceDegrees - 1e-3),
                    "The capsule's route to the mother ship (+Z) stays clear.");
            }

            CollectionAssert.AreEquivalent(new[] { "satellite", "fuel_tank", "rocket_stage" }, kinds);
        }

        [Test]
        public void Wrecks_DoNotOverlap()
        {
            var b = TestBalances.Prototype();
            var wrecks = WreckFieldGenerator.Generate(b, b.DebrisCount).Wrecks;
            for (int i = 0; i < wrecks.Length; i++)
            {
                for (int j = i + 1; j < wrecks.Length; j++)
                {
                    float d = Float3.Distance(wrecks[i].Position, wrecks[j].Position);
                    Assert.That(d, Is.GreaterThan(15f), $"Wrecks {i} and {j} are only {d} m apart.");
                }
            }
        }

        [Test]
        public void Layout_IsDeterministic()
        {
            var a = WreckFieldGenerator.Generate(TestBalances.Prototype(), 300);
            var b = WreckFieldGenerator.Generate(TestBalances.Prototype(), 300);
            Assert.That(a.Chunks.Length, Is.EqualTo(b.Chunks.Length));
            for (int i = 0; i < a.Wrecks.Length; i++)
            {
                Assert.That(a.Wrecks[i].Position, Is.EqualTo(b.Wrecks[i].Position));
                Assert.That(a.Wrecks[i].YawDegrees, Is.EqualTo(b.Wrecks[i].YawDegrees));
            }

            for (int i = 0; i < a.Chunks.Length; i++)
            {
                Assert.That(a.Chunks[i].Position, Is.EqualTo(b.Chunks[i].Position));
            }
        }

        [Test]
        public void EveryWreck_IsExactlyTheSumOfItsParts()
        {
            var b = TestBalances.Prototype();
            var layout = WreckFieldGenerator.Generate(b, 300);
            int expectedId = 300;
            long all = 0;
            foreach (var wreck in layout.Wrecks)
            {
                var type = b.WreckTypes[wreck.TypeIndex];
                Assert.That(wreck.PointCount, Is.InRange(3, 6), "Approved: 3–6 attachment points.");
                Assert.That(wreck.FirstChunkId, Is.EqualTo(expectedId), "Part ids follow each other without gaps.");
                long sum = 0;
                for (int k = 0; k < wreck.ChunkCount; k++)
                {
                    var chunk = layout.Chunks[wreck.FirstChunkId - 300 + k];
                    Assert.That(chunk.Id, Is.EqualTo(wreck.FirstChunkId + k));
                    string expectedType = k < wreck.PointCount ? type.PartTypeId : type.CoreTypeId;
                    Assert.That(b.DebrisTypes[chunk.TypeIndex].Id, Is.EqualTo(expectedType));
                    Assert.That(chunk.Units, Is.EqualTo(b.DebrisTypes[chunk.TypeIndex].Units));
                    Assert.That(chunk.Units, Is.LessThanOrEqualTo(b.InventoryBaseCapacityUnits), "Every part fits into the base cargo.");
                    sum += chunk.Units;
                }

                Assert.That(wreck.Units, Is.EqualTo(sum));
                all += sum;
                expectedId += wreck.ChunkCount;
            }

            Assert.That(all, Is.EqualTo(b.ComputeWreckUnits()));
            Assert.That(all, Is.EqualTo(327));
        }

        [Test]
        public void ReleasedPart_FloatsJustOutsideWhereItWasAttached()
        {
            var b = TestBalances.Prototype();
            var layout = WreckFieldGenerator.Generate(b, 300);
            var wreck = layout.Wrecks[0];
            var type = b.WreckTypes[wreck.TypeIndex];
            for (int p = 0; p < wreck.PointCount; p++)
            {
                var chunk = layout.Chunks[wreck.FirstChunkId - 300 + p];
                var attached = wreck.Position + WreckFieldGenerator.RotateYaw(WreckFieldGenerator.AttachedPartLocal(type, p, chunk.Scale), wreck.YawDegrees);
                Assert.That(Float3.Distance(chunk.Position, attached), Is.EqualTo(b.Wrecks.PartDriftMeters).Within(1e-3f));
                var point = wreck.Position + WreckFieldGenerator.RotateYaw(WreckFieldGenerator.AttachmentLocal(type, p), wreck.YawDegrees);
                Assert.That(Float3.Distance(point, wreck.Position), Is.EqualTo(type.Radius).Within(1e-3f));
            }

            var core = layout.Chunks[wreck.CoreChunkId - 300];
            Assert.That(core.Position, Is.EqualTo(wreck.Position), "The core stays where the wreck was.");
        }

        [Test]
        public void RotateYaw_MatchesUnityConvention()
        {
            // Quaternion.Euler(0, 90, 0) * forward = right; * right = back.
            var f = WreckFieldGenerator.RotateYaw(Float3.Forward, 90f);
            Assert.That(f.X, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(f.Z, Is.EqualTo(0f).Within(1e-5f));
            var r = WreckFieldGenerator.RotateYaw(Float3.Right, 90f);
            Assert.That(r.Z, Is.EqualTo(-1f).Within(1e-5f));
        }

        [Test]
        public void SmallField_IsUnchangedByM3()
        {
            // M2 saves keep working only if the 300 small pieces are exactly where they were.
            var m2 = BalanceMigration.M2Defaults();
            var now = TestBalances.Prototype();
            var a = DebrisFieldGenerator.Generate(m2);
            var b = DebrisFieldGenerator.Generate(now);
            Assert.That(b.Length, Is.EqualTo(a.Length));
            for (int i = 0; i < a.Length; i++)
            {
                Assert.That(b[i].TypeIndex, Is.EqualTo(a[i].TypeIndex));
                Assert.That(b[i].Position, Is.EqualTo(a[i].Position));
            }

            Assert.That(now.ComputeSmallDebrisUnits(), Is.EqualTo(405));
        }
    }

    public class CuttingTests
    {
        private static GameSession WithCutter()
        {
            var s = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            s.Wallet.TryAdd(ResourceKind.Credits, 10);
            Assert.That(s.TryPurchaseUpgrade("cutter_1"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.TrySelectTool(ToolKind.Cutter), Is.True);
            return s;
        }

        private static void AssertInvariants(GameSession s)
        {
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void WithoutCutter_NothingHappens()
        {
            var s = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            Assert.That(s.TickCut(0, 0, 100), Is.EqualTo(CutOutcome.NoCutter));
            Assert.That(s.TrySelectTool(ToolKind.Cutter), Is.False, "A tool that was not bought cannot be taken.");
            Assert.That(s.SelectedTool, Is.EqualTo(ToolKind.Hands));
            Assert.That(s.GetCutMask(0), Is.EqualTo(0));
        }

        [Test]
        public void CutterMustBeInHand()
        {
            var s = WithCutter();
            s.TrySelectTool(ToolKind.Hands);
            Assert.That(s.TickCut(0, 0, 100), Is.EqualTo(CutOutcome.ToolNotSelected));
            Assert.That(s.GetCutMask(0), Is.EqualTo(0));
        }

        [Test]
        public void CuttingAPoint_TakesItsCutSeconds()
        {
            var s = WithCutter();
            double seconds = s.Balance.WreckTypes[0].CutSeconds; // wreck 0 is a satellite: 2.5 s
            Assert.That(s.CutSecondsFor(0), Is.EqualTo(seconds));
            Assert.That(s.TickCut(0, 1, 1.0), Is.EqualTo(CutOutcome.Cutting));
            Assert.That(s.GetCutProgress(0, 1), Is.EqualTo(1.0 / seconds).Within(1e-9));
            Assert.That(s.TickCut(0, 1, 1.0), Is.EqualTo(CutOutcome.Cutting));
            Assert.That(s.IsPointCut(0, 1), Is.False);
            Assert.That(s.TickCut(0, 1, 0.6), Is.EqualTo(CutOutcome.PointCut));
            Assert.That(s.IsPointCut(0, 1), Is.True);
            Assert.That(s.TickCut(0, 1, 1.0), Is.EqualTo(CutOutcome.AlreadyCut));
            AssertInvariants(s);
        }

        [Test]
        public void BetterCutter_IsFaster()
        {
            var s = WithCutter();
            double tier1 = s.CutSecondsFor(0);
            Assert.That(s.TryPurchaseUpgrade("cutter_2"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.CutterTier, Is.EqualTo(2));
            Assert.That(s.CutSecondsFor(0), Is.EqualTo(tier1 / 1.6).Within(1e-6));
        }

        [Test]
        public void InvalidTargets_AreRejected()
        {
            var s = WithCutter();
            Assert.That(s.TickCut(-1, 0, 1), Is.EqualTo(CutOutcome.InvalidTarget));
            Assert.That(s.TickCut(99, 0, 1), Is.EqualTo(CutOutcome.InvalidTarget));
            Assert.That(s.TickCut(0, -1, 1), Is.EqualTo(CutOutcome.InvalidTarget));
            Assert.That(s.TickCut(0, s.Wrecks[0].PointCount, 1), Is.EqualTo(CutOutcome.InvalidTarget));
            Assert.That(s.TickCut(0, 0, double.NaN), Is.EqualTo(CutOutcome.Cutting));
            Assert.That(s.GetCutProgress(0, 0), Is.EqualTo(0.0), "NaN time does not advance the cut.");
        }

        [Test]
        public void CutPart_BecomesOrdinaryDebris_UnitsAreOnlyMoved()
        {
            var s = WithCutter();
            var wreck = s.Wrecks[0];
            int part = wreck.PartChunkId(2);
            long total = s.Ledger.TotalUnits;
            long attached = s.Ledger.AttachedUnits;
            Assert.That(s.TryCollect(part), Is.EqualTo(CollectOutcome.NotInWorld), "An attached part cannot be grabbed.");

            WreckCutResult? seen = null;
            s.WreckPartCut += r => seen = r;
            Assert.That(s.TickCut(0, 2, 100), Is.EqualTo(CutOutcome.PointCut));
            Assert.That(seen.HasValue, Is.True);
            Assert.That(seen.Value.ReleasedIds, Is.EqualTo(new[] { part }));
            Assert.That(seen.Value.WreckDestroyed, Is.False);
            Assert.That(s.Ledger.GetLocation(part), Is.EqualTo(DebrisLocation.World));
            Assert.That(s.Ledger.TotalUnits, Is.EqualTo(total), "Cutting creates nothing.");
            Assert.That(s.Ledger.AttachedUnits, Is.EqualTo(attached - s.Ledger.GetUnits(part)));
            Assert.That(s.TryCollect(part), Is.EqualTo(CollectOutcome.Collected));
            AssertInvariants(s);
        }

        [Test]
        public void LastCut_ReleasesTheCore_AndTheWreckFallsApart()
        {
            var s = WithCutter();
            var wreck = s.Wrecks[1];
            var results = new List<WreckCutResult>();
            s.WreckPartCut += results.Add;
            for (int p = 0; p < wreck.PointCount - 1; p++)
            {
                Assert.That(s.TickCut(1, p, 100), Is.EqualTo(CutOutcome.PointCut));
                Assert.That(s.IsWreckDestroyed(1), Is.False);
                Assert.That(s.Ledger.GetLocation(wreck.CoreChunkId), Is.EqualTo(DebrisLocation.Attached));
            }

            Assert.That(s.TickCut(1, wreck.PointCount - 1, 100), Is.EqualTo(CutOutcome.WreckDestroyed));
            Assert.That(s.IsWreckDestroyed(1), Is.True);
            Assert.That(s.DestroyedWreckCount, Is.EqualTo(1));
            Assert.That(results[results.Count - 1].ReleasedIds, Is.EqualTo(new[] { wreck.PartChunkId(wreck.PointCount - 1), wreck.CoreChunkId }));
            Assert.That(results[results.Count - 1].WreckDestroyed, Is.True);

            long freed = 0;
            for (int id = wreck.FirstChunkId; id <= wreck.CoreChunkId; id++)
            {
                Assert.That(s.Ledger.GetLocation(id), Is.EqualTo(DebrisLocation.World));
                freed += s.Ledger.GetUnits(id);
            }

            Assert.That(freed, Is.EqualTo(wreck.Units), "Volume is conserved: the wreck is exactly its parts.");
            AssertInvariants(s);
        }

        [Test]
        public void Death_ReturnsCarriedPartsToSpace_NotBackOntoTheWreck()
        {
            var s = WithCutter();
            int part = s.Wrecks[0].PartChunkId(0);
            s.TickCut(0, 0, 100);
            s.TryCollect(part);
            s.Die();
            Assert.That(s.Ledger.GetLocation(part), Is.EqualTo(DebrisLocation.World));
            Assert.That(s.IsPointCut(0, 0), Is.True, "A cut stays cut.");
            AssertInvariants(s);
        }

        [Test]
        public void RecycledParts_PayLikeAnyDebris()
        {
            var s = WithCutter();
            long before = s.Wallet.Credits;
            TestPlay.CutWholeWreck(s, 0);
            TestPlay.CollectEverythingFloating(s);
            Assert.That(s.Ledger.AttachedUnits, Is.EqualTo(s.Wrecks[1].Units), "Only the untouched wreck is left.");
            Assert.That(s.Wallet.Credits - before, Is.EqualTo((12 + s.Wrecks[0].Units) * s.Balance.CreditsPerUnit));
            AssertInvariants(s);
        }

        [Test]
        public void RandomizedPlayWithWrecks_NeverBreaksInvariants()
        {
            var s = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            var rng = new DeterministicRandom(777);
            long total = s.Ledger.TotalUnits;
            for (int step = 0; step < 4000; step++)
            {
                switch (rng.Range(0, 7))
                {
                    case 0: s.TryCollect(rng.Range(-1, s.Ledger.Count + 1)); break;
                    case 1: s.RecycleCarried(); break;
                    case 2: s.TickCut(rng.Range(-1, 3), rng.Range(-1, 6), rng.NextDouble() * 2.0); break;
                    case 3: s.TrySelectTool((ToolKind)rng.Range(0, 4)); break;
                    case 4: s.TryPurchaseBranch(GameSession.ToolShopBranches[rng.Range(0, 2)]); break;
                    case 5: if (rng.NextDouble() < 0.05) { s.Die(); } break;
                    default: s.Tick(rng.NextDouble(), rng.NextDouble() < 0.5); break;
                }

                Assert.That(s.CheckInvariants(out string problem), Is.True, $"step {step}: {problem}");
                Assert.That(s.Ledger.TotalUnits, Is.EqualTo(total));
            }

            Assert.That(s.DestroyedWreckCount, Is.GreaterThan(0), "The monkey test should reach the cutting part of the game.");
        }
    }

    public class ToolTests
    {
        [Test]
        public void Hands_AreAlwaysOwned_ToolsAreBought()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            Assert.That(s.OwnsTool(ToolKind.Hands), Is.True);
            Assert.That(s.OwnsTool(ToolKind.Magnet), Is.False);
            Assert.That(s.OwnsTool(ToolKind.Cutter), Is.False);
            Assert.That(s.MagnetRange, Is.EqualTo(0f));
            Assert.That(s.TrySelectTool(ToolKind.Magnet), Is.False);
            Assert.That(s.TrySelectTool((ToolKind)42), Is.False);

            s.Wallet.TryAdd(ResourceKind.Credits, 1000);
            var selected = new List<ToolKind>();
            s.ToolSelected += selected.Add;
            Assert.That(s.TryPurchaseBranch(UpgradeEffectKind.MagnetTier), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.MagnetTier, Is.EqualTo(1));
            Assert.That(s.TrySelectTool(ToolKind.Magnet), Is.True);
            Assert.That(s.TrySelectTool(ToolKind.Magnet), Is.True, "Selecting the same tool again is fine.");
            Assert.That(selected, Is.EqualTo(new[] { ToolKind.Magnet }), "The event fires only on a change.");
        }

        [Test]
        public void MagnetTiers_IncreaseRangeAndPull()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            s.Wallet.TryAdd(ResourceKind.Credits, 1000);
            float lastRange = 0f, lastPull = 0f;
            for (int tier = 1; tier <= 3; tier++)
            {
                Assert.That(s.TryPurchaseBranch(UpgradeEffectKind.MagnetTier), Is.EqualTo(PurchaseOutcome.Purchased));
                Assert.That(s.MagnetTier, Is.EqualTo(tier));
                Assert.That(s.MagnetRange, Is.GreaterThan(lastRange));
                Assert.That(s.MagnetPullSpeed, Is.GreaterThan(lastPull));
                lastRange = s.MagnetRange;
                lastPull = s.MagnetPullSpeed;
            }

            Assert.That(s.TryPurchaseBranch(UpgradeEffectKind.MagnetTier), Is.EqualTo(PurchaseOutcome.AlreadyOwned));
        }

        [Test]
        public void ToolShop_TwoBranches_ThreeLevels_MagnetCheaperThanCutter()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            foreach (var branch in GameSession.ToolShopBranches)
            {
                var offer = s.GetShopOffer(branch);
                Assert.That(offer.TotalLevels, Is.EqualTo(3), branch.ToString());
                Assert.That(offer.Available, Is.True);
            }

            var magnet = s.GetShopOffer(UpgradeEffectKind.MagnetTier).Next;
            var cutter = s.GetShopOffer(UpgradeEffectKind.CutterTier).Next;
            Assert.That(magnet.Id, Is.EqualTo("magnet_1"));
            Assert.That(cutter.Id, Is.EqualTo("cutter_1"));
            Assert.That(magnet.CostCredits, Is.LessThan(cutter.CostCredits));
        }

        [Test]
        public void MagnetPull_NeedsTheMagnet_AFloatingPiece_AndRoom()
        {
            var s = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            Assert.That(s.CanMagnetPull(0), Is.False, "No magnet yet.");
            s.Wallet.TryAdd(ResourceKind.Credits, 5);
            s.TryPurchaseUpgrade("magnet_1");
            Assert.That(s.CanMagnetPull(0), Is.True);
            Assert.That(s.CanMagnetPull(s.Wrecks[0].FirstChunkId), Is.False, "Attached parts stay on the wreck.");
            s.TryCollect(0);
            Assert.That(s.CanMagnetPull(0), Is.False, "Already in the cargo.");
            Assert.That(s.CanMagnetPull(-5), Is.False);
        }

        [Test]
        public void MagnetCone_Geometry()
        {
            var origin = Float3.Zero;
            var forward = Float3.Forward;
            Assert.That(MagnetMath.InCone(origin, forward, new Float3(0, 0, 5), 10f, 25f), Is.True);
            Assert.That(MagnetMath.InCone(origin, forward, new Float3(0, 0, 11), 10f, 25f), Is.False, "Too far.");
            Assert.That(MagnetMath.InCone(origin, forward, new Float3(0, 0, -5), 10f, 25f), Is.False, "Behind.");
            Assert.That(MagnetMath.InCone(origin, forward, new Float3(2, 0, 5), 10f, 25f), Is.True, "≈ 22°.");
            Assert.That(MagnetMath.InCone(origin, forward, new Float3(3, 0, 5), 10f, 25f), Is.False, "≈ 31°.");
            Assert.That(MagnetMath.InCone(origin, Float3.Zero, new Float3(0, 0, 5), 10f, 25f), Is.False, "No direction.");

            var step = MagnetMath.PullStep(new Float3(0, 0, 10), origin, 5f, 0.5f);
            Assert.That(step.Z, Is.EqualTo(7.5f).Within(1e-5f));
            Assert.That(MagnetMath.PullStep(new Float3(0, 0, 1), origin, 5f, 1f), Is.EqualTo(origin), "Does not overshoot.");
        }
    }

    public class WreckSaveTests
    {
        private static GameSession PlayedWithWrecks()
        {
            var s = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            s.Wallet.TryAdd(ResourceKind.Credits, 10);
            s.TryPurchaseUpgrade("cutter_1");
            s.TrySelectTool(ToolKind.Cutter);
            s.TickCut(0, 0, 100);
            s.TickCut(0, 2, 100);
            TestPlay.CutWholeWreck(s, 1);
            s.TryCollect(s.Wrecks[0].PartChunkId(0)); // carried
            s.TryCollect(s.Wrecks[1].CoreChunkId);
            s.RecycleCarried();                      // recycled
            s.TryCollect(s.Wrecks[0].PartChunkId(2)); // carried
            return s;
        }

        private static GameSession RoundTrip(GameSession s, GameBalance balance, out string error)
        {
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.3.0"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out error), Is.True, error);
            return GameSession.TryRestore(balance, data, out error);
        }

        [Test]
        public void CutWrecks_CarriedAndRecycledParts_RoundTrip()
        {
            var s = PlayedWithWrecks();
            var data = s.CreateSaveData(default, "0.3.0");
            Assert.That(data.SchemaVersion, Is.EqualTo(3));
            Assert.That(data.WreckCutMasks, Is.EqualTo(new[] { 0b101, s.Wrecks[1].FullMask }));
            string text = SaveSerializer.Serialize(data);
            Assert.That(text, Does.Contain("wrecks=5,"));
            Assert.That(text, Does.Contain("tool=2"));

            var r = RoundTrip(s, TestBalances.TinyWithWrecks(), out string error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.SelectedTool, Is.EqualTo(ToolKind.Cutter));
            Assert.That(r.CutterTier, Is.EqualTo(1));
            for (int id = 0; id < s.Ledger.Count; id++)
            {
                Assert.That(r.Ledger.GetLocation(id), Is.EqualTo(s.Ledger.GetLocation(id)), "id " + id);
            }

            Assert.That(r.IsWreckDestroyed(1), Is.True);
            Assert.That(r.Ledger.AttachedUnits, Is.EqualTo(s.Ledger.AttachedUnits));
            Assert.That(r.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void M2Save_LoadsWithEveryWreckIntact()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            s.TryCollect(0);
            var data = s.CreateSaveData(default, "0.2.0");
            data.SchemaVersion = 2;
            data.WreckCutMasks = new List<int>();
            data.WreckChunkCount = 0;
            data.SelectedTool = 0;
            string text = SaveSerializer.Serialize(data)
                .Replace("wrecks=\n", string.Empty).Replace("wreckParts=0\n", string.Empty).Replace("tool=0\n", string.Empty);
            text = text.Substring(0, text.IndexOf("checksum=", StringComparison.Ordinal));
            text += "checksum=" + SaveSerializer.Checksum(text) + "\n";
            Assert.That(text, Does.Not.Contain("wrecks="));

            Assert.That(SaveSerializer.TryDeserialize(text, out var loaded, out string error), Is.True, error);
            var r = GameSession.TryRestore(TestBalances.Prototype(), loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.Ledger.AttachedUnits, Is.EqualTo(327));
            Assert.That(r.Ledger.GetLocation(0), Is.EqualTo(DebrisLocation.Carried));
            Assert.That(r.SelectedTool, Is.EqualTo(ToolKind.Hands));
        }

        [Test]
        public void PartThatWasNeverCut_CannotBeCarriedOrRecycled()
        {
            var s = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            var data = s.CreateSaveData(default, "0.3.0");
            data.CarriedIds = new List<int> { s.Wrecks[0].FirstChunkId };
            Assert.That(GameSession.TryRestore(TestBalances.TinyWithWrecks(), data, out string error), Is.Null);
            Assert.That(error, Does.Contain("never cut"));

            data = s.CreateSaveData(default, "0.3.0");
            data.RecycledRanges = new List<IdRange> { new IdRange(s.Wrecks[1].CoreChunkId, s.Wrecks[1].CoreChunkId) };
            Assert.That(GameSession.TryRestore(TestBalances.TinyWithWrecks(), data, out error), Is.Null);
        }

        [Test]
        public void InvalidCutMasks_AreRejected()
        {
            var s = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            var data = s.CreateSaveData(default, "0.3.0");
            data.WreckCutMasks[0] = 1 << s.Wrecks[0].PointCount; // a point that does not exist
            Assert.That(GameSession.TryRestore(TestBalances.TinyWithWrecks(), data, out string error), Is.Null);
            Assert.That(error, Does.Contain("cut mask"));

            data = s.CreateSaveData(default, "0.3.0");
            data.WreckCutMasks[0] = -1;
            Assert.That(GameSession.TryRestore(TestBalances.TinyWithWrecks(), data, out _), Is.Null);
        }

        [Test]
        public void ChangedWreckLayout_RejectsSavesWithCuts_ButAcceptsUntouchedOnes()
        {
            var played = PlayedWithWrecks();
            var other = TestBalances.TinyWithWrecks();
            other.Wrecks.Count = 3;
            Assert.That(RoundTrip(played, other, out string error), Is.Null);
            Assert.That(error, Does.Contain("wreck layout"));

            var fresh = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            fresh.TryCollect(0);
            var r = RoundTrip(fresh, other, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.Wrecks.Count, Is.EqualTo(3));
        }

        [Test]
        public void UnknownTool_FallsBackToHands()
        {
            var s = GameSession.CreateNew(TestBalances.TinyWithWrecks());
            var data = s.CreateSaveData(default, "0.3.0");
            data.SelectedTool = 2; // cutter, but not owned
            var r = GameSession.TryRestore(TestBalances.TinyWithWrecks(), data, out string error);
            Assert.That(r.SelectedTool, Is.EqualTo(ToolKind.Hands), error);
            data.SelectedTool = 99;
            r = GameSession.TryRestore(TestBalances.TinyWithWrecks(), data, out error);
            Assert.That(r.SelectedTool, Is.EqualTo(ToolKind.Hands), error);
        }
    }

    public class BalanceM3Tests
    {
        [Test]
        public void Defaults_AreValid_AndTheEconomyLeavesAMargin()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.Validate(), Is.Empty);
            long cost = 0;
            foreach (var u in b.Upgrades)
            {
                cost += u.CostCredits;
            }

            long field = b.ComputeFieldUnits() * b.CreditsPerUnit;
            Assert.That(field, Is.EqualTo(732));
            Assert.That(cost, Is.EqualTo(640));
            Assert.That(field - cost, Is.GreaterThanOrEqualTo(cost / 10), "At least a 10 % margin so one missed bolt does not block the shop.");
            Assert.That(b.ComputeSmallDebrisUnits() * b.CreditsPerUnit, Is.GreaterThanOrEqualTo(b.CostWithPrerequisites(b.FindUpgrade("cutter_1"))));
        }

        [Test]
        public void WrecksWithoutACutterInTheShop_AreADeadEnd()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Upgrades.RemoveAll(u => u.Effect == UpgradeEffectKind.CutterTier);
            Assert.That(b.Validate(), Has.Some.Contains("no cutter"));
            b.Wrecks.Count = 0;
            Assert.That(b.Validate(), Has.Some.Contains("405"), "Without wrecks the small debris cannot pay for the suit and the magnet.");
            b.Upgrades.RemoveAll(u => u.Effect == UpgradeEffectKind.MagnetTier);
            Assert.That(b.Validate(), Is.Empty, "The M2 shop alone fits into the small debris.");
        }

        [Test]
        public void CutterTooExpensiveForTheSmallDebris_IsADeadEnd()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.FindUpgrade("cutter_1").CostCredits = 406;
            b.FindUpgrade("cutter_3").CostCredits = 1; // keep the total affordable
            b.FindUpgrade("cutter_2").CostCredits = 1;
            b.FindUpgrade("magnet_3").CostCredits = 1;
            b.FindUpgrade("magnet_2").CostCredits = 1;
            b.FindUpgrade("magnet_1").CostCredits = 1;
            var errors = b.Validate();
            Assert.That(errors, Has.Some.Contains("small debris"));
            b.FindUpgrade("cutter_1").CostCredits = 405;
            Assert.That(b.Validate(), Is.Empty);
        }

        [Test]
        public void BrokenWreckAndToolData_IsReported()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.WreckTypes[0].PartTypeId = "nope";
            Assert.That(b.Validate(), Has.Some.Contains("unknown debris type"));

            b = GameBalance.CreatePrototypeDefaults();
            b.WreckTypes[1].AttachmentPoints = 0;
            Assert.That(b.Validate(), Has.Some.Contains("attachment points"));

            b = GameBalance.CreatePrototypeDefaults();
            b.FindUpgrade("magnet_3").EffectValue = 4;
            Assert.That(b.Validate(), Has.Some.Contains("tier 4"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Tools.CutterSpeedByTier = new float[0];
            Assert.That(b.Validate(), Has.Some.Contains("CutterSpeedByTier"));

            b = GameBalance.CreatePrototypeDefaults();
            b.WreckTypes[2].CutSeconds = 0;
            Assert.That(b.Validate(), Has.Some.Contains("CutSeconds"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Wrecks.MaxDistance = 10f;
            Assert.That(b.Validate(), Has.Some.Contains("MinDistance"));
        }

        [Test]
        public void Clone_IsDeep()
        {
            var a = GameBalance.CreatePrototypeDefaults();
            var b = a.Clone();
            b.Tools.MagnetRangeByTier[0] = 99f;
            b.WreckTypes[0].AttachmentPoints = 6;
            b.Wrecks.Count = 1;
            Assert.That(a.Tools.MagnetRangeByTier[0], Is.Not.EqualTo(99f));
            Assert.That(a.WreckTypes[0].AttachmentPoints, Is.EqualTo(4));
            Assert.That(a.Wrecks.Count, Is.EqualTo(10));
        }
    }

    public class BalanceMigrationM3Tests
    {
        [Test]
        public void UntouchedM2Config_BecomesTheM3Defaults()
        {
            var notes = new List<string>();
            var migrated = BalanceMigration.Migrate(BalanceMigration.M2Defaults(), 2, notes);
            var expected = GameBalance.CreatePrototypeDefaults();
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(migrated.Upgrades.Count, Is.EqualTo(15));
            Assert.That(migrated.DebrisTypes.Count, Is.EqualTo(8));
            Assert.That(migrated.WreckTypes.Count, Is.EqualTo(3));
            Assert.That(migrated.ComputeFieldUnits(), Is.EqualTo(expected.ComputeFieldUnits()));
            Assert.That(notes, Has.Some.Contains("cutter_1"));
            Assert.That(notes, Has.Some.Contains("rocket_stage"));
        }

        [Test]
        public void M2DesignerEdits_AreKept()
        {
            var mine = BalanceMigration.M2Defaults();
            mine.FindUpgrade("jetpack_1").CostCredits = 18;
            mine.OxygenCapacitySeconds = 150;
            var migrated = BalanceMigration.Migrate(mine, 2, new List<string>());
            Assert.That(migrated.FindUpgrade("jetpack_1").CostCredits, Is.EqualTo(18));
            Assert.That(migrated.OxygenCapacitySeconds, Is.EqualTo(150));
            Assert.That(migrated.FindUpgrade("magnet_1"), Is.Not.Null);
            Assert.That(migrated.Tools.MagnetRangeByTier, Is.EqualTo(new[] { 9f, 13f, 18f }));
        }

        [Test]
        public void AssetWithMissingToolArrays_GetsTheDefaults()
        {
            var mine = BalanceMigration.M2Defaults();
            mine.Tools = null;
            mine.Wrecks = null;
            var migrated = BalanceMigration.Migrate(mine, 2, new List<string>());
            Assert.That(migrated.Tools, Is.Not.Null);
            Assert.That(migrated.Wrecks.Count, Is.EqualTo(10));
            Assert.That(migrated.Validate(), Is.Empty);
        }
    }
}
