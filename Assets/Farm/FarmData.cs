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
        [Min(1)] public int width = 10, depth = 10;
        [Min(0)] public int cost;
        [Min(.25f)] public float cellSize = 1;
        public GameObject lockedMarker;
        public GameObject cultivatedGround;
    }

    [Serializable]
    public sealed class FarmCrop
    {
        public string id, title;
        [Min(1)] public int price = 1;
        [Min(1)] public int unlockPlots = 1;
        [Min(.1f)] public float visualSpan = .9f;
        public GameObject visual;
    }

    [Serializable]
    public struct HarvestLevelStats
    {
        [Min(1)] public int widthCells, depthCells, maxHarvestCells, itemsPerCell;
        [Min(.08f)] public float attackCooldown;
        [Min(.25f)] public float reachMeters;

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
        [Min(0)] public int craftCost, materialCount;
        public string materialId;
        public HarvestLevelStats[] upgradeLevels = new HarvestLevelStats[6];

        public HarvestLevelStats GetStats(int level) =>
            upgradeLevels[Mathf.Clamp(level, 0, upgradeLevels.Length - 1)];

        public static EquipmentConfig[] Defaults() => new[]
        {
            Make("sickle_01", "낡은 낫", 0, "wheat", 0,
                new(1,1,1,1,.80f,1.6f), new(1,1,1,2,.73f,1.7f), new(1,2,2,2,.68f,2),
                new(1,2,2,2,.61f,2.1f), new(2,2,3,2,.55f,2.2f), new(2,2,4,2,.49f,2.3f)),
            Make("sickle_02", "강화 낫", 135, "wheat", 12,
                new(1,3,3,1,.65f,2.9f), new(2,3,4,1,.61f,3), new(2,3,5,2,.56f,3.1f),
                new(2,3,6,2,.52f,3.2f), new(3,3,7,2,.49f,3.3f), new(3,3,8,2,.45f,3.4f)),
            Make("sickle_03", "대형 낫", 310, "carrot", 15,
                new(3,3,5,2,.80f,3), new(3,3,6,2,.72f,3.1f), new(3,4,8,2,.65f,3.6f),
                new(4,4,10,2,.58f,3.7f), new(4,4,12,3,.51f,3.9f), new(4,4,14,3,.46f,4)),
            Make("mower_01", "예초기", 540, "cabbage", 20,
                new(5,3,10,2,.35f,3.2f), new(5,3,11,2,.34f,3.3f), new(5,4,13,2,.33f,3.8f),
                new(5,4,15,3,.32f,4), new(5,4,17,3,.31f,4.1f), new(5,5,19,3,.30f,4.6f)),
            Make("harvester_01", "수확 기계", 900, "corn", 30,
                new(5,5,20,3,.25f,4.7f), new(5,5,21,3,.24f,4.8f), new(6,5,24,3,.23f,4.9f),
                new(6,5,27,4,.22f,5), new(6,6,30,4,.21f,5.6f), new(7,6,34,4,.20f,5.8f))
        };

        static EquipmentConfig Make(string id, string title, int cost, string crop, int count,
            params HarvestLevelStats[] levels) => new()
        {
            equipmentId = id, displayName = title, craftCost = cost, materialId = crop,
            materialCount = count, upgradeLevels = levels
        };
    }

    public sealed class FarmCell
    {
        public int PlotIndex, X, Z;
        public bool Ready;
        public Vector3 Position;
        public string CropId;
        internal GameObject Visual;
    }

    public sealed class FarmOption
    {
        public string Title, Detail, ActionLabel;
        public bool Enabled;
        public Action Execute;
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

        internal void Restore(FarmStock source, Predicate<string> knownCrop)
        {
            Clear();
            if (source?.items == null)
                return;
            foreach (var item in source.items)
            {
                if (item != null && knownCrop(item.id))
                    TryAdd(item.id, Mathf.Min(item.count, Capacity - Count));
            }
        }
    }
}
