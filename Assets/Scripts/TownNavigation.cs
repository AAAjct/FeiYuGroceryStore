using System;
using Pathfinding;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace FeiYu
{
    [RequireComponent(typeof(AstarPath))]
    public sealed class TownNavigation : MonoBehaviour
    {
        [SerializeField] private Tilemap ground;
        [SerializeField] private Tilemap walls;
        [SerializeField] private TileBase productionTile;
        [SerializeField] private TileBase warehouseTile;
        [SerializeField] private TileBase[] annexWalls;
        [SerializeField] private RectInt map = new(0, 0, 60, 40);

        private static readonly RectInt ProductionFloor = new(4, 30, 12, 6);
        private static readonly RectInt WarehouseFloor = new(16, 30, 11, 4);
        private static readonly RectInt SalesFloor = new(1, 19, 26, 10);
        private static readonly RectInt AnnexCells = new(3, 30, 25, 12);
        private const int ExpansionDepth = 5;

        private Tilemap overviewGrid;
        private Tile gridCell;
        private Tile productionCell;
        private Texture2D gridTexture;

        public Rect Bounds => new(map.x, map.y, map.width, map.height);
        internal Vector3Int WorldToCell(Vector2 point) => ground.WorldToCell(point);
        internal Vector2 CellCenter(Vector3Int cell) => ground.GetCellCenterWorld(cell);

        internal bool HasClearFloor(Vector2 point)
        {
            Vector3Int cell = WorldToCell(point);
            return ground.HasTile(cell) && !walls.HasTile(cell);
        }

        internal bool IsProductionCell(Vector3Int cell, bool expanded) =>
            FloorArea(ProductionFloor, expanded).Contains((Vector2Int)cell);

        internal bool IsWarehouseCell(Vector3Int cell, bool expanded) =>
            FloorArea(WarehouseFloor, expanded).Contains((Vector2Int)cell);

        internal bool IsSalesCell(Vector3Int cell) => SalesFloor.Contains((Vector2Int)cell);

        internal void SetAnnexLayout(bool productionExpanded, bool warehouseExpanded, bool updateGraph)
        {
            RectInt production = FloorArea(ProductionFloor, productionExpanded);
            RectInt warehouse = FloorArea(WarehouseFloor, warehouseExpanded);
            RectInt productionEdge = WithBorder(production);
            RectInt warehouseEdge = WithBorder(warehouse);
            bool IsOuterWall(Vector2Int point) => AnnexCells.Contains(point) &&
                !production.Contains(point) && !warehouse.Contains(point) &&
                (productionEdge.Contains(point) || warehouseEdge.Contains(point));

            foreach (Vector2Int point in AnnexCells.allPositionsWithin)
            {
                var cell = new Vector3Int(point.x, point.y, 0);
                TileBase floor = production.Contains(point) ? productionTile : warehouse.Contains(point) ? warehouseTile : null;
                ground.SetTile(cell, floor);
                if (!IsOuterWall(point))
                {
                    walls.SetTile(cell, null);
                    continue;
                }

                // Match the wall tiles' north, east, south and west connection masks.
                int mask = IsOuterWall(point + Vector2Int.up) ? 1 : 0;
                mask |= IsOuterWall(point + Vector2Int.right) ? 2 : 0;
                mask |= point.y == AnnexCells.yMin || IsOuterWall(point + Vector2Int.down) ? 4 : 0;
                mask |= IsOuterWall(point + Vector2Int.left) ? 8 : 0;
                walls.SetTile(cell, annexWalls[mask]);
                walls.SetTileFlags(cell, TileFlags.None);
                walls.SetColor(cell, Color.white);
            }

            walls.GetComponent<TilemapCollider2D>().ProcessTilemapChanges();
            if (updateGraph)
                UpdateDoor(new Bounds(AnnexCells.center, new Vector3(AnnexCells.width, AnnexCells.height, 1f)));
        }

        private static RectInt FloorArea(RectInt floor, bool expanded)
        {
            if (expanded)
                floor.height += ExpansionDepth;
            return floor;
        }

        private static RectInt WithBorder(RectInt floor) =>
            new(floor.x - 1, floor.y - 1, floor.width + 2, floor.height + 2);

        private void Start()
        {
            var pathfinder = GetComponent<AstarPath>();
            if (pathfinder.graphs == null || pathfinder.graphs.Length == 0)
            {
                pathfinder.ConfigureReferencesInternal();
                pathfinder.data.FindGraphTypes();
                pathfinder.data.DeserializeGraphs();
            }
            Physics2D.SyncTransforms();
            pathfinder.Scan();
        }

        public bool TryGetDestination(Vector2 point, out Vector2 destination)
        {
            Vector3Int cell = WorldToCell(point);
            destination = CellCenter(cell);
            if (!map.Contains((Vector2Int)cell) || !HasClearFloor(destination))
                return false;

            return AstarPath.active.GetNearest(destination, NNConstraint.None).node is { Walkable: true };
        }

        internal bool CanReach(Vector2 from, Vector2 to)
        {
            var graph = AstarPath.active;
            if (!graph || !TryGetDestination(to, out Vector2 destination))
                return false;
            var start = graph.GetNearest(from, NNConstraint.Default).node;
            var end = graph.GetNearest(destination, NNConstraint.None).node;
            return start != null && end != null && PathUtilities.IsPathPossible(start, end);
        }

        internal void SetOverviewGrid(bool visible, Predicate<Vector3Int> canPlace)
        {
            if (visible && !overviewGrid)
                CreateOverviewGrid(canPlace);
            if (overviewGrid && overviewGrid.gameObject.activeSelf != visible)
                overviewGrid.gameObject.SetActive(visible);
        }

        internal void UpdateDoor(Bounds bounds)
        {
            Physics2D.SyncTransforms();
            var pathfinder = GetComponent<AstarPath>();
            pathfinder.UpdateGraphs(bounds);
            pathfinder.FlushGraphUpdates();
        }

        private void CreateOverviewGrid(Predicate<Vector3Int> canPlace)
        {
            var overlay = new GameObject("上帝模式格线", typeof(Tilemap), typeof(TilemapRenderer));
            overlay.transform.SetParent(ground.transform.parent, false);
            overviewGrid = overlay.GetComponent<Tilemap>();
            var groundRenderer = ground.GetComponent<TilemapRenderer>();
            var gridRenderer = overlay.GetComponent<TilemapRenderer>();
            gridRenderer.sharedMaterial = groundRenderer.sharedMaterial;
            gridRenderer.sortingLayerID = groundRenderer.sortingLayerID;
            gridRenderer.sortingOrder = groundRenderer.sortingOrder + 1;

            const int pixelsPerCell = 32;
            gridTexture = new Texture2D(pixelsPerCell * 2, pixelsPerCell, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[pixelsPerCell * pixelsPerCell * 2];
            for (int y = 0; y < pixelsPerCell; y++)
            for (int x = 0; x < pixelsPerCell; x++)
            {
                int index = y * pixelsPerCell * 2 + x;
                bool edge = x < 2 || y < 2;
                pixels[index] = edge ? new Color32(44, 35, 51, 121) : default;
                pixels[index + pixelsPerCell] = edge ? new Color32(35, 113, 63, 220) : new Color32(98, 224, 117, 108);
            }
            gridTexture.SetPixels32(pixels);
            gridTexture.Apply(false, true);
            gridCell = CreateOverlayTile(0, pixelsPerCell);
            productionCell = CreateOverlayTile(pixelsPerCell, pixelsPerCell);
            RefreshOverviewGrid(canPlace);
        }

        internal void RefreshOverviewGrid(Predicate<Vector3Int> canPlace)
        {
            if (!overviewGrid)
                return;
            var tiles = new TileBase[map.width * map.height];
            foreach (Vector2Int point in map.allPositionsWithin)
            {
                var cell = new Vector3Int(point.x, point.y, 0);
                if (ground.HasTile(cell))
                    tiles[(point.y - map.yMin) * map.width + point.x - map.xMin] =
                        canPlace?.Invoke(cell) == true ? productionCell : gridCell;
            }
            overviewGrid.SetTilesBlock(new BoundsInt(map.x, map.y, 0, map.width, map.height, 1), tiles);
        }

        private Tile CreateOverlayTile(int x, int size)
        {
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = Sprite.Create(gridTexture, new Rect(x, 0, size, size), Vector2.one * .5f, size,
                0, SpriteMeshType.FullRect);
            tile.colliderType = Tile.ColliderType.None;
            return tile;
        }

        private void OnDestroy()
        {
            if (!gridTexture)
                return;
            if (overviewGrid)
                Destroy(overviewGrid.gameObject);
            Destroy(gridCell.sprite);
            Destroy(productionCell.sprite);
            Destroy(gridCell);
            Destroy(productionCell);
            Destroy(gridTexture);
        }
    }
}
