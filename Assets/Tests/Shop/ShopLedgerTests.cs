using FeiYu.Shop;
using Newtonsoft.Json;
using NUnit.Framework;

namespace FeiYu.Tests
{
    public sealed class ShopLedgerTests
    {
        private ShopLedger ledger;

        [Test]
        public void TailLotCanBeSortedProcessedSoldAndSettled()
        {
            Fixture shelf = Build(FixtureKind.Shelf, 13, 24);
            Assert.That(ledger.AcceptTail(), Is.True);
            Assert.That(ledger.AcceptTail(), Is.False);
            Assert.That(ledger.TailUsed, Is.EqualTo(14));
            Assert.That(ledger.SortTail(), Is.True);
            Assert.That(ledger.StartTailWork(), Is.True);
            Assert.That(ledger.CollectTailWork(), Is.False);

            ShopLedger restored = JsonConvert.DeserializeObject<ShopLedger>(JsonConvert.SerializeObject(ledger));
            restored.Advance(ShopLedger.TailWorkSeconds);
            Assert.That(restored.CollectTailWork(), Is.True);
            Assert.That(restored.CollectTailWork(), Is.False);

            Assert.That(ledger.SellTailWholesale(Goods.Jar, 4), Is.True);
            Assert.That(ledger.SellTailWholesale(Goods.Jar, 1), Is.False);
            ledger.Advance(ShopLedger.TailWorkSeconds);
            Assert.That(ledger.CollectTailWork(), Is.True);
            Assert.That(ledger.TakeTail(Goods.JarSet, 1), Is.True);
            Assert.That(ledger.Stock(shelf, ledger.carrying, ledger.carrying.bag[0].parcel), Is.True);
            Assert.That(ledger.ReserveForCustomer(shelf, Goods.JarSet), Is.True);
            Assert.That(ledger.Scan(out int price), Is.True);
            Assert.That(price, Is.EqualTo(33));
            Assert.That(ledger.SkipDay(), Is.True);
            Assert.That((ledger.tailCostYesterday, ledger.tailRetailYesterday, ledger.tailWholesaleYesterday),
                Is.EqualTo((63, 33, 32)));
            Assert.That(ledger.TailWholesaleRemaining, Is.EqualTo(4));
            Assert.That(ledger.AcceptTail(), Is.True);
            Assert.That(ledger.SkipDay(), Is.True);
            Assert.That(ledger.TailWholesalePrice(Goods.Jar), Is.EqualTo(12));
        }

        [Test]
        public void TailBatchReservesInputsAndOccupiesSpaceUntilCollected()
        {
            ledger.AcceptTail();
            ledger.SortTail();
            Assert.That(ledger.StartTailWork(3), Is.False);
            Assert.That(ledger.StartTailWork(2), Is.True);
            Assert.That(ledger.TailUsed, Is.EqualTo(10));
            Assert.That(ledger.TailCraftLimit, Is.Zero);
            ledger.Advance(ShopLedger.TailWorkSeconds);
            Assert.That(ledger.CollectTailWork(), Is.False);
            ledger.Advance(ShopLedger.TailWorkSeconds);
            Assert.That(ledger.CollectTailWork(), Is.True);
            Assert.That(ledger.TailAvailable(Goods.JarSet), Is.EqualTo(2));
            Assert.That(ledger.TailUsed, Is.EqualTo(10));
        }

