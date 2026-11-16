using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmGame
    {
        public bool TryHarvest(FarmCell cell, FarmStock stock, int amount)
        {
            if (cell == null || !cell.Ready || stock == null || !stock.TryAdd(cell.CropId, amount))
                return false;
            cell.Ready = false;
            SetCropVisible(cell, false);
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
            if (!string.IsNullOrEmpty(pendingCrop) && pendingCrop != planted)
            {
                if (generatedCrops != null)
                {
                    generatedCrops.gameObject.SetActive(false);
                    Destroy(generatedCrops.gameObject);
                    generatedCrops = null;
                }
                foreach (var cell in cells)
                    cell.Ready = false;
                cells.Clear();
                fieldGrid.Clear();
                cropChunks.Clear();
                RemainingCells = 0;
                planted = pendingCrop;
                AddFieldCells();
            }
            pendingCrop = null;

            foreach (var cell in cells)
            {
                cell.Ready = true;
                SetCropVisible(cell, true);
            }
            RemainingCells = TotalCells;
            autoResetWait = 0;
            ResetRemaining = FieldResetCooldown;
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
            autoResetWait = 0;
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
                    detail += ExpansionResetPending ? $" · 확장 재생까지 {Mathf.CeilToInt(ResetRemaining)}초"
                        : CanReset ? " · 지금 재생 가능" : $" · {Mathf.CeilToInt(ResetRemaining)}초 후 가능";
                    options.Add(Option("농지 재생", detail, "재생", CanReset, () => ResetFarm()));
                    if (AutoResetUnlocked)
                        AddAutoResetOption(options);
                    break;

                case FarmStationKind.Sale:
                    int value = StockValue(handDepot) + StockValue(vehicleDepot);
                    options.Add(Option("통합 판매", $"직판장 {HandStock}개 · 차량 하역장 {VehicleStock}개",
                        $"{value:N0} G 받기", value > 0, CompleteSale));
                    break;

                case FarmStationKind.Craft:
                    options.Add(BagUpgradeOption());
                    options.Add(ShoeUpgradeOption());
                    AddCraftOptions(options);
                    break;

                case FarmStationKind.Expansion:
                    AddFieldOptions(options);
                    break;

                case FarmStationKind.Workers:
                    if (actors != null)
                        options.AddRange(actors.GetOptions(this, kind));
                    if (AutoResetUnlocked)
                        AddAutoResetOption(options);
                    else
                    {
                        options.Add(Option("자동 재생 장치", $"농지 확장 {autoResetFieldLevel}단계에서 해금됩니다.", $"{autoResetCost:N0} G",
                            FieldLevel >= autoResetFieldLevel && Money >= autoResetCost, () =>
                            {
                                if (AutoResetUnlocked || FieldLevel < autoResetFieldLevel || !Spend(autoResetCost))
                                    return;
                                AutoResetUnlocked = true;
                                Notify("자동 재생 장치를 설치했습니다.");
                            }));
                    }
                    break;

                case FarmStationKind.Vehicles:
                case FarmStationKind.TractorDispatch:
                case FarmStationKind.HarvesterDispatch:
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

        public int DepositHandCrops(int max, out string cropId)
        {
            cropId = null;
            if (max <= 0 || bag == null || bag.Items.Count == 0 || IsDriving)
                return 0;

            var item = bag.Items[0];
            string id = item.id;
            int amount = Mathf.Min(max, item.count, handDepot.Capacity - handDepot.Count);
            if (!handDepot.TryAdd(id, amount))
                return 0;
            bag.TryTake(id, amount);
            cropId = id;
            MarkDirty();
            return amount;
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

        int BagUpgradeCount => Mathf.Min(bagUpgradeCosts?.Length ?? 0, 30);

        int CapacityAtLevel(int level) =>
            (int)Math.Min(int.MaxValue, (long)Mathf.Max(1, bagCapacity) << level);

        public int BagQuantity(string cropId) => bag?.Quantity(cropId) ?? 0;

        FarmOption BagUpgradeOption()
        {
            if (bagLevel >= BagUpgradeCount || BagCapacity == int.MaxValue)
                return Option("가방 업그레이드", $"가방 용량 {BagCapacity:N0}개", "최대 단계", false, null);

            int level = bagLevel;
            int nextCapacity = CapacityAtLevel(level + 1);
            int cost = Mathf.Max(0, bagUpgradeCosts[level]);
            return Option("가방 업그레이드", $"가방 용량 {BagCapacity:N0}개 → {nextCapacity:N0}개",
                $"{cost:N0} G", Money >= cost, () => UpgradeBag(level));
        }

        void UpgradeBag(int expectedLevel)
        {
            if (bagLevel != expectedLevel || bagLevel >= BagUpgradeCount ||
                BagCapacity == int.MaxValue || !Spend(Mathf.Max(0, bagUpgradeCosts[bagLevel])))
                return;

            bagLevel++;
            bag.capacity = CapacityAtLevel(bagLevel);
            Notify($"가방 용량 {BagCapacity:N0}개");
        }

        int ShoeUpgradeCount => shoeUpgradeCosts?.Length ?? 0;

        float ShoeMultiplier(int level) => ShoeUpgradeCount == 0 ? 1f :
            1f + .5f * level / ShoeUpgradeCount;

        FarmOption ShoeUpgradeOption()
        {
            int level = shoeLevel;
            float current = runSpeed * ShoeMultiplier(level);
            if (level >= ShoeUpgradeCount)
                return Option("신발 업그레이드", $"달리기 {current:0.##} m/s", "최대 단계", false, null);

            int cost = Mathf.Max(0, shoeUpgradeCosts[level]);
            float next = runSpeed * ShoeMultiplier(level + 1);
            return Option("신발 업그레이드", $"왼쪽 Shift 달리기 {current:0.##} → {next:0.##} m/s",
                $"{cost:N0} G", Money >= cost, () => UpgradeShoes(level));
        }

        void UpgradeShoes(int expectedLevel)
        {
            if (shoeLevel != expectedLevel || shoeLevel >= ShoeUpgradeCount ||
                !Spend(Mathf.Max(0, shoeUpgradeCosts[shoeLevel])))
                return;
            shoeLevel++;
            Notify($"신발 {shoeLevel}단계 · 달리기 {runSpeed * ShoeMultiplier(shoeLevel):0.##} m/s");
        }

        void AddCraftOptions(List<FarmOption> options)
        {
            for (int i = 0; i < equipment.Length; i++)
            {
                int index = i;
                var config = equipment[index];
                if (ownedTools[index])
                {
                    options.Add(Option(config.displayName, StatsSummary(config.stats),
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
                string detail = $"{previous.displayName} 보유 · {CropTitle(config.materialId)} {config.materialCount}개";
                bool canCraft = ownedTools[index - 1] && Money >= config.craftCost &&
                    bag.Quantity(config.materialId) >= config.materialCount;
                options.Add(Option(config.displayName, detail, $"{config.craftCost:N0} G", canCraft, () =>
                {
                    if (ownedTools[index] || !ownedTools[index - 1] || Money < config.craftCost ||
                        !bag.TryTake(config.materialId, config.materialCount))
                        return;
                    Spend(config.craftCost);
                    ownedTools[index] = true;
                    equippedTool = index;
                    CancelSwing();
                    attackTimer = 0;
                    effects.ResetChime();
                    Notify($"{config.displayName} 제작 및 장착 완료");
                }));
            }
        }

        void AddFieldOptions(List<FarmOption> options)
        {
            string currentSize = $"{FieldWidth}×{FieldDepth}";
            if (FieldLevel >= MaxFieldLevel)
            {
                options.Add(Option("농지 넓히기", $"{currentSize} · 전체 {TotalCells}칸", "최대 크기", false, null));
            }
            else
            {
                int currentLevel = FieldLevel;
                var expansion = Field.expansions[currentLevel];
                int added = expansion.width * expansion.depth - TotalCells;
                options.Add(Option("농지 넓히기", $"{currentSize} → {expansion.width}×{expansion.depth} · {added}칸 추가",
                    $"{expansion.cost:N0} G", Money >= expansion.cost, () => ExpandField(currentLevel)));
            }

            foreach (var crop in crops)
            {
                bool unlocked = FieldLevel >= crop.unlockFieldLevel;
                bool current = crop.id == planted;
                bool scheduled = crop.id == pendingCrop;
                int cost = Mathf.Max(1, crop.changeCost);
                string detail = unlocked ? $"개당 {crop.price:N0} G · 변경은 다음 재생 때 적용" :
                    $"농지 확장 {crop.unlockFieldLevel}단계 필요";
                string action = scheduled ? "변경 예정" : current ? "재배 중" : $"{cost:N0} G · 변경";
                options.Add(Option(crop.title, detail, action,
                    unlocked && !current && pendingCrop == null && Money >= cost, () => PurchaseCropChange(crop)));
            }
        }

        void PurchaseCropChange(FarmCrop crop)
        {
            if (pendingCrop != null || crop.id == planted || FieldLevel < crop.unlockFieldLevel ||
                !Spend(Mathf.Max(1, crop.changeCost)))
                return;

            pendingCrop = crop.id;
            Notify($"작물 변경 예약 · 다음 재생부터 {crop.title} 재배");
        }

        void ExpandField(int expectedLevel)
        {
            if (FieldLevel != expectedLevel || FieldLevel >= MaxFieldLevel)
                return;
            var expansion = Field.expansions[FieldLevel];
            if (expansion.firstColumn > FirstFieldColumn ||
                expansion.firstColumn + expansion.width < FirstFieldColumn + FieldWidth ||
                expansion.depth < FieldDepth || expansion.width * expansion.depth <= TotalCells || !Spend(expansion.cost))
                return;

            FieldLevel++;
            ExpansionResetPending = true;
            ResetRemaining = ExpansionResetDelay;
            autoResetWait = 0f;
            SetFieldGround();
            AddFieldCells();
            effects.ResetChime();
            Notify($"농지 확장 완료 · {FieldWidth}×{FieldDepth} · 3초 후 재생");
        }

        static string StatsSummary(HarvestLevelStats stats) =>
            $"{stats.widthCells}×{stats.depthCells} 범위 · 최대 {stats.maxHarvestCells}칸 · 칸당 {stats.itemsPerCell}개 · {stats.attackCooldown:0.##}초";

        static FarmOption Option(string title, string detail, string button, bool enabled, Action action) => new()
        {
            Title = title, Detail = detail, ActionLabel = button, Enabled = enabled, Execute = action
        };
    }
}
