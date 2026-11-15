using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace GridFarm
{
    public sealed partial class FarmActors
    {
        private const int WorkerLimit = 3;
        private const float WorkerScale = 1f / 1.5f;
        private static readonly string[] WorkerNames = { "민수", "지은", "다현" };
        private static readonly int WalkSpeed = Animator.StringToHash("Speed_f");
        private static readonly int Grounded = Animator.StringToHash("Grounded");

        [Header("주민 고용·작업 성능")]
        [SerializeField, Min(0), Tooltip("첫 주민을 고용하는 비용(G)입니다.")]
        private int workerHireBasePrice = 225;
        [SerializeField, Min(0), Tooltip("이미 고용한 주민 한 명당 추가되는 비용(G)입니다.")]
        private int workerHirePriceIncrement = 180;
        [SerializeField] private WorkerSettings workerSettings = new WorkerSettings(2.5f, .9f, 1, 1, 80);

        private int WorkerHirePrice(int hiredCount) => workerHireBasePrice + hiredCount * workerHirePriceIncrement;

        private void EnsureNavigation()
        {
            if (navigation == null)
                navigation = FindFirstObjectByType<NavMeshSurface>();
            if (navigation == null || navigation.navMeshData != null)
                return;

            navigation.layerMask &= ~(1 << 2);
            navigation.BuildNavMesh();
        }

        private IEnumerable<FarmOption> WorkerOptions(FarmGame game)
        {
            if (workers.Count < WorkerLimit)
            {
                int slot = workers.Count;
                int price = WorkerHirePrice(slot);
                yield return new FarmOption
                {
                    Title = $"주민 고용 · {WorkerNames[slot]}",
                    Detail = "가까운 작물을 수확하고 판매소로 운반해 두 적재함의 작물을 함께 판매합니다.",
                    ActionLabel = $"{price:N0} G · 고용",
                    Enabled = game.Money >= price && workerPrefab != null && workerSpawn != null,
                    Execute = () => HireWorker(game, slot)
                };
            }

            foreach (var worker in workers)
            {
                yield return new FarmOption
                {
                    Title = WorkerNames[worker.State.id],
                    Detail = $"{WorkerActivity(worker)} · 가방 {worker.State.stock.Count}/{worker.State.stock.Capacity} · 칸당 {workerSettings.ItemsPerCell}개",
                    ActionLabel = "고용됨",
                    Enabled = false
                };
            }
        }

        private static string WorkerActivity(Worker worker)
        {
            if (worker.Delivering)
                return "운반 중";
            return worker.Target != null ? "수확 중" : "대기 중";
        }

        private void HireWorker(FarmGame game, int slot)
        {
            int price = WorkerHirePrice(slot);
            if (workers.Count != slot || slot >= WorkerLimit || workerPrefab == null || workerSpawn == null || game.Money < price)
                return;

            EnsureNavigation();
            Vector3 start = WorkerSpawnPosition(workers.Count);
            if (!NavMesh.SamplePosition(start, out var hit, 6f, NavMesh.AllAreas))
            {
                game.Notify("주민이 이동할 수 있는 길을 찾지 못했습니다.");
                return;
            }

            if (!game.Spend(price))
                return;

            int id = workers.Count;
            CreateWorker(new WorkerState { id = id, position = hit.position, yaw = workerSpawn.eulerAngles.y });
            game.Notify($"{WorkerNames[id]} 님이 농장에 합류했습니다.");
            game.MarkDirty();
        }

        private Vector3 WorkerSpawnPosition(int id) => workerSpawn.position + workerSpawn.right * (id * 0.8f);

        private void RestoreWorker(WorkerState state, bool movedLayout)
        {
            if (workerSpawn != null && (movedLayout ||
                !NavMesh.SamplePosition(state.position, out _, 2f, NavMesh.AllAreas)))
            {
                state.position = WorkerSpawnPosition(state.id);
                state.yaw = workerSpawn.eulerAngles.y;
            }
            CreateWorker(state);
        }

        private void CreateWorker(WorkerState state)
        {
            if (workerPrefab == null || state.id < 0 || state.id >= WorkerLimit || workers.Exists(worker => worker.State.id == state.id))
                return;

            var body = new GameObject($"주민 · {WorkerNames[state.id]}").transform;
            body.SetParent(transform);
            Vector3 start = state.position;
            if (NavMesh.SamplePosition(start, out var hit, 8f, NavMesh.AllAreas))
                start = hit.position;
            body.SetPositionAndRotation(start, Quaternion.Euler(0, state.yaw, 0));

            int variant = state.id - 1;
            GameObject prefab = workerPrefab;
            if (variant >= 0 && variant < workerVariants.Length && workerVariants[variant] != null)
                prefab = workerVariants[variant];
            var visual = Instantiate(prefab, body).transform;
            visual.localScale *= WorkerScale;
            var animator = visual.GetComponentInChildren<Animator>();
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.applyRootMotion = false;
                animator.SetBool(Grounded, true);
            }

            var agent = body.gameObject.AddComponent<NavMeshAgent>();
            agent.radius = 0.26f * WorkerScale;
            agent.height = 1.7f * WorkerScale;
            agent.angularSpeed = 600f;
            agent.acceleration = 10f;
            agent.stoppingDistance = 0.28f;
            agent.avoidancePriority = 30 + state.id * 10;
            if (navigation != null)
                agent.agentTypeID = navigation.agentTypeID;

            state.stock ??= new FarmStock();
            state.stock.SetCapacity(workerSettings.Capacity);
            agent.speed = workerSettings.moveSpeed;
            workers.Add(new Worker(state, body, visual, agent, animator));
        }

        private void TickWorkers(FarmGame game, float deltaTime)
        {
            foreach (var worker in workers)
            {
                if (!worker.Agent.isOnNavMesh)
                    continue;

                worker.NextAction -= deltaTime;
                worker.NextSearch -= deltaTime;
                worker.Gesture = Mathf.MoveTowards(worker.Gesture, 0, deltaTime * 3.4f);
                worker.Visual.localRotation = Quaternion.Euler(Mathf.Sin(worker.Gesture * Mathf.PI) * 13f, 0, 0);
                if (worker.Animator != null && worker.Animator.runtimeAnimatorController != null)
                    worker.Animator.SetFloat(WalkSpeed, worker.Agent.velocity.sqrMagnitude > 0.15f ? 0.38f : 0f, 0.12f, deltaTime);

                if (worker.Delivering || worker.State.stock.Count > worker.State.stock.Capacity - workerSettings.ItemsPerCell)
                {
                    Deliver(game, worker);
                    continue;
                }

                if (worker.Target != null && !worker.Target.Ready)
                {
                    worker.Target = null;
                    worker.Agent.ResetPath();
                }
                if (worker.Target == null && worker.NextSearch <= 0)
                {
                    worker.NextSearch = 0.35f;
                    SelectCrop(game, worker);
                    if (worker.Target == null && HasItemsToSell(game, worker))
                        Deliver(game, worker);
                }
                if (worker.Target == null || worker.Agent.pathPending)
                    continue;

                if (worker.Agent.pathStatus != NavMeshPathStatus.PathComplete)
                {
                    worker.Target = null;
                    continue;
                }
                if (worker.NextAction <= 0 && HorizontalDistanceSquared(worker.Body.position, worker.Target.Position) < 0.82f * 0.82f)
                    HarvestWorkerCrop(game, worker);
            }
        }

        private static bool HasItemsToSell(FarmGame game, Worker worker)
        {
            return worker.State.stock.Count > 0 || game.handDepot.Count > 0 || game.vehicleDepot.Count > 0;
        }

        private void SelectCrop(FarmGame game, Worker worker)
        {
            float bestDistance = float.MaxValue;
            Vector3 destination = default;
            foreach (var cell in game.ReadyCells)
            {
                if (!cell.Ready)
                    continue;

                float distance = HorizontalDistanceSquared(cell.Position, worker.Body.position);
                if (distance >= bestDistance || IsReserved(cell, worker) ||
                    !NavMesh.SamplePosition(cell.Position, out var hit, 0.53f, NavMesh.AllAreas) ||
                    !worker.Agent.CalculatePath(hit.position, worker.Path) || worker.Path.status != NavMeshPathStatus.PathComplete)
                    continue;

                bestDistance = distance;
                destination = hit.position;
                worker.Target = cell;
            }
            if (worker.Target != null)
                worker.Agent.SetDestination(destination);
        }

        private bool IsReserved(FarmCell cell, Worker current)
        {
            foreach (var worker in workers)
            {
                if (worker != current && worker.Target == cell)
                    return true;
            }
            return false;
        }

        private void HarvestWorkerCrop(FarmGame game, Worker worker)
        {
            var target = worker.Target;
            worker.Target = null;
            worker.Agent.ResetPath();
            worker.NextAction = workerSettings.harvestInterval;
            worker.NextSearch = 0;

            if (!game.TryHarvest(target, worker.State.stock, workerSettings.ItemsPerCell))
                return;

            worker.Gesture = 1;
            int remaining = workerSettings.cellsPerAction - 1;
            if (remaining <= 0)
                return;

            foreach (var cell in game.ReadyCells)
            {
                if (!cell.Ready || IsReserved(cell, worker) ||
                    HorizontalDistanceSquared(cell.Position, target.Position) > 1.45f * 1.45f ||
                    !game.TryHarvest(cell, worker.State.stock, workerSettings.ItemsPerCell))
                    continue;
                if (--remaining == 0)
                    break;
            }
        }

        private void Deliver(FarmGame game, Worker worker)
        {
            var station = workerDepot != null ? workerDepot : FindStation(game, FarmStationKind.Sale);
            if (station == null)
                return;

            worker.Target = null;
            if (!worker.Delivering)
            {
                worker.Delivering = true;
                worker.NextSearch = 0;
            }
            if (!NavMesh.SamplePosition(station.position, out var hit, 3f, NavMesh.AllAreas))
                return;

            if (HorizontalDistanceSquared(worker.Body.position, hit.position) > 0.8f * 0.8f)
            {
                if (worker.NextSearch <= 0)
                {
                    worker.NextSearch = 0.8f;
                    worker.Agent.SetDestination(hit.position);
                }
                return;
            }

            worker.Agent.ResetPath();
            worker.Delivering = false;
            worker.NextSearch = 0;
            int deposited = worker.State.stock.TransferTo(game.handDepot);
            int sale = game.SellDepots();
            if (deposited > 0 || sale > 0)
                game.MarkDirty();
        }

        private static float HorizontalDistanceSquared(Vector3 first, Vector3 second)
        {
            float x = first.x - second.x;
            float z = first.z - second.z;
            return x * x + z * z;
        }

        [Serializable]
        private struct WorkerSettings
        {
            [Min(.1f), Tooltip("주민의 이동 속도(m/s)입니다.")] public float moveSpeed;
            [Min(.05f), Tooltip("수확 동작 사이의 시간(초)입니다.")] public float harvestInterval;
            [Min(1), Tooltip("한 번에 수확할 수 있는 칸 수입니다.")] public int cellsPerAction;
            [Min(1), Tooltip("한 칸에서 얻는 작물 수입니다.")] public int itemsPerCell;
            [Min(1), Tooltip("판매소로 한 번에 운반할 수 있는 작물 수입니다.")] public int capacity;

            public int Capacity => Mathf.Max(1, capacity);
            public int ItemsPerCell => Mathf.Clamp(itemsPerCell, 1, Capacity);

            public WorkerSettings(float speed, float interval, int cells, int items, int bag)
            {
                moveSpeed = speed;
                harvestInterval = interval;
                cellsPerAction = cells;
                itemsPerCell = items;
                capacity = bag;
            }
        }

        private sealed class Worker
        {
            public readonly WorkerState State;
            public readonly Transform Body;
            public readonly Transform Visual;
            public readonly NavMeshAgent Agent;
            public readonly Animator Animator;
            public readonly NavMeshPath Path = new NavMeshPath();
            public FarmCell Target;
            public float NextAction;
            public float NextSearch;
            public float Gesture;

            public bool Delivering
            {
                get => State.delivering;
                set => State.delivering = value;
            }

            public Worker(WorkerState state, Transform body, Transform visual, NavMeshAgent agent, Animator animator)
            {
                State = state;
                Body = body;
                Visual = visual;
                Agent = agent;
                Animator = animator;
            }
        }
    }
}
