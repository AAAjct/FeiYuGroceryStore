using System;
using System.Collections.Generic;
using System.Linq;
using FeiYu.Shop;
using UnityEngine;

namespace FeiYu
{
    public sealed partial class TownShop
    {
        private const float FixtureReach = 2.2f;
        private const int QueueCapacity = 4;
        private static readonly Vector3Int South = new(0, -1, 0);
        private static readonly Vector3Int East = new(1, 0, 0);

        [SerializeField] private Sprite rackSprite;
        [SerializeField] private Sprite shelfSprite;
        [SerializeField] private Sprite registerSprite;

        private readonly Dictionary<Fixture, SpriteRenderer> fixtureSprites = new();
        private Fixture register;
        private Fixture panelFixture;
        private Fixture moving;

        private static Vector3Int Cell(Fixture piece) => new(piece.x, piece.y, 0);
        private Vector2 Position(Fixture piece) => navigation.CellCenter(Cell(piece));
        private Vector2 ServicePoint(Fixture piece) => navigation.CellCenter(Cell(piece) + South);

        private WorldTarget Target(Fixture piece) => new(piece.kind switch
        {
            FixtureKind.Rack => Counter.Rack,
            FixtureKind.Shelf => Counter.Shelf,
            FixtureKind.Register => Counter.Register,
            _ => Counter.Oven
        }, Position(piece), fixture: piece);

        private void SpawnFixture(Fixture piece)
        {
            Sprite sprite = piece.kind switch
            {
                FixtureKind.Rack => rackSprite,
                FixtureKind.Shelf => shelfSprite,
                FixtureKind.Register => registerSprite,
                _ => ovenSprite
            };
            SpriteRenderer art = Marker(ShopLedger.Name(piece.kind), sprite);
            if (piece.kind == FixtureKind.Rack)
                art.color = new Color(.66f, .80f, .91f);
            if (piece.kind == FixtureKind.Register)
                register = piece;
            art.gameObject.AddComponent<BoxCollider2D>().size = new Vector2(.72f, .64f);
            MoveMarker(art, true, Position(piece));
            fixtureSprites.Add(piece, art);
        }

        private Fixture HitFixture(Vector2 point)
        {
            Fixture hit = null;
            float closest = float.PositiveInfinity;
            foreach (var (piece, art) in fixtureSprites)
            {
                Vector2 centered = Position(piece);
                Bounds bounds = art.bounds;
                bounds.Expand(new Vector3(.8f, .45f, .5f));
                float distance = (centered - point).sqrMagnitude;
                if (distance < closest && bounds.Contains(new Vector3(point.x, point.y, bounds.center.z)) &&
                    player.IsVisible(centered))
                {
                    hit = piece;
                    closest = distance;
                }
            }
            return hit;
        }

        private bool InsideZone(FixtureKind kind, Vector3Int cell) => kind switch
        {
            FixtureKind.Rack => navigation.IsWarehouseCell(cell, Ledger.warehouseExpanded) ||
                navigation.IsProductionCell(cell, Ledger.productionExpanded),
            FixtureKind.Oven => navigation.IsProductionCell(cell, Ledger.productionExpanded),
            _ => navigation.IsSalesCell(cell)
        };

        private bool CanBuild(FixtureKind kind, Vector3Int cell)
        {
            Vector2 point = navigation.CellCenter(cell);
            if (!InsideZone(kind, cell) || !navigation.TryGetDestination(point, out _) ||
                !BuildFloor(cell + South, out _) ||
                (groceryDoor && cell.y <= 20 && Mathf.Abs(point.x - groceryDoor.GraphBounds.center.x) < 2.35f))
                return false;

            foreach (Fixture piece in Ledger.fixtures)
            {
                if (piece == moving)
                    continue;
                Vector3Int occupied = Cell(piece);
                if (cell == occupied || cell == occupied + South ||
                    (piece.kind == FixtureKind.Register && point == CashierPoint(piece)))
                    return false;
            }
            if (register != null && register != moving)
                for (int i = 0; i < line.Count; i++)
                    if (TryQueuePosition(register, i, out Vector2 queued) && queued == point)
                        return false;

            return kind != FixtureKind.Register || BuildFloor(cell + East, out _) || BuildFloor(cell - East, out _);
        }

        private bool BuildFloor(Vector3Int cell, out Vector2 point)
        {
            point = navigation.CellCenter(cell);
            return (moving != null && Cell(moving) == cell) || navigation.TryGetDestination(point, out point);
        }

        internal bool CanPlaceAt(Vector3Int cell) => moving != null ? CanBuild(moving.kind, cell) :
            CanBuild(FixtureKind.Rack, cell) || CanBuild(FixtureKind.Shelf, cell);

