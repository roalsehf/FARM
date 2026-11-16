using UnityEngine;

namespace GridFarm
{
    public sealed partial class FarmSceneBuilder
    {
        private const float FieldRoadX = 22f;
        private const float FirstCellX = 32f;
        private const float HubRoadZ = -11f;
        private const float StationFrontZ = -5.7f;

        private void CreateServiceHub(Transform parent)
        {
            CreateFacility(parent, FarmStationKind.Craft, "장비제작소", "Building_Barn_Medium_01", -25, 6.4f, ink);
            CreateFacility(parent, FarmStationKind.Sale, "작물판매소", "Building_Shed_01", -9, 5.9f, teal);
            CreateFacility(parent, FarmStationKind.Workers, "주민관리소", "Building_Farm_House_01", -1, 6.2f, ink);
            CreateFacility(parent, FarmStationKind.Expansion, "농지확장소", "Building_Cottage_02", 7, 5.9f, teal);

            Transform entry = At(parent, "들녘 농장 입구", -5.45f, 0, -34.4f);
            LocalBox(entry, "기둥", new Vector3(-1.04f, 1.05f, 0), new Vector3(.16f, 2.1f, .18f), timber);
            LocalBox(entry, "기둥", new Vector3(1.04f, 1.05f, 0), new Vector3(.16f, 2.1f, .18f), timber);
            LocalBox(entry, "간판", new Vector3(0, 1.98f, 0), new Vector3(3.05f, .73f, .19f), ink);
            LocalBox(entry, "간판 바탕", new Vector3(0, 1.98f, -.102f), new Vector3(2.91f, .60f, .018f), teal);
            BakedSignText(entry, "들녘 농장", new Vector3(0, 1.98f, -.116f), .40f, Hex("#FFF3DB"));

            Transform reset = At(parent, "농장재생 구역", 0, 0, 0);
            Station(reset, FarmStationKind.Reset, "농장재생", 3, -21, 0, teal);
            FloatingStationLabel(reset, "농장재생", 3.9f, 2.9f, -21.0f, teal.color, .58f);
            SmallSign(parent, "농지 진입로 →", 12.9f, -9.0f, 0, teal, .21f, "농지 진입로");
            FloatingStationLabel(parent, "농지 진입로", 21.9f, 3.9f, -3.0f, teal.color, .76f);
        }

        private void CreateFacility(Transform parent, FarmStationKind kind, string title, string prefab, float x,
            float span, Material accent)
        {
            Transform facility = At(parent, title + " 구역", 0, 0, 0);
            GameObject building = Place(facility, Buildings, prefab, x, -1.6f, 0, span, true);
            PavedArea(facility, "보행 접근로", x, -6.1f, 4.1f, 4.4f, .042f, roadLight);
            Station(facility, kind, title, x, StationFrontZ, 0, accent);
            if (kind == FarmStationKind.Sale)
                Place(facility, Props, "Prop_Wheel_Barrow_01", x - 2.1f, -4.5f, 32, 1.07f);

            float labelHeight = TryBounds(building, out var bounds) ? bounds.max.y + .97f : 5.2f;
            FloatingStationLabel(facility, title, x, labelHeight, -2.2f, accent.color, .83f);
        }

        private void CreateVehicleFacilities(Transform parent)
        {
            Transform purchase = At(parent, "농기계 구매·출고", 0, 0, 0);
            GameObject garage = Place(purchase, Buildings, "Building_Barn_Small_01", 12, -26, 180, 6.8f, true);
            PavedArea(purchase, "구매소 접근로", 12, -20.25f, 4.7f, 5.9f, .044f, roadLight);
            Station(purchase, FarmStationKind.Vehicles, "농기계구매소", 12, -21, 180, rust, -1.55f);
            float roof = TryBounds(garage, out var garageBounds) ? garageBounds.max.y : 4.5f;
            FloatingStationLabel(purchase, "농기계구매소", 12, roof + 1.0f, -24.7f, rust.color, .87f);
            DrawVehicleBay(purchase, "트랙터 출고", 22, -22, 7.4f, 9.5f);
            DrawVehicleBay(purchase, "콤바인 출고", 32, -22, 8.4f, 10.4f);
            stations.Add(FarmScenePresentation.ConfigureDispatch(
                purchase.Find("트랙터 출고 구획/트랙터 출고 표지판"), FarmStationKind.TractorDispatch, "트랙터 출고장"));
            stations.Add(FarmScenePresentation.ConfigureDispatch(
                purchase.Find("콤바인 출고 구획/콤바인 출고 표지판"), FarmStationKind.HarvesterDispatch, "콤바인 출고장"));

            Transform unload = At(parent, "차량 하역장 구역", 0, 0, 0);
            Place(unload, Buildings, "Building_Barn_Big_01", -33.5f, -23, 90, 8.0f, true);
            DrawVehicleBay(unload, "차량하역장", -24, -23, 8.6f, 11f);
            Station(unload, FarmStationKind.Unload, "차량하역장", -19, -23, 90, teal, 1.12f);
            FloatingStationLabel(unload, "차량하역장", -24, 4.65f, -23, teal.color, .88f);
        }

