using System;
using System.Collections.Generic;
using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmActors
    {
        private const int TractorId = 1;
        private const int HarvesterId = 2;
        private const int DynamicVehicleLayer = 2;
        private const float MaxDriveStep = 0.5f;
        private const float MaxTurnStep = 3f;
        private const float BrakeStrength = 3f;
        private static readonly (int Cost, int TractorCapacity, int HarvesterCapacity)[] VehicleUpgrades =
        {
            (500, 600, 1000),
            (1200, 1500, 3000),
            (2800, 3000, 7000)
        };
        private readonly Collider[] vehicleContacts = new Collider[48];

        [Header("수확 차량 성능")]
        [SerializeField] private VehicleSettings tractor = new VehicleSettings("수확 트랙터", 200, 0.65f, 9.15f);
        [SerializeField] private VehicleSettings harvester = new VehicleSettings("콤바인", 300, 0.55f, 6.1f);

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
                    yield return new FarmOption
                    {
                        Title = settings.label,
                        Detail = $"최고 속도 {settings.SpeedAtLevel(id, 0) * 3.6f:0.#} km/h · 적재 {settings.CapacityAtLevel(id, 0):N0}개 · 수확 폭 {settings.cutterWidth:0.0}m",
                        ActionLabel = $"{settings.price:N0} G · 구매",
                        Enabled = game.Money >= settings.price && GetVehicleSpawn(id) != null && GetVehiclePrefab(id) != null,
                        Execute = () => BuyVehicle(game, id)
                    };
                    continue;
                }

                int level = owned.State.speedLevel;
                bool canUpgrade = level < VehicleUpgrades.Length;
                int cost = canUpgrade ? VehicleUpgrades[level].Cost : 0;
                float speed = owned.TopSpeed * 3.6f;
                int capacity = owned.State.stock.Capacity;
                string detail = $"최고 속도 {speed:0.#} km/h · 적재 {capacity:N0}개";
                if (canUpgrade)
                {
                    float nextSpeed = settings.SpeedAtLevel(id, level + 1) * 3.6f;
                    int nextCapacity = settings.CapacityAtLevel(id, level + 1);
                    detail = $"속도 {speed:0.#} → {nextSpeed:0.#} km/h · 적재 {capacity:N0} → {nextCapacity:N0}개";
                }
                yield return new FarmOption
                {
                    Title = $"{settings.label} 강화 {level}단계",
                    Detail = detail,
                    ActionLabel = canUpgrade ? $"{cost:N0} G · 강화" : "최대 단계",
                    Enabled = canUpgrade && game.Money >= cost,
                    Execute = () => UpgradeVehicle(game, id, level)
                };
            }
        }

        private void UpgradeVehicle(FarmGame game, int id, int expectedLevel)
        {
            var vehicle = FindVehicle(id);
            if (vehicle == null || vehicle.State.speedLevel != expectedLevel ||
                expectedLevel >= VehicleUpgrades.Length || !game.Spend(VehicleUpgrades[expectedLevel].Cost))
                return;

            vehicle.State.speedLevel++;
            vehicle.State.stock.SetCapacity(vehicle.Settings.CapacityAtLevel(id, vehicle.State.speedLevel));
            game.MarkDirty();
            game.Notify($"{vehicle.Settings.label} {vehicle.State.speedLevel}단계 · {vehicle.TopSpeed * 3.6f:0.#} km/h · 적재 {vehicle.State.stock.Capacity:N0}개");
        }

        private Transform GetVehicleSpawn(int id) => id == TractorId ? tractorSpawn : harvesterSpawn;
        private GameObject GetVehiclePrefab(int id) => id == TractorId ? tractorPrefab : harvesterPrefab;

        private void BuyVehicle(FarmGame game, int id)
        {
            var settings = GetVehicleSettings(id);
            var spawn = GetVehicleSpawn(id);
            if (settings == null || spawn == null || FindVehicle(id) != null || game.Money < settings.price)
                return;

            var vehicle = CreateAtDispatch(settings, id, spawn, 0, true);
            if (vehicle == null)
                return;
            if (VehicleBlocked(game, vehicle, vehicle.Body.position, vehicle.Body.rotation) || !game.Spend(settings.price))
            {
                RemoveVehicle(vehicle);
                game.Notify("차량을 받을 수 있도록 출고 공간을 비워 주세요.");
                return;
            }

            game.Notify($"{settings.label} 출고 완료 · 차량 가까이에서 E로 탑승");
            game.MarkDirty();
        }

        private IEnumerable<FarmOption> DispatchOptions(FarmGame game, int id)
        {
            var owned = FindVehicle(id);
            yield return new FarmOption
            {
                Title = GetVehicleSettings(id).label + " 다시 출고",
                Detail = owned == null
                    ? "농기계 구매소에서 먼저 구매하세요."
                    : $"다시 출고하면 기존 차량과 적재 작물 {owned.State.stock.Count:N0}개가 사라집니다.",
                ActionLabel = "다시 출고",
                Enabled = owned != null && GetVehicleSpawn(id) != null && GetVehiclePrefab(id) != null,
                Execute = () => RedispatchVehicle(game, owned)
            };
        }

        private void RedispatchVehicle(FarmGame game, Vehicle owned)
        {
            if (owned == null || owned == driven || !vehicles.Contains(owned))
                return;
            int id = owned.State.id;
            var spawn = GetVehicleSpawn(id);
            if (spawn == null)
                return;

            var replacement = CreateAtDispatch(owned.Settings, id, spawn, owned.State.speedLevel, owned.State.chaseCamera);
            if (replacement == null)
                return;
            if (VehicleBlocked(game, replacement, replacement.Body.position, replacement.Body.rotation, owned))
            {
                RemoveVehicle(replacement);
                game.Notify("출고 공간을 비운 뒤 다시 시도해 주세요.");
                return;
            }

            RemoveVehicle(owned);
            game.MarkDirty();
            game.Notify($"{owned.Settings.label} 다시 출고 완료");
        }

        private Vehicle CreateAtDispatch(VehicleSettings settings, int id, Transform spawn, int level, bool chaseCamera)
        {
            return CreateVehicle(settings, new VehicleState
            {
                id = id,
                position = spawn.position,
                yaw = spawn.eulerAngles.y,
                speedLevel = level,
                chaseCamera = chaseCamera
            });
        }

        private void RemoveVehicle(Vehicle vehicle)
        {
            vehicles.Remove(vehicle);
            vehicle.Body.gameObject.SetActive(false);
            Destroy(vehicle.Body.gameObject);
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
            Transform reel = null;
            if (state.id == HarvesterId)
            {
                reel = visual.Find("Crop_Cutter");
                if (reel != null)
                    cutterZ = reel.position.z;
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
            state.speedLevel = Mathf.Clamp(state.speedLevel, 0, VehicleUpgrades.Length);
            state.stock.SetCapacity(settings.CapacityAtLevel(state.id, state.speedLevel));

            var wheels = new List<Wheel>();
            foreach (var child in visual.GetComponentsInChildren<Transform>())
            {
                if (child.name.StartsWith("Wheel_", StringComparison.Ordinal))
                    wheels.Add(new Wheel(child));
            }

            float seatY = Mathf.Max(1.25f, bounds.max.y + (state.id == TractorId ? -0.16f : 0.09f));
            float seatZ = state.id == TractorId ? 0.24f : 0.81f;
            var vehicle = new Vehicle(state, settings, body, collider, cutterZ, new Vector3(0, seatY, seatZ), wheels, reel);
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

        private void TickVehicle(FarmGame game, float deltaTime, Vector2 move, Vector2 look, bool braking)
        {
            var vehicle = driven;
            float throttle = braking ? 0f : move.y;
            float speedLimit = throttle < 0 ? vehicle.TopSpeed * 0.48f : vehicle.TopSpeed;
            float acceleration = Mathf.Abs(throttle) < 0.01f ? vehicle.Settings.brake : vehicle.Settings.acceleration;
            if (braking)
                acceleration *= BrakeStrength;
            vehicle.Speed = Mathf.MoveTowards(vehicle.Speed, throttle * speedLimit,
                deltaTime * acceleration * vehicle.SpeedMultiplier);
            float turn = Mathf.Clamp01(Mathf.Abs(vehicle.Speed) * 0.45f);
            float steeringDirection = vehicle.Speed < -0.01f ? -1f : 1f;
            float yaw = move.x * vehicle.Settings.turnSpeed * steeringDirection * deltaTime;
            float travel = vehicle.Speed * deltaTime;
            if (Mathf.Abs(travel) > 0.0005f || Mathf.Abs(yaw) > 0.01f)
                MoveVehicle(game, vehicle, travel, yaw, move.x);
            if (vehicle.Reel != null)
                vehicle.Reel.Rotate(Vector3.right, Mathf.Lerp(100f, 220f, turn) * deltaTime, Space.Self);

            cameraYaw = Mathf.Clamp(cameraYaw + look.x * game.mouseSensitivity, -155, 155);
            cameraPitch = Mathf.Clamp(cameraPitch - look.y * game.mouseSensitivity, -43, 53);
            UpdateVehicleCamera(game, Mathf.Clamp01(deltaTime * 12f));
            TryUnload(game, vehicle);
        }

        private void MoveVehicle(FarmGame game, Vehicle vehicle, float travel, float yaw, float steering)
        {
            var body = vehicle.Body;
            Vector3 oldPosition = body.position;
            Quaternion oldRotation = body.rotation;
            Vector3 position = oldPosition;
            Quaternion rotation = oldRotation;
            int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(travel) / MaxDriveStep, Mathf.Abs(yaw) / MaxTurnStep));
            float stepDistance = travel / steps;
            Quaternion stepRotation = Quaternion.Euler(0, yaw / steps, 0);
            Quaternion halfway = Quaternion.Euler(0, yaw / steps * 0.5f, 0);
            int completed = 0;
            for (; completed < steps; completed++)
            {
                Vector3 nextPosition = position + rotation * halfway * Vector3.forward * stepDistance;
                Quaternion nextRotation = rotation * stepRotation;
                if (VehicleBlocked(game, vehicle, nextPosition, nextRotation))
                {
                    vehicle.Speed = 0;
                    break;
                }
                position = nextPosition;
                rotation = nextRotation;
            }
            if (completed == 0)
                return;

            body.SetPositionAndRotation(position, rotation);
            Physics.SyncTransforms();
            RollWheels(vehicle, stepDistance * completed, steering);
            HarvestFromVehicle(game, vehicle, oldPosition, oldRotation, position, rotation);
            game.MarkDirty();
        }

        private bool VehicleBlocked(FarmGame game, Vehicle vehicle, Vector3 position, Quaternion rotation,
            Vehicle replaced = null)
        {
            Vector3 center = position + rotation * vehicle.Collider.center;
            int count = Physics.OverlapBoxNonAlloc(center, vehicle.Collider.size * 0.5f, vehicleContacts, rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var contact = vehicleContacts[i];
                if (contact == null || contact.transform.IsChildOf(vehicle.Body) ||
                    (vehicle == driven && contact.transform.IsChildOf(game.player)) ||
                    (replaced != null && contact.transform.IsChildOf(replaced.Body)))
                    continue;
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
            int itemsPerCell = vehicle.Settings.YieldPerCell(vehicle.State.id);
            if (free < itemsPerCell)
                return;

            Vector3 offset = Vector3.forward * vehicle.CutterZ;
            Vector3 start = oldPosition + oldRotation * offset;
            Vector3 end = newPosition + newRotation * offset;
            float halfWidth = vehicle.Settings.cutterWidth * 0.5f;
            float halfDepth = vehicle.Settings.cutterDepth * 0.5f;
            float searchRadius = halfWidth + halfDepth + (end - start).magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt((end - start).magnitude / 0.27f));
            foreach (var cell in game.CellsInRange(start, searchRadius))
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

                    if (game.TryHarvest(cell, vehicle.State.stock, itemsPerCell))
                        free -= itemsPerCell;
                    break;
                }
                if (free < itemsPerCell)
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
            [Tooltip("상점과 운전 HUD에 표시되는 이름입니다.")] public string label;
            [Min(0), Tooltip("차량 구매 비용(G)입니다.")] public int price;
            [Min(.05f), Tooltip("차량 프리팹의 크기 배율입니다.")] public float scale;
            [Min(.1f), Tooltip("강화 전 최대 전진 속도(m/s)입니다.")] public float moveSpeed;
            [Min(1), Tooltip("최대 회전 속도(도/초)입니다.")] public float turnSpeed = 59f;
            [Min(.1f), Tooltip("가속도(m/s²)입니다.")] public float acceleration = 5.5f;
            [Min(.1f), Tooltip("감속도(m/s²)입니다.")] public float brake = 9f;
            [Min(1), Tooltip("강화 전 최대 적재량입니다.")] public int capacity = 160;
            [Min(1), Tooltip("한 칸에서 얻는 작물 수입니다.")] public int itemsPerCell = 2;
            [Min(.1f), Tooltip("수확 커터의 너비(m)입니다.")] public float cutterWidth = 4.65f;
            [Min(.1f), Tooltip("수확 커터의 깊이(m)입니다.")] public float cutterDepth = 1.10f;

            public int YieldPerCell(int id) => Mathf.Clamp(itemsPerCell, 1, CapacityAtLevel(id, 0));

            public float SpeedAtLevel(int id, int level)
            {
                float maximum = (id == TractorId ? 90f : 75f) / 3.6f;
                float initial = Mathf.Clamp(moveSpeed, .1f, maximum);
                return Mathf.Lerp(initial, maximum, (float)level / VehicleUpgrades.Length);
            }

            public int CapacityAtLevel(int id, int level)
            {
                var upgrade = VehicleUpgrades[Mathf.Max(0, level - 1)];
                int upgradedCapacity = id == TractorId ? upgrade.TractorCapacity : upgrade.HarvesterCapacity;
                return level == 0 ? Mathf.Clamp(capacity, 1, upgradedCapacity - 1) : upgradedCapacity;
            }

            public VehicleSettings(string name, int cost, float size, float speed)
            {
                label = name;
                price = cost;
                scale = size;
                moveSpeed = speed;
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
            public readonly Transform Reel;
            public float TopSpeed => Settings.SpeedAtLevel(State.id, State.speedLevel);
            public float SpeedMultiplier => TopSpeed / Settings.SpeedAtLevel(State.id, 0);
            public float Speed;

            public Vehicle(VehicleState state, VehicleSettings settings, Transform body, BoxCollider collider,
                float cutterZ, Vector3 seat, List<Wheel> wheels, Transform reel)
            {
                State = state;
                Settings = settings;
                Body = body;
                Collider = collider;
                CutterZ = cutterZ;
                Seat = seat;
                Wheels = wheels;
                Reel = reel;
            }
        }
    }
}
