using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmGame
    {
        void SetFieldGround()
        {
            var field = Field;
            if (field.cultivatedGround != null)
                field.cultivatedGround.SetActive(FieldLevel == 0);
            for (int i = 0; i < MaxFieldLevel; i++)
            {
                var ground = field.expansions[i].ground;
                if (ground != null)
                    ground.SetActive(FieldLevel == i + 1);
            }
            var current = FieldLevel == 0 ? field.cultivatedGround : field.expansions[FieldLevel - 1].ground;
            if (current != null)
                ResizeFieldGround(current.transform, field, FieldWidth, FieldDepth);
        }

        static void ResizeFieldGround(Transform ground, FarmPlot field, int width, int depth)
        {
            var bed = ground.Find("경작지 테두리");
            if (bed == null)
                return;

            const float border = .17f;
            ground.rotation = field.origin.rotation * Quaternion.Inverse(bed.localRotation);
            float currentWidth = bed.TransformVector(Vector3.right).magnitude;
            float currentDepth = bed.TransformVector(Vector3.forward).magnitude;
            if (currentWidth <= .001f || currentDepth <= .001f)
                return;

            Vector3 scale = ground.localScale;
            scale.x *= (width * field.cellSize + border) / currentWidth;
            scale.z *= (depth * field.cellSize + border) / currentDepth;
            ground.localScale = scale;

            var center = field.origin.TransformPoint(new Vector3((width - 1) * field.cellSize * .5f,
                0, (depth - 1) * field.cellSize * .5f));
            ground.position += Vector3.ProjectOnPlane(center - bed.position, field.origin.up);
        }

        static bool PreviewMatchesCell(FarmPlot field, Transform crop, int x, int z)
        {
            Vector3 local = field.origin.InverseTransformPoint(crop.position);
            return Mathf.Abs(local.x - x * field.cellSize) < .005f &&
                Mathf.Abs(local.z - z * field.cellSize) < .005f;
        }

        void AddFieldCells(int previousWidth, int previousDepth)
        {
            var crop = cropById[planted];
            var field = Field;
            var preview = field.initialVisuals;
            bool usePreview = preview != null && crop.id == field.cropId &&
                preview.childCount > 0 && preview.childCount == field.width * field.depth &&
                PreviewMatchesCell(field, preview.GetChild(0), 0, 0) &&
                PreviewMatchesCell(field, preview.GetChild(preview.childCount - 1), field.width - 1, field.depth - 1);
            if (preview != null)
                preview.gameObject.SetActive(usePreview);

            float scale = 1;
            float lift = .065f;
            bool measured = false;
            for (int z = 0; z < FieldDepth; z++)
            for (int x = 0; x < FieldWidth; x++)
            {
                if (x < previousWidth && z < previousDepth)
                    continue;

                Vector3 position = field.origin.TransformPoint(x * field.cellSize, 0, z * field.cellSize);
                GameObject visual;
                if (usePreview && x < field.width && z < field.depth)
                {
                    visual = preview.GetChild(z * field.width + x).gameObject;
                }
                else
                {
                    if (generatedCrops == null)
                    {
                        generatedCrops = new GameObject("작물 · " + field.title).transform;
                        generatedCrops.SetParent(field.origin, false);
                    }
                    visual = Instantiate(crop.visual, position, field.origin.rotation, generatedCrops);
                    visual.name = $"{crop.title} [{x + 1}, {z + 1}]";
                    if (!measured)
                    {
                        measured = true;
                        if (visual.TryGetComponent<Renderer>(out var renderer))
                        {
                            var bounds = renderer.bounds;
                            float span = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                            scale = crop.visualSpan / Mathf.Max(.01f, span);
                            lift += (position.y - bounds.min.y) * scale;
                        }
                    }
                    visual.transform.localScale *= scale;
                    visual.transform.SetPositionAndRotation(position + Vector3.up * lift,
                        field.origin.rotation * Quaternion.Euler(0, (x * 73 + z * 47) % 360, 0));
                    foreach (var collider in visual.GetComponentsInChildren<Collider>())
                        collider.enabled = false;
                }
                visual.SetActive(true);
                cells.Add(new FarmCell { X = x, Z = z, Ready = true, Position = position, CropId = crop.id, Visual = visual });
                RemainingCells++;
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
                RemainingCells = 0;
                planted = pendingCrop;
                AddFieldCells(0, 0);
            }
            pendingCrop = null;

            foreach (var cell in cells)
            {
                cell.Ready = true;
                cell.Visual.SetActive(true);
            }
            RemainingCells = TotalCells;
            autoResetWait = 0;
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
                    detail += CanReset ? " · 지금 재생 가능" : $" · {Mathf.CeilToInt(ResetRemaining)}초 후 가능";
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
            int oldWidth = FieldWidth;
            int oldDepth = FieldDepth;
            if (expansion.width < oldWidth || expansion.depth < oldDepth ||
                expansion.width * expansion.depth <= oldWidth * oldDepth || !Spend(expansion.cost))
                return;

            FieldLevel++;
            SetFieldGround();
            AddFieldCells(oldWidth, oldDepth);
            effects.ResetChime();
            Notify($"농지 확장 완료 · {FieldWidth}×{FieldDepth}");
        }

        static string StatsSummary(HarvestLevelStats stats) =>
            $"{stats.widthCells}×{stats.depthCells} 범위 · 최대 {stats.maxHarvestCells}칸 · 칸당 {stats.itemsPerCell}개 · {stats.attackCooldown:0.##}초";

        static FarmOption Option(string title, string detail, string button, bool enabled, Action action) => new()
        {
            Title = title, Detail = detail, ActionLabel = button, Enabled = enabled, Execute = action
        };
    }
}
