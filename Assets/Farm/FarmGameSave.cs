using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmGame
    {
        [Serializable]
        sealed class SaveData
        {
            public int version = 1, money;
            public float resetRemaining;
            public bool autoResetUnlocked, autoResetEnabled;
            public string equipped, actors;
            public FarmStock bag, handDepot, vehicleDepot;
            public List<PlotRecord> plots = new();
            public List<ToolRecord> tools = new();
        }

        [Serializable]
        sealed class PlotRecord
        {
            public string id, planted, nextCrop;
            public bool unlocked;
            public List<int> harvested = new();
        }

        [Serializable]
        sealed class ToolRecord
        {
            public string id;
            public int level;
        }

        readonly Dictionary<string, PlotRecord> restoredPlots = new(StringComparer.Ordinal);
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
                if (data != null && data.version == 1)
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

        void ApplySave(SaveData save)
        {
            if (save == null)
                return;
            Money = Mathf.Max(0, save.money);
            ResetRemaining = Mathf.Clamp(save.resetRemaining, 0, resetCooldownSeconds);
            AutoResetUnlocked = save.autoResetUnlocked;
            AutoResetEnabled = save.autoResetEnabled && AutoResetUnlocked;
            bag.Restore(save.bag, IsKnownCrop);
            handDepot.Restore(save.handDepot, IsKnownCrop);
            vehicleDepot.Restore(save.vehicleDepot, IsKnownCrop);
            foreach (var record in save.plots ?? new List<PlotRecord>())
            {
                if (record?.id == null || record.harvested == null)
                    continue;
                restoredPlots[record.id] = record;
            }
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                if (!restoredPlots.TryGetValue(plot.id, out var record))
                    continue;
                unlocked[i] = unlocked[i] || record.unlocked;
                if (IsKnownCrop(record.planted))
                    planted[i] = record.planted;
                if (IsKnownCrop(record.nextCrop))
                    pendingCrop[i] = record.nextCrop;
            }
            foreach (var record in save.tools ?? new List<ToolRecord>())
            {
                if (record?.id == null)
                    continue;
                int index = Array.FindIndex(equipment, config => config.equipmentId == record.id);
                if (index >= 0)
                    levels[index] = Mathf.Clamp(record.level, 0, equipment[index].upgradeLevels.Length - 1);
            }
            int equipped = Array.FindIndex(equipment, config => config.equipmentId == save.equipped);
            if (equipped >= 0 && levels[equipped] >= 0)
                equippedTool = equipped;
        }

        bool IsKnownCrop(string id) => !string.IsNullOrEmpty(id) && cropById.ContainsKey(id);

        public void Save() => WriteSave(true);

        void WriteSave(bool announce)
        {
            if (!initialized || reloading)
                return;
            var data = new SaveData
            {
                money = Money,
                resetRemaining = ResetRemaining,
                autoResetUnlocked = AutoResetUnlocked,
                autoResetEnabled = AutoResetEnabled,
                equipped = equipment[equippedTool].equipmentId,
                actors = actors?.ExportState(),
                bag = bag,
                handDepot = handDepot,
                vehicleDepot = vehicleDepot
            };
            for (int i = 0; i < plots.Length; i++)
            {
                data.plots.Add(new PlotRecord
                {
                    id = plots[i].id,
                    unlocked = unlocked[i],
                    planted = planted[i],
                    nextCrop = pendingCrop[i]
                });
            }
            foreach (var cell in cells)
            {
                if (!cell.Ready)
                    data.plots[cell.PlotIndex].harvested.Add(cell.Z * plots[cell.PlotIndex].width + cell.X);
            }
            for (int i = 0; i < equipment.Length; i++)
            {
                if (levels[i] >= 0)
                    data.tools.Add(new ToolRecord { id = equipment[i].equipmentId, level = levels[i] });
            }

            nextAutoSave = Time.unscaledTime + 8f;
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
