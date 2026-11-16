using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GridFarm
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Grid Farm/농작물 자동 적재 구역")]
    public sealed class FarmDepositZone : MonoBehaviour
    {
        [Header("자동 적재 구역")]
        public FarmGame farm;
        [Tooltip("날아오는 작물이 도착하는 위치입니다. 판매소의 수레나 상자에 맞춰 놓으세요.")]
        public Transform intake;
        [Min(.25f), Tooltip("플레이어가 적재를 시작하는 원의 반지름(m)입니다.")]
        public float radius = 1.35f;
        [Min(.05f), Tooltip("원과 플레이어 발 사이에 허용되는 높이 차(m)입니다.")]
        public float heightTolerance = .7f;

        [Header("작물 이동 연출")]
        [Min(.1f), Tooltip("적재를 시작할 때 초당 옮기는 작물 수입니다.")]
        public float startingRate = 2;
        [Min(.1f), Tooltip("원 안에 머무르는 매초 초당 적재량에 더하는 값입니다.")]
        public float rateGainPerSecond = 12;
        [Min(.1f), Tooltip("작물이 플레이어에서 적재소까지 이동하는 시간(초)입니다.")]
        public float flightDuration = .52f;
        [Min(0), Tooltip("작물 이동 경로의 포물선 높이(m)입니다.")]
        public float flightArcHeight = .48f;
        [Min(.04f), Tooltip("이동 중인 작물 모델의 최대 크기(m)입니다.")]
        public float flyingCropSize = .32f;
        [Range(1, 48), Tooltip("동시에 화면에 나타날 수 있는 작물 모델 수입니다.")]
        public int maxVisibleCrops = 24;

        [Header("바닥 표시")]
        public Shader markerShader;
        [SerializeField] MeshRenderer ringRenderer;
        [Min(.005f), Tooltip("지면과 원 표시의 간격(m)입니다.")]
        public float markerHeight = .065f;
        public Color idleColor = new(.20f, .90f, .65f, .85f);
        public Color loadingColor = new(1f, .80f, .32f, 1f);

        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int ActivityId = Shader.PropertyToID("_Activity");
        static readonly int PhaseId = Shader.PropertyToID("_Phase");

        struct Flight
        {
            public Transform visual;
            public Vector3 start, end, scale;
            public Quaternion rotation;
            public float elapsed, duration;
        }

        readonly List<Flight> flights = new();
        GameObject marker;
        Mesh markerMesh;
        Material markerMaterial;
        MaterialPropertyBlock ringProperties;
        float loadingTime, markerActivity;
        double loadingCredit;

        public bool Contains(Vector3 position)
        {
            Vector3 offset = transform.InverseTransformPoint(position);
            float effectiveRadius = Mathf.Max(.25f, radius);
            return Mathf.Abs(offset.y) <= heightTolerance &&
                offset.x * offset.x + offset.z * offset.z <= effectiveRadius * effectiveRadius;
        }

        void OnEnable() => DrawMarker(0, 0);

        void LateUpdate()
        {
            bool playing = Application.IsPlaying(gameObject);
            if (playing && farm != null)
            {
                float dt = Time.deltaTime;
                AnimateFlights(dt);
                bool inside = !farm.IsDriving && farm.player != null && Contains(farm.player.position);
                bool loading = inside && !farm.Paused && !farm.AtMainMenu && farm.BagCount > 0;
                if (loading)
                    LoadCrops(dt);
                else if (!inside)
                {
                    loadingTime = 0;
                    loadingCredit = 0;
                }
                markerActivity = Mathf.MoveTowards(markerActivity, loading || flights.Count > 0 ? 1 : 0, dt * 7);
            }
            DrawMarker(playing ? markerActivity : 0, playing ? Time.time : 0);
        }

        void LoadCrops(float dt)
        {
            float baseRate = Mathf.Max(.1f, startingRate);
            float gain = Mathf.Max(.1f, rateGainPerSecond);
            loadingCredit += dt * (baseRate + gain * (loadingTime + dt * .5f));
            loadingTime += dt;
            int available = (int)System.Math.Min(loadingCredit, farm.BagCount);
            float speed = baseRate + gain * loadingTime;
            float duration = Mathf.Max(.08f, flightDuration * Mathf.Sqrt(baseRate / speed));
            while (available > 0)
            {
                int moved = farm.DepositHandCrops(available, out string cropId);
                if (moved == 0)
                {
                    loadingCredit = 0;
                    break;
                }
                available -= moved;
                loadingCredit -= moved;
                LaunchCrops(cropId, moved, duration);
            }
            if (farm.BagCount == 0)
                loadingCredit = 0;
        }

        void LaunchCrops(string cropId, int moved, float duration)
        {
            GameObject prefab = null;
            foreach (var crop in farm.crops)
            {
                if (crop != null && crop.id == cropId)
                {
                    prefab = crop.visual;
                    break;
                }
            }
            if (prefab == null)
                return;

            int visible = Mathf.Min(moved, Mathf.Max(0, maxVisibleCrops - flights.Count));
            Vector3 destination = intake != null ? intake.position : transform.position + transform.forward * 1.7f + Vector3.up;
            Vector3 fromPlayer = farm.player.position + Vector3.up * 1.12f;
            Vector3 travel = destination - fromPlayer;
            travel.y = 0;
            Vector3 direction = travel.sqrMagnitude > .01f ? travel.normalized : farm.player.forward;
            Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
            fromPlayer += direction * .52f;

            for (int i = 0; i < visible; i++)
            {
                float spread = visible > 1 ? i / (float)(visible - 1) * 2 - 1 : 0;
                Vector3 start = fromPlayer + right * (spread * .27f);
                Quaternion rotation = Quaternion.Euler(18 + spread * 16, i * 65f, spread * 25);
                var visual = Instantiate(prefab, start, Quaternion.identity, transform).transform;
                visual.name = "적재 중 · " + cropId;
                foreach (var collider in visual.GetComponentsInChildren<Collider>())
                    collider.enabled = false;
                foreach (var body in visual.GetComponentsInChildren<Rigidbody>())
                    body.isKinematic = true;
                var renderers = visual.GetComponentsInChildren<Renderer>();
                if (renderers.Length != 0)
                {
                    var bounds = renderers[0].bounds;
                    foreach (var renderer in renderers)
                    {
                        bounds.Encapsulate(renderer.bounds);
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    float span = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                    visual.localScale *= flyingCropSize / Mathf.Max(.01f, span);
                }
                visual.rotation = rotation;
                visual.gameObject.SetActive(false);
                flights.Add(new Flight
                {
                    visual = visual, start = start, end = destination + right * (spread * .06f),
                    scale = visual.localScale, rotation = rotation, elapsed = -.032f * i, duration = duration
                });
            }
        }

        void AnimateFlights(float dt)
        {
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                Flight flight = flights[i];
                flight.elapsed += dt;
                if (flight.visual == null || flight.elapsed >= flight.duration)
                {
                    if (flight.visual != null)
                        Destroy(flight.visual.gameObject);
                    flights.RemoveAt(i);
                    continue;
                }
                flights[i] = flight;
                if (flight.elapsed < 0)
                    continue;

                if (!flight.visual.gameObject.activeSelf)
                    flight.visual.gameObject.SetActive(true);
                float t = flight.elapsed / flight.duration;
                Vector3 position = Vector3.Lerp(flight.start, flight.end, t);
                position.y += flightArcHeight * 4 * t * (1 - t);
                flight.visual.SetPositionAndRotation(position, flight.rotation * Quaternion.Euler(t * 130, t * 175, 0));
                flight.visual.localScale = flight.scale * (1 - Mathf.SmoothStep(0, .82f, Mathf.InverseLerp(.7f, 1, t)));
            }
        }

        void DrawMarker(float activity, float phase)
        {
            if (ringRenderer != null)
            {
                ringRenderer.transform.localPosition = Vector3.up * markerHeight;
                float diameter = Mathf.Max(.25f, radius) * 2;
                ringRenderer.transform.localScale = new Vector3(diameter, diameter, 1);
                ringProperties ??= new MaterialPropertyBlock();
                ringRenderer.GetPropertyBlock(ringProperties);
                ringProperties.SetColor(TintId, Color.Lerp(idleColor, loadingColor, activity));
                ringProperties.SetFloat(ActivityId, activity);
                ringProperties.SetFloat(PhaseId, phase);
                ringRenderer.SetPropertyBlock(ringProperties);
                return;
            }

            Shader shader = markerShader != null ? markerShader : Shader.Find("Grid Farm/Deposit Zone");
            if (shader == null || !shader.isSupported)
                return;
            if (marker == null || markerMaterial == null || markerMaterial.shader != shader)
            {
                ReleaseMarker();
                CreateMarker(shader);
            }

            float size = Mathf.Max(.25f, radius);
            marker.transform.localPosition = Vector3.up * markerHeight;
            marker.transform.localScale = new Vector3(size, 1, size);
            markerMaterial.SetColor(TintId, Color.Lerp(idleColor, loadingColor, activity));
            markerMaterial.SetFloat(ActivityId, activity);
            markerMaterial.SetFloat(PhaseId, phase);
        }

        void CreateMarker(Shader shader)
        {
            marker = new GameObject("자동 적재 원형 표시") { hideFlags = HideFlags.HideAndDontSave, layer = gameObject.layer };
            marker.transform.SetParent(transform, false);
            markerMesh = new Mesh { name = "Deposit ring plane", hideFlags = HideFlags.HideAndDontSave };
            markerMesh.vertices = new[]
            {
                new Vector3(-1, 0, -1), new Vector3(1, 0, -1),
                new Vector3(-1, 0, 1), new Vector3(1, 0, 1)
            };
            markerMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            markerMesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            markerMesh.bounds = new Bounds(Vector3.zero, new Vector3(2, .02f, 2));
            marker.AddComponent<MeshFilter>().sharedMesh = markerMesh;
            var renderer = marker.AddComponent<MeshRenderer>();
            markerMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            renderer.sharedMaterial = markerMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        void OnDisable()
        {
            foreach (Flight flight in flights)
            {
                if (flight.visual != null)
                    Release(flight.visual.gameObject);
            }
            flights.Clear();
            loadingTime = markerActivity = 0;
            loadingCredit = 0;
            ReleaseMarker();
            if (ringRenderer != null)
                ringRenderer.SetPropertyBlock(null);
        }

        void ReleaseMarker()
        {
            Release(marker);
            Release(markerMesh);
            Release(markerMaterial);
            marker = null;
            markerMesh = null;
            markerMaterial = null;
        }

        static void Release(Object instance)
        {
            if (instance == null)
                return;
            if (Application.isPlaying)
                Destroy(instance);
            else
                DestroyImmediate(instance);
        }

        void OnDrawGizmosSelected()
        {
            if (intake == null)
                return;
            Gizmos.color = loadingColor;
            Gizmos.DrawLine(transform.position, intake.position);
            Gizmos.DrawWireSphere(intake.position, .13f);
        }
    }
}
