using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GridFarm
{
    public sealed partial class FarmSceneBuilder
    {
        private const string KoreanSignArt = "Assets/Farm/Signs";
        private const float SignTexturePadding = 1.22f;
        private readonly Dictionary<string, Texture2D> koreanSignTextures = new();
        private Mesh koreanSignQuad;
        private Shader koreanSignShader;

        private float BakedSignWidth(string label, float size)
        {
            Texture2D texture = GetKoreanSignTexture(label);
            return size * SignTexturePadding * texture.width / texture.height;
        }

        private void BakedSignText(Transform parent, string label, Vector3 offset, float size, Color color,
            float angle = 0)
        {
            Transform lettering = At(parent, label, 0, 0, 0);
            lettering.localPosition = offset;
            lettering.localRotation = Quaternion.Euler(0, angle, 0);
            SetKoreanLettering(lettering, label, size, color, false);
        }

        private void FloatingStationLabel(Transform parent, string title, float x, float y, float z, Color accent,
            float textHeight = 0.72f)
        {
            Transform lettering = At(parent, $"공중 안내 · {title}", x, y, z);
            Color color = Color.Lerp(Hex("#FFF4DF"), accent, 0.07f);
            SetKoreanLettering(lettering, title, textHeight, color, true);
        }

        private void SetKoreanLettering(Transform lettering, string label, float size, Color color, bool billboard)
        {
            Texture2D texture = GetKoreanSignTexture(label);
            float height = size * SignTexturePadding;
            float width = height * texture.width / texture.height;
            lettering.localScale = new Vector3(width, height, billboard ? width : 0.01f);

            if (koreanSignShader == null)
                koreanSignShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Farm/FarmKoreanSign.shader");
            if (koreanSignShader == null)
                throw new InvalidOperationException("The Korean sign shader is missing.");

            string kind = billboard ? "Sky" : "Board";
            string tint = ColorUtility.ToHtmlStringRGBA(color);
            Material material = GetMaterial($"{kind} {label} {tint}", koreanSignShader);
            material.SetTexture("_MainTex", texture);
            material.SetColor("_Tint", color);
            material.SetFloat("_Billboard", billboard ? 1 : 0);
            EditorUtility.SetDirty(material);

            lettering.gameObject.AddComponent<MeshFilter>().sharedMesh = GetKoreanSignQuad();
            MeshRenderer renderer = lettering.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            lettering.gameObject.AddComponent<FarmSignLabel>().ConfigureFromBaked(label);
        }

        private Texture2D GetKoreanSignTexture(string label)
        {
            if (koreanSignTextures.TryGetValue(label, out Texture2D texture))
                return texture;

            string path = $"{KoreanSignArt}/{label}.png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException($"The Korean lettering for '{label}' is missing at {path}.");

            if (!importer.alphaIsTransparency || importer.npotScale != TextureImporterNPOTScale.None ||
                importer.wrapMode != TextureWrapMode.Clamp || importer.filterMode != FilterMode.Trilinear ||
                importer.textureCompression != TextureImporterCompression.Uncompressed || !importer.mipmapEnabled)
            {
                importer.alphaIsTransparency = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Trilinear;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            koreanSignTextures.Add(label, texture);
            return texture;
        }

        private Mesh GetKoreanSignQuad()
        {
            if (koreanSignQuad != null)
                return koreanSignQuad;

            string path = $"{ArtPath}/Korean lettering quad.asset";
            koreanSignQuad = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (koreanSignQuad != null)
                return koreanSignQuad;

            koreanSignQuad = new Mesh
            {
                name = "Korean lettering quad",
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f),
                    new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f)
                },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.right, Vector2.one },
                triangles = new[] { 0, 1, 2, 2, 1, 3 }
            };
            // The shader turns the airborne signs, so their culling bounds cover every yaw.
            koreanSignQuad.bounds = new Bounds(Vector3.zero, Vector3.one);
            AssetDatabase.CreateAsset(koreanSignQuad, path);
            return koreanSignQuad;
        }
    }
}
