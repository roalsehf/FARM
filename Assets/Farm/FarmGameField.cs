using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GridFarm
{
    public sealed partial class FarmGame
    {
        const int CropChunkSize = 16;
        const float ExpansionResetDelay = 3f;

        readonly Dictionary<Vector2Int, FarmCell> fieldGrid = new();
        readonly Dictionary<Vector2Int, CropChunk> cropChunks = new();
        Mesh cropMesh;
        Material[] cropMaterials;
        string displayedCrop;

        int FirstFieldColumn => FieldLevel == 0 ? 0 : Field.expansions[FieldLevel - 1].firstColumn;
        float FieldResetCooldown => Mathf.Max(.1f, resetCooldownSeconds);

        void TickFieldReset(float deltaTime)
        {
            ResetRemaining = Mathf.Max(0f, ResetRemaining - deltaTime);
            if (ExpansionResetPending)
            {
                if (ResetRemaining <= 0f)
                {
                    ExpansionResetPending = false;
                    ResetFarm();
                }
                return;
            }
            if (!AutoResetEnabled || !CanReset)
            {
                autoResetWait = 0f;
                return;
            }
            autoResetWait += deltaTime;
            if (autoResetWait >= autoResetDelaySeconds)
                ResetFarm();
        }

        sealed class CropChunk
        {
            public readonly List<FarmCell> cells = new(CropChunkSize * CropChunkSize);
            public readonly List<Matrix4x4> visible = new(CropChunkSize * CropChunkSize);
            public Bounds bounds;
            public bool dirty;
        }

        public IEnumerable<FarmCell> CellsInRange(Vector3 position, float radius)
        {
            var field = Field;
            Vector3 center = field.origin.InverseTransformPoint(position) / field.cellSize;
            float range = radius / field.cellSize;
            int first = Mathf.Max(FirstFieldColumn, Mathf.CeilToInt(center.x - range));
            int last = Mathf.Min(FirstFieldColumn + FieldWidth - 1, Mathf.FloorToInt(center.x + range));
            int front = Mathf.Max(0, Mathf.CeilToInt(center.z - range));
            int back = Mathf.Min(FieldDepth - 1, Mathf.FloorToInt(center.z + range));
            for (int z = front; z <= back; z++)
            for (int x = first; x <= last; x++)
            {
                if (fieldGrid.TryGetValue(new Vector2Int(x, z), out var cell))
                    yield return cell;
            }
        }

        void SetFieldGround()
        {
            var field = Field;
            var current = FieldLevel == 0 ? field.cultivatedGround : field.expansions[FieldLevel - 1].ground;
            if (field.cultivatedGround != null)
                field.cultivatedGround.SetActive(field.cultivatedGround == current);
            foreach (var expansion in field.expansions)
            {
                if (expansion.ground != null)
                    expansion.ground.SetActive(expansion.ground == current);
            }
            if (current == null)
                return;

            var ground = current.transform;
            var bed = ground.Find("경작지 테두리");
            var furrows = new List<Transform>(FieldWidth);
            foreach (Transform child in ground)
            {
                if (child.name == "고랑")
                    furrows.Add(child);
            }

            float size = field.cellSize;
            float centerX = (FirstFieldColumn + (FieldWidth - 1) * .5f) * size;
            float centerZ = (FieldDepth - 1) * size * .5f;
            if (bed != null)
                PlaceGroundPiece(bed, centerX, centerZ, FieldWidth * size + .17f, FieldDepth * size + .17f);
            if (furrows.Count == 0)
                return;
            while (furrows.Count < FieldWidth)
            {
                var row = Instantiate(furrows[0], ground);
                row.name = "고랑";
                furrows.Add(row);
            }
            for (int i = 0; i < furrows.Count; i++)
            {
                bool active = i < FieldWidth;
                furrows[i].gameObject.SetActive(active);
                if (active)
                    PlaceGroundPiece(furrows[i], (FirstFieldColumn + i) * size, centerZ, .62f * size, FieldDepth * size - .19f);
            }
        }

        void PlaceGroundPiece(Transform piece, float x, float z, float width, float depth)
        {
            var origin = Field.origin;
            var center = origin.TransformPoint(x, 0, z);
            piece.position += Vector3.ProjectOnPlane(center - piece.position, origin.up);
            piece.rotation = origin.rotation;
            var scale = piece.localScale;
            scale.x *= width / piece.TransformVector(Vector3.right).magnitude;
            scale.z *= depth / piece.TransformVector(Vector3.forward).magnitude;
            piece.localScale = scale;
        }

        static bool PreviewMatchesCell(FarmPlot field, Transform crop, int x, int z)
        {
            Vector3 local = field.origin.InverseTransformPoint(crop.position);
            return Mathf.Abs(local.x - x * field.cellSize) < .005f &&
                Mathf.Abs(local.z - z * field.cellSize) < .005f;
        }

        void AddFieldCells()
        {
            var crop = cropById[planted];
            var field = Field;
            var preview = field.initialVisuals;
            bool usePreview = preview != null && crop.id == field.cropId &&
                preview.childCount == field.width * field.depth &&
                PreviewMatchesCell(field, preview.GetChild(0), 0, 0) &&
                PreviewMatchesCell(field, preview.GetChild(preview.childCount - 1), field.width - 1, field.depth - 1);
            if (preview != null)
                preview.gameObject.SetActive(usePreview);

            PrepareCropRendering(crop);
            bool instanced = cropMesh != null;
            float scaleFactor = 1f;
            float lift = .065f;
            Vector3 prefabScale = crop.visual.transform.localScale;
            if (instanced)
            {
                Bounds bounds = cropMesh.bounds;
                Vector3 size = Vector3.Scale(bounds.size, prefabScale);
                scaleFactor = crop.visualSpan / Mathf.Max(.01f, size.x, size.y, size.z);
                lift -= bounds.min.y * prefabScale.y * scaleFactor;
            }

            for (int z = 0; z < FieldDepth; z++)
            for (int x = FirstFieldColumn; x < FirstFieldColumn + FieldWidth; x++)
            {
                var coordinate = new Vector2Int(x, z);
                if (fieldGrid.ContainsKey(coordinate))
                    continue;
                Vector3 position = field.origin.TransformPoint(x * field.cellSize, 0, z * field.cellSize);
                var cell = new FarmCell { X = x, Z = z, Ready = true, Position = position, CropId = crop.id };
                if (usePreview && x >= 0 && x < field.width && z < field.depth)
                    cell.Visual = preview.GetChild(z * field.width + x).gameObject;
                else if (instanced)
                {
                    cell.Transform = Matrix4x4.TRS(position + Vector3.up * lift,
                        CropRotation(field, x, z), prefabScale * scaleFactor);
                    var key = CropChunkKey(cell);
                    if (!cropChunks.TryGetValue(key, out var chunk))
                    {
                        chunk = new CropChunk { bounds = new Bounds(position, Vector3.one * 2f) };
                        cropChunks.Add(key, chunk);
                    }
                    chunk.bounds.Encapsulate(new Bounds(position, Vector3.one * 2f));
                    chunk.cells.Add(cell);
                    chunk.dirty = true;
                }
                else
                    cell.Visual = SpawnCropVisual(crop, field, cell);

                if (cell.Visual != null)
                    cell.Visual.SetActive(true);
                fieldGrid.Add(coordinate, cell);
                cells.Add(cell);
                RemainingCells++;
            }
        }

        static Quaternion CropRotation(FarmPlot field, int x, int z) =>
            field.origin.rotation * Quaternion.Euler(0, (x * 73 + z * 47) % 360, 0);

        GameObject SpawnCropVisual(FarmCrop crop, FarmPlot field, FarmCell cell)
        {
            if (generatedCrops == null)
            {
                generatedCrops = new GameObject("작물 · " + field.title).transform;
                generatedCrops.SetParent(field.origin, false);
            }
            var visual = Instantiate(crop.visual, cell.Position, field.origin.rotation, generatedCrops);
            visual.name = $"{crop.title} [{cell.X + 1}, {cell.Z + 1}]";
            float lift = .065f;
            if (visual.TryGetComponent<Renderer>(out var renderer))
            {
                var bounds = renderer.bounds;
                float span = Mathf.Max(.01f, bounds.size.x, bounds.size.y, bounds.size.z);
                float factor = crop.visualSpan / span;
                visual.transform.localScale *= factor;
                lift += (cell.Position.y - bounds.min.y) * factor;
            }
            visual.transform.SetPositionAndRotation(cell.Position + Vector3.up * lift,
                CropRotation(field, cell.X, cell.Z));
            foreach (var collider in visual.GetComponentsInChildren<Collider>())
                collider.enabled = false;
            return visual;
        }

        // Current crop prefabs each contain a single mesh. Retain the authored-object path for other prefabs.
        void PrepareCropRendering(FarmCrop crop)
        {
            if (displayedCrop == crop.id)
                return;
            ReleaseCropMaterials();
            displayedCrop = crop.id;
            if (!SystemInfo.supportsInstancing || crop.visual.transform.childCount != 0 ||
                !crop.visual.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null ||
                !crop.visual.TryGetComponent<MeshRenderer>(out var renderer))
                return;

            var materials = renderer.sharedMaterials;
            if (materials.Length == 0 || System.Array.Exists(materials, material => material == null))
                return;
            cropMesh = filter.sharedMesh;
            cropMaterials = new Material[cropMesh.subMeshCount];
            for (int i = 0; i < cropMaterials.Length; i++)
                cropMaterials[i] = new Material(materials[Mathf.Min(i, materials.Length - 1)]) { enableInstancing = true };
        }

        static Vector2Int CropChunkKey(FarmCell cell) => new(
            Mathf.FloorToInt(cell.X / (float)CropChunkSize), cell.Z / CropChunkSize);

        void SetCropVisible(FarmCell cell, bool visible)
        {
            if (cell.Visual != null)
                cell.Visual.SetActive(visible);
            else if (cropChunks.TryGetValue(CropChunkKey(cell), out var chunk))
                chunk.dirty = true;
        }

        void LateUpdate()
        {
            if (cropMesh == null)
                return;
            foreach (var chunk in cropChunks.Values)
            {
                if (chunk.dirty)
                {
                    chunk.dirty = false;
                    chunk.visible.Clear();
                    foreach (var cell in chunk.cells)
                    {
                        if (cell.Ready)
                            chunk.visible.Add(cell.Transform);
                    }
                }
                if (chunk.visible.Count == 0)
                    continue;
                for (int i = 0; i < cropMaterials.Length; i++)
                {
                    var rendering = new RenderParams(cropMaterials[i])
                    {
                        worldBounds = chunk.bounds,
                        shadowCastingMode = ShadowCastingMode.Off
                    };
                    Graphics.RenderMeshInstanced(rendering, cropMesh, i, chunk.visible);
                }
            }
        }

        void ReleaseCropMaterials()
        {
            if (cropMaterials != null)
            {
                foreach (var material in cropMaterials)
                    Destroy(material);
            }
            cropMaterials = null;
            cropMesh = null;
        }
    }
}
