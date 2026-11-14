using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GridFarm
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshRenderer))]
    [AddComponentMenu("Grid Farm/한글 표지판 글자")]
    public sealed class FarmSignLabel : MonoBehaviour
    {
        const int GlyphSize = 80;
        const string DefaultFontName = "Malgun Gothic";
        static readonly int MainTexture = Shader.PropertyToID("_MainTex");
        static readonly int Tint = Shader.PropertyToID("_Tint");
        static readonly int Billboard = Shader.PropertyToID("_Billboard");
        static readonly int TextScale = Shader.PropertyToID("_TextScale");
        static readonly int GlyphAtlas = Shader.PropertyToID("_GlyphAtlas");
        static readonly int GlyphTexelSize = Shader.PropertyToID("_GlyphTexelSize");
        static readonly Dictionary<string, Font> systemFonts = new(StringComparer.OrdinalIgnoreCase);

        [SerializeField, TextArea(1, 3), InspectorName("표시할 문구")]
        string label;
        [SerializeField, Min(.1f), InspectorName("글자 크기 배율")]
        float textScale = 1;
        [SerializeField, InspectorName("글자색")]
        Color tint = Color.white;
        [SerializeField, InspectorName("카메라 방향으로 회전")]
        bool faceCamera;
        [SerializeField, InspectorName("글꼴 에셋")]
        Font font = null;
        [SerializeField, InspectorName("시스템 글꼴 이름"), Tooltip("글꼴 에셋을 비워 두면 이 이름으로 시스템 글꼴을 찾습니다.")]
        string fontName = DefaultFontName;
        [SerializeField, InspectorName("글꼴 스타일")]
        FontStyle fontStyle = FontStyle.Bold;
        [SerializeField, HideInInspector]
        string bakedLabel;

        MeshRenderer original;
        MeshRenderer lettering;
        Mesh letterMesh;
        Font activeFont;
        MaterialPropertyBlock properties;
        Vector3 measuredScale;
        bool needsRefresh = true;

        public string Text
        {
            get => label;
            set
            {
                if (label == value)
                    return;
                label = value;
                needsRefresh = true;
            }
        }

        public void ConfigureFromBaked(string text)
        {
            label = bakedLabel = text;
            var material = GetComponent<MeshRenderer>().sharedMaterial;
            if (material != null)
            {
                tint = material.GetColor(Tint);
                faceCamera = material.GetFloat(Billboard) > .5f;
            }
            needsRefresh = true;
        }

        void OnEnable()
        {
            original = GetComponent<MeshRenderer>();
            Font.textureRebuilt += OnFontTextureRebuilt;
            needsRefresh = true;
        }

        void OnValidate() => needsRefresh = true;

        void Update()
        {
            if (needsRefresh || transform.localScale != measuredScale)
                RefreshLettering();
        }

        void OnDisable()
        {
            Font.textureRebuilt -= OnFontTextureRebuilt;
            if (original != null)
            {
                original.SetPropertyBlock(null);
                original.ResetLocalBounds();
            }
            if (lettering != null)
            {
                lettering.gameObject.SetActive(false);
                Release(lettering.gameObject);
            }
            if (letterMesh != null)
                Release(letterMesh);
            lettering = null;
            letterMesh = null;
            activeFont = null;
        }

        void OnFontTextureRebuilt(Font rebuilt)
        {
            if (rebuilt == activeFont)
                needsRefresh = true;
        }

        void RefreshLettering()
        {
            needsRefresh = false;
            measuredScale = transform.localScale;
            if (original == null || original.sharedMaterial == null)
                return;

            properties ??= new MaterialPropertyBlock();
            bool blank = string.IsNullOrWhiteSpace(label);
            bool useBaked = label == bakedLabel && font == null && fontStyle == FontStyle.Bold &&
                (string.IsNullOrWhiteSpace(fontName) || string.Equals(fontName, DefaultFontName, StringComparison.OrdinalIgnoreCase));
            activeFont = blank || useBaked ? null : ResolveFont();
            bool custom = activeFont != null && BuildMesh(activeFont);
            ApplyProperties(original, blank || custom ? Color.clear : tint);
            if (lettering != null)
            {
                lettering.enabled = custom;
                if (custom)
                {
                    var atlas = activeFont.material.mainTexture;
                    ApplyProperties(lettering, tint, atlas);
                }
            }
        }

        Font ResolveFont()
        {
            if (font != null)
                return font;
            string family = string.IsNullOrWhiteSpace(fontName) ? DefaultFontName : fontName.Trim();
            if (!systemFonts.TryGetValue(family, out var result) || result == null)
            {
                result = Font.CreateDynamicFontFromOSFont(new[]
                {
                    family, DefaultFontName, "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "Arial"
                }, GlyphSize);
                if (result != null)
                {
                    result.hideFlags = HideFlags.HideAndDontSave;
                    systemFonts[family] = result;
                }
            }
            return result;
        }

        bool BuildMesh(Font typeface)
        {
            string content = label.Replace("\r", string.Empty).Replace("\t", "    ");
            int size = typeface.dynamic ? GlyphSize : 0;
            float em = typeface.dynamic ? GlyphSize : Mathf.Max(1, typeface.fontSize);
            if (typeface.dynamic)
                typeface.RequestCharactersInTexture(content + "?", size, fontStyle);
            if (typeface.material == null || typeface.material.mainTexture == null)
                return false;

            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            float y = 0;
            foreach (string line in content.Split('\n'))
            {
                int firstVertex = vertices.Count;
                float x = 0;
                foreach (char character in line)
                {
                    if (!typeface.GetCharacterInfo(character, out var glyph, size, fontStyle) &&
                        !typeface.GetCharacterInfo('?', out glyph, size, fontStyle))
                        continue;
                    if (glyph.glyphWidth > 0 && glyph.glyphHeight > 0)
                        AddGlyph(glyph, x, y, vertices, uv, triangles);
                    x += glyph.advance;
                }
                for (int i = firstVertex; i < vertices.Count; i++)
                    vertices[i] -= Vector3.right * (x * .5f);
                y -= em * 1.23f;
            }

            if (vertices.Count == 0)
                return false;
            float bottom = float.MaxValue;
            float top = float.MinValue;
            foreach (Vector3 vertex in vertices)
            {
                bottom = Mathf.Min(bottom, vertex.y);
                top = Mathf.Max(top, vertex.y);
            }
            float center = (top + bottom) * .5f;
            float ratio = Mathf.Max(.001f, Mathf.Abs(measuredScale.y)) / Mathf.Max(.001f, Mathf.Abs(measuredScale.x));
            for (int i = 0; i < vertices.Count; i++)
            {
                var vertex = vertices[i];
                vertices[i] = new Vector3(vertex.x * ratio / em, (vertex.y - center) / em, 0);
            }

            EnsureRenderer();
            letterMesh.Clear();
            letterMesh.SetVertices(vertices);
            letterMesh.SetUVs(0, uv);
            letterMesh.SetTriangles(triangles, 0);
            letterMesh.RecalculateBounds();
            return true;
        }

        static void AddGlyph(CharacterInfo glyph, float x, float y, List<Vector3> vertices, List<Vector2> uv, List<int> triangles)
        {
            const float margin = 2;
            int start = vertices.Count;
            vertices.Add(new Vector3(x + glyph.minX - margin, y + glyph.minY - margin));
            vertices.Add(new Vector3(x + glyph.minX - margin, y + glyph.maxY + margin));
            vertices.Add(new Vector3(x + glyph.maxX + margin, y + glyph.minY - margin));
            vertices.Add(new Vector3(x + glyph.maxX + margin, y + glyph.maxY + margin));
            Vector2 u = (glyph.uvBottomRight - glyph.uvBottomLeft) * (margin / glyph.glyphWidth);
            Vector2 v = (glyph.uvTopLeft - glyph.uvBottomLeft) * (margin / glyph.glyphHeight);
            uv.Add(glyph.uvBottomLeft - u - v);
            uv.Add(glyph.uvTopLeft - u + v);
            uv.Add(glyph.uvBottomRight + u - v);
            uv.Add(glyph.uvTopRight + u + v);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start + 2);
            triangles.Add(start + 1);
            triangles.Add(start + 3);
        }

        void EnsureRenderer()
        {
            if (lettering != null)
                return;

            var child = new GameObject("표지판 표시 글자") { hideFlags = HideFlags.HideAndDontSave, layer = gameObject.layer };
            child.transform.SetParent(transform, false);
            letterMesh = new Mesh { name = "표지판 글자", hideFlags = HideFlags.HideAndDontSave };
            child.AddComponent<MeshFilter>().sharedMesh = letterMesh;
            lettering = child.AddComponent<MeshRenderer>();
            lettering.sharedMaterial = original.sharedMaterial;
            lettering.shadowCastingMode = ShadowCastingMode.Off;
            lettering.receiveShadows = false;
            lettering.lightProbeUsage = LightProbeUsage.Off;
            lettering.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        void ApplyProperties(MeshRenderer target, Color color, Texture atlas = null)
        {
            float scale = Mathf.Max(.1f, textScale);
            properties.Clear();
            properties.SetColor(Tint, color);
            properties.SetFloat(Billboard, faceCamera ? 1 : 0);
            properties.SetFloat(TextScale, scale);
            if (atlas != null)
            {
                properties.SetTexture(MainTexture, atlas);
                properties.SetFloat(GlyphAtlas, 1);
                properties.SetVector(GlyphTexelSize, new Vector4(1f / atlas.width, 1f / atlas.height, 0, 0));
            }
            target.SetPropertyBlock(properties);

            var mesh = target.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null)
                return;
            Bounds bounds = mesh.bounds;
            bounds.center *= scale;
            bounds.extents *= scale;
            if (faceCamera)
            {
                Vector3 worldScale = target.transform.lossyScale;
                var safeScale = new Vector3(Mathf.Max(.001f, Mathf.Abs(worldScale.x)),
                    Mathf.Max(.001f, Mathf.Abs(worldScale.y)), Mathf.Max(.001f, Mathf.Abs(worldScale.z)));
                Vector3 outerEdge = bounds.extents + new Vector3(Mathf.Abs(bounds.center.x), Mathf.Abs(bounds.center.y), 0);
                float diameter = new Vector2(outerEdge.x * safeScale.x, outerEdge.y * safeScale.y).magnitude * 2;
                bounds = new Bounds(Vector3.zero, new Vector3(diameter / safeScale.x, diameter / safeScale.y,
                    diameter / safeScale.z));
            }
            target.localBounds = bounds;
        }

        static void Release(UnityEngine.Object resource)
        {
            if (Application.isPlaying)
                Destroy(resource);
            else
                DestroyImmediate(resource);
        }
    }
}
