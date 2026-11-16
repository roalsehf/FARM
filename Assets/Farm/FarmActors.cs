using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmActors : MonoBehaviour
    {
        private const int CurrentLayoutVersion = 2;

        [Header("주민 배치")]
        public GameObject workerPrefab;
        public GameObject[] workerVariants = Array.Empty<GameObject>();
        public Transform workerSpawn;
        public Transform workerDepot;
        public NavMeshSurface navigation;

        [Header("농기계 출고·하역 위치")]
        public GameObject tractorPrefab;
        public GameObject harvesterPrefab;
        public Transform tractorSpawn;
        public Transform harvesterSpawn;
        public Transform unloadZone;
        [Tooltip("차량 하역 구역의 가로·세로 반경(m)입니다.")]
        public Vector2 unloadHalfSize = new Vector2(3.4f, 3.1f);

        private readonly List<Worker> workers = new List<Worker>();
        private readonly List<Vehicle> vehicles = new List<Vehicle>();
        private Vehicle driven;

        public bool IsDriving => driven != null;
        public bool HasHarvestVehicle => vehicles.Count > 0;
        public string DrivingStatus => driven == null ? string.Empty :
            $"{driven.Settings.label}   {Mathf.Abs(driven.Speed) * 3.6f:0} km/h   " +
            $"적재 {driven.State.stock.Count}/{driven.State.stock.Capacity}";

        public void Tick(FarmGame game, float deltaTime, Vector2 move, Vector2 look, bool braking = false)
        {
            TickWorkers(game, deltaTime);
            if (driven != null)
                TickVehicle(game, Mathf.Min(deltaTime, 0.1f), move, look, braking);
        }

        public bool TryInteract(FarmGame game)
        {
            if (driven != null)
            {
                TryExit(game);
                return true;
            }

            var vehicle = FindFocusedVehicle(game);
            if (vehicle == null)
                return false;

            EnterVehicle(game, vehicle);
            return true;
        }

        public void ToggleCamera(FarmGame game)
        {
            if (driven == null)
                return;

            driven.State.chaseCamera = !driven.State.chaseCamera;
            cameraYaw = 0;
            cameraPitch = 0;
            UpdateVehicleCamera(game, 1);
            game.MarkDirty();
        }

        public string FocusHint(FarmGame game)
        {
            if (driven != null)
                return DrivingStatus;

            var vehicle = FindFocusedVehicle(game);
            return vehicle == null ? string.Empty :
                $"{vehicle.Settings.label} 탑승 · 적재 {vehicle.State.stock.Count}/{vehicle.State.stock.Capacity}";
        }

        public IEnumerable<FarmOption> GetOptions(FarmGame game, FarmStationKind station)
        {
            if (station == FarmStationKind.Workers)
                return WorkerOptions(game);
            if (station == FarmStationKind.Vehicles)
                return VehicleOptions(game);
            if (station == FarmStationKind.TractorDispatch)
                return DispatchOptions(game, TractorId);
            if (station == FarmStationKind.HarvesterDispatch)
                return DispatchOptions(game, HarvesterId);

            return Array.Empty<FarmOption>();
        }

        public void ResetTargets()
        {
            foreach (var worker in workers)
            {
                worker.Target = null;
                worker.NextSearch = 0;
                if (!worker.Delivering && worker.Agent.isOnNavMesh)
                    worker.Agent.ResetPath();
            }
        }

        public string ExportState()
        {
            var state = new ActorState { layoutVersion = CurrentLayoutVersion };
            foreach (var worker in workers)
            {
                worker.State.position = worker.Body.position;
                worker.State.yaw = worker.Body.eulerAngles.y;
                state.workers.Add(worker.State);
            }
            foreach (var vehicle in vehicles)
            {
                vehicle.State.position = vehicle.Body.position;
                vehicle.State.yaw = vehicle.Body.eulerAngles.y;
                state.vehicles.Add(vehicle.State);
            }
            return JsonUtility.ToJson(state);
        }

        public void ImportState(FarmGame game, string json)
        {
            if (string.IsNullOrEmpty(json))
                return;

            var state = JsonUtility.FromJson<ActorState>(json);
            if (state == null)
                return;

            bool movedLayout = state.layoutVersion < CurrentLayoutVersion;
            if (movedLayout)
                game.MarkDirty();

            if (state.workers != null && state.workers.Count > 0)
            {
                EnsureNavigation();
                foreach (var savedWorker in state.workers)
                {
                    if (savedWorker != null && workers.Count < WorkerLimit)
                        RestoreWorker(savedWorker, movedLayout);
                }
            }
            if (state.vehicles == null)
                return;

            foreach (var savedVehicle in state.vehicles)
            {
                if (savedVehicle == null || FindVehicle(savedVehicle.id) != null)
                    continue;
                var settings = GetVehicleSettings(savedVehicle.id);
                if (settings != null)
                    RestoreVehicle(game, settings, savedVehicle, movedLayout);
            }
        }

        private static Transform FindStation(FarmGame game, FarmStationKind kind)
        {
            foreach (var station in game.stations)
            {
                if (station != null && station.kind == kind)
                    return station.transform;
            }
            return null;
        }

        [Serializable]
        private sealed class ActorState
        {
            public int layoutVersion;
            public List<WorkerState> workers = new List<WorkerState>();
            public List<VehicleState> vehicles = new List<VehicleState>();
        }

        [Serializable]
        private class PositionedActorState
        {
            public int id;
            public Vector3 position;
            public float yaw;
            public FarmStock stock;
        }

        [Serializable]
        private sealed class WorkerState : PositionedActorState
        {
            public bool delivering;
            public string displayName;
            public int upgradeLevel;
        }

        [Serializable]
        private sealed class VehicleState : PositionedActorState
        {
            public bool chaseCamera;
            public int speedLevel;
        }
    }
}
