using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GridFarm
{
    [InitializeOnLoad]
    public static class FarmLayoutSmoke
    {
        private const string ScenePath = "Assets/Scenes/FarmScene.unity";
        private const string Prefix = "GridFarm.LayoutSmoke.";
        private const string SaveEnvironment = "GRID_FARM_TEST_SAVE_DIR";
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly string[] ActorCategories = { "Characters", "Vehicles" };

        static FarmLayoutSmoke()
        {
            if (SessionState.GetBool(Prefix + "Active", false))
                EditorApplication.update += Tick;
        }

        public static void Run()
        {
            try
            {
                string saveDirectory = Path.Combine(Path.GetTempPath(), "GridFarmLayout-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(saveDirectory);
                SessionState.SetString(Prefix + "OldSaveEnv", Environment.GetEnvironmentVariable(SaveEnvironment) ?? "");
                SessionState.SetString(Prefix + "SaveDir", saveDirectory);
                SessionState.SetString(Prefix + "Deadline", DateTime.UtcNow.AddSeconds(90).Ticks.ToString());
                SessionState.SetInt(Prefix + "ExitCode", -1);
                SessionState.SetBool(Prefix + "Active", true);
                Environment.SetEnvironmentVariable(SaveEnvironment, saveDirectory);

                VerifySaveDirectory(saveDirectory);
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                VerifyNoPreplacedActors(scene.GetRootGameObjects());
                EditorApplication.update += Tick;
                EditorApplication.EnterPlaymode();
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private static void Tick()
        {
            int exitCode = SessionState.GetInt(Prefix + "ExitCode", -1);
            if (exitCode >= 0)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    Exit(exitCode);
                return;
            }

            try
            {
                if (DateTime.UtcNow.Ticks > long.Parse(SessionState.GetString(Prefix + "Deadline", "0")))
                    throw new TimeoutException("Play mode did not initialize within 90 seconds.");
                if (!EditorApplication.isPlaying || !Application.isPlaying)
                    return;

                var game = UnityEngine.Object.FindFirstObjectByType<FarmGame>();
                if (game == null || game.TotalCells == 0)
                    return;

                VerifySaveDirectory(SessionState.GetString(Prefix + "SaveDir", ""));
                Exercise(game);
                Debug.Log("[FarmLayoutSmoke] SUCCESS");
                Finish(0);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private static void Exercise(FarmGame game)
        {
            var actors = game.GetComponent<FarmActors>();
            Require(actors != null && !actors.HasHarvestVehicle &&
                UnityEngine.Object.FindObjectsByType<NavMeshAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 0,
                "Fresh play has no vehicle or worker.");
            Require(game.TotalCells == 100 && game.OwnedPlots == 1 && game.RemainingCells == 100 &&
                game.ReadyCells.All(cell => cell.PlotIndex == 0 && cell.CropId == "wheat" && cell.Ready),
                "Fresh play has 100 active wheat cells in one plot.");

            VerifyLabels(game);
            var entryCamera = game.playerCamera;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                Capture(entryCamera, "farm-layout-entry.png");

            Vector3 spawn = game.player.position;
            Invoke(actors, "EnsureNavigation");
            Require(NavMesh.SamplePosition(spawn, out var spawnGround, 1.2f, NavMesh.AllAreas),
                "Player start is on the walkable ground.");
            VerifyStations(game, spawnGround.position);

            int desiredBudget = 30000;
            Require(game.handDepot.TryAdd("wheat", desiredBudget / 3) && game.SellDepots() >= desiredBudget,
                "Funded the isolated play test through the sale transaction.");
            VerifyPlots(game);
            VerifyVehicles(game, actors);

            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                CaptureLayout(game);
        }

        private static void VerifySaveDirectory(string directory)
        {
            var property = typeof(FarmGame).GetProperty("SavePath", BindingFlags.Static | BindingFlags.NonPublic);
            var resolvedPath = property?.GetValue(null) as string;
            if (string.IsNullOrWhiteSpace(resolvedPath) || string.IsNullOrWhiteSpace(directory) ||
                !string.Equals(Path.GetFullPath(directory), Path.GetFullPath(Path.GetDirectoryName(resolvedPath)),
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The smoke test save location is not isolated. Enable the editor-only environment override before running.");
        }

        private static void VerifyNoPreplacedActors(IEnumerable<GameObject> roots)
        {
            foreach (var root in roots)
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (!PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject))
                    continue;
                string source = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(child.gameObject);
                if (!string.IsNullOrEmpty(source) && ActorCategories.Any(category =>
                    source.StartsWith("Assets/SimpleFarm/Prefabs/" + category + "/", StringComparison.Ordinal)))
                    throw new InvalidOperationException($"Preplaced actor prefab {source} at {child.position}.");
            }
            Pass("Saved scene contains no preplaced character or vehicle prefab instances.");
        }

        private static void VerifyLabels(FarmGame game)
        {
            Require(game.stations.Length == 8 && game.stations.Select(station => station.kind).Distinct().Count() == 8,
                "All eight functional station kinds exist once.");
            var signRenderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(renderer => renderer.sharedMaterial != null &&
                    renderer.sharedMaterial.shader.name == "Grid Farm/Korean Sign").ToArray();
            var labels = signRenderers.Where(renderer => renderer.sharedMaterial.GetFloat("_Billboard") > .5f).ToArray();
            var placards = signRenderers.Where(renderer => renderer.sharedMaterial.GetFloat("_Billboard") < .5f).ToArray();
            foreach (var station in game.stations)
            {
                string labelName = "공중 안내 · " + station.title;
                var renderer = labels.SingleOrDefault(label => label.name == labelName);
                Require(ContainsHangul(station.title) && renderer != null && renderer.enabled &&
                    renderer.transform.position.y - station.transform.position.y >= 2.7f &&
                    IsBakedLabel(renderer, station.title),
                    $"{station.title} has a Korean station name and an elevated textured label.");
                Require(placards.Any(placard => IsBakedLabel(placard, station.title)),
                    $"{station.title} also has a physical placard with baked Korean lettering.");
            }

            Require(UnityEngine.Object.FindObjectsByType<TextMesh>(FindObjectsSortMode.None)
                .All(label => ContainsHangul(label.text)), "No visible English-only TextMesh placards remain.");
        }

        private static bool ContainsHangul(string value) =>
            !string.IsNullOrWhiteSpace(value) && value.Any(character => character >= '가' && character <= '힣');

        private static bool IsBakedLabel(MeshRenderer renderer, string title)
        {
            Texture texture = renderer.sharedMaterial.GetTexture("_MainTex");
            return texture != null && AssetDatabase.GetAssetPath(texture) == $"Assets/Farm/Signs/{title}.png";
        }

        private static void VerifyStations(FarmGame game, Vector3 start)
        {
            foreach (var station in game.stations)
            {
                bool reached = false;
                for (int i = 0; i < 16 && !reached; i++)
                {
                    float angle = i * Mathf.PI / 8;
                    Vector3 approach = station.transform.position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 1.7f;
                    if (!NavMesh.SamplePosition(approach, out var floor, .55f, NavMesh.AllAreas) ||
                        !HasWalkPath(start, floor.position))
                        continue;

                    PlacePlayer(game, floor.position + Vector3.up * .04f, station.transform.position);
                    Invoke(game, "FindFocus");
                    if (game.FocusStation != station)
                        continue;
                    Invoke(game, "Interact");
                    reached = game.ActiveStation == station && game.GetOptions(station.kind).Count > 0;
                    game.ClosePanel();
                }
                Require(reached, $"{station.title} is reachable on foot and opens the correct interaction panel.");
            }
        }

        private static void VerifyPlots(FarmGame game)
        {
            Require(game.plots.Length == 6, "The field corridor has six development plots.");
            var firstEnd = new Vector3(22, 0, -8);
            var reserve = new Vector3(22, 0, 118);
            Require(ClearWalkSegment(firstEnd, reserve), "The separate northbound driveway stays open past the final plot.");

            int cells = game.TotalCells;
            float previousZ = float.NegativeInfinity;
            for (int i = 0; i < game.plots.Length; i++)
            {
                var plot = game.plots[i];
                Vector3 center = PlotCenter(plot);
                Require(center.x > 22 && center.z > previousZ, $"{plot.title} lies outward along the field corridor.");
                previousZ = center.z;
                Vector3 junction = new(22, 0, center.z);
                Require(ClearWalkSegment(junction, center), $"{plot.title} has an unobstructed branch from the driveway.");

                if (i == 0)
                    continue;
                var options = game.GetOptions(FarmStationKind.Expansion);
                var current = options.Single(option => option.Title == plot.title);
                if (i + 1 < game.plots.Length)
                    Require(!options.Single(option => option.Title == game.plots[i + 1].title).Enabled,
                        $"The next expansion stays locked before {plot.title} is purchased.");
                Require(plot.lockedMarker != null && plot.lockedMarker.activeSelf && current.Enabled,
                    $"{plot.title} starts locked and can be purchased in order.");
                Require(plot.cultivatedGround != null && !plot.cultivatedGround.activeSelf,
                    $"{plot.title} is still visibly uncultivated before purchase.");
                current.Execute();
                cells += plot.width * plot.depth;
                Require(!plot.lockedMarker.activeSelf && plot.cultivatedGround.activeSelf &&
                    game.OwnedPlots == i + 1 && game.TotalCells == cells &&
                    game.ReadyCells.Count(cell => cell.PlotIndex == i && cell.CropId == plot.cropId) == plot.width * plot.depth,
                    $"Purchasing {plot.title} clears the lock marker and opens {plot.width * plot.depth} crop cells.");
            }
            Require(game.TotalCells == 1056 && game.RemainingCells == 1056, "Fully expanded farm has 1,056 reachable crop cells.");
        }

        private static void VerifyVehicles(FarmGame game, FarmActors actors)
        {
            var vehicles = (IList)actors.GetType().GetField("vehicles", Hidden).GetValue(actors);
            var shop = game.stations.Single(station => station.kind == FarmStationKind.Vehicles);
            PlacePlayer(game, shop.transform.position + new Vector3(0, .04f, 1.5f), shop.transform.position);
            foreach (var pad in new[] { actors.tractorSpawn, actors.harvesterSpawn })
            {
                int before = vehicles.Count;
                int funds = game.Money;
                var choice = game.GetOptions(FarmStationKind.Vehicles)
                    .First(option => option.Enabled && option.ActionLabel.Contains("구매", StringComparison.Ordinal));
                choice.Execute();
                Require(vehicles.Count == before + 1 && game.Money < funds,
                    $"Buying {choice.Title} charges the balance and creates exactly one vehicle.");

                var vehicle = vehicles[before];
                var body = (Transform)vehicle.GetType().GetField("Body").GetValue(vehicle);
                Require(Vector3.Distance(body.position, pad.position) < .15f, $"{choice.Title} appears in its designated release bay.");
                choice.Execute();
                Require(vehicles.Count == before + 1, $"Repeating {choice.Title} purchase does not duplicate the vehicle.");

                var merge = new Vector3(body.position.x, body.position.y, -12);
                Require(ClearVehicleSegment(game, actors, vehicle, body.position, merge),
                    $"{choice.Title} can drive out from the release bay.");
                Require(ClearVehicleSegment(game, actors, vehicle, merge, new Vector3(22, body.position.y, -12)),
                    $"{choice.Title} can merge onto the field driveway.");
                Require(ClearVehicleSegment(game, actors, vehicle, new Vector3(22, body.position.y, -12),
                    new Vector3(22, body.position.y, 118)), $"{choice.Title} fits along the complete field driveway.");
                var unloadApproach = new Vector3(actors.unloadZone.position.x, body.position.y, -11);
                Require(ClearVehicleSegment(game, actors, vehicle, new Vector3(22, body.position.y, -11), unloadApproach) &&
                    ClearVehicleSegment(game, actors, vehicle, unloadApproach, actors.unloadZone.position),
                    $"{choice.Title} has a clear route from the field driveway to the unloading bay.");

                foreach (var plot in game.plots)
                {
                    Vector3 center = PlotCenter(plot);
                    Vector3 junction = new(22, body.position.y, center.z);
                    center.y = body.position.y;
                    Require(ClearVehicleTurn(game, actors, vehicle, junction, 0, 90) &&
                        ClearVehicleSegment(game, actors, vehicle, junction, center),
                        $"{choice.Title} fits through the branch into {plot.title}.");
                }
                VerifyDriveAndExit(game, actors, vehicle, body, choice.Title);
            }
            Require(actors.HasHarvestVehicle && vehicles.Count == 2, "Only the purchased tractor and combine exist.");
        }

        private static bool ClearVehicleTurn(FarmGame game, FarmActors actors, object vehicle, Vector3 point,
            int startAngle, int endAngle)
        {
            for (int angle = startAngle; angle <= endAngle; angle += 10)
                if ((bool)Invoke(actors, "VehicleBlocked", game, vehicle, point, Quaternion.Euler(0, angle, 0)))
                    return false;
            return true;
        }

        private static void VerifyDriveAndExit(FarmGame game, FarmActors actors, object vehicle, Transform body, string title)
        {
            var hull = (BoxCollider)vehicle.GetType().GetField("Collider").GetValue(vehicle);
            Vector3 hullCenter = hull.bounds.center;
            Vector3 approach = hullCenter + body.right * (hull.size.x * .5f + .86f);
            approach.y = .04f;
            PlacePlayer(game, approach, hullCenter);
            game.playerCamera.transform.LookAt(hullCenter);
            Require(actors.TryInteract(game) && actors.IsDriving, $"{title} can be boarded from its release bay.");

            Vector3 start = body.position;
            for (int i = 0; i < 18; i++)
                actors.Tick(game, .05f, Vector2.up, Vector2.zero);
            Require(Vector3.Distance(start, body.position) > .75f, $"{title} responds to driving input in its release bay.");
            Require(actors.TryInteract(game) && !actors.IsDriving, $"{title} has space to exit safely in its release bay.");
        }

        private static bool ClearVehicleSegment(FarmGame game, FarmActors actors, object vehicle, Vector3 from, Vector3 to)
        {
            if ((to - from).sqrMagnitude < .001f)
                return true;
            Quaternion rotation = Quaternion.LookRotation(to - from);
            int steps = Mathf.CeilToInt(Vector3.Distance(from, to) / .75f);
            for (int step = 0; step <= steps; step++)
            {
                Vector3 sample = Vector3.Lerp(from, to, (float)step / steps);
                if ((bool)Invoke(actors, "VehicleBlocked", game, vehicle, sample, rotation))
                {
                    Debug.LogWarning($"[FarmLayoutSmoke] Vehicle path blocked at {sample} while heading {rotation.eulerAngles.y:0}°.");
                    return false;
                }
            }
            return true;
        }

        private static Vector3 PlotCenter(FarmPlot plot) => plot.origin.TransformPoint(
            (plot.width - 1) * plot.cellSize * .5f, 0, (plot.depth - 1) * plot.cellSize * .5f);

        private static bool ClearWalkSegment(Vector3 from, Vector3 to) =>
            NavMesh.SamplePosition(from, out var start, .55f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(to, out var end, .55f, NavMesh.AllAreas) &&
            !NavMesh.Raycast(start.position, end.position, out _, NavMesh.AllAreas);

        private static bool HasWalkPath(Vector3 from, Vector3 to)
        {
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
        }

        private static void PlacePlayer(FarmGame game, Vector3 position, Vector3 lookAt)
        {
            var controller = game.player.GetComponent<CharacterController>();
            Vector3 direction = lookAt - position;
            direction.y = 0;
            controller.enabled = false;
            game.player.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            game.playerCamera.transform.localRotation = Quaternion.identity;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private static object Invoke(object target, string method, params object[] arguments) =>
            target.GetType().GetMethod(method, Hidden).Invoke(target, arguments);

        private static void CaptureLayout(FarmGame game)
        {
            var camera = game.playerCamera;
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            float oldFar = camera.farClipPlane;
            bool fog = RenderSettings.fog;
            bool toolVisible = game.heldTool.gameObject.activeSelf;
            try
            {
                game.heldTool.gameObject.SetActive(false);
                camera.farClipPlane = 350;
                camera.transform.position = new Vector3(22, 7.2f, -6.7f);
                camera.transform.LookAt(new Vector3(34, 1f, 36));
                Capture(camera, "farm-layout-driveway.png");

                RenderSettings.fog = false;
                camera.orthographic = true;
                camera.orthographicSize = 71;
                camera.transform.position = new Vector3(-22, 137, -58);
                camera.transform.LookAt(new Vector3(13, 0, 44));
                Capture(camera, "farm-layout-aerial.png");
            }
            finally
            {
                camera.orthographic = false;
                camera.farClipPlane = oldFar;
                camera.transform.SetPositionAndRotation(position, rotation);
                RenderSettings.fog = fog;
                game.heldTool.gameObject.SetActive(toolVisible);
            }
        }

        private static void Capture(Camera camera, string fileName)
        {
            const int width = 1600;
            const int height = 900;
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Preview"));
            Directory.CreateDirectory(directory);
            RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var oldActive = RenderTexture.active;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Path.Combine(directory, fileName), texture.EncodeToPNG());
                Debug.Log($"[FarmLayoutSmoke] Captured {Path.Combine(directory, fileName)}");
            }
            finally
            {
                RenderTexture.active = oldActive;
                UnityEngine.Object.DestroyImmediate(texture);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
            Pass(message);
        }

        private static void Pass(string message) => Debug.Log("[FarmLayoutSmoke] PASS " + message);

        private static void Fail(Exception exception)
        {
            Debug.LogError("[FarmLayoutSmoke] FAIL " + exception);
            Finish(1);
        }

        private static void Finish(int code)
        {
            SessionState.SetInt(Prefix + "ExitCode", code);
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                EditorApplication.ExitPlaymode();
            else
                Exit(code);
        }

        private static void Exit(int code)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Prefix + "Active", false);
            string previous = SessionState.GetString(Prefix + "OldSaveEnv", "");
            Environment.SetEnvironmentVariable(SaveEnvironment, previous.Length == 0 ? null : previous);
            EditorApplication.Exit(code);
        }
    }
}
