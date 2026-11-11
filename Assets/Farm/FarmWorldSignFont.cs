using UnityEngine;

namespace GridFarm
{
    [ExecuteAlways]
    public sealed class FarmWorldSignFont : MonoBehaviour
    {
        private static readonly int AtlasProperty = Shader.PropertyToID("_MainTex");

        public Font typeface;
        public MeshRenderer[] labels;

        private MaterialPropertyBlock fontAtlas;

        private void OnEnable()
        {
            if (typeface == null || labels == null)
                return;

            Font.textureRebuilt += UpdateAtlas;
            typeface.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .-", 80, FontStyle.Bold);
            UpdateAtlas(typeface);
        }

        private void OnDisable()
        {
            Font.textureRebuilt -= UpdateAtlas;
        }

        private void UpdateAtlas(Font font)
        {
            if (font != typeface || labels == null)
                return;

            Texture atlas = font.material.mainTexture;
            if (atlas == null)
                return;

            fontAtlas ??= new MaterialPropertyBlock();
            foreach (MeshRenderer label in labels)
            {
                if (label == null)
                    continue;

                label.GetPropertyBlock(fontAtlas);
                fontAtlas.SetTexture(AtlasProperty, atlas);
                label.SetPropertyBlock(fontAtlas);
            }
        }
    }
}