        [Test]
        public void LegacyShelfAndPricesRetainExistingStockAndCanSellTailGoods()
        {
            ShopLedger old = JsonConvert.DeserializeObject<ShopLedger>(
                @"{""prices"":[19,18,12,35,0],""fixtures"":[{""kind"":1,""stock"":[3,0,0,0,0]}]}");
            old.Configure(new[] { 8, 10, 6, 0, 120 }, new[] { 16, 18, 12, 35, 0, 0, 14, 33 });
            Fixture shelf = old.fixtures[0];
            Assert.That(shelf.stock[(int)Goods.Water], Is.EqualTo(3));
            Assert.That(old.prices[(int)Goods.Water], Is.EqualTo(19));
            Assert.That(old.prices[(int)Goods.Jar], Is.EqualTo(14));

            old.SelectActor("shopkeeper");
            old.AcceptTail();
            old.SortTail();
            Assert.That(old.TakeTail(Goods.Jar, 1), Is.True);
            Assert.That(old.Stock(shelf, old.carrying, old.carrying.bag[0].parcel), Is.True);
        }


        [SetUp]
        public void SetUp()
        {
            ledger = new ShopLedger { RecruitPrice = 100, Wage = 70 };
            ledger.Configure(new[] { 8, 10, 6, 0, 120 }, new[] { 16, 18, 12, 35, 0, 0, 14, 33 });
            ledger.StartStock();
            ledger.SelectActor("shopkeeper");
        }

        [Test]
        public void NewStoreCanPlaceTwoShelvesBeforeBuyingAny()
        {
            Assert.That(ledger.PlaceFixture(FixtureKind.Shelf, 13, 24), Is.True);
            Assert.That(ledger.PlaceFixture(FixtureKind.Shelf, 15, 24), Is.True);
            Assert.That(ledger.PlaceFixture(FixtureKind.Shelf, 17, 24), Is.False);
            Assert.That(ledger.cash, Is.EqualTo(500));
        }

        [Test]
        public void WholesaleBoxAndOnlineDeliveryCanBothReachTheTill()
        {
            Fixture rack = Build(FixtureKind.Rack, 22, 32);
            Fixture shelf = Build(FixtureKind.Shelf, 13, 24);
            Build(FixtureKind.Register, 23, 22);
            Assert.That(ledger.cash, Is.EqualTo(335));
            Assert.That(ledger.Purchase(Supplier.Wholesale, Goods.Water), Is.True);
            Parcel water = ledger.carrying.bag[0].parcel;
            Assert.That(ledger.MoveCargo(water, ledger.carrying, rack.storage), Is.True);
            Assert.That(ledger.MoveCargo(water, ledger.carrying, rack.storage), Is.False);
            Assert.That(ledger.Unpack(water, rack.storage), Is.True);
            Assert.That(ledger.Purchase(Supplier.Online, Goods.Sugar), Is.True);
            Delivery delivery = ledger.deliveries[0];
            Assert.That(ledger.Pickup(delivery), Is.False);
            ledger.Advance(20);
            Assert.That(ledger.Pickup(delivery), Is.True);
            Assert.That(ledger.Pickup(delivery), Is.False);
            Assert.That(ledger.Unpack(delivery.parcel, ledger.carrying), Is.True);
            Assert.That(ledger.MoveCargo(water, rack.storage, ledger.carrying), Is.True);
            foreach (Parcel box in new[] { water, delivery.parcel })
            {
                Parcel item = box.contents.bag[0].parcel;
                Assert.That(ledger.Stock(shelf, box.contents, item), Is.True);
                Assert.That(ledger.ReserveForCustomer(shelf, item.goods), Is.True);
            }
            Assert.That(ledger.SetPrice(Goods.Water, 0), Is.False);
            Assert.That(ledger.SetPrice(Goods.Water, 33), Is.False);
            Assert.That(ledger.SetPrice(Goods.Water, 32), Is.True);
            Assert.That(ledger.Scan(out int first), Is.True);
            Assert.That(first, Is.EqualTo(32));
            Assert.That(ledger.Scan(out int second), Is.True);
            Assert.That(second, Is.EqualTo(12));
            Assert.That(ledger.Scan(out _), Is.False);
            Assert.That(ledger.cash, Is.EqualTo(323));
            Assert.That(water.contents.bag, Has.Count.EqualTo(3));
            Assert.That(delivery.parcel.contents.bag, Has.Count.EqualTo(3));
        }