        private bool TryCashierPoint(Vector3Int cell, out Vector2 point) =>
            navigation.TryGetDestination(navigation.CellCenter(cell + East), out point) ||
            navigation.TryGetDestination(navigation.CellCenter(cell - East), out point);

        private Vector2 CashierPoint(Fixture piece) =>
            TryCashierPoint(Cell(piece), out Vector2 point) ? point : ServicePoint(piece);

        private bool TryQueuePosition(Fixture piece, int index, out Vector2 point)
        {
            point = ServicePoint(piece);
            if (index >= QueueCapacity)
                return false;
            for (int i = 1; i <= index + 1; i++)
                if (!navigation.TryGetDestination(navigation.CellCenter(Cell(piece) + South * i), out point))
                    return false;
            return true;
        }

        internal bool BuildPointer(Vector2 point, Vector2 pointer, bool rightClick)
        {
            Vector3Int cell = navigation.WorldToCell(point);
            Fixture piece = Ledger.fixtures.Find(fixture => Cell(fixture) == cell);
            bool production = navigation.IsProductionCell(cell, Ledger.productionExpanded);
            bool storage = InsideZone(FixtureKind.Rack, cell);
            bool sales = InsideZone(FixtureKind.Shelf, cell);
            string zone = sales ? "商品区" : production ? "生产区" : "仓库";
            if (!storage && !sales && piece == null && moving == null)
                return false;
            if (!rightClick)
            {
                if (moving != null)
                    ui.SetWorldHint($"移动{ShopLedger.Name(moving.kind)}",
                        CanBuild(moving.kind, cell) ? "右键选择移到这里" : "请选择空旷且留有通道的格子", pointer);
                else if (piece != null)
                    ui.SetWorldHint(ShopLedger.Name(piece.kind), "右键格子可移动或拆除", pointer);
                else
                    ui.SetWorldHint(zone, "右键格子摆放已购家具", pointer);
                return true;
            }

            CancelWorldInteraction();
            if (moving != null)
            {
                ui.OpenMenu($"移动{ShopLedger.Name(moving.kind)}", pointer,
                    ("移到这里", () => Build(moving.kind, cell), CanBuild(moving.kind, cell)),
                    ("取消移动", () => CancelPlacement(), true));
            }
            else if (piece != null)
            {
                bool waitForQueue = piece.kind == FixtureKind.Register && line.Count > 0;
                string remove = Ledger.CanRemoveFixture(piece) ? "拆下并收回" : piece.kind switch
                {
                    FixtureKind.Register => "结完账后拆除",
                    FixtureKind.Oven => "取走成品后拆除",
                    _ => "清空后拆除"
                };
                ui.OpenMenu(ShopLedger.Name(piece.kind), pointer,
                    ("移动", () =>
                    {
                        moving = piece;
                        navigation.RefreshOverviewGrid(CanPlaceAt);
                        ui.Notify("右键目标格子确认移动，Esc 取消。");
                    }, !waitForQueue),
                    (remove, () => Dismantle(piece), Ledger.CanRemoveFixture(piece)));
            }
            else
            {
                var actions = new List<(string, Action, bool)>();
                foreach (FixtureKind kind in Enum.GetValues(typeof(FixtureKind)))
                {
                    if (!InsideZone(kind, cell))
                        continue;
                    bool owned = Ledger.CanPlaceFixture(kind) && (kind != FixtureKind.Oven ||
                        active || Ledger.ownedFixtures[(int)kind] > 0);
                    actions.Add((owned ? $"摆放{ShopLedger.Name(kind)}" : $"待摆放{ShopLedger.Name(kind)}：0",
                        () => Build(kind, cell), owned && CanBuild(kind, cell)));
                }
                if (storage && !(production ? Ledger.productionExpanded : Ledger.warehouseExpanded))
                    actions.Add((production ? "扩建生产区" : "扩建仓库", () => ExpandAnnex(production), true));
                ui.OpenMenu($"{zone}格子", pointer, actions.ToArray());
            }
            return true;
        }

        internal bool CancelPlacement()
        {
            if (moving == null)
                return false;
            moving = null;
            navigation.RefreshOverviewGrid(CanPlaceAt);
            ui?.Notify("已取消移动。");
            return true;
        }

        internal void CancelBuildMenu()
        {
            CancelPlacement();
            ui?.DismissMenu();
        }