        private void DrawVehicleBay(Transform parent, string title, float x, float z, float width, float depth)
        {
            Transform bay = At(parent, title + " 구획", 0, 0, 0);
            PavedArea(bay, "구획 바닥", x, z, width, depth, .048f, slate);
            for (int side = -1; side <= 1; side += 2)
                PavedArea(bay, "측면 표시선", x + side * (width * .5f - .21f), z,
                    .15f, depth - .38f, .053f, honey);
            PavedArea(bay, "후면 표시선", x, z - depth * .5f + .21f, width - .25f, .15f, .054f, honey);

            if (title != "차량하역장")
                SmallSign(bay, title, x + width * .5f + .55f, z - depth * .35f, 0, ink, .16f);
        }

        private void CreateFields(Transform parent)
        {
            const int starterSize = 10;
            const string title = "시작 밀밭";
            Transform root = At(parent, title, 0, 0, 0);
            Transform origin = At(root, "첫 재배 칸", FirstCellX, 0, 0);
            GameObject starterGround = CreateFieldGround(root, starterSize, starterSize);
            Transform initialVisuals = At(root, $"시작 밀 {starterSize * starterSize}칸", 0, 0, 0);

            plots.Add(new FarmPlot
            {
                id = "wheat_field", title = title, cropId = "wheat", origin = origin,
                width = starterSize, depth = starterSize, cellSize = 1,
                cultivatedGround = starterGround, initialVisuals = initialVisuals,
                expansions = new[]
                {
                    CreateFieldExpansion(root, 10, 20, 90),
                    CreateFieldExpansion(root, 20, 20, 240),
                    CreateFieldExpansion(root, 20, 40, 600),
                    CreateFieldExpansion(root, 40, 40, 1400, -16),
                    CreateFieldExpansion(root, 40, 80, 3400, -16),
                    CreateFieldExpansion(root, 80, 80, 7800, -49),
                    CreateFieldExpansion(root, 106, 121, 17500, -74)
                }
            });

            const float drivewayCenter = (starterSize - 1) * .5f;
            Lane(root, "wheat_field driveway", 6.8f, .034f,
                P(FieldRoadX - .55f, drivewayCenter), P(FirstCellX - .45f, drivewayCenter));
            SmallSign(root, title, FirstCellX - 2.3f, drivewayCenter - 3.9f, -90, honey, .16f);

            for (int row = 0; row < starterSize; row++)
            for (int column = 0; column < starterSize; column++)
                Place(initialVisuals, Environment, "Env_Plant_Maze", FirstCellX + column, row,
                    Range(-9f, 9f), Range(.75f, .91f), y: .058f);
        }

        private FarmPlotExpansion CreateFieldExpansion(Transform parent, int width, int depth, int cost, int firstColumn = 0)
        {
            GameObject ground = CreateFieldGround(parent, width, depth, firstColumn);
            ground.SetActive(false);
            return new FarmPlotExpansion
            {
                width = width, depth = depth, firstColumn = firstColumn, cost = cost, ground = ground
            };
        }

        private GameObject CreateFieldGround(Transform parent, int width, int depth, int firstColumn = 0)
        {
            float firstX = FirstCellX + firstColumn;
            float centerZ = (depth - 1) * .5f;
            Transform ground = At(parent, $"재배지 바닥 {width}×{depth}", 0, 0, 0);
            PavedArea(ground, "경작지 테두리", firstX + (width - 1) * .5f, centerZ,
                width + .17f, depth + .17f, .041f, soil);
            for (int column = 0; column < width; column++)
                PavedArea(ground, "고랑", firstX + column, centerZ, .62f, depth - .19f, .050f, soilDark);
            return ground.gameObject;
        }

        private void PavedArea(Transform parent, string name, float x, float z, float width, float depth,
            float top, Material material)
        {
            const float thickness = .012f;
            GameObject pad = Box(parent, name, new Vector3(x, top - thickness * .5f, z),
                new Vector3(width, thickness, depth), material);
            pad.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
