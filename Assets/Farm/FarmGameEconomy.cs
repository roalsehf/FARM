using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmGame
    {
        static void SetPlotAvailability(FarmPlot plot, bool available)
        {
            if (plot.lockedMarker != null)
                plot.lockedMarker.SetActive(!available);
            if (plot.cultivatedGround != null)
                plot.cultivatedGround.SetActive(available);
        }

        void BuildCells()
        {
            for (int i = 0; i < plots.Length; i++)
            {
                if (unlocked[i])
                    BuildPlot(i, true);
            }
            foreach (var cell in cells)
            {
                if (restoredPlots.TryGetValue(plots[cell.PlotIndex].id, out var record) &&
                    record.harvested.Contains(cell.Z * plots[cell.PlotIndex].width + cell.X))
                {
                    cell.Ready = false;
                    cell.Visual.SetActive(false);
                }
            }
            restoredPlots.Clear();
            RemainingCells = cells.Count(cell => cell.Ready);
        }

        void BuildPlot(int index, bool usePreview)
        {
            var plot = plots[index];
            var crop = cropById[planted[index]];
            var visuals = plot.initialVisuals;
            bool hasPreview = usePreview && visuals != null && visuals.childCount == plot.width * plot.depth;
            bool useBaked = hasPreview && crop.id == plot.cropId;
            if (visuals != null && !useBaked)
                visuals.gameObject.SetActive(false);

            var parent = useBaked ? visuals : new GameObject("작물 · " + plot.title).transform;
            if (!useBaked)
                parent.SetParent(plot.origin, false);
            float visualScale = 1;
            float visualLift = .065f;
            for (int z = 0; z < plot.depth; z++)
            for (int x = 0; x < plot.width; x++)
            {
                int number = z * plot.width + x;
                var position = plot.origin.TransformPoint(x * plot.cellSize, 0, z * plot.cellSize);
                GameObject visual = useBaked ? visuals.GetChild(number).gameObject :
                    Instantiate(crop.visual, position, plot.origin.rotation, parent);
                if (!useBaked)
                {
                    visual.name = $"{crop.title} [{x + 1}, {z + 1}]";
                    if (number == 0 && visual.TryGetComponent<Renderer>(out var renderer))
                    {
                        var bounds = renderer.bounds;
                        float span = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                        visualScale = crop.visualSpan / Mathf.Max(.01f, span);
                        visualLift += (position.y - bounds.min.y) * visualScale;
                    }
                    visual.transform.localScale *= visualScale;
                    visual.transform.SetPositionAndRotation(position + Vector3.up * visualLift,
                        plot.origin.rotation * Quaternion.Euler(0, (number * 47) % 360, 0));
                    foreach (var collider in visual.GetComponentsInChildren<Collider>())
                        collider.enabled = false;
                }
                visual.SetActive(true);
                cells.Add(new FarmCell
                {
                    PlotIndex = index, X = x, Z = z, Ready = true,
                    Position = position, CropId = crop.id, Visual = visual
                });
            }
        }

        public bool TryHarvest(FarmCell cell, FarmStock stock, int amount)
        {
            if (cell == null || !cell.Ready || stock == null || !stock.TryAdd(cell.CropId, amount))
                return false;
            cell.Ready = false;
            cell.Visual.SetActive(false);
            RemainingCells--;
            MarkDirty();
            return true;
        }

        public bool ResetFarm()
        {
            if (!CanReset)
                return false;
            actors?.ResetTargets();
            CancelSwing();
            for (int i = 0; i < plots.Length; i++)
            {
                if (!unlocked[i] || string.IsNullOrEmpty(pendingCrop[i]))
                    continue;
                string nextCrop = pendingCrop[i];
                pendingCrop[i] = null;
                if (nextCrop == planted[i])
                    continue;
                var first = cells.Find(cell => cell.PlotIndex == i);
                if (first != null)
                {
                    var oldGroup = first.Visual.transform.parent.gameObject;
                    oldGroup.SetActive(false);
                    if (plots[i].initialVisuals == null || oldGroup != plots[i].initialVisuals.gameObject)
                        Destroy(oldGroup);
                }
                int plotIndex = i;
                cells.RemoveAll(cell => cell.PlotIndex == plotIndex);
                planted[i] = nextCrop;
                BuildPlot(i, true);
                if (plots[i].initialVisuals != null && nextCrop == plots[i].cropId)
                    plots[i].initialVisuals.gameObject.SetActive(true);
            }

            foreach (var cell in cells)
            {
                cell.Ready = true;
                cell.Visual.SetActive(true);
            }
            RemainingCells = TotalCells;
            ResetRemaining = Mathf.Max(.1f, resetCooldownSeconds);
            effects.ResetChime();
            MarkDirty();
            Notify($"농지를 재생했습니다. 수확할 작물 {TotalCells}칸");
            return true;
        }

        public bool Spend(int amount)
        {
            if (amount < 0 || Money < amount)
                return false;
            Money -= amount;
            MarkDirty();
            return true;
        }

        public int SellDepots()
        {
            int earned = StockValue(handDepot) + StockValue(vehicleDepot);
            if (earned <= 0)
                return 0;
            handDepot.Clear();
            vehicleDepot.Clear();
            Money += earned;
            effects.Sale();
            MarkDirty();
            return earned;
        }

        int StockValue(FarmStock stock) => stock.Items.Sum(item =>
            cropById.TryGetValue(item.id, out var crop) ? crop.price * item.count : 0);

        public string GetInventorySummary() => bag == null || bag.Count == 0
            ? "수확물 없음"
            : string.Join("  ·  ", bag.Items.Select(item => $"{CropTitle(item.id)} {item.count}"));

        string CropTitle(string id) => id != null && cropById.TryGetValue(id, out var crop) ? crop.title : id;

        public void SetAutoReset(bool enabled)
        {
            if (!AutoResetUnlocked)
                return;
            AutoResetEnabled = enabled;
            MarkDirty();
            Notify(enabled ? "농지 자동 재생을 켰습니다." : "농지 자동 재생을 껐습니다.");
        }

        public IReadOnlyList<FarmOption> GetOptions(FarmStationKind kind)
        {
            var options = new List<FarmOption>();
            switch (kind)
            {
                case FarmStationKind.Reset:
                    string detail = $"남은 작물 {RemainingCells}/{TotalCells}칸";
                    detail += CanReset ? " · 지금 재생 가능" : $" · {Mathf.CeilToInt(ResetRemaining)}초 후 가능";
                    options.Add(Option("농지 재생", detail, "재생", CanReset, () => ResetFarm()));
                    if (AutoResetUnlocked)
                        AddAutoResetOption(options);
                    break;

                case FarmStationKind.Sale:
                    options.Add(Option("수확물 맡기기", $"가방 {BagCount}/{BagCapacity}개 · " +
                        GetInventorySummary(), "전부 적재", BagCount > 0, () =>
                        {
                            int moved = bag.TransferTo(handDepot);
                            if (moved == 0)
                                return;
                            Notify($"직판장에 {moved}개를 맡겼습니다.");
                            MarkDirty();
                        }));
                    foreach (var item in bag.Items)
                    {
                        var id = item.id;
                        options.Add(Option(CropTitle(id), $"{item.count}개 · 개당 {cropById[id].price:N0} G",
                            "10개 적재", true, () => DepositCrop(id)));
                    }
                    int value = StockValue(handDepot) + StockValue(vehicleDepot);
                    options.Insert(0, Option("통합 판매", $"직판장 {HandStock}개 · 차량 하역장 {VehicleStock}개",
                        $"{value:N0} G 받기", value > 0, CompleteSale));
                    break;

                case FarmStationKind.Upgrade:
                    AddUpgradeOption(options);
                    break;

                case FarmStationKind.Craft:
                    AddCraftOptions(options);
                    break;

                case FarmStationKind.Expansion:
                    AddPlotOptions(options);
                    break;

                case FarmStationKind.Workers:
                    if (actors != null)
                        options.AddRange(actors.GetOptions(this, kind));
                    if (AutoResetUnlocked)
                        AddAutoResetOption(options);
                    else
                    {
                        const int autoResetCost = 650;
                        options.Add(Option("자동 재생 장치", "농지 3구역 개방 후 구매할 수 있습니다.", "650 G",
                            OwnedPlots >= 3 && Money >= autoResetCost, () =>
                            {
                                if (OwnedPlots < 3 || !Spend(autoResetCost))
                                    return;
                                AutoResetUnlocked = true;
                                Notify("자동 재생 장치를 설치했습니다.");
                            }));
                    }
                    break;

                case FarmStationKind.Vehicles:
                    if (actors != null)
                        options.AddRange(actors.GetOptions(this, kind));
                    break;

                case FarmStationKind.Unload:
                    options.Add(Option("차량 하역 구역", actors != null && actors.HasHarvestVehicle
                        ? $"차량을 타고 표시 구역에 진입하면 자동 하역합니다. 보관 {VehicleStock}개"
                        : "수확 차량을 구매하면 자동 하역 구역이 열립니다.",
                        "자동 하역", false, null));
                    int revenue = StockValue(handDepot) + StockValue(vehicleDepot);
                    options.Add(Option("통합 판매", $"직판장 {HandStock}개 · 차량 하역장 {VehicleStock}개",
                        $"{revenue:N0} G 받기", revenue > 0, CompleteSale));
                    break;
            }
            return options;
        }

        void DepositCrop(string id)
        {
            int amount = Mathf.Min(10, bag.Quantity(id));
            if (!handDepot.TryAdd(id, amount))
                return;
            bag.TryTake(id, amount);
            MarkDirty();
            Notify($"{CropTitle(id)} {amount}개를 맡겼습니다.");
        }

        void CompleteSale()
        {
            int earned = SellDepots();
            if (earned > 0)
                Notify($"수확물을 판매했습니다. +{earned:N0} G");
        }

        void AddAutoResetOption(List<FarmOption> options)
        {
            options.Add(Option("자동 재생", "대기 시간 종료 또는 전체 수확 시 농지를 다시 채웁니다.",
                AutoResetEnabled ? "끄기" : "켜기", true, () => SetAutoReset(!AutoResetEnabled)));
        }

        void AddUpgradeOption(List<FarmOption> options)
        {
            int index = equippedTool;
            var config = equipment[index];
            int level = levels[index];
            var current = config.GetStats(level);
            int maxLevel = config.upgradeLevels.Length - 1;
            if (level == maxLevel)
            {
                options.Add(Option($"{config.displayName} +{level}", StatsSummary(current), "최고 단계", false, null));
                return;
            }
            int cost = (level + 1) * (50 + index * 24);
            var next = config.GetStats(level + 1);
            options.Add(Option($"{config.displayName} +{level} → +{level + 1}", StatsSummary(next), $"{cost:N0} G",
                Money >= cost, () =>
                {
                    if (levels[index] != level || !Spend(cost))
                        return;
                    levels[index]++;
                    CancelSwing();
                    effects.ResetChime();
                    Notify($"{config.displayName} +{levels[index]} 강화 완료");
                }));
        }

        void AddCraftOptions(List<FarmOption> options)
        {
            for (int i = 0; i < equipment.Length; i++)
            {
                int index = i;
                var config = equipment[index];
                int level = levels[index];
                if (level >= 0)
                {
                    options.Add(Option($"{config.displayName} +{level}", StatsSummary(config.GetStats(level)),
                        equippedTool == index ? "사용 중" : "장착", equippedTool != index, () =>
                        {
                            equippedTool = index;
                            CancelSwing();
                            attackTimer = 0;
                            Notify($"{config.displayName} 장착");
                            MarkDirty();
                        }));
                    continue;
                }
                var previous = equipment[index - 1];
                int requiredLevel = previous.upgradeLevels.Length - 1;
                string detail = $"{previous.displayName} +{requiredLevel} · {CropTitle(config.materialId)} {config.materialCount}개";
                bool canCraft = levels[index - 1] >= requiredLevel && Money >= config.craftCost &&
                    bag.Quantity(config.materialId) >= config.materialCount;
                options.Add(Option(config.displayName, detail, $"{config.craftCost:N0} G", canCraft, () =>
                {
                    if (levels[index] >= 0 || levels[index - 1] < requiredLevel || Money < config.craftCost ||
                        !bag.TryTake(config.materialId, config.materialCount))
                        return;
                    Spend(config.craftCost);
                    levels[index] = 0;
                    equippedTool = index;
                    CancelSwing();
                    attackTimer = 0;
                    effects.ResetChime();
                    Notify($"{config.displayName} 제작 및 장착 완료");
                }));
            }
        }

        void AddPlotOptions(List<FarmOption> options)
        {
            for (int i = 0; i < plots.Length; i++)
            {
                int index = i;
                var plot = plots[index];
                if (!unlocked[index])
                {
                    bool canBuy = index == 0 || unlocked[index - 1];
                    options.Add(Option(plot.title, $"{plot.width} × {plot.depth}칸 · {CropTitle(plot.cropId)}",
                        $"{plot.cost:N0} G", canBuy && Money >= plot.cost, () =>
                        {
                            if (unlocked[index] || (index > 0 && !unlocked[index - 1]) || !Spend(plot.cost))
                                return;
                            unlocked[index] = true;
                            OwnedPlots++;
                            SetPlotAvailability(plot, true);
                            BuildPlot(index, true);
                            RemainingCells += plot.width * plot.depth;
                            effects.ResetChime();
                            Notify($"{plot.title} 개방 완료");
                        }));
                    continue;
                }

                string current = pendingCrop[index] ?? planted[index];
                var available = crops.Where(crop => crop.unlockPlots <= OwnedPlots).ToArray();
                if (available.Length < 2)
                {
                    options.Add(Option(plot.title, $"{CropTitle(current)} 재배 중 · 농지를 확장하면 작물이 추가됩니다.",
                        "재배 중", false, null));
                    continue;
                }
                int cropIndex = Array.FindIndex(available, crop => crop.id == current);
                var next = available[(cropIndex + 1) % available.Length];
                string detail = $"{CropTitle(planted[index])} 재배 중";
                if (pendingCrop[index] != null)
                    detail += $" · 다음 재생: {CropTitle(pendingCrop[index])}";
                options.Add(Option(plot.title, detail, $"{next.title} 예약", true, () =>
                {
                    pendingCrop[index] = next.id == planted[index] ? null : next.id;
                    MarkDirty();
                    Notify(pendingCrop[index] == null ? "작물 변경 예약을 해제했습니다." :
                        $"다음 재생부터 {plot.title}에 {next.title}을 재배합니다.");
                }));
            }
        }

        static string StatsSummary(HarvestLevelStats stats) =>
            $"{stats.widthCells}×{stats.depthCells} 범위 · 최대 {stats.maxHarvestCells}칸 · 칸당 {stats.itemsPerCell}개 · {stats.attackCooldown:0.##}초";

        static FarmOption Option(string title, string detail, string button, bool enabled, Action action) => new()
        {
            Title = title, Detail = detail, ActionLabel = button, Enabled = enabled, Execute = action
        };
    }
}
