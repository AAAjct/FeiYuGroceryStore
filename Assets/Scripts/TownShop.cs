using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FeiYu.Shop;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FeiYu
{
    [DefaultExecutionOrder(-100)]
    public sealed partial class TownShop : MonoBehaviour
    {
        internal enum Counter { None, Entrance, Rack, Shelf, Register, Oven, Bike, Phone, Bag, Box }
        private readonly struct WorldTarget
        {
            public readonly Counter Counter;
            public readonly Vector2 Position;
            public readonly TownDoor Door;
            public readonly Fixture Fixture;

            public WorldTarget(Counter counter, Vector2 position, TownDoor door = null, Fixture fixture = null)
            {
                Counter = counter;
                Position = position;
                Door = door;
                Fixture = fixture;
            }
        }

        private static readonly Goods[] Products = { Goods.Water, Goods.Flour, Goods.Sugar, Goods.Cookies, Goods.Jar, Goods.JarSet };
        private static readonly (string id, string label)[] Candidates =
        {
            ("claude", "克劳德"), ("dragon", "肥龙"), ("hakimi", "哈基米")
        };
        internal static readonly Vector2 Entrance = new(14.5f, 17.5f);
        internal static readonly Vector2 StreetExit = new(35.5f, 15.5f);
        private static readonly Vector2 BikeParking = new(18.5f, 17.5f);

        [SerializeField] private TownActor shopkeeper;
        [SerializeField] private TownPlayer player;
        [SerializeField] private TownNavigation navigation;
        [SerializeField] private TownActor claudePrefab;
        [SerializeField] private TownActor dragonPrefab;
        [SerializeField] private TownActor hakimiPrefab;
        [SerializeField] private TownCustomer customerPrefab;
        [SerializeField] private TownAudio audio;
        [SerializeField] private TownDoor groceryDoor;
        [SerializeField] private Sprite bikeSprite;
        [SerializeField] private Sprite ovenSprite;
        [SerializeField] private Sprite deliverySprite;

        private readonly Dictionary<Employee, TownActor> workers = new();
        private readonly List<TownCustomer> shoppers = new();
        private readonly List<TownCustomer> line = new();
        private ShopPanel ui;
        private SpriteRenderer bike;
        private SpriteRenderer package;
        private TownActor driver;
        private TownActor active;
        private Counter panel;
        private WorldTarget? pendingTarget;
        private bool pendingDoorToggle;
        private BagSlot selectedSlot;
        private Parcel openedBox;
        private enum PhoneTab { Day, Order, Staff, Tail }
        private PhoneTab phoneTab;
        private bool saveFailed;
        private bool allowSaving = true;
        private string savePath;
        private double nextSave;
        private double nextCustomer = 4;
        private int visibleTimedState;

        internal ShopLedger Ledger { get; private set; }
        internal bool IsPointerOnUi => ui?.IsPointerOnUi ?? false;
        internal TownAudio Audio => audio;
        internal bool CanEnterGrocery => Ledger.open && register != null && (!groceryDoor || groceryDoor.IsOpen);
        private void Awake()
        {
            savePath = Path.Combine(Application.persistentDataPath, "shop-v1.json");
            Ledger = Load();
            Ledger.Configure(new[] { 8, 10, 6, 0, 120 }, new[] { 16, 18, 12, 35, 0, 0, 14, 33 });
            Ledger.RecruitPrice = 100;
            Ledger.Wage = 70;
            if (groceryDoor)
                groceryDoor.SetOpen(Ledger.doorStates.TryGetValue(groceryDoor.DoorId, out bool saved) ? saved : groceryDoor.InitiallyOpen, false);
            if (Ledger.productionExpanded || Ledger.warehouseExpanded)
                navigation.SetAnnexLayout(Ledger.productionExpanded, Ledger.warehouseExpanded, false);
            if (Ledger.bikePurchased && !navigation.HasClearFloor(new Vector2(Ledger.bikeX, Ledger.bikeY)))
            {
                Ledger.bikeX = BikeParking.x;
                Ledger.bikeY = BikeParking.y;
            }
            if (Ledger.prices[0] == 0)
            {
                Ledger.StartStock();
                Ledger.SelectActor(shopkeeper.ActorId);
                Ledger.Take(ShopLedger.MakePack(Goods.Water));
                Ledger.Take(ShopLedger.MakePack(Goods.Flour));
            }

            foreach (Employee employee in Ledger.employees)
                Spawn(employee);
            while (Ledger.checkout.Count > 0)
                Ledger.ReturnReservation(Ledger.checkout.Count - 1);
            foreach (Fixture fixture in Ledger.fixtures)
                SpawnFixture(fixture);
            bike = Marker("电动车", bikeSprite);
            package = Marker("到货", deliverySprite);
            RefreshMarkers();
            nextSave = Ledger.time + 15;
            nextCustomer = Ledger.time + 6;
        }

        private void Start()
        {
            ui = new ShopPanel(transform, audio);
            ui.OpenPhone = () => Show(Counter.Phone);
            ui.OpenBag = () => { if (active) Show(Counter.Bag); };
            ui.SetSummary(Ledger.cash, Ledger.day, Ledger.time, Ledger.open, player.ControlledActor);
        }

        private void Update()
        {
            bool baking = Ledger.bakedAt > Ledger.time;
            bool preparingTailOrder = Ledger.tailWorkAt > Ledger.time;
            Ledger.Advance(Time.deltaTime);
            if (baking && Ledger.bakedAt <= Ledger.time)
                audio?.Play(TownAudio.Cue.OvenReady);
            if (preparingTailOrder && Ledger.TailWorkReady)
            {
                audio?.Play(TownAudio.Cue.OvenReady);
                ui?.Notify("果酱礼盒已做好，可在手机尾货页收取。");
            }
            if (driver)
            {
                Ledger.bikeX = driver.Position.x;
                Ledger.bikeY = driver.Position.y;
            }
            foreach (var pair in workers)
                UpdateEmployee(pair.Key, pair.Value);
            if (Ledger.time >= nextCustomer && shoppers.Count < 6)
            {
                nextCustomer = Ledger.time + 9;
                SpawnCustomer();
            }
            RefreshMarkers();
            ui?.SetSummary(Ledger.cash, Ledger.day, Ledger.time, Ledger.open, active);
            if (panel != Counter.None && visibleTimedState != TimedState(panel) && !ui.HasMenu)
                Show(panel);
            if (Ledger.time >= nextSave)
            {
                nextSave = Ledger.time + 15;
                Save();
            }
        }

        internal void SetActiveActor(TownActor actor)
        {
            if (active == actor)
                return;
            if (driver && driver != actor)
            {
                driver.SetVehicleSpeed(1f);
                driver = null;
            }
            active = actor;
            if (active)
                Ledger.SelectActor(active.ActorId);
            ClosePanel();
        }

        internal bool HandleInput(Keyboard keyboard)
        {
            if (ui == null)
                return false;
            if (active && panel == Counter.None && pendingTarget is { } target)
            {
                if (IsInReach(target))
                    ActivateWorldTarget(target, pendingDoorToggle);
                else if (!active.HasRoute)
                    CancelWorldInteraction();
            }
            if (keyboard == null)
                return panel != Counter.None || ui.HasMenu;
            if (panel != Counter.None || ui.HasMenu)
            {
                if (keyboard.escapeKey.wasPressedThisFrame && !ui.DismissMenu())
                    ClosePanel();
                return true;
            }
            if (keyboard.pKey.wasPressedThisFrame)
                Show(Counter.Phone);
            else if (!active)
                return false;
            else if (keyboard.bKey.wasPressedThisFrame)
                Show(Counter.Bag);
            else if (keyboard.fKey.wasPressedThisFrame && FindDoor(active.Position) is { } door)
            {
                if (ToggleDoor(door))
                    Save();
            }
            else if (keyboard.eKey.wasPressedThisFrame && Nearest(active.Position) is { } nearby)
                ActivateWorldTarget(nearby, false);
            return panel != Counter.None;
        }

        private TownDoor FindDoor(Vector2 position) => groceryDoor && groceryDoor.IsNear(position) ? groceryDoor : null;

        internal void CancelWorldInteraction() => pendingTarget = null;

        internal void ClearWorldPointer() => ui?.SetWorldHint(null, null, Vector2.zero);

        internal void ShowActorInfo(TownActor actor, Vector2 pointer)
        {
            Employee employee = workers.FirstOrDefault(pair => pair.Value == actor).Key;
            string role = employee == null ? "店主" : EmployeeRole(employee);
            string detail = employee != null && employee.owed > 0 ? $"{role} · 欠薪 ¥{employee.owed}" : role;
            ui?.SetWorldHint(actor.name, $"{detail}\n双击接管", pointer);
        }

        internal bool HandleWorldPointer(Vector2 point, Vector2 pointer, bool leftClick, bool rightClick)
        {
            if (ui == null || !active || !TryGetWorldTarget(point, out WorldTarget target))
            {
                ClearWorldPointer();
                return false;
            }

            string title = target.Door ? target.Door.name : WorldName(target);
            ui.SetWorldHint(title, WorldDetails(target), pointer);
            if (rightClick)
            {
                CancelWorldInteraction();
                var open = (target.Fixture == null ? "打开功能面板" : "走近使用",
                    (Action)(() => Approach(target, false)), true);
                if (target.Counter == Counter.Rack && IsInReach(target))
                {
                    active.Stop();
                    OpenRack(target.Fixture, pointer);
                    return true;
                }
                if (target.Door)
                    ui.OpenMenu(title, pointer, open, (DoorActionLabel(target.Door), () => Approach(target, true), true));
                else
                    ui.OpenMenu(title, pointer, open);
            }
            else if (leftClick)
                Approach(target, false);
            return leftClick || rightClick;
        }

        private bool TryGetWorldTarget(Vector2 point, out WorldTarget target)
        {
            if (groceryDoor && groceryDoor.IsUnderPointer(point))
            {
                target = new WorldTarget(Counter.Entrance, groceryDoor.GraphBounds.center, groceryDoor);
                return true;
            }

            if (TryHitMarker(bike, Counter.Bike, point, out target) ||
                TryHitMarker(package, Counter.Entrance, point, out target))
                return true;
            if (HitFixture(point) is { } fixture)
            {
                target = Target(fixture);
                return true;
            }
            Vector2 offset = point - Entrance;
            if (Mathf.Abs(offset.x) <= .85f && offset.y >= -.32f && offset.y <= 1.16f)
            {
                target = new WorldTarget(Counter.Entrance, Entrance);
                return true;
            }
            target = default;
            return false;
        }

        private bool TryHitMarker(SpriteRenderer marker, Counter counter, Vector2 point, out WorldTarget target)
        {
            Vector3 position = marker.transform.position;
            target = new WorldTarget(counter, counter == Counter.Entrance ? Entrance : (Vector2)position);
            return marker.enabled && marker.bounds.Contains(new Vector3(point.x, point.y, position.z)) && player.IsVisible(position);
        }

        private static string WorldName(WorldTarget target) => CounterLabel(target.Counter);

        private string WorldDetails(WorldTarget target)
        {
            if (target.Door)
                return target.Door.IsOpen ? "玻璃门已打开　右键可关门" : "玻璃门已关闭　右键可开门";
            return target.Counter switch
            {
                Counter.Entrance => Ledger.open ? "营业中　可签收送到店门口的货物" : "已打烊　可管理营业和到货",
                Counter.Rack => $"存取物品　·　已占 {target.Fixture.storage.bag.Sum(slot => slot.Width * slot.Height)}/24 格",
                Counter.Shelf => "上架商品和调整售价",
                Counter.Register => "为排队顾客结账",
                Counter.Oven when Ledger.bakedAt > Ledger.time => "正在烘焙饼干",
                Counter.Oven when Ledger.bakedAt > 0 => "饼干已烤好　·　左键或 E 取货",
                Counter.Oven => "左键或 E 投入面粉和糖",
                Counter.Bike => "骑行或装卸车载货物",
                _ => "左键查看商品和库存"
            };
        }

        private bool IsInReach(WorldTarget target) => target.Door ? target.Door.IsNear(active.Position) :
            target.Fixture == null ? Vector2.Distance(active.Position, target.Position) <= 1.75f :
            fixtureSprites.ContainsKey(target.Fixture) &&
            Vector2.Distance(active.Position, Position(target.Fixture)) <= FixtureReach &&
            navigation.CanReach(active.Position, ServicePoint(target.Fixture)) &&
            !Physics2D.Linecast(active.Position, ServicePoint(target.Fixture), 1);

        private void Approach(WorldTarget target, bool toggleDoor)
        {
            CancelWorldInteraction();
            if (IsInReach(target))
            {
                ActivateWorldTarget(target, toggleDoor);
                return;
            }
            Vector2 approach = target.Door ? target.Door.ApproachFrom(active.Position) :
                target.Fixture != null ? ServicePoint(target.Fixture) : target.Position;
            if (!navigation.TryGetDestination(approach, out Vector2 destination) ||
                !navigation.CanReach(active.Position, destination))
                return;
            pendingTarget = target;
            pendingDoorToggle = toggleDoor;
            active.WalkTo(destination);
        }

        private void ActivateWorldTarget(WorldTarget target, bool toggleDoor)
        {
            CancelWorldInteraction();
            active.Stop();
            if (toggleDoor)
            {
                if (ToggleDoor(target.Door))
                    Save();
                return;
            }
            switch (target.Counter)
            {
                case Counter.Rack:
                    OpenRack(target.Fixture, Mouse.current?.position.ReadValue() ?? player.MapToScreen(target.Position));
                    break;
                case Counter.Oven:
                    UseOven();
                    break;
                default:
                    panelFixture = target.Fixture;
                    Show(target.Counter);
                    break;
            }
        }

        private static string DoorActionLabel(TownDoor door) => door.IsOpen ? "拉上玻璃门" : "拉开玻璃门";

        private bool ToggleDoor(TownDoor door)
        {
            if (door.IsOpen && (door.OccupiesThreshold(shopkeeper.Position) ||
                workers.Values.Any(worker => door.OccupiesThreshold(worker.Position)) ||
                shoppers.Any(customer => customer.InGrocery || door.OccupiesThreshold(customer.transform.position))))
                return false;

            door.SetOpen(!door.IsOpen, true);
            Ledger.doorStates[door.DoorId] = door.IsOpen;
            navigation.UpdateDoor(door.GraphBounds);
            if (shopkeeper.HasRoute)
                shopkeeper.Stop();
            foreach (TownActor worker in workers.Values)
                if (worker.HasRoute)
                    worker.Stop();
            foreach (TownCustomer customer in shoppers)
                customer.Repath();
            audio?.Play(TownAudio.Cue.GlassDoor);
            return true;
        }

        private WorldTarget? Nearest(Vector2 position)
        {
            if (Ledger.bikePurchased && (driver == active ||
                Vector2.Distance(position, new Vector2(Ledger.bikeX, Ledger.bikeY)) < 1.1f))
                return new WorldTarget(Counter.Bike, position);
            Fixture fixture = Ledger.fixtures.Where(piece => IsInReach(Target(piece)))
                .OrderBy(piece => (Position(piece) - position).sqrMagnitude).FirstOrDefault();
            if (fixture != null)
                return Target(fixture);
            return Vector2.Distance(position, Entrance) <= 1.75f ? new WorldTarget(Counter.Entrance, Entrance) : null;
        }

        private static string CounterLabel(Counter counter) => counter switch
        {
            Counter.Entrance => "杂货店门口",
            Counter.Rack => ShopLedger.Name(FixtureKind.Rack),
            Counter.Shelf => ShopLedger.Name(FixtureKind.Shelf),
            Counter.Register => ShopLedger.Name(FixtureKind.Register),
            Counter.Oven => ShopLedger.Name(FixtureKind.Oven),
            Counter.Bike => "电动车",
            _ => null
        };

        private void ClosePanel()
        {
            CancelWorldInteraction();
            panel = Counter.None;
            panelFixture = null;
            selectedSlot = null;
            openedBox = null;
            ui?.Hide();
        }

        private void Show(Counter page, string feedback = null)
        {
            if (page == Counter.None)
                return;
            CancelWorldInteraction();
            if (active && panel == Counter.None)
                active.Stop();
            if (page != Counter.Bag && page != Counter.Box)
                selectedSlot = null;
            if (page == Counter.Phone && panel != page)
                phoneTab = PhoneTab.Day;
            panel = page;
            visibleTimedState = TimedState(page);
            string title = page switch { Counter.Phone => "手机", Counter.Bag => "背包", Counter.Box => "收纳箱与背包", _ => CounterLabel(page) };
            ui.Open(title, ClosePanel, saveFailed ? "存档写入失败" : feedback, page == Counter.Phone, page == Counter.Bag,
                page == Counter.Box);
            switch (page)
            {
                case Counter.Phone:
                    DrawPhone();
                    break;
                case Counter.Bag:
                    DrawBag();
                    break;
                case Counter.Box:
                    DrawBox();
                    break;
                case Counter.Entrance:
                    if (groceryDoor)
                        ui.Action(DoorActionLabel(groceryDoor), () => Perform(() => ToggleDoor(groceryDoor)));
                    bool equipped = register != null && Ledger.fixtures.Any(piece => piece.kind == FixtureKind.Shelf);
                    ui.Action(Ledger.open ? "结束营业" : "开始营业", () => Perform(() => { Ledger.open = !Ledger.open; return true; }),
                        Ledger.open || equipped);
                    if (!equipped && !Ledger.open)
                        ui.Line("营业前请在商品区摆放商品货架和收银台。");
                    ui.Line($"今日已售 {Ledger.soldToday} 件   ·   营业额 ¥{Ledger.revenueToday}");
                    bool canFinish = !Ledger.open && !shoppers.Any(person => person.InGrocery) && Ledger.checkout.Count == 0;
                    ui.Action("结算并进入次日", () =>
                    {
                        if (Ledger.SkipDay())
                        {
                            Save();
                            Show(Counter.Phone);
                        }
                    }, canFinish);
                    if (!Ledger.open && !canFinish)
                        ui.Line("请先为店内顾客结账，待顾客离店后结算。");
                    foreach (Delivery item in Ledger.deliveries.ToArray())
                    {
                        if (item.arrival <= Ledger.time)
                            ui.Row(Describe(item.parcel), ("收进背包", () => Perform(() => Ledger.Pickup(item))));
                        else
                            ui.Line($"{Describe(item.parcel)}  ·  配送中");
                    }
                    break;
                case Counter.Shelf: DrawShelves(); break;
                case Counter.Register: DrawRegister(); break;
                case Counter.Bike: DrawBike(); break;
            }
        }

        private int TimedState(Counter page)
        {
            return page switch
            {
                Counter.Entrance => HashCode.Combine(Ledger.day, Ledger.soldToday, shoppers.Any(p => p.InGrocery),
                    Ledger.deliveries.Count(item => item.arrival <= Ledger.time)),
                Counter.Phone when phoneTab == PhoneTab.Day => HashCode.Combine(Ledger.day, Ledger.soldToday,
                    NextStop()),
                Counter.Phone when phoneTab == PhoneTab.Order => HashCode.Combine(Ledger.supplierStock[0],
                    Ledger.supplierStock[1], Ledger.supplierStock[2], Ledger.supplierStock[(int)Goods.Oven],
                    Ledger.bikeStock, Ledger.deliveries.Count(d => d.arrival <= Ledger.time)),
                Counter.Phone when phoneTab == PhoneTab.Tail => HashCode.Combine(Ledger.day, Ledger.TailWorkReady),
                Counter.Phone => Ledger.day,
                Counter.Register => line.Count * 2 + (line.Count > 0 && line[0].Ready ? 1 : 0),
                Counter.Shelf => Products.Aggregate(0, (state, goods) => state * 9 + panelFixture.stock[(int)goods]),
                _ => 0
            };
        }

        private (Counter counter, string hint) NextStop()
        {
            if (Ledger.checkout.Count > 0)
                return (Counter.Register, "顾客正在排队，去收银台扫码。");
            if (Ledger.soldToday >= ShopLedger.DailySalesGoal)
                return (Counter.Entrance, Ledger.open ? "目标已达成，可在门口打烊。" : "目标已达成，可在门口结算。");
            if (register == null || !Ledger.fixtures.Any(piece => piece.kind == FixtureKind.Shelf))
                return (Counter.None, "先在手机订货页购买家具，再按 Tab 进入上帝模式，右键商品区格子摆放。");
            if (Ledger.fixtures.Any(piece => piece.kind == FixtureKind.Shelf && piece.stock.Any(n => n > 0)))
                return Ledger.open ? (Counter.Register, "货架已备好，在收银台等候顾客。") :
                    (Counter.Entrance, "货架已备好，去店门口开门。");
            if (Ledger.CarriedProducts().Any())
                return (Counter.Shelf, "把随身散货补到店内货架。");
            if (Carried().Any(item => item.boxed))
                return (Counter.Bag, "打开背包，右键运输箱拆箱，再到货架补货。");
            if (Ledger.fixtures.Any(piece => piece.kind == FixtureKind.Rack && piece.storage.bag.Count > 0))
                return (Counter.Rack, "到储物架取货。");
            if (Ledger.deliveries.Count > 0)
                return (Counter.Entrance, Ledger.deliveries.Any(d => d.arrival <= Ledger.time) ?
                    "货已送到，在门口签收。" : "配送中，货到后在门口签收。");
            return (Counter.Phone, "在手机上订货，货物会送到杂货铺门口。");
        }

        private void DrawPhone()
        {
            void Tab(PhoneTab page, string label) => ui.Tab(label, phoneTab == page, () =>
            {
                phoneTab = page;
                Show(Counter.Phone);
                ui.ScrollToTop();
            });
            Tab(PhoneTab.Day, "营业");
            Tab(PhoneTab.Order, "订货");
            Tab(PhoneTab.Staff, "店员");
            Tab(PhoneTab.Tail, "尾货");
            if (phoneTab == PhoneTab.Tail)
            {
                DrawTailWarehouse();
                return;
            }
            if (phoneTab == PhoneTab.Order)
            {
                DrawOrders();
                if (Ledger.deliveries.Count > 0)
                    ui.Line($"配送 {Ledger.deliveries.Count} 箱   ·   可签收 {Ledger.deliveries.Count(d => d.arrival <= Ledger.time)} 箱");
                return;
            }
            if (phoneTab == PhoneTab.Staff)
            {
                DrawEmployees();
                return;
            }
            ui.Section($"第 {Ledger.day} 天   /   营业手账");
            ui.Sales(Ledger.soldToday, Ledger.revenueToday);
            var stop = NextStop();
            ui.Line(stop.hint);
            if (stop.counter == Counter.Phone)
            {
                ui.Action("打开订货", () => { phoneTab = PhoneTab.Order; Show(Counter.Phone); });
            }
            else if (stop.counter == Counter.Bag)
                ui.Action("打开背包", () => Show(Counter.Bag), active);
            else if (stop.counter != Counter.None)
            {
                ui.Action($"前往{CounterLabel(stop.counter)}", () =>
                {
                    ClosePanel();
                    if (stop.counter == Counter.Entrance)
                        Approach(new WorldTarget(Counter.Entrance, Entrance), false);
                    else if (Ledger.fixtures.FirstOrDefault(piece => Target(piece).Counter == stop.counter) is { } piece)
                        Approach(Target(piece), false);
                }, active);
            }
            else
                ui.Action("购买家具", () => { phoneTab = PhoneTab.Order; Show(Counter.Phone); });
            ui.Action("查看今日尾货报价", () =>
            {
                phoneTab = PhoneTab.Tail;
                ShowTailPage(TailPage.Receive);
            });
            if (Ledger.lastReportDay > 0)
            {
                ui.Section($"第 {Ledger.lastReportDay} 天   /   结算单");
                ui.Line($"售出 {Ledger.soldYesterday} 件   ·   营业额 ¥{Ledger.revenueYesterday}");
            }
        }

        private void DrawOrders()
        {
            ui.Section("店铺家具  /  购买后到上帝模式摆放");
            foreach (FixtureKind kind in new[] { FixtureKind.Rack, FixtureKind.Shelf, FixtureKind.Register })
            {
                int owned = Ledger.ownedFixtures[(int)kind];
                int price = ShopLedger.FixturePrice(kind);
                bool available = kind != FixtureKind.Register || (owned == 0 && register == null);
                ui.Action($"{ShopLedger.Name(kind)}  ·  ¥{price}  ·  待摆放 {owned}",
                    () => Perform(() => Ledger.BuyFixture(kind)), available && Ledger.cash >= price);
            }
            ui.Section("送货到店   /   约 20 秒");
            foreach (Goods goods in Products.Append(Goods.Oven))
            {
                if (!ShopLedger.Sells(Supplier.Online, goods))
                    continue;
                int idx = (int)goods;
                int quantity = ShopLedger.PackQuantity(goods);
                string line = $"{ShopLedger.Name(goods)} × {quantity}   ¥{Ledger.BuyPrices[idx] * quantity}   库存 {Ledger.supplierStock[idx]}";
                ui.ProductRow(ShopLedger.MakePack(goods), line, ("下单", () => Perform(() => Ledger.Purchase(Supplier.Online, goods))));
            }
            ui.Action(Ledger.bikePurchased ? "已购电动车" : $"订购电动车  ·  ¥200  ·  库存 {Ledger.bikeStock}",
                () => Perform(() => Ledger.BuyBike(200, BikeParking.x, BikeParking.y)), !Ledger.bikePurchased && Ledger.bikeStock > 0);
        }

        private void DrawBag()
        {
            DrawCargo(Ledger.carrying, 0, slot =>
            {
                Parcel item = slot.parcel;
                if (item.boxed)
                    return new[] { ("拆开运输箱", (Action)(() => Perform(() => Ledger.Unpack(item, Ledger.carrying))), true) };
                if (item.goods == Goods.Box)
                    return new[] { ("打开 4×4 收纳箱", (Action)(() => { openedBox = item; Show(Counter.Box); }), true) };
                return Array.Empty<(string, Action, bool)>();
            });
        }

        private void DrawBox()
        {
            Parcel box = openedBox;
            ui.GridLabels("收纳箱 4×4　·　右键取出", "背包　·　右键装箱");
            DrawCargo(box.contents, 0, slot => new[]
            {
                ("取回背包", (Action)(() => Perform(() => Ledger.MoveCargo(slot.parcel, box.contents, Ledger.carrying))), true)
            });
            DrawCargo(Ledger.carrying, 1, slot => slot.parcel.goods == Goods.Box || slot.parcel.boxed
                ? Array.Empty<(string, Action, bool)>()
                : new[] { ("放进收纳箱", (Action)(() => Perform(() => Ledger.PackBox(box, slot.parcel))), true) });
        }

        private void DrawCargo(Carrying cargo, int column, Func<BagSlot, (string, Action, bool)[]> actions)
        {
            void Move(BagSlot slot, int x, int y, bool rotated)
            {
                selectedSlot = slot;
                if (cargo.TryMove(slot, x, y, rotated))
                {
                    Save();
                    Show(panel);
                }
                else
                    ui.Notify("这里放不下，物品已留在原位。");
            }
            void Rotate(BagSlot slot)
            {
                selectedSlot = slot;
                Perform(() => cargo.TryMove(slot, slot.x, slot.y, !slot.rotated));
            }
            ui.Grid(cargo, selectedSlot, (x, y) =>
            {
                BagSlot hit = cargo.bag.Find(slot => x >= slot.x && x < slot.x + slot.Width &&
                    y >= slot.y && y < slot.y + slot.Height);
                if (hit == null && cargo.bag.Contains(selectedSlot))
                    Move(selectedSlot, x, y, selectedSlot.rotated);
                else
                {
                    selectedSlot = hit;
                    Show(panel);
                }
            }, Move, Rotate, column, actions);
        }

        private IEnumerable<Parcel> Carried() => Ledger.carrying.bag.Select(slot => slot.parcel);

        private static string Describe(Parcel item) =>
            item.contents != null ? $"收纳箱（{item.contents.bag.Count} 件）" :
                $"{ShopLedger.Name(item.goods)} × {item.quantity}{(item.boxed ? "（整箱）" : "")}";

        private void DrawShelves()
        {
            Fixture shelf = panelFixture;
            foreach (Goods goods in Products)
            {
                int idx = (int)goods;
                ui.Price($"{ShopLedger.Name(goods)}  ·  {shelf.stock[idx]}/{ShopLedger.ShelfCapacity}",
                    Ledger.prices[idx], Ledger.DefaultPrices[idx] * 2,
                    value => Perform(() => Ledger.SetPrice(goods, value)));
                if (shelf.stock[idx] > 0)
                    ui.Action($"取下一件{ShopLedger.Name(goods)}", () => Perform(() => Ledger.TakeFromShelf(shelf, goods)));
            }
            foreach (var group in Ledger.CarriedProducts().GroupBy(entry => entry.item.goods))
            {
                Goods goods = group.Key;
                ui.Action($"上架{ShopLedger.Name(goods)} · 随身 {group.Sum(entry => entry.item.quantity)} 件",
                    () => Perform(() =>
                    {
                        bool stocked = false;
                        foreach (var (source, item) in Ledger.CarriedProducts().Where(entry => entry.item.goods == goods).ToArray())
                            stocked |= Ledger.Stock(shelf, source, item);
                        return stocked;
                    }), shelf.stock[(int)goods] < ShopLedger.ShelfCapacity);
            }
        }

        private void DrawRegister()
        {
            ui.Line($"排队：{line.Count}");
            if (line.Count > 0 && line[0].Ready && Ledger.checkout.Count > 0)
            {
                Goods goods = Ledger.checkout[0];
                ui.Action($"扫描 {ShopLedger.Name(goods)}  ·  {Ledger.prices[(int)goods]}",
                    () => Perform(Scan));
            }
        }

        private void DrawEmployees()
        {
            ui.Section("店员名册");
            foreach (var candidate in Candidates)
            {
                Employee employee = Ledger.employees.Find(item => item.id == candidate.id);
                if (employee == null)
                {
                    ui.Row($"{candidate.label}  ·  {Ledger.RecruitPrice}",
                        ("招募", () => Perform(() =>
                        {
                            Vector2 point = new(20.5f + Ledger.employees.Count, 20.5f);
                            if (!Ledger.Hire(candidate.id, point.x, point.y))
                                return false;
                            Spawn(Ledger.employees[^1]);
                            return true;
                        })));
                    continue;
                }
                string role = EmployeeRole(employee);
                ui.Row($"{candidate.label}  ·  {role}", ("补货", () => Assign(employee, 1)),
                    ("收银", () => Assign(employee, 2)), ("待命", () => Assign(employee, 0)));
                if (employee.owed > 0)
                    ui.Row($"欠薪 {employee.owed}", ("补发", () => Perform(() => Ledger.Pay(employee))));
            }
        }

        private static string EmployeeRole(Employee employee) => employee.role switch
        {
            1 => "补货",
            2 => "收银",
            _ => "待命"
        };

        private void Assign(Employee employee, int role) => Perform(() =>
        {
            employee.role = role;
            workers[employee].Stop();
            return true;
        });

        private void ExpandAnnex(bool production)
        {
            if (production ? Ledger.productionExpanded : Ledger.warehouseExpanded)
                return;
            navigation.SetAnnexLayout(production || Ledger.productionExpanded, !production || Ledger.warehouseExpanded, true);
            if (production)
                Ledger.productionExpanded = true;
            else
                Ledger.warehouseExpanded = true;
            navigation.RefreshOverviewGrid(CanPlaceAt);
            Save();
            ui.Notify(production ? "生产区已扩建。" : "仓库已扩建。");
        }

        private void DrawBike()
        {
            if (!driver || driver == active)
                ui.Action(driver ? "下车" : "骑车", () =>
                {
                    if (driver)
                    {
                        driver.SetVehicleSpeed(1f);
                        driver = null;
                    }
                    else
                    {
                        driver = active;
                        driver.SetVehicleSpeed(1.7f);
                    }
                    ClosePanel();
                });
            foreach (Parcel item in Carried())
                ui.ProductRow(item, Describe(item), ("装车", () => Perform(() => Ledger.MoveCargo(item, Ledger.carrying, Ledger.bikeCargo))));
            foreach (BagSlot slot in Ledger.bikeCargo.bag)
                ui.Row(Describe(slot.parcel), ("卸到背包", () => Perform(() => Ledger.MoveCargo(slot.parcel, Ledger.bikeCargo, Ledger.carrying))));
        }

        private void Perform(Func<bool> action)
        {
            bool success = action();
            if (success)
                Save();
            if (panel == Counter.Bag || panel == Counter.Box)
            {
                if (!success)
                    ui.Notify("当前条件不足，物品已留在原位。");
                Show(panel);
            }
            else
                Show(panel, success ? null : "当前条件不足，操作未完成。");
        }

        private void Spawn(Employee employee)
        {
            TownActor prefab = employee.id switch
            {
                "claude" => claudePrefab,
                "dragon" => dragonPrefab,
                "hakimi" => hakimiPrefab,
                _ => null
            };
            if (!prefab)
                return;

            Vector2 position = new(employee.x, employee.y);
            if (!navigation.HasClearFloor(position))
                position = new Vector2(20.5f + workers.Count, 20.5f);
            TownActor worker = Instantiate(prefab, position, Quaternion.identity);
            worker.name = prefab.name;
            workers.Add(employee, worker);
            player.RegisterActor(worker);
        }

        private void UpdateEmployee(Employee employee, TownActor actor)
        {
            Vector2 position = actor.Position;
            employee.x = position.x;
            employee.y = position.y;
            if (player.IsActorControlled(actor))
                return;
            if (employee.owed > 0 || employee.role == 0)
            {
                if (actor.HasRoute)
                    actor.Stop();
                return;
            }
            if (actor.HasRoute)
                return;
            if (Ledger.time < actor.NextTaskTime)
                return;
            actor.NextTaskTime = Ledger.time + .4;
            if (employee.role == 2)
            {
                if (register == null)
                    return;
                Vector2 workplace = CashierPoint(register);
                if (Vector2.Distance(position, workplace) > .4f && navigation.CanReach(position, workplace))
                    actor.WalkTo(workplace);
                else if (Vector2.Distance(position, workplace) <= .4f && Scan())
                    actor.NextTaskTime = Ledger.time + 1;
                return;
            }

            if (!Ledger.actorCargo.TryGetValue(employee.id, out Carrying cargo))
                Ledger.actorCargo[employee.id] = cargo = new Carrying();
            foreach (BagSlot slot in cargo.bag)
            {
                Parcel load = slot.parcel;
                Fixture shelf = FindStockingShelf(load, position);
                if (shelf == null)
                    continue;
                Vector2 workplace = ServicePoint(shelf);
                if (Vector2.Distance(position, workplace) > .4f)
                    actor.WalkTo(workplace);
                else
                    Ledger.Stock(shelf, cargo, load);
                return;
            }
            foreach (Fixture rack in Ledger.fixtures)
            {
                if (rack.kind != FixtureKind.Rack || !navigation.CanReach(position, ServicePoint(rack)))
                    continue;
                foreach (BagSlot slot in rack.storage.bag)
                {
                    Parcel outer = slot.parcel;
                    if (outer.boxed)
                    {
                        if (FindStockingShelf(outer, ServicePoint(rack), 1) == null)
                            continue;
                        if (Vector2.Distance(position, ServicePoint(rack)) > .4f)
                            actor.WalkTo(ServicePoint(rack));
                        else
                            Ledger.Unpack(outer, rack.storage);
                        return;
                    }
                    Carrying source = outer.contents ?? rack.storage;
                    Parcel load = outer.contents == null ? outer :
                        source.bag.Find(item => FindStockingShelf(item.parcel, ServicePoint(rack)) != null)?.parcel;
                    if (load == null || FindStockingShelf(load, ServicePoint(rack)) == null)
                        continue;
                    if (Vector2.Distance(position, ServicePoint(rack)) > .4f)
                        actor.WalkTo(ServicePoint(rack));
                    else
                        Ledger.MoveCargo(load, source, cargo);
                    return;
                }
            }
        }

        private Fixture FindStockingShelf(Parcel parcel, Vector2 position, int quantity = 0) =>
            !ShopLedger.IsRetail(parcel.goods) || (parcel.boxed && quantity == 0) ? null :
            Ledger.fixtures.Find(piece => piece.kind == FixtureKind.Shelf &&
                piece.stock[(int)parcel.goods] <= ShopLedger.ShelfCapacity - (quantity == 0 ? parcel.quantity : quantity) &&
                navigation.CanReach(position, ServicePoint(piece)));

        private SpriteRenderer Marker(string label, Sprite sprite)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            return renderer;
        }

        private static void MoveMarker(SpriteRenderer marker, bool visible, Vector2 position)
        {
            marker.enabled = visible;
            if (!visible)
                return;
            marker.transform.position = position;
            marker.sortingOrder = -Mathf.RoundToInt(position.y * 100) + 6;
        }

        private void RefreshMarkers()
        {
            MoveMarker(bike, Ledger.bikePurchased, new Vector2(Ledger.bikeX, Ledger.bikeY) + (driver ? Vector2.down * .24f : Vector2.zero));
            MoveMarker(package, Ledger.deliveries.Any(delivery => delivery.arrival <= Ledger.time), Entrance + Vector2.right * 1.35f);
        }

        private void SpawnCustomer()
        {
            if (!CanEnterGrocery)
                return;
            Goods[] choices = Products.Where(product => FindShopShelf(product, Entrance) != null &&
                ((product != Goods.Jar && product != Goods.JarSet) ||
                 UnityEngine.Random.value <= Mathf.Min(1f, Ledger.DefaultPrices[(int)product] *
                     (Ledger.TailMarketDay ? 1.4f : 1f) / Ledger.prices[(int)product]))).ToArray();
            if (choices.Length == 0)
                return;
            var customer = Instantiate(customerPrefab, StreetExit, Quaternion.identity, transform);
            shoppers.Add(customer);
            customer.Begin(this, choices[UnityEngine.Random.Range(0, choices.Length)]);
        }

        internal Fixture FindShopShelf(Goods goods, Vector2 from) =>
            Ledger.fixtures.Find(piece => piece.kind == FixtureKind.Shelf && piece.stock[(int)goods] > 0 &&
                navigation.CanReach(from, ServicePoint(piece)) && register != null &&
                navigation.CanReach(ServicePoint(piece), ServicePoint(register)));

        internal Vector2 ShelfApproach(Fixture shelf) => ServicePoint(shelf);

        internal bool EnterQueue(TownCustomer customer, Fixture shelf, Goods goods)
        {
            if (register == null || !TryQueuePosition(register, line.Count, out _) || !Ledger.ReserveForCustomer(shelf, goods))
                return false;
            line.Add(customer);
            return true;
        }

        internal Vector2 QueuePosition(TownCustomer customer) =>
            TryQueuePosition(register, Mathf.Max(0, line.IndexOf(customer)), out Vector2 point) ? point : ServicePoint(register);

        internal void RemoveCustomer(TownCustomer customer)
        {
            int queueIndex = line.IndexOf(customer);
            if (queueIndex >= 0)
            {
                line.RemoveAt(queueIndex);
                Ledger.ReturnReservation(queueIndex);
            }
            shoppers.Remove(customer);
        }

        private bool Scan()
        {
            if (line.Count == 0 || !line[0].Ready || !Ledger.Scan(out _))
                return false;
            TownCustomer customer = line[0];
            line.RemoveAt(0);
            customer.Leave();
            audio?.Play(TownAudio.Cue.Checkout);
            return true;
        }

        private ShopLedger Load()
        {
            try
            {
                if (File.Exists(savePath))
                    return JsonConvert.DeserializeObject<ShopLedger>(File.ReadAllText(savePath)) ?? new ShopLedger();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                Debug.LogWarning($"无法读取经营存档：{error.Message}", this);
                allowSaving = false;
                saveFailed = true;
            }
            return new ShopLedger();
        }

        private void Save()
        {
            if (!allowSaving)
                return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(savePath));
                string pending = savePath + ".writing";
                File.WriteAllText(pending, JsonConvert.SerializeObject(Ledger));
                if (File.Exists(savePath))
                    File.Replace(pending, savePath, null);
                else
                    File.Move(pending, savePath);
                saveFailed = false;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                if (!saveFailed)
                    Debug.LogWarning($"无法保存经营进度：{error.Message}", this);
                saveFailed = true;
            }
        }

        private void OnApplicationQuit() => Save();
    }
}
