using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace FeiYu.Shop
{
    [Serializable]
    public sealed class Delivery
    {
        public Parcel parcel;
        public double arrival;
    }

    [Serializable]
    public sealed class Employee
    {
        public string id;
        public int role;
        public int payDueDay;
        public int owed;
        public float x;
        public float y;
    }

    [Serializable]
    public sealed partial class ShopLedger
    {
        public const int ShelfCapacity = 8;
        public const int GoodsCount = 8;
        private const int SupplierGoodsCount = 5;
        public const double DaySeconds = 3600;
        public const double OvenSeconds = 12;
        public const int DailySalesGoal = 4;

        public int cash = 500;
        public int day = 1;
        public double time;
        public bool open;
        public Dictionary<string, bool> doorStates = new();
        public int soldToday;
        public int revenueToday;
        public int soldYesterday;
        public int revenueYesterday;
        public int lastReportDay;
        [NonSerialized] public Carrying carrying = new();
        public Dictionary<string, Carrying> actorCargo = new();
        public Carrying bikeCargo = new();
        public List<Delivery> deliveries = new();
        public List<Goods> checkout = new();
        public List<Employee> employees = new();
        public List<Fixture> fixtures = new();
        public int[] ownedFixtures = new int[4];
        public int[] prices = new int[GoodsCount];
        public int[] supplierStock = new int[GoodsCount];
        public int[] supplierSales = new int[GoodsCount];
        public double[] restockAt = new double[GoodsCount];
        public bool warehouseExpanded;
        public bool productionExpanded;
        public double bakedAt;
        public bool bikePurchased;
        public int bikeStock = 3;
        public int bikeSales;
        public double nextBikeRestock;
        public float bikeX;
        public float bikeY;

        private List<Parcel> oldBoxes;
        private int[] oldWarehouse;
        private int[] oldShelves;
        private bool oldOven;
        private int oldOvenX;
        private int oldOvenY;

        public List<Parcel> sealedBoxes { set => oldBoxes = value; }
        public int[] warehouse { set => oldWarehouse = value; }
        public int[] shelves { set => oldShelves = value; }
        public bool ovenPlaced { set => oldOven = value; }
        public int ovenX { set => oldOvenX = value; }
        public int ovenY { set => oldOvenY = value; }

        [OnDeserialized]
        private void RecoverLegacySave(StreamingContext context)
        {
            foreach (Carrying cargo in actorCargo.Values)
                Recover(cargo);
            Recover(bikeCargo);

            if (oldShelves != null || oldWarehouse != null || oldBoxes != null || oldOven)
                RestoreOldLayout();

            void Recover(Carrying cargo)
            {
                Parcel overflow = cargo.RecoverLegacyParcel();
                if (overflow != null)
                    RecoverAtEntrance(overflow);
            }
        }

        private void RestoreOldLayout()
        {
            bool stocked = Array.Exists(oldShelves ?? Array.Empty<int>(), count => count > 0);
            if (stocked)
                AddFixture(FixtureKind.Shelf, 13, 24).stock = oldShelves;
            if (stocked || open || soldToday > 0 || lastReportDay > 0 || checkout.Count > 0)
                AddFixture(FixtureKind.Register, 23, 22);
            if (oldOven)
            {
                int x = oldOvenX is >= 17 and < 27 && oldOvenY is >= 30 and < 34 ? oldOvenX - 13 : oldOvenX;
                AddFixture(FixtureKind.Oven, x, oldOvenY);
            }
            if (oldBoxes?.Count > 0 || Array.Exists(oldWarehouse ?? Array.Empty<int>(), count => count > 0))
            {
                Carrying rack = AddFixture(FixtureKind.Rack, 22, 32).storage;
                foreach (Parcel parcel in oldBoxes ?? new List<Parcel>())
                    StoreOrRecover(parcel);
                for (int item = 0; oldWarehouse != null && item < Math.Min(oldWarehouse.Length, (int)Goods.Oven); item++)
                {
                    for (int remaining = oldWarehouse[item]; remaining > 0; remaining -= 4)
                        StoreOrRecover(Loose((Goods)item, Math.Min(remaining, 4)));
                }

                void StoreOrRecover(Parcel parcel)
                {
                    if (!rack.TryBag(parcel))
                        RecoverAtEntrance(parcel);
                }
            }
        }

        public static string Name(FixtureKind kind) => kind switch
        {
            FixtureKind.Rack => "储物架",
            FixtureKind.Shelf => "商品货架",
            FixtureKind.Register => "收银台",
            FixtureKind.Oven => "烘焙机",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static int FixturePrice(FixtureKind kind) => kind switch
        {
            FixtureKind.Rack => 45,
            FixtureKind.Shelf => 55,
            FixtureKind.Register => 65,
            _ => 0
        };

        public bool BuyFixture(FixtureKind kind)
        {
            int price = FixturePrice(kind);
            if (price == 0 || cash < price || (kind == FixtureKind.Register && HasRegister()))
                return false;
            cash -= price;
            ownedFixtures[(int)kind]++;
            return true;
        }

        private bool HasRegister() => ownedFixtures[(int)FixtureKind.Register] > 0 ||
            fixtures.Exists(piece => piece.kind == FixtureKind.Register);

        public bool CanPlaceFixture(FixtureKind kind) =>
            (kind != FixtureKind.Oven || !fixtures.Exists(piece => piece.kind == kind)) &&
            (ownedFixtures[(int)kind] > 0 || (kind == FixtureKind.Oven &&
                carrying.bag.Exists(slot => slot.parcel.goods == Goods.Oven)));

        public bool PlaceFixture(FixtureKind kind, int x, int y)
        {
            if (!CanPlaceFixture(kind) || fixtures.Exists(piece => piece.x == x && piece.y == y))
                return false;
            if (ownedFixtures[(int)kind] > 0)
                ownedFixtures[(int)kind]--;
            else
                carrying.Remove(carrying.bag.Find(slot => slot.parcel.goods == Goods.Oven).parcel);
            AddFixture(kind, x, y);
            return true;
        }

        private Fixture AddFixture(FixtureKind kind, int x, int y)
        {
            var piece = new Fixture { kind = kind, x = x, y = y };
            if (kind == FixtureKind.Rack)
                piece.storage = new Carrying();
            if (kind == FixtureKind.Shelf)
                piece.stock = new int[GoodsCount];
            fixtures.Add(piece);
            return piece;
        }

        public bool CanRemoveFixture(Fixture piece) => fixtures.Contains(piece) && piece.kind switch
        {
            FixtureKind.Rack => piece.storage.bag.Count == 0,
            FixtureKind.Shelf => !Array.Exists(piece.stock, count => count > 0),
            FixtureKind.Register => checkout.Count == 0,
            FixtureKind.Oven => bakedAt == 0,
            _ => false
        };

        public bool RemoveFixture(Fixture piece)
        {
            if (!CanRemoveFixture(piece))
                return false;
            fixtures.Remove(piece);
            ownedFixtures[(int)piece.kind]++;
            return true;
        }

        public static string Name(Goods goods) => goods switch
        {
            Goods.Water => "瓶装水",
            Goods.Flour => "面粉",
            Goods.Sugar => "糖",
            Goods.Cookies => "饼干",
            Goods.Oven => "烘焙机",
            Goods.Box => "收纳箱",
            Goods.Jar => "玻璃罐",
            Goods.JarSet => "果酱礼盒",
            _ => throw new ArgumentOutOfRangeException(nameof(goods))
        };

        public static bool Sells(Supplier supplier, Goods goods) => supplier switch
        {
            Supplier.Wholesale => goods == Goods.Water,
            Supplier.Ingredients => goods == Goods.Flour || goods == Goods.Sugar,
            Supplier.Equipment => goods == Goods.Oven,
            Supplier.Online => goods == Goods.Water || goods == Goods.Flour || goods == Goods.Sugar || goods == Goods.Oven,
            _ => false
        };

        public int[] BuyPrices { get; private set; }
        public int[] DefaultPrices { get; private set; }

        public void Configure(int[] buyPrices, int[] defaultPrices)
        {
            BuyPrices = buyPrices;
            DefaultPrices = new int[GoodsCount];
            Array.Copy(defaultPrices, DefaultPrices, Math.Min(defaultPrices.Length, GoodsCount));
            Array.Resize(ref prices, GoodsCount);
            Array.Resize(ref supplierStock, GoodsCount);
            Array.Resize(ref supplierSales, GoodsCount);
            Array.Resize(ref restockAt, GoodsCount);
            foreach (Fixture shelf in fixtures.FindAll(piece => piece.kind == FixtureKind.Shelf))
                Array.Resize(ref shelf.stock, GoodsCount);
            foreach (Goods goods in new[] { Goods.Jar, Goods.JarSet })
                if (prices[(int)goods] == 0)
                    prices[(int)goods] = DefaultPrices[(int)goods];
        }

        public void StartStock()
        {
            Array.Copy(DefaultPrices, prices, DefaultPrices.Length);
            ownedFixtures[(int)FixtureKind.Shelf] = 2;
            for (int i = 0; i < SupplierGoodsCount; ++i)
                supplierStock[i] = i == (int)Goods.Cookies ? 0 : 12;
        }

        public void SelectActor(string id)
        {
            if (!actorCargo.TryGetValue(id, out Carrying cargo))
                actorCargo[id] = cargo = new Carrying();
            carrying = cargo;
        }

        public bool BuyBike(int price, float x, float y)
        {
            if (bikePurchased || price <= 0 || cash < price || !BikeShopSale())
                return false;
            cash -= price;
            bikePurchased = true;
            bikeX = x;
            bikeY = y;
            return true;
        }

        public bool BikeShopSale()
        {
            if (bikeStock <= 0)
                return false;
            bikeStock--;
            bikeSales++;
            return true;
        }

        public bool MoveCargo(Parcel parcel, Carrying from, Carrying to)
        {
            if (parcel == null || from == to || !from.bag.Exists(slot => slot.parcel == parcel) || !to.TryBag(parcel))
                return false;
            from.Remove(parcel);
            return true;
        }

        public static int PackQuantity(Goods goods) => goods == Goods.Oven ? 1 : 4;

        public static Parcel MakePack(Goods goods) => new()
        {
            goods = goods, quantity = PackQuantity(goods), boxed = goods != Goods.Oven,
            width = 2, height = goods == Goods.Oven || goods == Goods.Water ? 2 : 1
        };

        public bool Purchase(Supplier supplier, Goods goods)
        {
            if (!Sells(supplier, goods))
                return false;

            int item = (int)goods;
            int quantity = PackQuantity(goods);
            int unitPrice = BuyPrices[item];
            if (unitPrice <= 0 || unitPrice > cash / quantity || supplierStock[item] < quantity)
                return false;

            var parcel = MakePack(goods);
            if (supplier == Supplier.Online)
                deliveries.Add(new Delivery { parcel = parcel, arrival = time + 20 });
            else if (!Take(parcel))
                return false;

            cash -= unitPrice * quantity;
            supplierStock[item] -= quantity;
            supplierSales[item] += quantity;
            return true;
        }

        public bool Pickup(Delivery delivery)
        {
            if (delivery == null || !deliveries.Contains(delivery) || delivery.arrival > time ||
                !Take(delivery.parcel))
                return false;

            deliveries.Remove(delivery);
            return true;
        }

        public bool Take(Parcel parcel) => carrying.TryBag(parcel);

        public bool Unpack(Parcel parcel, Carrying source)
        {
            if (parcel == null || !parcel.boxed || !source.bag.Exists(slot => slot.parcel == parcel))
                return false;

            var contents = new Carrying { columns = 4 };
            for (int count = 0; count < parcel.quantity; count++)
                if (!contents.TryBag(Loose(parcel.goods, 1)))
                    return false;
            parcel.goods = Goods.Box;
            parcel.boxed = false;
            parcel.quantity = 1;
            parcel.height = 1;
            parcel.contents = contents;
            return true;
        }

        public bool PackBox(Parcel box, Parcel parcel)
        {
            if (box?.goods != Goods.Box || parcel == null || parcel.boxed || parcel.goods == Goods.Box ||
                !carrying.bag.Exists(slot => slot.parcel == box))
                return false;
            return MoveCargo(parcel, carrying, box.contents);
        }

        public IEnumerable<(Carrying source, Parcel item)> CarriedProducts()
        {
            foreach (BagSlot slot in carrying.bag)
            {
                Parcel parcel = slot.parcel;
                if (!parcel.boxed && IsRetail(parcel.goods))
                    yield return (carrying, parcel);
                if (parcel.contents == null)
                    continue;
                foreach (BagSlot inside in parcel.contents.bag)
                    if (IsRetail(inside.parcel.goods))
                        yield return (parcel.contents, inside.parcel);
            }
        }

        public bool Stock(Fixture shelf, Carrying source, Parcel parcel)
        {
            if (shelf?.kind != FixtureKind.Shelf || !fixtures.Contains(shelf) || parcel == null || parcel.boxed ||
                !IsRetail(parcel.goods) || shelf.stock[(int)parcel.goods] > ShelfCapacity - parcel.quantity ||
                !source.Remove(parcel))
                return false;

            shelf.stock[(int)parcel.goods] += parcel.quantity;
            return true;
        }

        public bool TakeFromShelf(Fixture shelf, Goods goods)
        {
            if (shelf?.kind != FixtureKind.Shelf || !fixtures.Contains(shelf) || !IsRetail(goods) || shelf.stock[(int)goods] == 0 ||
                !Take(Loose(goods, 1)))
                return false;
            shelf.stock[(int)goods]--;
            return true;
        }

        private static Parcel Loose(Goods goods, int quantity) => new()
        {
            goods = goods, quantity = quantity, width = quantity == 1 ? 1 : 2, height = quantity > 2 ? 2 : 1
        };

        public bool SetPrice(Goods goods, int price)
        {
            int item = (int)goods;
            if (!IsRetail(goods) || price <= 0 || price > DefaultPrices[item] * 2L)
                return false;

            prices[item] = price;
            return true;
        }

        public bool ReserveForCustomer(Fixture shelf, Goods goods)
        {
            int item = (int)goods;
            if (shelf?.kind != FixtureKind.Shelf || !fixtures.Contains(shelf) ||
                !IsRetail(goods) || shelf.stock[item] == 0)
                return false;

            shelf.stock[item]--;
            checkout.Add(goods);
            return true;
        }

        public bool Scan(out int charged)
        {
            charged = 0;
            if (checkout.Count == 0)
                return false;

            charged = prices[(int)checkout[0]];
            cash += charged;
            soldToday++;
            revenueToday += charged;
            if (checkout[0] == Goods.Jar || checkout[0] == Goods.JarSet)
                tailRetailToday += charged;
            checkout.RemoveAt(0);
            return true;
        }

        public void ReturnReservation(int index)
        {
            Goods goods = checkout[index];
            int item = (int)goods;
            checkout.RemoveAt(index);
            Fixture shelf = fixtures.Find(piece => piece.kind == FixtureKind.Shelf && piece.stock[item] < ShelfCapacity);
            if (shelf != null)
                shelf.stock[item]++;
            else
                RecoverAtEntrance(Loose(goods, 1));
        }

        private void RecoverAtEntrance(Parcel parcel) => deliveries.Add(new Delivery { parcel = parcel, arrival = time });

        public bool SupplierSale(Goods goods)
        {
            int item = (int)goods;
            if (supplierStock[item] <= 0)
                return false;
            supplierStock[item]--;
            supplierSales[item]++;
            return true;
        }

        public int RecruitPrice { get; set; }
        public int Wage { get; set; }

        public bool Hire(string id, float x, float y)
        {
            if (RecruitPrice <= 0 || cash < RecruitPrice || employees.Exists(employee => employee.id == id))
                return false;

            cash -= RecruitPrice;
            employees.Add(new Employee { id = id, x = x, y = y, payDueDay = day + 7 });
            return true;
        }

        public bool Pay(Employee employee)
        {
            if (!employees.Contains(employee) || employee.owed <= 0 || cash < employee.owed)
                return false;

            cash -= employee.owed;
            employee.owed = 0;
            return true;
        }

        public void Advance(double seconds)
        {
            time += seconds;
            if (bikeStock < 2 && nextBikeRestock == 0)
                nextBikeRestock = time + 30;
            if (nextBikeRestock > 0 && time >= nextBikeRestock)
            {
                bikeStock = Math.Max(bikeStock, 3);
                nextBikeRestock = 0;
            }
            for (int i = 0; i < SupplierGoodsCount; i++)
            {
                if (i == (int)Goods.Cookies)
                    continue;
                if (supplierStock[i] < 4 && restockAt[i] == 0)
                    restockAt[i] = time + 30;
                if (restockAt[i] > 0 && time >= restockAt[i])
                {
                    supplierStock[i] = Math.Max(supplierStock[i], 8);
                    restockAt[i] = 0;
                }
            }
            while (time >= day * DaySeconds)
                FinishDay();
        }

        public bool SkipDay()
        {
            if (open || checkout.Count != 0)
                return false;

            Advance(day * DaySeconds - time);
            return true;
        }

        private void FinishDay()
        {
            lastReportDay = day;
            FinishTailDay();
            soldYesterday = soldToday;
            revenueYesterday = revenueToday;
            soldToday = revenueToday = 0;
            day++;
            bikeStock = Math.Max(bikeStock, Math.Clamp(3 + bikeSales, 3, 12));
            bikeSales = 0;
            foreach (Employee employee in employees)
            {
                if (day < employee.payDueDay)
                    continue;

                employee.payDueDay += 7;
                if (employee.owed == 0 && cash >= Wage)
                    cash -= Wage;
                else
                    employee.owed += Wage;
            }

            for (int i = 0; i < SupplierGoodsCount; i++)
            {
                if (i == (int)Goods.Cookies)
                    continue;
                supplierStock[i] = Math.Max(supplierStock[i], Math.Clamp(8 + supplierSales[i], 8, 32));
                supplierSales[i] = 0;
            }
        }

        public bool StartOven()
        {
            if (bakedAt > 0 || !fixtures.Exists(piece => piece.kind == FixtureKind.Oven))
                return false;
            (Carrying source, Parcel item) flour = FindIngredient(Goods.Flour);
            (Carrying source, Parcel item) sugar = FindIngredient(Goods.Sugar);
            if (flour.item == null || sugar.item == null)
                return false;
            if (--flour.item.quantity == 0)
                flour.source.Remove(flour.item);
            if (--sugar.item.quantity == 0)
                sugar.source.Remove(sugar.item);
            bakedAt = time + OvenSeconds;
            return true;
        }

        private (Carrying source, Parcel item) FindIngredient(Goods goods)
        {
            foreach (var entry in CarriedProducts())
                if (entry.item.goods == goods)
                    return entry;
            return default;
        }

        public bool CollectCookies()
        {
            if (bakedAt <= 0 || time < bakedAt ||
                !Take(new Parcel { goods = Goods.Cookies, quantity = 1, width = 1, height = 1 }))
                return false;

            bakedAt = 0;
            return true;
        }

    }
}
