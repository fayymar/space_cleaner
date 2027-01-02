using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>Layout 3: the landing zone, the rocket graveyard and the satellite belt.</summary>
    public class V2SectorTests
    {
        private const int Player = 1;

        private static V2Game NewGame(ulong seed, out V2FieldLayout f)
        {
            var g = new V2Game(V2WorldConfig.Default(seed));
            f = V2FieldLayout.Build(g.World, g.Specs, V2FieldConfig.For(g.LayoutVersion));
            f.BindLedger(g.Ledger);
            return g;
        }

        private static void Clear(V2Game g, int sector, int count)
        {
            for (int id = 0; id < g.Specs.Length && count > 0; id++)
            {
                if (g.Sectors.SectorOf[id] == sector && g.Ledger.TryPickUp(id, Player) && g.Deliver(id, Player))
                {
                    count--;
                }
            }
        }

        private static int Need(V2Game g, int sector) => (int)System.Math.Ceiling(g.Sectors.Size[sector] * V2SectorMap.UnlockShare);

        [Test]
        public void EveryOriginalIsInOneSector_AndTheWorldIsUnchanged([Values(1UL, 7UL, 42UL)] ulong seed)
        {
            var g = NewGame(seed, out var f);
            Assert.That(g.Sectors.Size, Is.EqualTo(new[] { 12000, 36000, 52000 }));
            Assert.That(f.SectorCount, Is.EqualTo(3));
            Assert.That(f.LayerViolations, Is.Zero, "the landing zone has enough small junk for its start");
            var seen = new HashSet<int>();
            for (int s = 0; s < 3; s++)
            {
                f.SelectSector(s);
                int n = 0;
                f.QuerySphere(0, 0, 0, 400f, id =>
                {
                    n++;
                    Assert.That(seen.Add(id), Is.True);
                    Assert.That(g.Sectors.SectorOf[id], Is.EqualTo(s));
                });
                Assert.That(n, Is.EqualTo(g.Sectors.Size[s]));
                Assert.That(f.AliveBySize().Sum(), Is.EqualTo(n));
            }

            foreach (var d in g.Specs.Where(d => d.Rare == V2Rare.PreciousComponent))
            {
                Assert.That(g.Sectors.SectorOf[d.Id], Is.EqualTo(2), "an early precious find would skip the early game");
            }
        }

        /// <summary>Owner, 02.01.2027: progression from sector to sector, as in the first version.</summary>
        [Test]
        public void EverySectorPaysMorePerObjectThanTheOneBefore()
        {
            var g = NewGame(5, out _);
            var mean = Enumerable.Range(0, 3).Select(s => g.Specs.Where(d => g.Sectors.SectorOf[d.Id] == s).Average(d => d.BaseCreditsCents / 100.0)).ToArray();
            Assert.That(mean[1], Is.GreaterThan(mean[0] * 1.8));
            Assert.That(mean[2], Is.GreaterThan(mean[1] * 1.15));
        }

        [Test]
        public void Landing_StartsWithSmallJunkOnly_AndNothingIsInsideTheShip()
        {
            var g = NewGame(3, out var f);
            for (int id = 0; id < f.Count; id++)
            {
                float d = f.DistanceFromShip(id);
                Assert.That(d, Is.GreaterThan(26f));
                if (f.SectorOf(id) == 0 && d < 45f)
                {
                    Assert.That(g.Specs[id].Size, Is.EqualTo(V2SizeClass.Small));
                }
            }
        }

        [Test]
        public void NextSectorOpensAtSixtyPercent_AndThePlayerCanGetThereWithTheFirstTools()
        {
            var g = NewGame(1, out _);
            Assert.That(new[] { 0, 1, 2, 3, -1 }.Select(g.IsSectorOpen), Is.EqualTo(new[] { true, false, false, false, false }));
            Assert.That(g.Specs.Count(d => g.Sectors.SectorOf[d.Id] == 0 && d.Size == V2SizeClass.Small), Is.GreaterThan(Need(g, 0)));
            Clear(g, 0, Need(g, 0) - 1);
            Assert.That(g.IsSectorOpen(1), Is.False);
            Clear(g, 0, 1);
            Assert.That(g.IsSectorOpen(1), Is.True);
            Assert.That(g.IsSectorOpen(2), Is.False);
            Clear(g, 1, Need(g, 1));
            Assert.That(g.IsSectorOpen(2), Is.True);
        }

        [Test]
        public void Travel_BringsDronesAndContainers_AndKeepsEveryPiece()
        {
            var g = NewGame(5, out var f);
            Assert.That(V2DevTools.AddCredits(g, 10_000_000), Is.True);
            V2DevTools.GrantEverything(g);
            var containers = new V2ContainerField(g);
            var fleet = new V2DroneFleet(g, f, containers);
            Assert.That(V2SectorTravel.TryGo(g, f, fleet, containers, 1), Is.False, "closed");
            Clear(g, 0, Need(g, 0));
            for (int i = 0; i < 20; i++)
            {
                fleet.Tick(0.5);
            }

            var box = containers.Items[0];
            containers.SetMode(box, V2ContainerMode.Anchored);
            containers.SetPosition(box, 60, 0, 0);
            int held = fleet.All.Sum(d => d.LoadCount);
            Assert.That(V2SectorTravel.TryGo(g, f, fleet, containers, 1), Is.True);
            Assert.That(V2SectorTravel.TryGo(g, f, fleet, containers, 1), Is.False, "already there");
            Assert.That(box.Mode, Is.EqualTo(V2ContainerMode.Parked));
            Assert.That(fleet.All.Sum(d => d.LoadCount), Is.EqualTo(held));
            Assert.That(Enumerable.Range(0, g.Specs.Length).Count(id => g.Ledger.StateOf(id) == V2PieceState.Reserved), Is.Zero);

            int landing = g.SectorBurned(0) + held;
            g.FreeDroneCharge = true;
            for (int i = 0; i < 120; i++)
            {
                fleet.Tick(0.5);
            }

            Assert.That(g.SectorBurned(1), Is.GreaterThan(0), "the drones work where the ship is");
            Assert.That(g.SectorBurned(0), Is.LessThanOrEqualTo(landing), "and nowhere else");
        }

        [Test]
        public void Save_KeepsTheSector_AndRefusesAClosedOne()
        {
            var g = NewGame(9, out var f);
            Clear(g, 0, Need(g, 0));
            Assert.That(V2SectorTravel.TryGo(g, f, null, null, 1), Is.True);
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(g.CaptureSave()), out var d, out string error), Is.True, error);
            var back = V2Game.TryRestore(d, out error);
            Assert.That(back, Is.Not.Null, error);
            Assert.That(back.CurrentSector, Is.EqualTo(1));
            Assert.That(back.SectorBurned(0), Is.EqualTo(g.SectorBurned(0)));
            d.CurrentSector = 2;
            Assert.That(V2Game.TryRestore(d, out _), Is.Null);
        }

        [Test]
        public void RunStartedAsOneField_StaysOneField()
        {
            var g = new V2Game(V2WorldConfig.Default(4)) { LayoutVersion = 2 };
            var d = g.CaptureSave();
            d.SchemaVersion = V2SaveData.Schema2006;
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(d), out var read, out string error), Is.True, error);
            var back = V2Game.TryRestore(read, out error);
            Assert.That(back, Is.Not.Null, error);
            Assert.That(back.Sectors, Is.Null);
            Assert.That(back.IsSectorOpen(0), Is.False, "no map in such a run");
            Assert.That(V2FieldLayout.Build(back.World, back.Specs, V2FieldConfig.For(back.LayoutVersion)).SectorCount, Is.EqualTo(1));
        }
    }
}
