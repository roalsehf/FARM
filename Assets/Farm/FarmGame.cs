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
        [Header("Scene")]
        public Transform player;
        public Camera playerCamera;
        public Transform heldTool;
        public FarmPlot[] plots;
        public FarmCrop[] crops;
        public FarmStation[] stations;
        public InputActionAsset playerActions;

        [Header("Rules")]
        [Min(1)] public int bagCapacity = 160;
        [Min(0)] public int startingMoney;
        [Min(0)] public float resetCooldownSeconds = 60;
        [Min(1)] public float walkSpeed = 4.9f, runSpeed = 7.1f;
        [Min(.01f)] public float mouseSensitivity = .125f;
        public EquipmentConfig[] equipment = EquipmentConfig.Defaults();

        public FarmStation ActiveStation { get; private set; }
        public FarmStation FocusStation { get; private set; }
        public string FocusExtra { get; private set; }
        public int Money { get; private set; }
        public int RemainingCells { get; private set; }
        public int TotalCells => cells.Count;
        public int BagCount => bag?.Count ?? 0;
        public int BagCapacity => bagCapacity;
        public int HandStock => handDepot.Count;
        public int VehicleStock => vehicleDepot.Count;
        public int OwnedPlots { get; private set; }
        public int ToolLevel => levels?[equippedTool] ?? 0;
        public string ToolName => equipment[equippedTool].displayName;
        public string Notice { get; private set; }
        public float NoticeUntil { get; private set; }
        public float ResetRemaining { get; private set; }
        public bool Paused { get; private set; }
        public bool IsDriving => actors != null && actors.IsDriving;
        public string DrivingStatus => actors != null ? actors.DrivingStatus : "";
        public bool CanReset => ResetRemaining <= 0 || (TotalCells > 0 && RemainingCells == 0);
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
        bool[] unlocked;
        string[] planted;
        string[] pendingCrop;
        int[] levels;
        int equippedTool;
        Vector3 spawnPosition, toolRestPosition;
        Quaternion spawnRotation, toolRestRotation;
        float pitch, fallVelocity, attackTimer, inputDelay, nextAutoSave;
        float swingRemaining;
        bool pendingHit, dirty, reloading, initialized;
        HarvestLevelStats swingStats;
        InputActionAsset activeInput;
        InputAction moveAction, lookAction, attackAction, interactAction, sprintAction, jumpAction;

        void Awake()
        {
            if (player == null || playerCamera == null || plots == null || plots.Length == 0 ||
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
            if (equipment == null || equipment.Length == 0)
                equipment = EquipmentConfig.Defaults();

            bag = new FarmStock(bagCapacity);
            unlocked = new bool[plots.Length];
            planted = new string[plots.Length];
            pendingCrop = new string[plots.Length];
            levels = new int[equipment.Length];
            Array.Fill(levels, -1);
            levels[0] = 0;
            Money = startingMoney;
            for (int i = 0; i < plots.Length; i++)
            {
                unlocked[i] = i == 0 || plots[i].cost == 0;
                planted[i] = plots[i].cropId;
            }

            var save = ReadSave();
            ApplySave(save);
            for (int i = 0; i < plots.Length; i++)
            {
                if (unlocked[i])
                    OwnedPlots++;
                SetPlotAvailability(plots[i], unlocked[i]);
            }
            BuildCells();
            if (actors != null)
                actors.ImportState(this, save?.actors);
            ConfigureInput();
            SyncPitch();
            nextAutoSave = Time.unscaledTime + 8f;
            initialized = true;
            SetCursor(true);
            if (save == null)
                Notify("들녘 농장에 오신 것을 환영합니다");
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
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard?.escapeKey.wasPressedThisFrame == true)
            {
                if (ActiveStation != null)
                    ClosePanel();
                else
                    TogglePause();
                return;
            }

            if (keyboard?.f5Key.wasPressedThisFrame == true)
                Save();
            if (Paused)
                return;

            float dt = Time.deltaTime;
            if (ResetRemaining > 0)
                ResetRemaining = Mathf.Max(0, ResetRemaining - dt);
            if (AutoResetEnabled && CanReset)
                ResetFarm();

            bool panelOpen = ActiveStation != null;
            Vector2 move = panelOpen ? Vector2.zero : moveAction?.ReadValue<Vector2>() ?? ReadMove(keyboard);
            Vector2 look = panelOpen ? Vector2.zero : lookAction?.ReadValue<Vector2>() ?? mouse?.delta.ReadValue() ?? Vector2.zero;
            actors?.Tick(this, dt, move, look);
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
                float speed = sprint ? runSpeed : walkSpeed;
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
        }

        void Interact()
        {
            if (actors != null && actors.TryInteract(this))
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
            SetCursor(!Paused);
        }

        public void TogglePause()
        {
            Paused = !Paused;
            Time.timeScale = Paused ? 0 : 1;
            inputDelay = .22f;
            SetCursor(!Paused && ActiveStation == null);
        }

        void OnApplicationFocus(bool focused)
        {
            if (initialized && focused)
                SetCursor(!Paused && ActiveStation == null);
        }

        void OnDestroy()
        {
            if (activeInput != null)
                Destroy(activeInput);
            if (Paused)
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
            const float duration = .34f;
            const float hitTime = .22f;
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
            swingStats = equipment[equippedTool].GetStats(ToolLevel);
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
            var forward = player.forward;
            var right = player.right;
            foreach (var cell in cells)
            {
                if (!cell.Ready)
                    continue;
                Vector3 offset = cell.Position - origin;
                if (Mathf.Abs(offset.y) > 1.8f)
                    continue;
                float size = plots[cell.PlotIndex].cellSize;
                float depth = Vector3.Dot(offset, forward);
                if (depth < -.02f || depth > Mathf.Min(stats.reachMeters, stats.depthCells * size + .42f))
                    continue;
                if (Mathf.Abs(Vector3.Dot(offset, right)) > stats.widthCells * size * .5f + .09f)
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
            reloading = true;
            Time.timeScale = 1;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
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
