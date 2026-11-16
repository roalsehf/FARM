using System;
using System.Collections.Generic;
using UnityEngine;

namespace GridFarm
{
    [Serializable]
    public sealed class FarmPlot
    {
        public string id, title, cropId;
        public Transform origin, initialVisuals;
        [InspectorName("시작 가로 칸 수"), Min(1)] public int width = 6;
        [InspectorName("시작 세로 칸 수"), Min(1)] public int depth = 6;
        [InspectorName("한 칸의 크기 (m)"), Min(.25f)] public float cellSize = 1;
        public GameObject cultivatedGround;
        public FarmPlotExpansion[] expansions = Array.Empty<FarmPlotExpansion>();
    }

    [Serializable]
    public sealed class FarmPlotExpansion
    {
        [InspectorName("가로 칸 수"), Min(1)] public int width;
        [InspectorName("세로 칸 수"), Min(1)] public int depth;
        [InspectorName("시작 가로 칸 좌표")] public int firstColumn;
        [InspectorName("확장 비용"), Min(0)] public int cost;
        public GameObject ground;
    }

    [Serializable]
    public sealed class FarmCrop
    {
        public string id, title;
        [InspectorName("개당 판매가"), Min(1)] public int price = 1;
        [InspectorName("작물 변경 비용"), Min(1)] public int changeCost = 75;
        [InspectorName("필요 농지 확장 단계"), Min(0)] public int unlockFieldLevel;
        [Min(.1f)] public float visualSpan = .9f;
        public GameObject visual;
    }

    [Serializable]
    public struct HarvestLevelStats
    {
        [InspectorName("수확 가로 칸 수"), Min(1)] public int widthCells;
        [InspectorName("수확 전방 칸 수"), Min(1)] public int depthCells;
        [InspectorName("타격당 최대 수확 칸"), Min(1)] public int maxHarvestCells;
        [InspectorName("칸당 획득량"), Min(1)] public int itemsPerCell;
        [InspectorName("타격 간격 (초)"), Min(.08f)] public float attackCooldown;
        [InspectorName("수확 도달 거리 (m)"), Min(.25f)] public float reachMeters;

        public HarvestLevelStats(int width, int depth, int maxCells, int items, float cooldown, float reach)
        {
            widthCells = width;
            depthCells = depth;
            maxHarvestCells = maxCells;
            itemsPerCell = items;
            attackCooldown = cooldown;
            reachMeters = reach;
        }
    }

    [Serializable]
    public sealed class EquipmentConfig
    {
        public string equipmentId, displayName;
        [InspectorName("제작 비용"), Min(0)] public int craftCost;
        [InspectorName("필요 작물 ID")] public string materialId;
        [InspectorName("필요 작물 수량"), Min(0)] public int materialCount;
        [InspectorName("수확 성능")] public HarvestLevelStats stats;
        [SerializeField, HideInInspector] private HarvestLevelStats[] upgradeLevels;

        public void MigrateLegacyStats()
        {
            if (stats.widthCells <= 0)
                stats = upgradeLevels != null && upgradeLevels.Length > 0
                    ? upgradeLevels[0] : new HarvestLevelStats(1, 1, 1, 1, .8f, 1.6f);
            upgradeLevels = null;
            if (equipmentId == "sickle_02" && displayName == "강화 낫")
                displayName = "개량 낫";
        }

        public static EquipmentConfig[] Defaults() => new[]
        {
            Make("sickle_01", "낡은 낫", 0, "wheat", 0, new(1, 1, 1, 1, .80f, 1.6f)),
            Make("sickle_02", "개량 낫", 150, "wheat", 12, new(2, 2, 4, 1, .65f, 2.9f)),
            Make("sickle_03", "대형 낫", 450, "carrot", 15, new(3, 3, 9, 2, .80f, 3f)),
            Make("mower_01", "예초기", 950, "cabbage", 20, new(4, 4, 16, 2, .35f, 4f)),
            Make("harvester_01", "수확 기계", 2100, "corn", 30, new(5, 5, 25, 3, .25f, 5f))
        };

        static EquipmentConfig Make(string id, string title, int cost, string crop, int count,
            HarvestLevelStats stats) => new()
        {
            equipmentId = id, displayName = title, craftCost = cost, materialId = crop,
            materialCount = count, stats = stats
        };
    }

    public sealed class FarmCell
    {
        public int PlotIndex, X, Z;
        public bool Ready;
        public Vector3 Position;
        public string CropId;
        internal GameObject Visual;
        internal Matrix4x4 Transform;
    }

    public sealed class FarmOption
    {
        public string Title, Detail, ActionLabel;
        public bool Enabled;
        public Action Execute;
        public string EditableName;
        public Func<string, bool> Rename;
    }

    [Serializable]
    public sealed class FarmItem
    {
        public string id;
        public int count;
    }

    [Serializable]
    public sealed class FarmStock
    {
        [SerializeField] public int capacity;
        [SerializeField] List<FarmItem> items = new();
        public FarmStock(int capacity = 0) => this.capacity = capacity;
        public int Capacity => capacity > 0 ? capacity : int.MaxValue;
        public int Count
        {
            get
            {
                int count = 0;
                foreach (var item in items)
                    count += item.count;
                return count;
            }
        }

        public IReadOnlyList<FarmItem> Items => items;

        public int Quantity(string id) => items.Find(item => item.id == id)?.count ?? 0;

        public bool TryAdd(string id, int amount)
        {
            if (amount <= 0 || string.IsNullOrWhiteSpace(id) || amount > Capacity - Count)
                return false;
            var item = items.Find(entry => entry.id == id);
            if (item != null)
                item.count += amount;
            else
                items.Add(new FarmItem { id = id, count = amount });
            return true;
        }

        public bool TryTake(string id, int amount)
        {
            if (amount < 0)
                return false;
            if (amount == 0)
                return true;
            var item = items.Find(entry => entry.id == id);
            if (item == null || item.count < amount)
                return false;
            item.count -= amount;
            if (item.count == 0)
                items.Remove(item);
            return true;
        }

        public int TransferTo(FarmStock target, int max = int.MaxValue)
        {
            if (target == null || target == this)
                return 0;
            int moved = 0;
            for (int i = 0; i < items.Count && moved < max;)
            {
                var item = items[i];
                int amount = Mathf.Min(item.count, max - moved, target.Capacity - target.Count);
                if (!target.TryAdd(item.id, amount))
                    break;
                item.count -= amount;
                moved += amount;
                if (item.count == 0)
                    items.RemoveAt(i);
                else
                    i++;
            }
            return moved;
        }

        public void Clear() => items.Clear();

        internal void SetCapacity(int newCapacity)
        {
            capacity = newCapacity;
            items ??= new List<FarmItem>();
        }

        internal void Restore(FarmStock source, Predicate<string> knownCrop)
        {
            Clear();
            if (source?.items == null)
                return;

            int configuredCapacity = capacity;
            capacity = 0;
            try
            {
                foreach (var item in source.items)
                {
                    if (item != null && knownCrop(item.id))
                        TryAdd(item.id, Mathf.Min(item.count, Capacity - Count));
                }
            }
            finally
            {
                capacity = configuredCapacity;
            }
        }
    }
}
