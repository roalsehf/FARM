using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace GridFarm
{
    [DisallowMultipleComponent]
    public sealed partial class FarmGame : MonoBehaviour
    {
        internal const string MainSceneName = "MAIN";
        [Header("씬 연결")]
        public Transform player;
        public Camera playerCamera;
        [SerializeField] Camera mainMenuCamera;
        public Transform heldTool;
        public FarmStation[] stations;
        public InputActionAsset playerActions;

        [Header("농지 · 작물 · 농기구")]
        [InspectorName("농지 크기와 확장 비용")] public FarmPlot[] plots;
        [InspectorName("작물 가격과 해금 조건")] public FarmCrop[] crops;
        [InspectorName("농기구 성능과 제작 조건")] public EquipmentConfig[] equipment = EquipmentConfig.Defaults();

        [Header("운영 규칙")]
        [InspectorName("시작 가방 용량")]
        [Min(1)] public int bagCapacity = 20;
        [InspectorName("가방 업그레이드 단계별 비용")]
        [SerializeField] int[] bagUpgradeCosts = { 90, 350, 950, 2400 };
        [InspectorName("신발 업그레이드 단계별 비용")]
        [SerializeField] int[] shoeUpgradeCosts = { 100, 420, 1250 };
        [InspectorName("손수확 적재함 용량"), Min(0), Tooltip("0이면 용량 제한이 없습니다.")]
        public int handDepotCapacity;
        [InspectorName("차량 하역 적재함 용량"), Min(0), Tooltip("0이면 용량 제한이 없습니다.")]
        public int vehicleDepotCapacity;
        [InspectorName("시작 자금")]
        [Min(0)] public int startingMoney;
        [InspectorName("재생 대기 시간 (초)")]
        [Min(0)] public float resetCooldownSeconds = 60;
        [InspectorName("자동 재생 구매 비용"), Min(0)] public int autoResetCost = 950;
        [InspectorName("자동 재생 필요 확장 단계"), Min(0)] public int autoResetFieldLevel = 2;
        [InspectorName("자동 재생 연출 대기 (초)"), Min(0)] public float autoResetDelaySeconds;
        [InspectorName("자동 저장 간격 (초)"), Min(1)] public float autosaveInterval = 8f;

        [Header("플레이어 조작")]
        [Min(1)] public float walkSpeed = 4.9f, runSpeed = 7.1f;
        [Min(.01f)] public float mouseSensitivity = .125f;
        [InspectorName("도구 휘두르기 길이 (초)"), Min(.08f)] public float swingDuration = .34f;
        [InspectorName("도구가 타격하는 지점"), Range(.05f, .95f)] public float swingHitPoint = .35f;

        public FarmStation ActiveStation { get; private set; }
        public FarmStation FocusStation { get; private set; }
        public string FocusExtra { get; private set; }
        public int Money { get; private set; }
        public int RemainingCells { get; private set; }
        public int TotalCells => cells.Count;
        public int BagCount => bag?.Count ?? 0;
        public int BagCapacity => bag?.Capacity ?? bagCapacity;
        public bool BagOpen { get; private set; }
        public int HandStock => handDepot.Count;
        public int VehicleStock => vehicleDepot.Count;
        public int OwnedPlots => Field == null ? 0 : 1;
        public int FieldLevel { get; private set; }
        public int FieldWidth => FieldLevel > 0 ? Field.expansions[FieldLevel - 1].width : Field?.width ?? 0;
        public int FieldDepth => FieldLevel > 0 ? Field.expansions[FieldLevel - 1].depth : Field?.depth ?? 0;
        public string ToolName => equipment[equippedTool].displayName;
        public string Notice { get; private set; }
        public float NoticeUntil { get; private set; }
        public float ResetRemaining { get; private set; }
        public bool Paused { get; private set; }
        public bool AtMainMenu { get; private set; }
        public bool HasSavedFarm { get; private set; }
        public bool IsDriving => actors != null && actors.IsDriving;
        public string DrivingStatus => actors != null ? actors.DrivingStatus : "";
        public bool ExpansionResetPending { get; private set; }
        public bool CanReset => !ExpansionResetPending &&
            (ResetRemaining <= 0 || (TotalCells > 0 && RemainingCells == 0));
        public bool AutoResetUnlocked { get; private set; }
        public bool AutoResetEnabled { get; private set; }
        public IReadOnlyList<FarmCell> ReadyCells => cells;

        [NonSerialized] public FarmStock handDepot = new();
        [NonSerialized] public FarmStock vehicleDepot = new();

        readonly List<FarmCell> cells = new();
        readonly List<FarmCell> candidates = new();
        readonly Dictionary<string, FarmCrop> cropById = new(StringComparer.Ordinal);
        readonly RaycastHit[] rayHits = new RaycastHit[16];

        FarmActors actors;
        FarmEffects effects;
        CharacterController controller;
        FarmStock bag;
        FarmPlot Field => plots != null && plots.Length > 0 ? plots[0] : null;
        int MaxFieldLevel => Field?.expansions?.Length ?? 0;
        Transform generatedCrops;
        string planted, pendingCrop;
        bool[] ownedTools;
        int equippedTool;
        int bagLevel;
        int shoeLevel;
        static bool enterGameAfterReload;
        bool startedGameplay;
        Vector3 spawnPosition, toolRestPosition;
        Quaternion spawnRotation, toolRestRotation;
        float pitch, fallVelocity, attackTimer, inputDelay, nextAutoSave;
        float swingRemaining;
        float autoResetWait;
        bool pendingHit, dirty, reloading, initialized;
        HarvestLevelStats swingStats;
        InputActionAsset activeInput;
        InputAction moveAction, lookAction, attackAction, interactAction, sprintAction, jumpAction;

        void Awake()
        {
            if (player == null || playerCamera == null || Field?.origin == null ||
                crops == null || crops.Length == 0)
            {
                Debug.LogError("FarmGame requires a player, camera, crops and at least one plot.", this);
                enabled = false;
                return;
            }

            actors = GetComponent<FarmActors>();
            effects = gameObject.AddComponent<FarmEffects>();
            controller = player.GetComponent<CharacterController>();
            spawnPosition = player.position;
            spawnRotation = player.rotation;
            if (heldTool != null)
            {
                toolRestPosition = heldTool.localPosition;
                toolRestRotation = heldTool.localRotation;
            }

            foreach (var crop in crops)
                cropById.Add(crop.id, crop);
            PrepareEquipment();

            bag = new FarmStock(CapacityAtLevel(0));
            handDepot.capacity = handDepotCapacity;
            vehicleDepot.capacity = vehicleDepotCapacity;
            planted = IsKnownCrop(Field.cropId) ? Field.cropId : crops[0].id;
            ownedTools = new bool[equipment.Length];
            ownedTools[0] = true;
            Money = startingMoney;
            var save = ReadSave();
            HasSavedFarm = save != null;
            var savedField = ApplySave(save);
            SetFieldGround();
            AddFieldCells();
            RestoreHarvestedCells(savedField);
            if (actors != null)
                actors.ImportState(this, save?.actors);
            ConfigureInput();
            SyncPitch();
            nextAutoSave = Time.unscaledTime + Mathf.Max(1f, autosaveInterval);
            initialized = true;
            if (enterGameAfterReload || !SceneManager.GetSceneByName(MainSceneName).isLoaded)
            {
                enterGameAfterReload = false;
                StartGame();
            }
            else
                OpenMainMenu();
        }

        public void PrepareEquipment()
        {
            if (equipment == null || equipment.Length == 0)
                equipment = EquipmentConfig.Defaults();
            foreach (var tool in equipment)
                tool.MigrateLegacyStats();
        }

        void ConfigureInput()
        {
            if (playerActions == null)
                return;
            activeInput = Instantiate(playerActions);
            var map = activeInput.FindActionMap("Player");
            if (map == null)
                return;
            moveAction = map.FindAction("Move");
            lookAction = map.FindAction("Look");
            attackAction = map.FindAction("Attack");
            interactAction = map.FindAction("Interact");
            sprintAction = map.FindAction("Sprint");
            jumpAction = map.FindAction("Jump");
            map.Enable();
        }

        void Update()
        {
            if (AtMainMenu)
                return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard?.escapeKey.wasPressedThisFrame == true)
            {
                if (BagOpen)
                    CloseBag();
                else if (ActiveStation != null)
                    ClosePanel();
                else
                    TogglePause();
                return;
            }

            if (keyboard?.f5Key.wasPressedThisFrame == true)
                Save();
            if (Paused)
                return;
            if (keyboard?.qKey.wasPressedThisFrame == true && ActiveStation == null)
            {
                if (BagOpen)
                    CloseBag();
                else
                {
                    BagOpen = true;
                    CancelSwing();
                    SetCursor(false);
                }
                return;
            }

            float dt = Time.deltaTime;
            TickFieldReset(dt);

            bool panelOpen = ActiveStation != null || BagOpen;
            Vector2 move = panelOpen ? Vector2.zero : moveAction?.ReadValue<Vector2>() ?? ReadMove(keyboard);
            Vector2 look = panelOpen ? Vector2.zero : lookAction?.ReadValue<Vector2>() ?? mouse?.delta.ReadValue() ?? Vector2.zero;
            bool braking = !panelOpen && (jumpAction?.IsPressed() ?? keyboard?.spaceKey.isPressed == true);
            actors?.Tick(this, dt, move, look, braking);
            if (!IsDriving)
            {
                if (!panelOpen)
                {
                    Walk(move, look, sprintAction?.IsPressed() ?? keyboard?.leftShiftKey.isPressed == true,
                        jumpAction?.WasPressedThisFrame() ?? keyboard?.spaceKey.wasPressedThisFrame == true, dt);
                }
                Swing(!panelOpen && (attackAction?.IsPressed() ?? mouse?.leftButton.isPressed == true), dt);
            }

            if (!panelOpen)
            {
                if (keyboard?.vKey.wasPressedThisFrame == true)
                    actors?.ToggleCamera(this);
                FindFocus();
                if (interactAction?.WasPressedThisFrame() ?? keyboard?.eKey.wasPressedThisFrame == true)
                    Interact();
            }
            if (dirty && Time.unscaledTime >= nextAutoSave)
                WriteSave(false);
        }

        static Vector2 ReadMove(Keyboard keyboard)
        {
            if (keyboard == null)
                return Vector2.zero;
            float x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            float z = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            return Vector2.ClampMagnitude(new Vector2(x, z), 1);
        }

        void Walk(Vector2 move, Vector2 look, bool sprint, bool jump, float dt)
        {
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                player.Rotate(0, look.x * mouseSensitivity, 0);
                pitch = Mathf.Clamp(pitch - look.y * mouseSensitivity, -76, 75);
                playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            }

            if (controller != null)
            {
                if (controller.isGrounded && fallVelocity < 0)
                    fallVelocity = -2f;
                if (controller.isGrounded && jump)
                    fallVelocity = 4.5f;
                fallVelocity -= 17f * dt;
                float speed = sprint ? runSpeed * ShoeMultiplier(shoeLevel) : walkSpeed;
                var velocity = (player.right * move.x + player.forward * move.y) * speed;
                velocity.y = fallVelocity;
                controller.Move(velocity * dt);
            }

            if (player.position.y < -8)
                TeleportHome();
        }

        void SyncPitch() => pitch = Mathf.DeltaAngle(0, playerCamera.transform.localEulerAngles.x);

        void TeleportHome()
        {
            if (controller != null)
                controller.enabled = false;
            player.SetPositionAndRotation(spawnPosition, spawnRotation);
            playerCamera.transform.localRotation = Quaternion.identity;
            if (controller != null)
                controller.enabled = true;
            fallVelocity = 0;
            SyncPitch();
        }

        void FindFocus()
        {
            FocusStation = null;
            FocusExtra = actors?.FocusHint(this);
            if (IsDriving)
                return;
            float best = float.MaxValue;
            Vector3 cameraPosition = playerCamera.transform.position;
            foreach (var station in stations ?? Array.Empty<FarmStation>())
            {
                if (station == null || !station.isActiveAndEnabled)
                    continue;
                Vector3 offset = station.transform.position - player.position;
                if (Mathf.Abs(offset.y) > 2.5f)
                    continue;
                offset.y = 0;
                float distance = offset.magnitude;
                if (distance > station.interactionDistance)
                    continue;
                float aim = Vector3.Dot(player.forward, offset.normalized);
                if (distance > 1.6f && aim < -.15f)
                    continue;
                if (Blocked(cameraPosition, station.transform.position + Vector3.up * .85f, station.transform))
                    continue;
                float rank = distance - aim * .65f;
                if (rank >= best)
                    continue;
                best = rank;
                FocusStation = station;
            }
            if (IsDispatch(FocusStation))
                FocusExtra = null;
        }

        static bool IsDispatch(FarmStation station) => station != null &&
            (station.kind == FarmStationKind.TractorDispatch || station.kind == FarmStationKind.HarvesterDispatch);

        void Interact()
        {
            if (!IsDispatch(FocusStation) && actors != null && actors.TryInteract(this))
            {
                CancelSwing();
                SyncPitch();
                fallVelocity = 0;
                inputDelay = .22f;
                return;
            }
            if (FocusStation == null)
                return;
            ActiveStation = FocusStation;
            SetCursor(false);
        }

        public void ClosePanel()
        {
            ActiveStation = null;
            inputDelay = .22f;
            SetCursor(!Paused && !BagOpen);
        }

        public void CloseBag()
        {
            BagOpen = false;
            inputDelay = .22f;
            SetCursor(!Paused && ActiveStation == null);
        }

        public void TogglePause()
        {
            Paused = !Paused;
            Time.timeScale = Paused ? 0 : 1;
            inputDelay = .22f;
            SetCursor(!Paused && ActiveStation == null && !BagOpen);
        }

        void OnApplicationFocus(bool focused)
        {
            if (initialized && focused)
                SetCursor(!AtMainMenu && !Paused && ActiveStation == null && !BagOpen);
        }

        void OnDestroy()
        {
            ReleaseCropMaterials();
            if (activeInput != null)
                Destroy(activeInput);
            if (Paused || AtMainMenu)
                Time.timeScale = 1;
        }

        static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Swing(bool attack, float dt)
        {
            attackTimer = Mathf.Max(0, attackTimer - dt);
            inputDelay = Mathf.Max(0, inputDelay - dt);
            float duration = Mathf.Max(.08f, swingDuration);
            float hitTime = duration * (1 - swingHitPoint);
            if (swingRemaining > 0)
            {
                swingRemaining = Mathf.Max(0, swingRemaining - dt);
                if (pendingHit && swingRemaining <= hitTime)
                {
                    pendingHit = false;
                    HarvestAhead(swingStats);
                }
                if (heldTool != null)
                {
                    float arc = Mathf.Sin((1 - swingRemaining / duration) * Mathf.PI);
                    heldTool.localPosition = toolRestPosition + new Vector3(-.25f, -.12f, .14f) * arc;
                    heldTool.localRotation = toolRestRotation * Quaternion.Euler(-32 * arc, -47 * arc, 24 * arc);
                }
            }

            if (!attack || attackTimer > 0 || inputDelay > 0 || pendingHit || Cursor.lockState != CursorLockMode.Locked)
                return;
            swingStats = equipment[equippedTool].stats;
            attackTimer = Mathf.Max(.08f, swingStats.attackCooldown);
            swingRemaining = duration;
            pendingHit = true;
            effects.Swish();
        }

        void CancelSwing()
        {
            pendingHit = false;
            swingRemaining = 0;
            if (heldTool != null)
                heldTool.SetLocalPositionAndRotation(toolRestPosition, toolRestRotation);
        }

        void HarvestAhead(HarvestLevelStats stats)
        {
            candidates.Clear();
            var origin = player.position;
            var field = Field;
            float size = field.cellSize;
            Vector3 local = field.origin.InverseTransformPoint(origin) / size;
            Vector3 facing = field.origin.InverseTransformDirection(player.forward);
            bool alongX = Mathf.Abs(facing.x) > Mathf.Abs(facing.z);
            int sign = (alongX ? facing.x : facing.z) >= 0 ? 1 : -1;
            float depth = alongX ? local.x : local.z;
            float lateral = alongX ? local.z : local.x;
            int firstDepth = Mathf.CeilToInt(depth * sign - .02f / size) * sign;
            int firstLateral = Mathf.RoundToInt(lateral - (stats.widthCells - 1) * .5f);
            for (int forwardCell = 0; forwardCell < stats.depthCells; forwardCell++)
            for (int sideCell = 0; sideCell < stats.widthCells; sideCell++)
            {
                int forwardCoordinate = firstDepth + forwardCell * sign;
                int sideCoordinate = firstLateral + sideCell;
                var coordinate = alongX ? new Vector2Int(forwardCoordinate, sideCoordinate)
                    : new Vector2Int(sideCoordinate, forwardCoordinate);
                if (!fieldGrid.TryGetValue(coordinate, out var cell) || !cell.Ready)
                    continue;
                Vector3 offset = cell.Position - origin;
                if (Mathf.Abs(offset.y) > 1.8f || Mathf.Abs(forwardCoordinate - depth) * size > stats.reachMeters)
                    continue;
                candidates.Add(cell);
            }

            candidates.Sort((a, b) => CompareCells(a, b, origin));
            int harvested = 0;
            foreach (var cell in candidates)
            {
                if (harvested >= stats.maxHarvestCells)
                    break;
                var basePoint = cell.Position + Vector3.up * .42f;
                if (Blocked(playerCamera.transform.position, basePoint))
                    continue;
                if (!TryHarvest(cell, bag, stats.itemsPerCell))
                {
                    Notify("가방이 가득 찼습니다. 수확물을 직판장에 맡겨 주세요.");
                    break;
                }
                harvested++;
                if (harvested <= 5)
                    effects.Harvest(basePoint);
            }
            if (harvested > 0)
                effects.Confirm();
        }

        bool Blocked(Vector3 start, Vector3 end, Transform target = null)
        {
            Vector3 delta = end - start;
            float distance = delta.magnitude;
            if (distance < .05f)
                return false;
            int hits = Physics.RaycastNonAlloc(start, delta / distance, rayHits, distance - .04f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var hit = rayHits[i].transform;
                if (hit == null || hit == player || hit.IsChildOf(player))
                    continue;
                if (target != null && (hit == target || hit.IsChildOf(target)))
                    continue;
                return true;
            }
            return false;
        }

        static int CompareCells(FarmCell a, FarmCell b, Vector3 origin)
        {
            int distance = (a.Position - origin).sqrMagnitude.CompareTo((b.Position - origin).sqrMagnitude);
            if (distance != 0) return distance;
            int column = a.X.CompareTo(b.X);
            if (column != 0) return column;
            int row = a.Z.CompareTo(b.Z);
            return row != 0 ? row : a.PlotIndex.CompareTo(b.PlotIndex);
        }

        public void Notify(string message)
        {
            Notice = message;
            NoticeUntil = Time.unscaledTime + 3.6f;
        }

        public void MarkDirty() => dirty = true;

        public void Restart()
        {
            if (!HasSavedFarm)
                return;
            ReloadFarm(true);
        }

        void ReloadFarm(bool playAfterReload)
        {
            enterGameAfterReload = playAfterReload;
            reloading = true;
            Time.timeScale = 1;
            string scene = SceneManager.GetSceneByName(MainSceneName).isLoaded ? MainSceneName : gameObject.scene.name;
            SceneManager.LoadScene(scene);
        }

        public void OpenMainMenu()
        {
            if (!SceneManager.GetSceneByName(MainSceneName).isLoaded)
                SceneManager.LoadSceneAsync(MainSceneName, LoadSceneMode.Additive);
            AtMainMenu = true;
            Paused = false;
            ActiveStation = null;
            BagOpen = false;
            CancelSwing();
            Time.timeScale = 0;
            SetMenuCamera(true);
            SetCursor(false);
        }

        public void StartGame()
        {
            AtMainMenu = false;
            startedGameplay = true;
            Time.timeScale = 1;
            inputDelay = .22f;
            SetMenuCamera(false);
            SetCursor(true);
        }

        void SetMenuCamera(bool menu)
        {
            if (menu && mainMenuCamera == null)
            {
                mainMenuCamera = new GameObject("Farm Top View", typeof(Camera)).GetComponent<Camera>();
                mainMenuCamera.transform.SetParent(transform, false);
                mainMenuCamera.transform.SetPositionAndRotation(spawnPosition + new Vector3(-20, 42, 64),
                    Quaternion.Euler(90, 0, 0));
                mainMenuCamera.orthographic = true;
                mainMenuCamera.orthographicSize = 88;
                mainMenuCamera.farClipPlane = 90;
            }
            if (mainMenuCamera != null)
            {
                int cloudLayer = FarmCloudDrift.RenderLayer;
                if (menu && cloudLayer >= 0)
                    mainMenuCamera.cullingMask &= ~(1 << cloudLayer);
                mainMenuCamera.enabled = menu;
            }
            playerCamera.enabled = !menu;
        }

        public void Quit()
        {
            WriteSave(false);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