        private void Build(FixtureKind kind, Vector3Int cell)
        {
            Vector2 point = navigation.CellCenter(cell);
            if (!CanBuild(kind, cell) || OccupiedByCharacter(point) ||
                (moving != null && moving == register && line.Count > 0))
            {
                ui.Notify("这里放不下，请留出通道并避开人物。");
                return;
            }
            Vector2 previous = point;
            bool relocating = moving != null;
            if (relocating)
            {
                previous = Position(moving);
                moving.x = cell.x;
                moving.y = cell.y;
                MoveMarker(fixtureSprites[moving], true, point);
                moving = null;
            }
            else
            {
                if (!Ledger.PlaceFixture(kind, cell.x, cell.y))
                    return;
                SpawnFixture(Ledger.fixtures[^1]);
            }
            LayoutChanged(previous, point);
            audio?.Play(TownAudio.Cue.EquipmentPlace);
            ui.Notify($"{ShopLedger.Name(kind)}已{(relocating ? "移动" : "摆放")}。");
        }

        private bool OccupiedByCharacter(Vector2 point)
        {
            bool Near(Vector2 position) => Mathf.Abs(position.x - point.x) < .62f && Mathf.Abs(position.y - point.y) < .58f;
            return Near(shopkeeper.Position) || workers.Values.Any(worker => Near(worker.Position)) ||
                shoppers.Any(customer => Near(customer.transform.position));
        }

        private void Dismantle(Fixture piece)
        {
            if (!Ledger.RemoveFixture(piece))
                return;
            SpriteRenderer art = fixtureSprites[piece];
            art.gameObject.SetActive(false);
            Destroy(art.gameObject);
            fixtureSprites.Remove(piece);
            if (register == piece)
                register = null;
            LayoutChanged(Position(piece), Position(piece));
            ui.Notify($"{ShopLedger.Name(piece.kind)}已收回，可重新摆放。");
        }

        private void LayoutChanged(Vector2 previous, Vector2 point)
        {
            var bounds = new Bounds(previous, new Vector3(1.6f, 1.6f, 1f));
            bounds.Encapsulate(new Bounds(point, new Vector3(1.6f, 1.6f, 1f)));
            navigation.UpdateDoor(bounds);
            navigation.RefreshOverviewGrid(CanPlaceAt);
            if (shopkeeper.HasRoute)
                shopkeeper.Stop();
            foreach (TownActor worker in workers.Values)
                if (worker.HasRoute)
                    worker.Stop();
            foreach (TownCustomer customer in shoppers)
                customer.Repath();
            Save();
        }

        private void OpenRack(Fixture rack, Vector2 pointer)
        {
            Carrying storage = rack.storage;
            Carrying bag = Ledger.carrying;
            ui.OpenMenu("储物架", pointer,
                ("存入背包里的物品", () => RackItems(bag, storage, pointer), bag.bag.Count > 0),
                ("取到背包", () => RackItems(storage, bag, pointer), storage.bag.Count > 0));
        }

        private void RackItems(Carrying source, Carrying destination, Vector2 pointer, int page = 0)
        {
            const int pageSize = 6;
            bool storing = source == Ledger.carrying;
            var actions = new List<(string, Action, bool)>();
            foreach (BagSlot slot in source.bag.Skip(page * pageSize).Take(pageSize))
            {
                Parcel parcel = slot.parcel;
                actions.Add((Describe(parcel), () =>
                {
                    if (Ledger.MoveCargo(parcel, source, destination))
                        Save();
                    else
                        ui.Notify(storing ? "储物架没有足够空间。" : "背包没有足够空间。");
                    RackItems(source, destination, pointer, Math.Clamp(page, 0, Math.Max(0, (source.bag.Count - 1) / pageSize)));
                }, true));
            }
            if (page > 0)
                actions.Add(("上一页", () => RackItems(source, destination, pointer, page - 1), true));
            if ((page + 1) * pageSize < source.bag.Count)
                actions.Add(("下一页", () => RackItems(source, destination, pointer, page + 1), true));
            if (actions.Count > 0)
                ui.OpenMenu(storing ? "存入储物架" : "取到背包", pointer, actions.ToArray());
        }

        private void UseOven()
        {
            if (Ledger.bakedAt > Ledger.time)
            {
                ui.Notify($"烘焙中，还需 {Math.Ceiling(Ledger.bakedAt - Ledger.time)} 秒。");
                return;
            }
            bool collect = Ledger.bakedAt > 0;
            bool success = collect ? Ledger.CollectCookies() : Ledger.StartOven();
            if (success)
                Save();
            ui.Notify(collect ? (success ? "饼干已放进背包。" : "背包已满，饼干留在烘焙机里。") :
                (success ? "已投入面粉和糖，开始烘焙。" : "需要拆箱后的面粉和糖各一件。"));
        }
    }
}
