using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GridFarm
{
    internal static class FarmScenePresentation
    {
        const string ArtPath = "Assets/Farm/Scene Art";

        public static void InstallMainMenuCamera(FarmGame farm, Bounds ground)
        {
            var serialized = new SerializedObject(farm);
            var property = serialized.FindProperty("mainMenuCamera");
            if (property.objectReferenceValue != null)
                return;

            var camera = new GameObject("Farm Top View", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(farm.transform, false);
            camera.transform.SetPositionAndRotation(new Vector3(ground.center.x - 30, ground.max.y + 42, ground.center.z),
                Quaternion.Euler(90, 0, 0));
            camera.orthographic = true;
            camera.orthographicSize = ground.extents.z + 6;
            camera.farClipPlane = 90;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.20f, .27f, .24f);
            camera.enabled = false;
            property.objectReferenceValue = camera;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static FarmStation ConfigureDispatch(Transform sign, FarmStationKind kind, string title)
        {
            var station = sign.GetComponent<FarmStation>() ?? sign.gameObject.AddComponent<FarmStation>();
            station.kind = kind;
            station.title = title;
            station.interactionDistance = 2.4f;
            return station;
        }

        public static void InstallUi(FarmUI ui)
        {
            const string path = ArtPath + "/Rounded Panel.png";
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) == null)
            {
                var texture = FarmUI.CreatePanelTexture();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.spriteBorder = new Vector4(15, 15, 15, 15);
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            ui.CreateEditableCanvas(AssetDatabase.LoadAssetAtPath<Sprite>(path));
            ui.InstallHudArtwork(
                AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "/왼쪽_UI_남은작물.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + "/오른쪽_UI_자금_가방.png"));
            ui.UpdatePauseExitButton();
            EditorUtility.SetDirty(ui);
        }

        public static void InstallRing(FarmDepositZone zone)
        {
            var ring = Quad(zone.transform, "판매 원형 표시", Material("Deposit Ring", zone.markerShader));
            ring.transform.localRotation = Quaternion.Euler(90, 0, 0);
            ring.transform.localPosition = Vector3.up * zone.markerHeight;
            ring.transform.localScale = new Vector3(zone.radius * 2, zone.radius * 2, 1);
            var serialized = new SerializedObject(zone);
            serialized.FindProperty("ringRenderer").objectReferenceValue = ring;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void PlantBoundaryTrees(Transform parent, Bounds ground)
        {
            var group = Group(parent, "맵 가장자리 나무");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/SimpleFarm/Prefabs/Props/Prop_Tree_NoApples.prefab");
            const float inset = 3f;
            const float spacing = 8f;
            float minX = ground.min.x + inset, maxX = ground.max.x - inset;
            float minZ = ground.min.z + inset, maxZ = ground.max.z - inset;
            int columns = Mathf.RoundToInt((maxX - minX) / spacing);
            int rows = Mathf.RoundToInt((maxZ - minZ) / spacing);
            int index = 0;
            for (int x = 0; x <= columns; x++)
            {
                float position = Mathf.Lerp(minX, maxX, x / (float)columns);
                Plant(position, minZ);
                Plant(position, maxZ);
            }
            for (int z = 1; z < rows; z++)
            {
                float position = Mathf.Lerp(minZ, maxZ, z / (float)rows);
                Plant(minX, position);
                Plant(maxX, position);
            }

            void Plant(float x, float z)
            {
                var tree = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                tree.name = $"가장자리 나무 {++index:00}";
                tree.transform.SetPositionAndRotation(new Vector3(x, ground.max.y, z),
                    Quaternion.Euler(0, index * 137.5f % 360f, 0));
            }
        }

        public static void PlaceClouds(Transform parent, Bounds ground)
        {
            var group = Group(parent, "반투명 구름");
            group.gameObject.AddComponent<FarmCloudDrift>();
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Farm/FarmSoftCloud.shader");
            var shapes = new Material[3];
            for (int i = 0; i < shapes.Length; i++)
            {
                shapes[i] = Material($"Soft Cloud {i + 1}", shader);
                shapes[i].SetColor("_Tint", new Color(1, 1, 1, .66f - .05f * i));
                EditorUtility.SetDirty(shapes[i]);
            }

            Vector3[] positions =
            {
                new(-35, 25, -47), new(20, 31, -30), new(63, 28, -8),
                new(-55, 38, 3), new(-10, 43, 24), new(42, 33, 35),
                new(-35, 35, 65), new(17, 41, 77), new(61, 37, 96),
                new(-53, 32, 105), new(0, 30, 113)
            };
            for (int i = 0; i < positions.Length; i++)
            {
                var cloud = Quad(group, $"구름 {i + 1:00}", shapes[i % shapes.Length]);
                cloud.transform.SetPositionAndRotation(ground.center + positions[i],
                    Quaternion.Euler(67 + i % 4 * 6, (i * 23 % 80) - 40, 0));
                cloud.transform.localScale = new Vector3(28 + i % 3 * 8, 12 + i % 4 * 2, 1);
            }
        }

        static Transform Group(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        static MeshRenderer Quad(Transform parent, string name, Material material)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(parent, false);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        static Material Material(string name, Shader shader)
        {
            string path = $"{ArtPath}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