        [Test]
        public void RotationChecksGridAndNeverStacksAnItem()
        {
            Assert.That(ledger.Purchase(Supplier.Ingredients, Goods.Flour), Is.True);
            Assert.That(ledger.Purchase(Supplier.Ingredients, Goods.Sugar), Is.True);
            var first = ledger.carrying.bag[0];
            Assert.That(ledger.carrying.TryMove(first, 5, 1, false), Is.False);
            Assert.That(ledger.carrying.TryMove(first, 2, 0, true), Is.False);
            Assert.That(ledger.carrying.TryMove(first, 5, 1, true), Is.True);
            Assert.That((first.Width, first.Height), Is.EqualTo((1, 2)));
            Assert.That(ledger.carrying.bag, Has.Count.EqualTo(2));
        }

        [Test]
        public void DailyReportCountsOnlyScannedGoodsAndSurvivesTheNextSale()
        {
            Fixture shelf = Build(FixtureKind.Shelf, 13, 24);
            shelf.stock[(int)Goods.Water] = 2;
            Assert.That(ledger.ReserveForCustomer(shelf, Goods.Water), Is.True);
            Assert.That(ledger.SkipDay(), Is.False);
            Assert.That(ledger.soldToday, Is.Zero);
            Assert.That(ledger.Scan(out _), Is.True);
            Assert.That(ledger.Scan(out _), Is.False);
            Assert.That(ledger.SkipDay(), Is.True);
            Assert.That((ledger.lastReportDay, ledger.soldYesterday, ledger.revenueYesterday), Is.EqualTo((1, 1, 16)));
            Assert.That((ledger.soldToday, ledger.revenueToday), Is.EqualTo((0, 0)));
            ledger.ReserveForCustomer(shelf, Goods.Water);
            ledger.Scan(out _);
            Assert.That((ledger.soldToday, ledger.revenueToday), Is.EqualTo((1, 16)));
            Assert.That(ledger.lastReportDay, Is.EqualTo(1));
        }

        [Test]
        public void ReturningAReservationPreservesQueueOrderAndFullShelfStock()
        {
            ledger.checkout.AddRange(new[] { Goods.Water, Goods.Flour, Goods.Sugar });
            Fixture shelf = Build(FixtureKind.Shelf, 13, 24);
            shelf.stock[(int)Goods.Flour] = ShopLedger.ShelfCapacity;
            ledger.ReturnReservation(1);
            Assert.That(ledger.deliveries[0].parcel.goods, Is.EqualTo(Goods.Flour));
            Assert.That(ledger.checkout, Is.EqualTo(new[] { Goods.Water, Goods.Sugar }));
            ledger.ReturnReservation(0);
            Assert.That(shelf.stock[(int)Goods.Water], Is.EqualTo(1));
            Assert.That(ledger.soldToday, Is.Zero);
        }

        [Test]
        public void FullBagPreservesStockAndAnUnclaimedDelivery()
        {
            Carrying cargo = ledger.carrying;
            var large = new Parcel { width = Carrying.Width, height = Carrying.Height };
            cargo.TryBag(large);
            BagSlot slot = cargo.bag[0];
            int cash = ledger.cash;
            int stock = ledger.supplierStock[(int)Goods.Flour];
            Assert.That(ledger.Purchase(Supplier.Ingredients, Goods.Flour), Is.False);
            Assert.That(ledger.cash, Is.EqualTo(cash));
            Assert.That(ledger.supplierStock[(int)Goods.Flour], Is.EqualTo(stock));
            Assert.That(ledger.Purchase(Supplier.Online, Goods.Flour), Is.True);
            Delivery delivery = ledger.deliveries[0];
            ledger.Advance(20);
            Assert.That(ledger.Pickup(delivery), Is.False);
            Assert.That(ledger.deliveries, Does.Contain(delivery));
            Assert.That(cargo.bag, Has.Count.EqualTo(1));
            Assert.That(cargo.bag[0], Is.SameAs(slot));
        }

