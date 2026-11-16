using System;
using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GridFarm
{
    public sealed partial class FarmSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/FarmScene.unity";
        private const string ArtPath = "Assets/Farm/Scene Art";
        private const string PrefabRoot = "Assets/SimpleFarm/Prefabs";
        private const string Buildings = "Buildings";
        private const string Props = "Props";
        private const string Environment = "Environment";
        private const string Characters = "Characters";
        private const string Vehicles = "Vehicles";

        private readonly Dictionary<string, GameObject> prefabs = new();
        private readonly HashSet<string> usedPrefabs = new();
        private readonly List<FarmStation> stations = new();
        private readonly List<FarmPlot> plots = new();
        private readonly System.Random random = new(2817);

        private Material turf;
        private Material verge;
        private Material road;
        private Material roadLight;
        private Material soil;
        private Material soilDark;
        private Material slate;
        private Material ink;
        private Material timber;
        private Material honey;
        private Material teal;
        private Material rust;
        private int prefabInstances;
        private int geometryInstances;

        public static void Build()
        {
            if (!Application.isBatchMode)
            {
                if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("농장 씬 다시 만들기",
                    "FarmScene을 기본 배치로 다시 만듭니다. 이 씬에 직접 추가한 배치는 덮어씁니다.", "다시 만들기", "취소"))
                    return;
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
            }

            new FarmSceneBuilder().CreateScene();
        }

        private void CreateScene()
        {
            Directory.CreateDirectory(ArtPath);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "FarmScene";
            CreatePalette();
            CreateLighting();
            Transform land = Root("01 지면·도로");
            CreateGround(land);
            var ground = land.Find("공용 지면").GetComponent<Collider>().bounds;
            FarmScenePresentation.PlantBoundaryTrees(land, ground);
            FarmScenePresentation.PlaceClouds(land, ground);
            CreateServiceHub(Root("02 입구·핵심 시설"));
            CreateVehicleFacilities(Root("03 농기계 출고·하역"));
            CreateFields(Root("04 농지·순차 확장"));

            Transform systems = Root("05 게임 시스템");
            FarmGame farm = systems.gameObject.AddComponent<FarmGame>();
            FarmScenePresentation.InstallUi(systems.gameObject.AddComponent<FarmUI>());
            FarmActors actors = systems.gameObject.AddComponent<FarmActors>();
            SetUpActors(actors, systems);
            CreatePlayer(farm);
            FarmScenePresentation.InstallMainMenuCamera(farm, ground);
            farm.plots = plots.ToArray();
            farm.stations = stations.ToArray();
            farm.crops = new[]
            {
                Crop("wheat", "밀", 3, 30, 0, "Env_Plant_Maze", 0.86f),
                Crop("carrot", "당근", 5, 130, 1, "Env_Plant_Carrot", 0.48f),
                Crop("cabbage", "양배추", 8, 390, 2, "Env_Plant_Cabbage", 0.58f),
                Crop("corn", "옥수수", 12, 950, 3, "Env_Plant_Corn_Mature", 1.07f)
            };

            FarmAuthoredSceneSetup.AddDepositZone(farm);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Could not save {ScenePath}");

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/Scenes/MAIN.unity", true),
                new EditorBuildSettingsScene(ScenePath, true)
            };
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.LookAtDirect(
                    new Vector3(10, 0, 26), Quaternion.Euler(54, -15, 0), 86);
            }

            Debug.Log($"Grid Farm scene saved: {prefabInstances} package prefab instances, " +
                      $"{usedPrefabs.Count} distinct placed prefabs, {geometryInstances} custom objects, " +
                      $"{plots.Count} fields, {stations.Count} interactable stations.");
        }

        private void CreatePalette()
        {
            turf = Surface("01 Meadow", "#8EAD59");
            verge = Surface("04 Grassy road shoulder", "#B6B974");
            road = Surface("05 Honey gravel", "#D6B584");
            roadLight = Surface("06 Light limestone", "#E4CD9D");
            soil = Surface("07 Cultivated earth", "#996447");
            soilDark = Surface("08 Furrows", "#79503B");
            slate = Surface("09 Yard stone", "#918B76");
            ink = Surface("11 Dark green trim", "#263E32");
            timber = Surface("12 Cedar", "#745138");
            honey = Surface("13 Golden ochre", "#DDA751");
            teal = Surface("14 Deep turquoise", "#47766B");
            rust = Surface("15 Terracotta", "#B05F47");
        }

        private void CreateLighting()
        {
            Transform lighting = Root("Daylight");
            var sky = GetMaterial("19 Afternoon sky", Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunSize", 0.038f);
            sky.SetFloat("_SunSizeConvergence", 5);
            sky.SetFloat("_AtmosphereThickness", 0.8f);
            sky.SetFloat("_Exposure", 1.14f);
            sky.SetColor("_SkyTint", Hex("#9BBBC7"));
            sky.SetColor("_GroundColor", Hex("#B9BC8B"));
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("#B2CBDD");
            RenderSettings.ambientEquatorColor = Hex("#C8C9A8");
            RenderSettings.ambientGroundColor = Hex("#807B5A");
            RenderSettings.ambientIntensity = 1.05f;
            RenderSettings.reflectionIntensity = 0.28f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Hex("#C9D8C3");
            RenderSettings.fogStartDistance = 52;
            RenderSettings.fogEndDistance = 168;

            Light sun = At(lighting, "Warm afternoon sun", 0, 0, 0).gameObject.AddComponent<Light>();
            sun.transform.rotation = Quaternion.Euler(36, -36, 0);
            sun.type = LightType.Directional;
            sun.intensity = 1.22f;
            sun.color = Hex("#FFF0D3");
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.77f;
            sun.shadowBias = 0.045f;
            sun.shadowNormalBias = 0.34f;
            RenderSettings.sun = sun;
        }

        private void CreatePlayer(FarmGame farm)
        {
            Transform player = At(null, "Player", 0, 0.05f, -32);
            player.tag = "Player";
            player.rotation = Quaternion.Euler(0, -6, 0);
            CharacterController controller = player.gameObject.AddComponent<CharacterController>();
            controller.height = 1.82f;
            controller.radius = 0.32f;
            controller.center = new Vector3(0, 0.91f, 0);
            controller.stepOffset = 0.28f;
            controller.slopeLimit = 49f;
            controller.minMoveDistance = 0;

            Transform view = At(player, "Farm view", 0, 0, 0);
            view.localPosition = new Vector3(0, 1.65f, 0);
            view.tag = "MainCamera";
            Camera camera = view.gameObject.AddComponent<Camera>();
            camera.fieldOfView = 69;
            camera.nearClipPlane = 0.055f;
            camera.farClipPlane = 225;
            camera.allowHDR = true;
            camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            view.gameObject.AddComponent<AudioListener>();

            Transform tool = At(view, "Held pitchfork", 0, 0, 0);
            tool.localPosition = new Vector3(0.53f, -0.43f, 0.74f);
            var fork = Place(tool, Props, "Prop_PitchFork_01", tool.position.x, tool.position.z, 0, 1.28f, y: tool.position.y);
            fork.transform.localPosition = Vector3.zero;
            fork.transform.localRotation = Quaternion.Euler(24, 158, -12);
            foreach (Renderer renderer in fork.GetComponentsInChildren<Renderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;

            farm.player = player;
            farm.playerCamera = camera;
            farm.heldTool = tool;
            farm.playerActions = AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(
                "Assets/InputSystem_Actions.inputactions");
        }

        private void SetUpActors(FarmActors actors, Transform systems)
        {
            Transform locations = At(systems, "Actor locations", 0, 0, 0);
            actors.workerSpawn = At(locations, "주민 고용 시 생성 위치", -1, 0, -8.5f);
            actors.tractorSpawn = At(locations, "트랙터 구매 시 출고 위치", 22, 0, -22);
            actors.harvesterSpawn = At(locations, "콤바인 구매 시 출고 위치", 32, 0, -22);
            actors.workerDepot = At(locations, "주민 수확물 전달 위치", -9, 0, -8.5f);
            actors.unloadZone = At(locations, "차량 자동 하역 중심", -24, 0, -23);
            actors.unloadHalfSize = new Vector2(4.3f, 5.5f);
            actors.workerPrefab = Prefab(Characters, "SimpleFarmer_Farmer_White");
            actors.tractorPrefab = Prefab(Vehicles, "Vehicle_Tractor_01");
            actors.harvesterPrefab = Prefab(Vehicles, "Vehicle_Harvester_01");
            actors.workerVariants = new[]
            {
                Prefab(Characters, "SimpleFarmer_FarmWrangler_Brown"),
                Prefab(Characters, "SimpleFarmer_FarmersDaughter_White")
            };
            NavMeshSurface surface = systems.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~(1 << 2);
            actors.navigation = surface;
        }

        private FarmCrop Crop(string id, string title, int price, int changeCost, int fieldLevel, string asset,
            float visualSpan)
        {
            return new FarmCrop
            {
                id = id, title = title, price = price, changeCost = changeCost, unlockFieldLevel = fieldLevel,
                visual = Prefab(Environment, asset), visualSpan = visualSpan
            };
        }

        private FarmStation Station(Transform parent, FarmStationKind kind, string title,
            float x, float z, float angle, Material accent, float signOffset = 1.4f)
        {
            Transform station = At(parent, title, x, 0, z);
            FarmStation component = station.gameObject.AddComponent<FarmStation>();
            component.title = title;
            component.kind = kind;
            component.accent = accent.GetColor("_BaseColor");
            stations.Add(component);

            Vector3 offset = Quaternion.Euler(0, angle, 0) * new Vector3(signOffset, 0, 0);
            SmallSign(parent, title, x + offset.x, z + offset.z, angle, accent, .17f);
            return component;
        }

        private void SmallSign(Transform parent, string label, float x, float z, float angle, Material accent,
            float textHeight, string reverseLabel = null)
        {
            Transform sign = At(parent, label + " 표지판", x, 0, z);
            sign.rotation = Quaternion.Euler(0, angle, 0);
            LocalBox(sign, "기둥", new Vector3(0, .59f, 0), new Vector3(.12f, 1.18f, .12f), timber);
            float width = Mathf.Max(.95f, BakedSignWidth(label, textHeight) + .20f);
            float height = textHeight * 1.36f + .12f;
            LocalBox(sign, "판", new Vector3(0, 1.18f, 0), new Vector3(width, height, .094f), ink);
            for (int side = -1; side <= 1; side += 2)
            {
                LocalBox(sign, "바탕", new Vector3(0, 1.18f, side * .054f),
                    new Vector3(width - .075f, height - .067f, .014f), accent);
                BakedSignText(sign, side > 0 ? reverseLabel ?? label : label, new Vector3(0, 1.18f, side * .065f), textHeight,
                    Hex("#FFF3DB"), side > 0 ? 180f : 0f);
            }
        }

        private GameObject Prefab(string folder, string name)
        {
            string path = $"{PrefabRoot}/{folder}/{name}.prefab";
            if (prefabs.TryGetValue(path, out GameObject prefab))
                return prefab;

            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                throw new FileNotFoundException($"Required farm prefab is missing: {path}");

            prefabs.Add(path, prefab);
            return prefab;
        }

        private GameObject Place(Transform parent, string folder, string name, float x, float z, float angle = 0,
            float span = 0, bool solid = false, float y = 0)
        {
            GameObject prefab = Prefab(folder, name);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Transform transform = instance.transform;
            transform.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.identity);
            foreach (Collider existing in instance.GetComponentsInChildren<Collider>(true))
                existing.enabled = false;

            if (span > 0 && TryBounds(instance, out Bounds original))
            {
                float largest = Mathf.Max(original.size.x, original.size.y, original.size.z);
                if (largest > 0.001f)
                    transform.localScale *= span / largest;
            }

            if (TryBounds(instance, out Bounds bounds))
            {
                if (solid)
                {
                    var collider = instance.AddComponent<BoxCollider>();
                    collider.center = transform.InverseTransformPoint(bounds.center);
                    Vector3 size = bounds.size;
                    size.x *= folder == Buildings ? 0.75f : 0.85f;
                    size.z *= folder == Buildings ? 0.75f : 0.85f;
                    collider.size = transform.InverseTransformVector(size);
                }

                transform.position += new Vector3(0, y - bounds.min.y, 0);
            }

            transform.rotation = Quaternion.Euler(0, angle, 0);
            usedPrefabs.Add(folder + "/" + name);
            prefabInstances++;
            return instance;
        }

        private static bool TryBounds(GameObject target, out Bounds bounds)
        {
            bounds = default;
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return false;

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);

            return true;
        }

        private Material Surface(string name, string color, float smoothness = 0.04f)
        {
            Material material = GetMaterial(name, Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", Hex(color));
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material GetMaterial(string name, Shader shader)
        {
            string path = $"{ArtPath}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }
            return material;
        }

        private GameObject Box(Transform parent, string name, Vector3 position, Vector3 scale, Material material,
            bool collider = false, float angle = 0)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent);
            box.transform.SetPositionAndRotation(position, Quaternion.Euler(0, angle, 0));
            box.transform.localScale = scale;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!collider)
                UnityEngine.Object.DestroyImmediate(box.GetComponent<BoxCollider>());
            geometryInstances++;
            return box;
        }

        private void LocalBox(Transform parent, string name, Vector3 offset, Vector3 scale, Material material,
            float zAngle = 0, bool collider = false)
        {
            GameObject box = Box(parent, name, parent.TransformPoint(offset), scale, material, collider);
            box.transform.localRotation = Quaternion.Euler(0, 0, zAngle);
        }

        private static Transform Root(string name)
        {
            return At(null, name, 0, 0, 0);
        }

        private static Transform At(Transform parent, string name, float x, float y, float z)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent);
            node.position = new Vector3(x, y, z);
            return node;
        }

        private static Color Hex(string value)
        {
            if (ColorUtility.TryParseHtmlString(value, out Color color))
                return color;

            throw new ArgumentException($"Invalid color {value}");
        }

        private float Range(float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }
    }
}
