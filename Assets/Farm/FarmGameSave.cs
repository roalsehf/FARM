using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmGame
    {
        const int SaveVersion = 3;

        [Serializable]
        sealed class SaveData
        {
            public int version = SaveVersion, money, fieldLevel, bagLevel, shoeLevel;
            public float resetRemaining;
            public bool autoResetUnlocked, autoResetEnabled, expansionResetPending;
            public string equipped, actors;
            public FarmStock bag, handDepot, vehicleDepot;
            public PlotRecord field;
            public List<PlotRecord> plots;
            public List<ToolRecord> tools = new();
        }

        [Serializable]
        sealed class PlotRecord
        {
            public string id, planted, nextCrop;
            public bool unlocked;
            public int width, depth, firstColumn;
            public List<int> harvested = new();
        }

        [Serializable]
        sealed class ToolRecord
        {
            public string id;
        }

        static string SavePath => Path.Combine(Application.persistentDataPath, "farm-save-v1.json");

        SaveData ReadSave()
        {
            var path = SavePath;
            return TryRead(path) ?? TryRead(path + ".bak");
        }

        SaveData TryRead(string path)
        {
            if (!File.Exists(path))
                return null;
            try
            {
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (data != null && data.version >= 1 && data.version <= SaveVersion)
                    return data;
                Debug.LogWarning("Unknown farm save version: " + path);
            }
            catch (Exception exception) when (exception is IOException || exception is ArgumentException ||
                exception is UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not read farm save: " + exception.Message);
            }
            return null;
        }

        PlotRecord ApplySave(SaveData save)
        {
            if (save == null)
                return null;
            Money = Mathf.Max(0, save.money);
            AutoResetUnlocked = save.autoResetUnlocked;
            AutoResetEnabled = save.autoResetEnabled && AutoResetUnlocked;
            bagLevel = Mathf.Clamp(save.bagLevel, 0, BagUpgradeCount);
            shoeLevel = Mathf.Clamp(save.shoeLevel, 0, ShoeUpgradeCount);
            bag.capacity = CapacityAtLevel(bagLevel);
            bag.Restore(save.bag, IsKnownCrop);
            handDepot.Restore(save.handDepot, IsKnownCrop);
            vehicleDepot.Restore(save.vehicleDepot, IsKnownCrop);
            FieldLevel = Mathf.Clamp(save.fieldLevel, 0, MaxFieldLevel);
            var savedField = save.version == 1 ? MigrateLegacyField(save.plots) : save.field;
            ExpansionResetPending = save.expansionResetPending && FieldLevel > 0;
            // Version 2 stored the shortened recurring cooldown for expanded fields.
            if (save.version == 2 && FieldLevel > 0 && save.resetRemaining > 0 && save.resetRemaining <= ExpansionResetDelay)
                ResetRemaining = FieldResetCooldown;
            else
                ResetRemaining = Mathf.Clamp(save.resetRemaining, 0, ExpansionResetPending ? ExpansionResetDelay : FieldResetCooldown);
            if (savedField?.id == Field.id)
            {
                if (IsKnownCrop(savedField.planted))
                    planted = savedField.planted;
                if (IsKnownCrop(savedField.nextCrop))
                    pendingCrop = savedField.nextCrop;
            }
            foreach (var record in save.tools ?? new List<ToolRecord>())
            {
                if (record?.id == null)
                    continue;
                int index = Array.FindIndex(equipment, config => config.equipmentId == record.id);
                if (index >= 0)
                    ownedTools[index] = true;
            }
            int equipped = Array.FindIndex(equipment, config => config.equipmentId == save.equipped);
            if (equipped >= 0 && ownedTools[equipped])
                equippedTool = equipped;
            return savedField?.id == Field.id ? savedField : null;
        }

        PlotRecord MigrateLegacyField(List<PlotRecord> oldPlots)
        {
            const int oldStarterSize = 10;
            var savedField = oldPlots?.Find(plot => plot?.id == Field.id);
            if (savedField == null)
                return null;

            // Keep the former starter grid and convert purchased parcels into expansion steps.
            while (FieldLevel < MaxFieldLevel && (FieldWidth < oldStarterSize || FieldDepth < oldStarterSize))
                FieldLevel++;
            var purchased = new HashSet<string>(StringComparer.Ordinal);
            foreach (var plot in oldPlots)
            {
                if (plot != null && plot.unlocked && !string.IsNullOrEmpty(plot.id) && plot.id != Field.id)
                    purchased.Add(plot.id);
            }
            FieldLevel = Mathf.Min(MaxFieldLevel, FieldLevel + purchased.Count);
            savedField.width = oldStarterSize;
            savedField.depth = oldStarterSize;
            return savedField;
        }

        void RestoreHarvestedCells(PlotRecord record)
        {
            if (record?.harvested == null || record.width <= 0 || record.depth <= 0)
                return;
            var harvested = new HashSet<int>(record.harvested);
            foreach (var cell in cells)
            {
                int column = cell.X - record.firstColumn;
                if (column < 0 || column >= record.width || cell.Z >= record.depth ||
                    !harvested.Contains(cell.Z * record.width + column))
                    continue;
                cell.Ready = false;
                SetCropVisible(cell, false);
                RemainingCells--;
            }
        }

        bool IsKnownCrop(string id) => !string.IsNullOrEmpty(id) && cropById.ContainsKey(id);

        public void Save() => WriteSave(true);

        public void ResetGameProgress()
        {
            if (!AtMainMenu || reloading)
                return;
            string path = SavePath;
            try
            {
                File.Delete(path + ".tmp");
                File.Delete(path + ".bak");
                File.Delete(path);
            }
            catch (DirectoryNotFoundException)
            {
                // A farm that has never been saved has no directory to clear.
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not reset the farm: " + exception.Message);
                Notify("농장 초기화에 실패했습니다.");
                return;
            }
            ReloadFarm(false);
        }

        void WriteSave(bool announce)
        {
            if (!initialized || reloading || !startedGameplay)
                return;
            var data = new SaveData
            {
                money = Money,
                bagLevel = bagLevel,
                shoeLevel = shoeLevel,
                fieldLevel = FieldLevel,
                resetRemaining = ResetRemaining,
                expansionResetPending = ExpansionResetPending,
                autoResetUnlocked = AutoResetUnlocked,
                autoResetEnabled = AutoResetEnabled,
                equipped = equipment[equippedTool].equipmentId,
                actors = actors?.ExportState(),
                bag = bag,
                handDepot = handDepot,
                vehicleDepot = vehicleDepot,
                field = new PlotRecord
                {
                    id = Field.id, planted = planted, nextCrop = pendingCrop,
                    unlocked = true, width = FieldWidth, depth = FieldDepth, firstColumn = FirstFieldColumn
                }
            };
            foreach (var cell in cells)
            {
                if (!cell.Ready)
                    data.field.harvested.Add(cell.Z * FieldWidth + cell.X - FirstFieldColumn);
            }
            for (int i = 0; i < equipment.Length; i++)
            {
                if (ownedTools[i])
                    data.tools.Add(new ToolRecord { id = equipment[i].equipmentId });
            }

            nextAutoSave = Time.unscaledTime + Mathf.Max(1f, autosaveInterval);
            try
            {
                string path = SavePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(data, true));
                if (File.Exists(path))
                    File.Replace(temporary, path, path + ".bak");
                else
                    File.Move(temporary, path);
                dirty = false;
                HasSavedFarm = true;
                if (announce)
                    Notify("농장 진행 상황을 저장했습니다.");
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not save the farm: " + exception.Message);
                if (announce)
                    Notify("농장 저장에 실패했습니다.");
            }
        }

        void OnApplicationQuit() => WriteSave(false);
    }
}
