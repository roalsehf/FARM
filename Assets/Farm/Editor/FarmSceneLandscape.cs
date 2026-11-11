using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GridFarm
{
    public sealed partial class FarmSceneBuilder
    {
        private void CreateGround(Transform land)
        {
            Box(land, "공용 지면", new Vector3(10, -.45f, 45), new Vector3(112, .90f, 166), turf, true);

            Transform roads = At(land, "도로와 진입로", 0, 0, 0);
            Lane(roads, "Entry road", 9.2f, .024f, P(0, -36), P(0, -23), P(0, HubRoadZ));
            Lane(roads, "Service avenue", 9.4f, .027f, P(-36, HubRoadZ), P(-24, HubRoadZ),
                P(-12, HubRoadZ), P(0, HubRoadZ), P(12, HubRoadZ), P(17, HubRoadZ));
            Lane(roads, "Farm expansion road", 9.4f, .031f, P(12, HubRoadZ), P(17, HubRoadZ),
                P(FieldRoadX, -6.7f), P(FieldRoadX, 4), P(FieldRoadX, 22),
                P(FieldRoadX, 42), P(FieldRoadX, 62), P(FieldRoadX, 82),
                P(FieldRoadX, 104), P(FieldRoadX, 118));
            Lane(roads, "Unload access", 8.9f, .033f, P(-24, -24.3f), P(-24, HubRoadZ));
            PavedArea(roads, "출고장 연결로", 27, -15.9f, 18.7f, 8.4f, .026f, road);
            PavedArea(roads, "북쪽 회차 공간", FieldRoadX, 117.7f, 15.2f, 9.2f, .029f, road);

            Transform bounds = At(land, "플레이 구역 경계", 0, 0, 0);
            InvisibleWall(bounds, "서쪽", -45.8f, 45, .5f, 166);
            InvisibleWall(bounds, "동쪽", 65.8f, 45, .5f, 166);
            InvisibleWall(bounds, "입구 뒤", 10, -37.8f, 112, .5f);
            InvisibleWall(bounds, "북쪽 끝", 10, 127.8f, 112, .5f);
        }

        private static void InvisibleWall(Transform parent, string name, float x, float z, float width, float depth)
        {
            BoxCollider collider = At(parent, name, x, 1.9f, z).gameObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(width, 3.8f, depth);
        }

        private void Lane(Transform parent, string name, float width, float y, params Vector2[] points)
        {
            Ribbon(parent, name + " shoulder", points, width + 1.3f, y - 0.003f, verge);
            Ribbon(parent, name + " surface", points, width, y, road);
            if (width > 4)
            {
                var rut = new Vector2[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 direction = points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(i - 1, 0)];
                    Vector2 right = new Vector2(direction.y, -direction.x).normalized;
                    rut[i] = points[i] + right * (width * 0.28f);
                }
                Ribbon(parent, name + " worn edge", rut, 0.35f, y + 0.0015f, roadLight);
            }
        }

        private void Ribbon(Transform parent, string name, Vector2[] points, float width, float y, Material material)
        {
            var vertices = new Vector3[points.Length * 2];
            var triangles = new int[(points.Length - 1) * 6];
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 direction = points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(i - 1, 0)];
                Vector2 right = new Vector2(direction.y, -direction.x).normalized;
                float half = width * 0.5f;
                Vector2 a = points[i] - right * half * Range(0.94f, 1.05f);
                Vector2 b = points[i] + right * half * Range(0.94f, 1.05f);
                vertices[2 * i] = new Vector3(a.x, y, a.y);
                vertices[2 * i + 1] = new Vector3(b.x, y, b.y);
                if (i == points.Length - 1)
                    continue;

                int start = 6 * i;
                triangles[start] = 2 * i;
                triangles[start + 1] = 2 * i + 2;
                triangles[start + 2] = 2 * i + 1;
                triangles[start + 3] = 2 * i + 1;
                triangles[start + 4] = 2 * i + 2;
                triangles[start + 5] = 2 * i + 3;
            }
            MeshObject(parent, name, vertices, triangles, material);
        }

        private void MeshObject(Transform parent, string name, Vector3[] vertices, int[] triangles,
            Material material, bool shadows = false)
        {
            string path = $"{ArtPath}/{name}.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew)
                mesh = new Mesh { name = name };
            else
                mesh.Clear();

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (isNew)
                AssetDatabase.CreateAsset(mesh, path);
            else
                EditorUtility.SetDirty(mesh);

            Transform node = At(parent, name, 0, 0, 0);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            geometryInstances++;
        }

        private static Vector2 P(float x, float z)
        {
            return new Vector2(x, z);
        }
    }
}
