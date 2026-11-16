using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GridFarm
{
    [DisallowMultipleComponent, RequireComponent(typeof(CanvasGroup))]
    public sealed class FarmTitleMenu : MonoBehaviour
    {
        [SerializeField] Button startButton, loadButton, resetButton, cancelResetButton;
        FarmGame farm;
        CanvasGroup group;
        Text resetLabel;
        Font ownedFont;
        bool resetArmed;

#if UNITY_EDITOR
        public void Configure(Button start, Button load, Button reset, Button cancel)
        {
            startButton = start;
            loadButton = load;
            resetButton = reset;
            cancelResetButton = cancel;
            cancelResetButton.gameObject.SetActive(false);
        }
#endif

        IEnumerator Start()
        {
            group = GetComponent<CanvasGroup>();
            SetVisible(false);
            resetLabel = resetButton.GetComponentInChildren<Text>(true);
            ApplyFont();

            var farmScene = SceneManager.GetSceneByName("FarmScene");
            if (!farmScene.isLoaded)
            {
                yield return SceneManager.LoadSceneAsync("FarmScene", LoadSceneMode.Additive);
                farmScene = SceneManager.GetSceneByName("FarmScene");
            }
            SceneManager.SetActiveScene(farmScene);
            foreach (var root in farmScene.GetRootGameObjects())
            {
                farm = root.GetComponentInChildren<FarmGame>(true);
                if (farm != null)
                    break;
            }
            if (farm == null)
            {
                Debug.LogError("MAIN requires a FarmGame in FarmScene.", this);
                yield break;
            }

            startButton.onClick.AddListener(() =>
            {
                ArmReset(false);
                farm.StartGame();
            });
            loadButton.onClick.AddListener(farm.Restart);
            resetButton.onClick.AddListener(() =>
            {
                if (resetArmed)
                {
                    ArmReset(false);
                    farm.ResetGameProgress();
                }
                else
                    ArmReset(true);
            });
            cancelResetButton.onClick.AddListener(() => ArmReset(false));
            Refresh();
        }

        void ApplyFont()
        {
            var fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            ownedFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 18);
            if (ownedFont == null)
                return;
            foreach (var text in GetComponentsInChildren<Text>(true))
            {
                if (text.font == null || text.font == fallback)
                    text.font = ownedFont;
            }
        }

        void LateUpdate()
        {
            if (farm != null)
                Refresh();
        }

        void Refresh()
        {
            SetVisible(farm.AtMainMenu);
            loadButton.interactable = farm.HasSavedFarm;
        }

        void SetVisible(bool visible)
        {
            group.alpha = visible ? 1f : 0f;
            group.blocksRaycasts = visible;
            group.interactable = visible;
        }

        void ArmReset(bool armed)
        {
            resetArmed = armed;
            resetLabel.text = armed ? "저장 삭제 후 초기화" : "게임 초기화";
            cancelResetButton.gameObject.SetActive(armed);
        }

        void OnDestroy()
        {
            if (ownedFont != null)
                Destroy(ownedFont);
        }
    }
}
