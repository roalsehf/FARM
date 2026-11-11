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
            CreateFacility(parent, FarmStationKind.Upgrade, "장비강화소", "Building_Cottage_01", -17, 5.9f, rust);
            CreateFacility(parent, FarmStationKind.Sale, "작물판매소", "Building_Shed_01", -9, 5.9f, teal);
            CreateFacility(parent, FarmStationKind.Workers, "주민관리소", "Building_Farm_House_01", -1, 6.2f, ink);
            CreateFacility(parent, FarmStationKind.Expansion, "농지확장소", "Building_Cottage_02", 7, 5.9f, teal);

            Transform entry = At(parent, "들녘 농장 입구", -4.4f, 0, -24.4f);
            LocalBox(entry, "기둥", new Vector3(-1.04f, 1.05f, 0), new Vector3(.16f, 2.1f, .18f), timber);
            LocalBox(entry, "기둥", new Vector3(1.04f, 1.05f, 0), new Vector3(.16f, 2.1f, .18f), timber);
            LocalBox(entry, "간판", new Vector3(0, 1.98f, 0), new Vector3(3.05f, .73f, .19f), ink);
            LocalBox(entry, "간판 바탕", new Vector3(0, 1.98f, -.102f), new Vector3(2.91f, .60f, .018f), teal);
            BakedSignText(entry, "들녘 농장", new Vector3(0, 1.98f, -.116f), .40f, Hex("#FFF3DB"));

            Transform reset = At(parent, "농장재생 구역", 0, 0, 0);
            Station(reset, FarmStationKind.Reset, "농장재생", 3, -21, 0, teal);
            FloatingStationLabel(reset, "농장재생", 3.9f, 3.1f, -21.0f, teal.color, .62f);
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
            // The original four identifiers and grid dimensions remain stable for existing saves.
            CreatePlot(parent, "wheat_field", "시작 밀밭", "wheat", 0, 10, 0, honey);
            CreatePlot(parent, "carrot_field", "제1 확장 농지", "carrot", 17, 10, 160, rust);
            CreatePlot(parent, "cabbage_field", "제2 확장 농지", "cabbage", 34, 10, 420, teal);
            CreatePlot(parent, "corn_field", "제3 확장 농지", "corn", 51, 10, 820, ink);
            CreatePlot(parent, "north_field_04", "제4 확장 농지", "cabbage", 68, 16, 1450, teal);
            CreatePlot(parent, "north_field_05", "제5 확장 농지", "corn", 92, 20, 2450, rust);
        }

        private void CreatePlot(Transform parent, string id, string title, string cropId, float z,
            int size, int cost, Material accent)
        {
            float x = FirstCellX;
            float halfGrid = (size - 1) * .5f;
            float middleZ = z + halfGrid;
            Transform root = At(parent, title, 0, 0, 0);
            Transform origin = At(root, "첫 재배 칸", x, 0, z);
            var plot = new FarmPlot
            {
                id = id, title = title, cropId = cropId, origin = origin,
                width = size, depth = size, cellSize = 1, cost = cost
            };
            plots.Add(plot);

            Lane(root, id + " access", 8.6f, .034f, P(FieldRoadX - .55f, middleZ), P(x - .23f, middleZ));
            SmallSign(root, title, x - 2.3f, middleZ - 4.85f, -90, accent, .16f);

            Transform cultivated = At(root, "재배지 바닥", 0, 0, 0);
            plot.cultivatedGround = cultivated.gameObject;
            PavedArea(cultivated, "경작지 테두리", x + halfGrid, middleZ, size + .17f, size + .17f, .041f, soil);
            for (int column = 0; column < size; column++)
                PavedArea(cultivated, "고랑", x + column, middleZ, .62f, size - .19f, .050f, soilDark);

            if (cost > 0)
            {
                Transform reserved = At(root, "미구매 안내", 0, 0, 0);
                plot.lockedMarker = reserved.gameObject;
                SmallSign(reserved, "구매 전", x - 2.3f, middleZ + 4.85f, -90, ink, .15f);
                PavedArea(reserved, "예정지", x + halfGrid, middleZ, size + .12f, size + .12f, .013f, turfLight);
                cultivated.gameObject.SetActive(false);
                return;
            }

            Transform initialVisuals = At(root, "시작 밀 100칸", 0, 0, 0);
            plot.initialVisuals = initialVisuals;
            for (int row = 0; row < size; row++)
            for (int column = 0; column < size; column++)
                Place(initialVisuals, Environment, "Env_Plant_Maze", x + column, z + row,
                    Range(-9f, 9f), Range(.75f, .91f), y: .058f);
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