        [Test]
        public void EmployeeAccruesWagesAndCanBePaidOnce()
        {
            Assert.That(ledger.Hire("claude", 4, 5), Is.True);
            Assert.That(ledger.Hire("claude", 4, 5), Is.False);
            Employee employee = ledger.employees[0];
            ledger.cash = 60;
            ledger.Advance(6 * ShopLedger.DaySeconds);
            Assert.That(employee.owed, Is.Zero);
            ledger.Advance(ShopLedger.DaySeconds);
            Assert.That(employee.owed, Is.EqualTo(70));
            Assert.That(ledger.Pay(employee), Is.False);
            ledger.cash += 20;
            Assert.That(ledger.Pay(employee), Is.True);
            Assert.That(ledger.Pay(employee), Is.False);
            Assert.That(ledger.cash, Is.EqualTo(10));
        }

        [Test]
        public void BakingConsumesJustOneOfEachIngredient()
        {
            Assert.That(ledger.Purchase(Supplier.Equipment, Goods.Oven), Is.True);
            Assert.That(ledger.PlaceFixture(FixtureKind.Oven, 9, 32), Is.True);
            Assert.That(ledger.Purchase(Supplier.Ingredients, Goods.Flour), Is.True);
            Assert.That(ledger.Purchase(Supplier.Ingredients, Goods.Sugar), Is.True);
            Parcel flour = ledger.carrying.bag[0].parcel;
            Parcel sugar = ledger.carrying.bag[1].parcel;
            Assert.That(ledger.Unpack(flour, ledger.carrying) && ledger.Unpack(sugar, ledger.carrying), Is.True);
            Assert.That(ledger.StartOven(), Is.True);
            Assert.That(ledger.StartOven(), Is.False);
            Assert.That(ledger.RemoveFixture(ledger.fixtures[0]), Is.False);
            Assert.That(ledger.CollectCookies(), Is.False);
            ledger.Advance(ShopLedger.OvenSeconds);
            Assert.That(ledger.CollectCookies(), Is.True);
            Assert.That(ledger.CollectCookies(), Is.False);
            Assert.That(ledger.carrying.bag[2].parcel.goods, Is.EqualTo(Goods.Cookies));
            Assert.That(flour.contents.bag, Has.Count.EqualTo(3));
            Assert.That(sugar.contents.bag, Has.Count.EqualTo(3));
        }

        [Test]
        public void BoxesHaveSixteenCellsAndSurviveStorageAndReload()
        {
            Fixture rack = Build(FixtureKind.Rack, 20, 32);
            Parcel shipment = ShopLedger.MakePack(Goods.Water);
            ledger.Take(shipment);
            Assert.That(ledger.Unpack(shipment, ledger.carrying), Is.True);
            var parcel = new Parcel { goods = Goods.Oven, width = 3, height = 4, quantity = 1 };
            Assert.That(ledger.Take(parcel), Is.True);
            Assert.That(ledger.PackBox(shipment, parcel), Is.True);
            Assert.That(ledger.Take(new Parcel { goods = Goods.Cookies, width = 1, height = 1, quantity = 1 }), Is.True);
            Assert.That(ledger.PackBox(shipment, ledger.carrying.bag[1].parcel), Is.False);
            Assert.That(ledger.PackBox(shipment, shipment), Is.False);
            Assert.That(ledger.MoveCargo(shipment, ledger.carrying, rack.storage), Is.True);
            Assert.That(ledger.RemoveFixture(rack), Is.False);
            rack.x = 21;
            ShopLedger loaded = JsonConvert.DeserializeObject<ShopLedger>(JsonConvert.SerializeObject(ledger));
            Fixture restored = loaded.fixtures[0];
            Assert.That(restored.x, Is.EqualTo(21));
            Assert.That(restored.storage.bag[0].parcel.contents.columns, Is.EqualTo(4));
            Assert.That(restored.storage.bag[0].parcel.contents.bag, Has.Count.EqualTo(5));
            loaded.SelectActor("shopkeeper");
            Assert.That(loaded.MoveCargo(restored.storage.bag[0].parcel, restored.storage, loaded.carrying), Is.True);
            Assert.That(loaded.RemoveFixture(restored), Is.True);
            Assert.That(loaded.PlaceFixture(FixtureKind.Rack, 19, 32), Is.True);
            Assert.That(loaded.cash, Is.EqualTo(455));
        }

