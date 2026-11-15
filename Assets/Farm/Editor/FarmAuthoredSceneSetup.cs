using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace GridFarm
{
    public static class FarmAuthoredSceneSetup
    {
        const string ScenePath = "Assets/Scenes/FarmScene.unity";
        const string RootName = "들녘 농장 (0, 0, 0)";
        const string RoadAsset = "Assets/Farm/Scene Art/Authored Farm Road.asset";

        public static void Apply()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var sceneRoots = scene.GetRootGameObjects();
            if (sceneRoots.Any(root => root.name == RootName))
            {
                Debug.Log("The authored farm setup is already installed.");
                return;
            }

            var farm = sceneRoots.SelectMany(root => root.GetComponentsInChildren<FarmGame>(true)).Single();
            var actors = farm.GetComponent<FarmActors>();
            if (actors == null || farm.player == null || farm.plots.Length != 1)
                throw new InvalidOperationException("The saved scene must contain the player, farm actors and one authored field.");
            var field = farm.plots[0];
            if (field.origin == null || field.initialVisuals == null || field.initialVisuals.childCount != field.width * field.depth)
                throw new InvalidOperationException("The field requires the authored starter crop grid and an origin.");

            AlignField(field);
            CleanRoad(sceneRoots, field);
            AlignBounds(sceneRoots);
            MoveResetStation(farm, field);
            RemoveReinforcementFacility(farm);
            AlignActorAnchors(sceneRoots, farm, actors);
            AddDepositZone(farm);
            InstallEditableSigns(sceneRoots);
            farm.PrepareEquipment();
            foreach (var crop in farm.crops)
            {
                if (crop != null && crop.changeCost == 0)
                    crop.changeCost = 75;
            }
            EditorUtility.SetDirty(farm);

            Vector3 offset = new(-farm.player.position.x, 0, -farm.player.position.z);
            var farmRoot = new GameObject(RootName).transform;
            foreach (var root in sceneRoots)
            {
                root.transform.position += offset;
                root.transform.SetParent(farmRoot, true);
            }
            farm.player.position = Vector3.zero;

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("The updated farm scene could not be saved.");
            Debug.Log($"Authored farm installed at zero. Field origin {field.origin.position}, {farm.stations.Length} stations.");
        }

        static void AlignField(FarmPlot field)
        {
            var firstCrop = field.initialVisuals.GetChild(0).position;
            var oldOrigin = field.origin.position;
            var offset = new Vector3(firstCrop.x - oldOrigin.x, 0, firstCrop.z - oldOrigin.z);
            field.origin.position += offset;
            if (field.expansions == null)
                return;
            foreach (var expansion in field.expansions)
            {
                if (expansion != null && expansion.ground != null)
                    expansion.ground.transform.position += offset;
            }
        }

        static void CleanRoad(GameObject[] roots, FarmPlot field)
        {
            var roadRoot = Find(roots, "도로와 진입로");
            var fixedRoads = new[] { "Entry road surface", "Service avenue surface", "Unload access surface", "출고장 연결로" }
                .Select(name => roadRoot.Find(name)).ToArray();
            if (fixedRoads.Any(road => road == null))
                throw new InvalidOperationException("The authored entry, service, unloading and vehicle roads are required.");

            var authoredDriveway = field.origin.parent.Cast<Transform>()
                .Where(node => node.name.StartsWith("wheat_field driveway surface", StringComparison.Ordinal)).ToArray();
            if (authoredDriveway.Length == 0)
                throw new InvalidOperationException("The authored field driveway is missing.");

            var footprints = fixedRoads.Select(road => Footprint(road.GetComponent<Renderer>().bounds)).ToList();
            var fieldBounds = authoredDriveway[0].GetComponent<Renderer>().bounds;
            foreach (var piece in authoredDriveway.Skip(1))
                fieldBounds.Encapsulate(piece.GetComponent<Renderer>().bounds);
            var driveway = Footprint(fieldBounds);
            // Bridge the small gap between the ends of the authored avenue and driveway.
            driveway.xMin = Mathf.Min(driveway.xMin, footprints[1].xMax - .06f);
            driveway.yMax = Mathf.Max(driveway.yMax, field.origin.position.z - field.cellSize * .5f + .04f);
            footprints.Add(driveway);

            var material = fixedRoads[0].GetComponent<Renderer>().sharedMaterial;
            var mesh = CreateRoadMesh(footprints, roadRoot);
            var existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(RoadAsset);
            if (existingMesh == null)
            {
                AssetDatabase.CreateAsset(mesh, RoadAsset);
                existingMesh = mesh;
            }
            else
            {
                EditorUtility.CopySerialized(mesh, existingMesh);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existingMesh);
            }

            // Consolidate just the roadway surfaces. Keep the approach pads, bays and authored placements.
            foreach (var road in fixedRoads.Concat(authoredDriveway))
                Object.DestroyImmediate(road.gameObject);
            foreach (string name in new[] { "Unload access shoulder", "Unload access worn edge" })
            {
                var overlay = roadRoot.Find(name);
                if (overlay != null)
                    Object.DestroyImmediate(overlay.gameObject);
            }

            var unified = new GameObject("연결 도로");
            unified.transform.SetParent(roadRoot, false);
            unified.AddComponent<MeshFilter>().sharedMesh = existingMesh;
            var renderer = unified.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Rect Footprint(Bounds bounds)
        {
            return Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
        }

        static Mesh CreateRoadMesh(List<Rect> footprints, Transform parent)
        {
            var xs = footprints.SelectMany(rect => new[] { rect.xMin, rect.xMax }).Distinct().OrderBy(x => x).ToArray();
            var zs = footprints.SelectMany(rect => new[] { rect.yMin, rect.yMax }).Distinct().OrderBy(z => z).ToArray();
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int x = 0; x < xs.Length - 1; x++)
            for (int z = 0; z < zs.Length - 1; z++)
            {
                var midpoint = new Vector2((xs[x] + xs[x + 1]) * .5f, (zs[z] + zs[z + 1]) * .5f);
                if (!footprints.Any(rect => rect.Contains(midpoint)))
                    continue;

                const float roadHeight = .034f;
                int first = vertices.Count;
                vertices.Add(parent.InverseTransformPoint(new Vector3(xs[x], roadHeight, zs[z])));
                vertices.Add(parent.InverseTransformPoint(new Vector3(xs[x], roadHeight, zs[z + 1])));
                vertices.Add(parent.InverseTransformPoint(new Vector3(xs[x + 1], roadHeight, zs[z + 1])));
                vertices.Add(parent.InverseTransformPoint(new Vector3(xs[x + 1], roadHeight, zs[z])));
                triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
            var mesh = new Mesh { name = "Authored Farm Road" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void AlignBounds(GameObject[] roots)
        {
            var ground = Find(roots, "공용 지면").GetComponent<Collider>().bounds;
            var borders = Find(roots, "플레이 구역 경계");
            foreach (var wall in borders.Cast<Transform>())
            {
                var position = wall.position;
                position.x = wall.name switch
                {
                    "서쪽" => ground.min.x + .2f,
                    "동쪽" => ground.max.x - .2f,
                    _ => ground.center.x
                };
                wall.position = position;
            }
        }

        static void MoveResetStation(FarmGame farm, FarmPlot field)
        {
            var reset = Station(farm, FarmStationKind.Reset);
            var group = reset.transform.parent;
            var fieldFront = field.origin.position + new Vector3(-.46f, 0, -1.75f);
            group.SetParent(field.origin.parent, true);
            group.position += fieldFront - reset.transform.position;
            reset.interactionDistance = Mathf.Max(reset.interactionDistance, 3.5f);
            var sign = group.Find("농장재생 표지판");
            if (sign != null)
                sign.position = fieldFront + new Vector3(-1.15f, 0, 0);
        }

        static void RemoveReinforcementFacility(FarmGame farm)
        {
            var formerStation = farm.stations.FirstOrDefault(station => station != null && station.title == "장비강화소");
            if (formerStation == null)
                return;
            var group = formerStation.transform.parent;
            var originalChildren = new HashSet<string>
            {
                "Building_Cottage_01", "보행 접근로", "장비강화소", "장비강화소 표지판", "공중 안내 · 장비강화소"
            };
            if (group != null && group.name == "장비강화소 구역" &&
                group.Cast<Transform>().All(child => originalChildren.Contains(child.name)))
            {
                Object.DestroyImmediate(group.gameObject);
            }
            else
            {
                Object.DestroyImmediate(formerStation);
            }
            farm.stations = farm.stations.Where(station => station != null).ToArray();
        }

        static void AlignActorAnchors(GameObject[] roots, FarmGame farm, FarmActors actors)
        {
            Vector3 tractorBay = Bay(roots, "트랙터 출고 구획").center;
            Vector3 combineBay = Bay(roots, "콤바인 출고 구획").center;
            var unloadingBay = Bay(roots, "차량하역장 구획");
            float ground = Find(roots, "공용 지면").GetComponent<Collider>().bounds.max.y;
            SetGroundPoint(actors.tractorSpawn, tractorBay, ground);
            SetGroundPoint(actors.harvesterSpawn, combineBay, ground);
            SetGroundPoint(actors.unloadZone, unloadingBay.center, ground);
            actors.unloadHalfSize = new Vector2(unloadingBay.extents.x, unloadingBay.extents.z);
            SetGroundPoint(actors.workerSpawn, Station(farm, FarmStationKind.Workers).transform.position + Vector3.back * 2.8f, ground);
            SetGroundPoint(actors.workerDepot, Station(farm, FarmStationKind.Sale).transform.position + Vector3.back * 2.8f, ground);
            if (actors.navigation != null)
                actors.navigation.navMeshData = null;
        }

        static Bounds Bay(GameObject[] roots, string name) =>
            Find(roots, name).Find("구획 바닥").GetComponent<Renderer>().bounds;

        static void SetGroundPoint(Transform marker, Vector3 position, float height)
        {
            if (marker != null)
                marker.position = new Vector3(position.x, height, position.z);
        }

        internal static void AddDepositZone(FarmGame farm)
        {
            var sale = Station(farm, FarmStationKind.Sale).transform;
            var group = sale.parent;
            if (group.GetComponentInChildren<FarmDepositZone>(true) != null)
                return;
            var pad = group.Find("보행 접근로");
            if (pad == null)
                throw new InvalidOperationException("The hand-sale approach pad is missing.");

            var intake = new GameObject("작물 적재 도착점").transform;
            intake.SetParent(group, true);
            var wheelbarrow = group.Find("Prop_Wheel_Barrow_01");
            var basket = wheelbarrow != null ? wheelbarrow.GetComponentInChildren<Renderer>() : null;
            intake.position = basket != null
                ? new Vector3(basket.bounds.center.x, basket.bounds.max.y + .22f, basket.bounds.center.z)
                : sale.position + new Vector3(-1.5f, .95f, 1.7f);

            var zoneRoot = new GameObject("작물 자동 적재 구역").transform;
            zoneRoot.SetParent(group, true);
            zoneRoot.position = new Vector3(pad.position.x - .55f, sale.position.y, pad.position.z - .2f);
            var zone = zoneRoot.gameObject.AddComponent<FarmDepositZone>();
            zone.farm = farm;
            zone.intake = intake;
            zone.markerShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Farm/FarmDepositZone.shader");
            zone.radius = 1.35f;
            FarmScenePresentation.InstallRing(zone);
        }

        static void InstallEditableSigns(GameObject[] roots)
        {
            foreach (var renderer in roots.SelectMany(root => root.GetComponentsInChildren<MeshRenderer>(true)))
            {
                var material = renderer.sharedMaterial;
                if (material == null || material.shader.name != "Grid Farm/Korean Sign")
                    continue;
                var baked = material.GetTexture("_MainTex");
                string label = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(baked));
                if (string.IsNullOrWhiteSpace(label))
                    continue;
                var sign = renderer.GetComponent<FarmSignLabel>();
                if (sign == null)
                    sign = renderer.gameObject.AddComponent<FarmSignLabel>();
                sign.ConfigureFromBaked(label);
            }
        }

        static FarmStation Station(FarmGame farm, FarmStationKind kind) =>
            farm.stations.Single(station => station != null && station.kind == kind);

        static Transform Find(GameObject[] roots, string name)
        {
            var result = roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .SingleOrDefault(node => node.name == name);
            if (result == null)
                throw new InvalidOperationException($"The authored scene is missing '{name}'.");
            return result;
        }
    }
}
