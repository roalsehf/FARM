#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;

namespace GridFarm
{
    public sealed partial class FarmUI
    {
        public void InstallHudArtwork(Sprite fieldArtwork, Sprite walletArtwork)
        {
            if (fieldArtwork != null && SetCardArtwork(remainingValue.rectTransform, fieldArtwork, 360f, remainingValue, toolValue, resetValue))
            {
                PositionHudText(remainingValue, new Rect(.26f, .36f, .62f, .18f), 26, Ivory);
                if (cropProgress != null)
                    PositionInArtwork((RectTransform)cropProgress.parent, new Rect(.30f, .55f, .54f, .027f));
                PositionHudText(toolValue, new Rect(.26f, .594f, .62f, .105f), 16, Ivory);
                PositionHudText(resetValue, new Rect(.26f, .704f, .62f, .084f), 13, Sage);
            }

            if (walletArtwork != null && SetCardArtwork(walletValue.rectTransform, walletArtwork, 380f, walletValue, bagValue))
            {
                Color textColor = Hex(0x412A18);
                PositionHudText(walletValue, new Rect(.495f, .205f, .36f, .21f), 24, textColor);
                PositionHudText(bagValue, new Rect(.448f, .59f, .352f, .19f), 23, textColor);
                if (bagProgress != null)
                {
                    var track = (RectTransform)bagProgress.parent;
                    PositionInArtwork(track, new Rect(.49f, .79f, .27f, .014f));
                    track.GetComponent<Image>().color = new Color(.36f, .22f, .12f, .22f);
                    bagProgress.GetComponent<Image>().color = Hex(0x6B7437);
                }
            }
        }

        private static bool SetCardArtwork(RectTransform value, Sprite artwork, float width, params Text[] values)
        {
            var card = (RectTransform)value.parent;
            var background = card.Find("Background").GetComponent<Image>();
            if (background.sprite == artwork)
                return false;

            background.sprite = artwork;
            background.type = Image.Type.Simple;
            background.color = Color.white;
            background.preserveAspect = true;
            card.Find("Shadow").gameObject.SetActive(false);
            card.sizeDelta = new Vector2(width, width * artwork.rect.height / artwork.rect.width);
            foreach (Transform child in card)
            {
                if (child.TryGetComponent<Text>(out var label) && System.Array.IndexOf(values, label) < 0)
                    child.gameObject.SetActive(false);
            }
            return true;
        }

        private static void PositionHudText(Text label, Rect rectangle, int fontSize, Color color)
        {
            PositionInArtwork(label.rectTransform, rectangle);
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = fontSize;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Mathf.Max(10, fontSize - 9);
            label.resizeTextMaxSize = fontSize;
            label.color = color;
        }

        private static void PositionInArtwork(RectTransform element, Rect rectangle)
        {
            element.anchorMin = new Vector2(rectangle.xMin, 1f - rectangle.yMax);
            element.anchorMax = new Vector2(rectangle.xMax, 1f - rectangle.yMin);
            element.offsetMin = element.offsetMax = Vector2.zero;
        }
    }
}
#endif