        [Test]
        public void LegacyStockIsRecoveredOnPhysicalFixtures()
        {
            const string oldSave = "{\"warehouse\":[5,0,0,0,0],\"shelves\":[0,2,0,0,0],\"ovenPlaced\":true,\"ovenX\":22,\"ovenY\":32}";
            ShopLedger loaded = JsonConvert.DeserializeObject<ShopLedger>(oldSave);
            Assert.That(loaded.fixtures, Has.Count.EqualTo(4));
            Assert.That(loaded.fixtures.Find(piece => piece.kind == FixtureKind.Shelf).stock[1], Is.EqualTo(2));
            Assert.That(loaded.fixtures.Find(piece => piece.kind == FixtureKind.Rack).storage.bag, Has.Count.EqualTo(2));
            Assert.That(loaded.fixtures.Find(piece => piece.kind == FixtureKind.Oven).x, Is.EqualTo(9));
            Assert.That(JsonConvert.DeserializeObject<ShopLedger>(JsonConvert.SerializeObject(loaded)).fixtures, Has.Count.EqualTo(4));
        }

        private Fixture Build(FixtureKind kind, int x, int y)
        {
            Assert.That(ledger.BuyFixture(kind), Is.True);
            Assert.That(ledger.PlaceFixture(kind, x, y), Is.True);
            return ledger.fixtures[^1];
        }

        [Test]
        public void RoomRosterKeepsRolesExclusiveAndRecognizesReturningAccounts()
        {
            var room = new RoomRoster(System.Array.Empty<string>(), new[] { "shopkeeper" });
            Assert.That(room.Join("host", out bool hostNew) && hostNew, Is.True);
            Assert.That(room.Join("guest", out bool guestNew) && guestNew, Is.True);
            Assert.That(room.AddRole("employee-1"), Is.True);
            Assert.That(room.Claim("host", "shopkeeper"), Is.True);
            Assert.That(room.Claim("guest", "shopkeeper"), Is.False);
            Assert.That(room.Claim("guest", "employee-1"), Is.True);
            Assert.That(room.Leave("guest"), Is.True);
            Assert.That(room.Claim("host", "employee-1"), Is.True);
            Assert.That(room.Join("guest", out bool newAgain) && !newAgain, Is.True);
            Assert.That(room.Claim("guest", "shopkeeper"), Is.True);
        }

        [Test]
        public void RoomRosterRequiresOverHalfOfOnlinePlayersAndCapsAtSixteen()
        {
            var room = new RoomRoster(System.Array.Empty<string>(), System.Array.Empty<string>());
            for (int i = 0; i < RoomRoster.Capacity; i++)
                Assert.That(room.Join($"member-{i}", out _), Is.True);
            Assert.That(room.Join("extra", out _), Is.False);
            for (int i = 0; i < 8; i++)
                Assert.That(room.Vote($"member-{i}", true), Is.True);
            Assert.That(room.HasMajority, Is.False);
            Assert.That(room.Vote("extra", true), Is.False);
            Assert.That(room.Vote("member-8", true), Is.True);
            Assert.That(room.HasMajority, Is.True);
            room.ResetVotes();
            Assert.That(room.HasMajority, Is.False);
        }
    }
}
