using System;
using System.Collections.Generic;
using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmActors
    {
        private const int TractorId = 1;
        private const int HarvesterId = 2;
        private const int MaxVehicleLevel = 5;
        private const int DynamicVehicleLayer = 2;
        private readonly Collider[] vehicleContacts = new Collider[48];

        [SerializeField] private VehicleSettings tractor = new VehicleSettings("수확 트랙터", 560, 0.65f, 7.1f, 76f, 70, 1, 2.75f);
        [SerializeField] private VehicleSettings harvester = new VehicleSettings("콤바인", 1280, 0.55f, 6.1f, 59f, 160, 2, 4.65f);

        private Transform walkingCameraParent;
        private Vector3 walkingCameraPosition;
        private Quaternion walkingCameraRotation;
        private CharacterController walkingController;
        private bool walkingToolVisible;
        private float cameraYaw;
        private float cameraPitch;
        private Material cutterMetal;
        private Material cutterPaint;

        private VehicleSettings GetVehicleSettings(int id)
        {
            if (id == TractorId)
                return tractor;
            return id == HarvesterId ? harvester : null;
        }

        private Vehicle FindVehicle(int id)
        {
            foreach (var vehicle in vehicles)
            {
                if (vehicle.State.id == id)
                    return vehicle;
            }
            return null;
        }

        private IEnumerable<FarmOption> VehicleOptions(FarmGame game)
        {
            foreach (int id in new[] { TractorId, HarvesterId })
            {
                var settings = GetVehicleSettings(id);
                var owned = FindVehicle(id);
                if (owned == null)
                {
                    string detail = id == TractorId
                        ? "민첩한 소형 수확기. 구매하면 차량 하역장을 이용할 수 있습니다."
                        : "넓은 전방 커터와 대형 저장고를 갖춘 수확기입니다.";
                    yield return new FarmOption
                    {
                        Title = settings.label,
                        Detail = $"{detail} 적재 {settings.capacity}개 · 폭 {settings.cutterWidth:0.0}m",
                        ActionLabel = $"{settings.price:N0} G · 구매",
                        Enabled = game.Money >= settings.price && GetVehicleSpawn(id) != null && GetVehiclePrefab(id) != null,
                        Execute = () => BuyVehicle(game, id)
                    };
                    continue;
                }

                int price = VehicleUpgradePrice(owned);
                bool canUpgrade = owned.State.level < MaxVehicleLevel;
                yield return new FarmOption
                {
                    Title = $"{settings.label} +{owned.State.level}",
                    Detail = $"적재 {owned.State.stock.Count}/{owned.State.stock.Capacity} · 수확 폭 {owned.CutterWidth:0.0}m · 칸당 {owned.ItemsPerCell}개",
                    ActionLabel = canUpgrade ? $"{price:N0} G · 강화" : "최고 단계",
                    Enabled = canUpgrade && game.Money >= price,
                    Execute = () => UpgradeVehicle(game, owned)
                };
            }
        }

        private Transform GetVehicleSpawn(int id) => id == TractorId ? tractorSpawn : harvesterSpawn;
        private GameObject GetVehiclePrefab(int id) => id == TractorId ? tractorPrefab : harvesterPrefab;
        private static int VehicleUpgradePrice(Vehicle vehicle) => Mathf.RoundToInt(vehicle.Settings.price * (0.42f + vehicle.State.level * 0.24f));

        private void BuyVehicle(FarmGame game, int id)
        {
            var settings = GetVehicleSettings(id);
            var spawn = GetVehicleSpawn(id);
            if (settings == null || spawn == null || FindVehicle(id) != null || game.Money < settings.price)
                return;

            var vehicle = CreateVehicle(settings, new VehicleState
            {
                id = id,
                position = spawn.position,
                yaw = spawn.eulerAngles.y,
                chaseCamera = true
            });
            if (vehicle == null)
                return;
            if (VehicleBlocked(game, vehicle, vehicle.Body.position, vehicle.Body.rotation) || !game.Spend(settings.price))
            {
                vehicles.Remove(vehicle);
                Destroy(vehicle.Body.gameObject);
                game.Notify("차량을 받을 수 있도록 출고 공간을 비워 주세요.");
                return;
            }

            game.Notify($"{settings.label} 출고 완료 · 차량 가까이에서 E로 탑승");
            game.MarkDirty();
        }

        private void UpgradeVehicle(FarmGame game, Vehicle vehicle)
        {
            if (vehicle.State.level >= MaxVehicleLevel || !game.Spend(VehicleUpgradePrice(vehicle)))
                return;

            vehicle.State.level++;
            vehicle.State.stock.capacity = vehicle.Capacity;
            game.Notify($"{vehicle.Settings.label} +{vehicle.State.level} 강화 완료");
            game.MarkDirty();
        }

        private void RestoreVehicle(FarmGame game, VehicleSettings settings, VehicleState state, bool movedLayout)
        {
            var spawn = GetVehicleSpawn(state.id);
            if (movedLayout && spawn != null)
            {
                state.position = spawn.position;
                state.yaw = spawn.eulerAngles.y;
            }

            var vehicle = CreateVehicle(settings, state);
            if (vehicle == null || spawn == null)
                return;

            Vector3 position = vehicle.Body.position;
            bool supported = Physics.Raycast(position + Vector3.up * 0.2f, Vector3.down, out var ground, 0.85f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && ground.normal.y >= 0.6f;
            if (supported && !VehicleBlocked(game, vehicle, position, vehicle.Body.rotation))
                return;

            vehicle.Body.SetPositionAndRotation(spawn.position, spawn.rotation);
            Physics.SyncTransforms();
            game.MarkDirty();
        }

        private Vehicle CreateVehicle(VehicleSettings settings, VehicleState state)
        {
            var prefab = GetVehiclePrefab(state.id);
            if (prefab == null)
                return null;

            var body = new GameObject(settings.label).transform;
            body.SetParent(transform, true);
            body.gameObject.layer = DynamicVehicleLayer;
            var visual = Instantiate(prefab, body).transform;
            visual.localRotation = Quaternion.Euler(0, 180, 0);
            visual.localScale *= settings.scale;
            foreach (var existingCollider in visual.GetComponentsInChildren<Collider>())
                existingCollider.enabled = false;

            var renderers = visual.GetComponentsInChildren<Renderer>();
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            if (renderers.Length > 0)
                bounds = renderers[0].bounds;
            foreach (var renderer in renderers)
                bounds.Encapsulate(renderer.bounds);
            if (bounds.size.sqrMagnitude < 0.25f)
                bounds = new Bounds(new Vector3(0, 1, 0), new Vector3(2.2f, 2, 3.3f));

            float cutterZ = bounds.max.z + 0.33f;
            if (state.id == HarvesterId)
            {
                var cutter = visual.Find("Crop_Cutter");
                if (cutter != null)
                    cutterZ = cutter.position.z;
            }
            else
            {
                BuildTractorCutter(body, cutterZ, settings.cutterWidth);
                bounds.Encapsulate(new Vector3(settings.cutterWidth * 0.5f, 0.5f, cutterZ + 0.25f));
                bounds.Encapsulate(new Vector3(-settings.cutterWidth * 0.5f, 0.5f, cutterZ + 0.25f));
            }

            var collider = body.gameObject.AddComponent<BoxCollider>();
            float colliderHeight = Mathf.Max(0.9f, bounds.max.y - 0.25f);
            collider.size = new Vector3(bounds.size.x * 0.88f, colliderHeight, bounds.size.z * 0.94f);
            collider.center = new Vector3(bounds.center.x, colliderHeight * 0.5f + 0.18f, bounds.center.z);
            state.stock ??= new FarmStock();
            state.level = Mathf.Clamp(state.level, 0, MaxVehicleLevel);

            var wheels = new List<Wheel>();
            foreach (var child in visual.GetComponentsInChildren<Transform>())
            {
                if (child.name.StartsWith("Wheel_", StringComparison.Ordinal))
                    wheels.Add(new Wheel(child));
            }

            float seatY = Mathf.Max(1.25f, bounds.max.y + (state.id == TractorId ? -0.16f : 0.09f));
            float seatZ = state.id == TractorId ? 0.24f : 0.81f;
            var vehicle = new Vehicle(state, settings, body, collider, cutterZ, new Vector3(0, seatY, seatZ), wheels);
            state.stock.capacity = vehicle.Capacity;
            body.SetPositionAndRotation(state.position, Quaternion.Euler(0, state.yaw, 0));
            Physics.SyncTransforms();
            vehicles.Add(vehicle);
            return vehicle;
        }

        private void BuildTractorCutter(Transform body, float z, float width)
        {
            if (cutterMetal == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    return;
                cutterMetal = new Material(shader) { name = "Cutter | graphite", color = new Color(0.14f, 0.18f, 0.18f) };
                cutterPaint = new Material(shader) { name = "Cutter | ochre", color = new Color(0.82f, 0.53f, 0.14f) };
                cutterMetal.SetFloat("_Smoothness", 0.18f);
                cutterPaint.SetFloat("_Smoothness", 0.26f);
            }

            CutterPart(body, "커터 지지대", new Vector3(0, 0.45f, z - 0.39f), new Vector3(1.08f, 0.18f, 0.75f), cutterMetal);
            CutterPart(body, "전방 커터", new Vector3(0, 0.52f, z), new Vector3(width, 0.22f, 0.46f), cutterPaint);
            for (int i = 0; i < 9; i++)
            {
                float x = Mathf.Lerp(-width * 0.45f, width * 0.45f, i / 8f);
                CutterPart(body, "커터 날", new Vector3(x, 0.38f, z + 0.21f), new Vector3(0.13f, 0.12f, 0.39f), cutterMetal);
            }
        }

        private static void CutterPart(Transform body, string name, Vector3 position, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.layer = DynamicVehicleLayer;
            part.transform.SetParent(body, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            var collider = part.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        private Vehicle FindFocusedVehicle(FarmGame game)
        {
            Vehicle nearest = null;
            float bestRank = float.MaxValue;
            var camera = game.playerCamera.transform;
            foreach (var vehicle in vehicles)
            {
                Vector3 closest = vehicle.Collider.ClosestPoint(camera.position);
                Vector3 toVehicle = closest - camera.position;
                float distance = toVehicle.magnitude;
                if (distance > 2.65f)
                    continue;

                float alignment = distance > 0.05f ? Vector3.Dot(camera.forward, toVehicle / distance) : 1f;
                if (alignment < 0.18f || Physics.Linecast(camera.position, closest,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;

                float rank = distance - alignment * 0.75f;
                if (rank < bestRank)
                {
                    nearest = vehicle;
                    bestRank = rank;
                }
            }
            return nearest;
        }

        private void EnterVehicle(FarmGame game, Vehicle vehicle)
        {
            var camera = game.playerCamera.transform;
            walkingCameraParent = camera.parent;
            walkingCameraPosition = camera.localPosition;
            walkingCameraRotation = camera.localRotation;
            walkingController = game.player.GetComponent<CharacterController>();
            if (walkingController != null)
                walkingController.enabled = false;

            if (game.heldTool != null)
            {
                walkingToolVisible = game.heldTool.gameObject.activeSelf;
                game.heldTool.gameObject.SetActive(false);
            }
            driven = vehicle;
            cameraYaw = 0;
            cameraPitch = 0;
            UpdateVehicleCamera(game, 1);
            TryUnload(game, vehicle);
        }

        private void TryExit(FarmGame game)
        {
            var body = driven.Body;
            float side = driven.Collider.size.x * 0.5f + 0.82f;
            float back = driven.Collider.center.z - driven.Collider.size.z * 0.5f - 0.82f;
            float front = driven.Collider.center.z + driven.Collider.size.z * 0.5f + 0.82f;
            var positions = new[]
            {
                body.TransformPoint(new Vector3(-side, 0, 0)),
                body.TransformPoint(new Vector3(side, 0, 0)),
                body.TransformPoint(new Vector3(0, 0, back)),
                body.TransformPoint(new Vector3(0, 0, front))
            };

            driven.Speed = 0;
            foreach (var candidate in positions)
            {
                if (!TryExitPosition(candidate, out var exitPosition))
                    continue;

                game.player.SetPositionAndRotation(exitPosition, body.rotation);
                var camera = game.playerCamera.transform;
                camera.SetParent(walkingCameraParent, false);
                camera.localPosition = walkingCameraPosition;
                camera.localRotation = walkingCameraRotation;
                if (walkingController != null)
                    walkingController.enabled = true;
                if (game.heldTool != null)
                    game.heldTool.gameObject.SetActive(walkingToolVisible);

                driven = null;
                game.MarkDirty();
                return;
            }
            game.Notify("하차 공간이 좁습니다. 넓은 곳에 정차해 주세요.");
        }

        private bool TryExitPosition(Vector3 candidate, out Vector3 position)
        {
            position = default;
            if (!Physics.Raycast(candidate + Vector3.up * 0.65f, Vector3.down, out var ground, 1.4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.6f)
                return false;

            position = ground.point + Vector3.up * 0.04f;
            float radius = walkingController != null ? walkingController.radius : 0.35f;
            float height = walkingController != null ? walkingController.height : 1.75f;
            var lower = position + Vector3.up * (radius + 0.04f);
            var upper = position + Vector3.up * (height - radius + 0.04f);
            return !Physics.CheckCapsule(lower, upper, radius, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        }

        private void TickVehicle(FarmGame game, float deltaTime, Vector2 move, Vector2 look)
        {
            var vehicle = driven;
            var body = vehicle.Body;
            float speedLimit = move.y < 0 ? vehicle.MaxSpeed * 0.48f : vehicle.MaxSpeed;
            float acceleration = Mathf.Abs(move.y) < 0.01f ? vehicle.Settings.brake : vehicle.Settings.acceleration;
            vehicle.Speed = Mathf.MoveTowards(vehicle.Speed, move.y * speedLimit, deltaTime * acceleration);
            float turn = Mathf.Clamp01(Mathf.Abs(vehicle.Speed) * 0.45f);
            float yaw = move.x * vehicle.Settings.turnSpeed * turn * Mathf.Sign(vehicle.Speed) * deltaTime;
            Vector3 oldPosition = body.position;
            Quaternion oldRotation = body.rotation;
            Quaternion rotation = oldRotation * Quaternion.Euler(0, yaw, 0);
            Quaternion travelDirection = oldRotation * Quaternion.Euler(0, yaw * 0.5f, 0);
            float travel = vehicle.Speed * deltaTime;
            Vector3 position = oldPosition + travelDirection * Vector3.forward * travel;
            if (Mathf.Abs(travel) > 0.0005f)
            {
                if (VehicleBlocked(game, vehicle, position, rotation))
                    vehicle.Speed = 0;
                else
                {
                    body.SetPositionAndRotation(position, rotation);
                    Physics.SyncTransforms();
                    RollWheels(vehicle, travel, move.x);
                    HarvestFromVehicle(game, vehicle, oldPosition, oldRotation, position, rotation);
                    game.MarkDirty();
                }
            }

            cameraYaw = Mathf.Clamp(cameraYaw + look.x * game.mouseSensitivity, -155, 155);
            cameraPitch = Mathf.Clamp(cameraPitch - look.y * game.mouseSensitivity, -43, 53);
            UpdateVehicleCamera(game, Mathf.Clamp01(deltaTime * 12f));
            TryUnload(game, vehicle);
        }

        private bool VehicleBlocked(FarmGame game, Vehicle vehicle, Vector3 position, Quaternion rotation)
        {
            Vector3 center = position + rotation * vehicle.Collider.center;
            int count = Physics.OverlapBoxNonAlloc(center, vehicle.Collider.size * 0.5f, vehicleContacts, rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var contact = vehicleContacts[i];
                if (contact != null && !contact.transform.IsChildOf(vehicle.Body) && !contact.transform.IsChildOf(game.player))
                    return true;
            }
            return count == vehicleContacts.Length;
        }

        private static void RollWheels(Vehicle vehicle, float distance, float steering)
        {
            foreach (var wheel in vehicle.Wheels)
            {
                wheel.Roll = Mathf.Repeat(wheel.Roll - distance / wheel.Radius * Mathf.Rad2Deg, 360f);
                float angle = wheel.Steers ? steering * 23f : 0;
                wheel.Transform.localRotation = wheel.Rest * Quaternion.Euler(wheel.Roll, angle, 0);
            }
        }

        private void HarvestFromVehicle(FarmGame game, Vehicle vehicle, Vector3 oldPosition, Quaternion oldRotation,
            Vector3 newPosition, Quaternion newRotation)
        {
            int free = vehicle.State.stock.Capacity - vehicle.State.stock.Count;
            if (free < vehicle.ItemsPerCell)
                return;

            Vector3 offset = Vector3.forward * vehicle.CutterZ;
            Vector3 start = oldPosition + oldRotation * offset;
            Vector3 end = newPosition + newRotation * offset;
            float halfWidth = vehicle.CutterWidth * 0.5f;
            float halfDepth = vehicle.Settings.cutterDepth * 0.5f;
            float searchRadius = halfWidth + halfDepth + (end - start).magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt((end - start).magnitude / 0.27f));
            foreach (var cell in game.ReadyCells)
            {
                if (!cell.Ready || HorizontalDistanceSquared(start, cell.Position) > searchRadius * searchRadius)
                    continue;

                for (int step = 0; step <= steps; step++)
                {
                    float t = step / (float)steps;
                    Vector3 center = Vector3.Lerp(start, end, t);
                    Quaternion rotation = Quaternion.Slerp(oldRotation, newRotation, t);
                    Vector3 local = Quaternion.Inverse(rotation) * (cell.Position - center);
                    if (Mathf.Abs(local.x) > halfWidth || Mathf.Abs(local.z) > halfDepth)
                        continue;

                    if (game.TryHarvest(cell, vehicle.State.stock, vehicle.ItemsPerCell))
                        free -= vehicle.ItemsPerCell;
                    break;
                }
                if (free < vehicle.ItemsPerCell)
                    return;
            }
        }

        private void TryUnload(FarmGame game, Vehicle vehicle)
        {
            if (vehicle.State.stock.Count == 0)
                return;

            var zone = unloadZone != null ? unloadZone : FindStation(game, FarmStationKind.Unload);
            if (zone == null)
                return;

            Vector3 local = zone.InverseTransformPoint(vehicle.Body.position);
            if (Mathf.Abs(local.x) > unloadHalfSize.x || Mathf.Abs(local.z) > unloadHalfSize.y || Mathf.Abs(local.y) > 2.5f)
                return;

            int moved = vehicle.State.stock.TransferTo(game.vehicleDepot);
            if (moved > 0)
            {
                game.Notify($"차량 하역 완료 · {moved:N0}개를 차량 적재함에 보관했습니다.");
                game.MarkDirty();
            }
        }

        private void UpdateVehicleCamera(FarmGame game, float blend)
        {
            var vehicle = driven;
            var camera = game.playerCamera.transform;
            Quaternion orbit = vehicle.Body.rotation * Quaternion.Euler(cameraPitch, cameraYaw, 0);
            Vector3 seat = vehicle.Body.TransformPoint(vehicle.Seat);
            if (!vehicle.State.chaseCamera)
            {
                camera.SetPositionAndRotation(seat, orbit);
                return;
            }

            Vector3 focus = vehicle.Body.position + Vector3.up * (vehicle.Seat.y * 0.57f + 0.55f);
            Vector3 desired = focus + orbit * new Vector3(0, 3.8f, -8.1f);
            Vector3 offset = desired - focus;
            if (Physics.SphereCast(focus, 0.19f, offset.normalized, out var obstacle, offset.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                desired = focus + offset.normalized * Mathf.Max(0.35f, obstacle.distance - 0.14f);

            Vector3 position = Vector3.Lerp(camera.position, desired, blend);
            camera.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position));
        }

        private void OnDestroy()
        {
            if (cutterMetal != null)
                Destroy(cutterMetal);
            if (cutterPaint != null)
                Destroy(cutterPaint);
        }

        [Serializable]
        private sealed class VehicleSettings
        {
            public string label;
            public int price;
            public float scale;
            public float moveSpeed;
            public float turnSpeed;
            public float acceleration = 5.5f;
            public float brake = 9f;
            public int capacity;
            public int itemsPerCell;
            public float cutterWidth;
            public float cutterDepth = 1.10f;

            public VehicleSettings(string name, int cost, float size, float speed, float turn, int stock, int yieldPerCell, float width)
            {
                label = name;
                price = cost;
                scale = size;
                moveSpeed = speed;
                turnSpeed = turn;
                capacity = stock;
                itemsPerCell = yieldPerCell;
                cutterWidth = width;
            }
        }

        private sealed class Wheel
        {
            public readonly Transform Transform;
            public readonly Quaternion Rest;
            public readonly float Radius;
            public readonly bool Steers;
            public float Roll;

            public Wheel(Transform transform)
            {
                Transform = transform;
                Rest = transform.localRotation;
                var renderer = transform.GetComponent<Renderer>();
                Radius = renderer != null ? Mathf.Max(0.1f, renderer.bounds.extents.y) : 0.38f;
                Steers = transform.name.StartsWith("Wheel_f", StringComparison.Ordinal);
            }
        }

        private sealed class Vehicle
        {
            public readonly VehicleState State;
            public readonly VehicleSettings Settings;
            public readonly Transform Body;
            public readonly BoxCollider Collider;
            public readonly float CutterZ;
            public readonly Vector3 Seat;
            public readonly List<Wheel> Wheels;
            public float Speed;
            public float MaxSpeed => Settings.moveSpeed + State.level * 0.42f;
            public float CutterWidth => Settings.cutterWidth + State.level * 0.23f;
            public int Capacity => Settings.capacity + State.level * (State.id == TractorId ? 24 : 38);
            public int ItemsPerCell => Settings.itemsPerCell + State.level / 2;

            public Vehicle(VehicleState state, VehicleSettings settings, Transform body, BoxCollider collider,
                float cutterZ, Vector3 seat, List<Wheel> wheels)
            {
                State = state;
                Settings = settings;
                Body = body;
                Collider = collider;
                CutterZ = cutterZ;
                Seat = seat;
                Wheels = wheels;
            }
        }
    }
}
