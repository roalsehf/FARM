using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GridFarm
{
    public sealed partial class FarmUI
    {
        [SerializeField] private RectTransform renameOverlay;
        [SerializeField] private Button pauseMainButton;
        [SerializeField] private Text renameError;
        [SerializeField] private InputField renameInput;
        [SerializeField] private Button renameApply, renameCancel;
        private FarmOption renamedWorker;

        private void BuildAdditionalPanels()
        {
            if (bagOverlay == null)
                BuildBagPanel();
            if (pauseMainButton == null)
            {
                pauseMainButton = ActionButton("Main Menu", pauseOverlay.Find("Pause Card"), "메인메뉴로 나가기", Paper, Ink);
                LayoutPauseActions();
            }
            if (renameOverlay == null)
                BuildRenamePanel();
        }

        private void WireAdditionalPanels()
        {
            pauseMainButton.onClick.AddListener(farm.OpenMainMenu);
            renameApply.onClick.AddListener(ApplyRename);
            renameCancel.onClick.AddListener(CloseRename);
        }

        private void LayoutPauseActions()
        {
            var actions = new[] { resumeButton, saveButton, loadButton, pauseMainButton, quitButton };
            for (int i = 0; i < actions.Length; i++)
                SpanTop((RectTransform)actions[i].transform, 130 + i * 55, 32, 32, 45);
        }

#if UNITY_EDITOR
        public void UpdatePauseExitButton()
        {
            if (pauseMainButton == null)
                return;
            var label = pauseMainButton.GetComponentInChildren<Text>(true);
            if (label.text == "메인메뉴로 나가기")
                return;
            label.text = "메인메뉴로 나가기";
            LayoutPauseActions();
        }

        public FarmTitleMenu CreateTitleMenu(Transform parent, Sprite panelSprite)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            roundedSprite = panelSprite;
            var overlay = Node("Main Menu", parent);
            Stretch(overlay, 0, 0, 0, 0);
            var menu = overlay.gameObject.AddComponent<FarmTitleMenu>();
            RectTransform card = Surface("Menu Buttons", overlay, new Color(.08f, .12f, .10f, .87f), false).rectTransform;
            At(card, 0, .5f, 0, .5f, 38, 0, 304, 258);
            Button start = ActionButton("Start Game", card, "게임 시작하기", Paper, Ink);
            Button load = ActionButton("Load Farm", card, "농장 불러오기", Paper, Ink);
            Button reset = ActionButton("Reset Farm Progress", card, "게임 초기화", Paper, Ink);
            Button cancel = ActionButton("Cancel Reset", card, "취소", Paper, Ink);
            SpanTop((RectTransform)start.transform, 26, 22, 22, 48);
            SpanTop((RectTransform)load.transform, 84, 22, 22, 48);
            SpanTop((RectTransform)reset.transform, 142, 22, 22, 48);
            SpanTop((RectTransform)cancel.transform, 202, 22, 22, 34);
            menu.Configure(start, load, reset, cancel);
            roundedSprite = null;
            return menu;
        }
#endif

        private void BuildRenamePanel()
        {
            Button rename = ActionButton("Rename Worker", optionTemplate, "이름 변경", Paper, Ink);
            Right(rename, 12, 54, 123, 30);
            rename.gameObject.SetActive(false);

            Image shade = Surface("Worker Name Editor", stationOverlay, new Color(0, 0, 0, .48f), false);
            shade.raycastTarget = true;
            renameOverlay = shade.rectTransform;
            Stretch(renameOverlay, 0, 0, 0, 0);
            RectTransform card = Card("Worker Name Card", renameOverlay, Cream);
            At(card, .5f, .5f, .5f, .5f, 0, 0, 408, 224);
            SpanTop(Label("주민 이름 변경", card, 27, Ink, TextAnchor.MiddleLeft, true).rectTransform,
                16, 24, 24, 38);
            Image entry = Surface("Worker Name Input", card, Ivory);
            entry.raycastTarget = true;
            SpanTop(entry.rectTransform, 66, 24, 24, 46);
            renameInput = entry.gameObject.AddComponent<InputField>();
            renameInput.targetGraphic = entry;
            renameInput.characterLimit = FarmActors.WorkerNameLimit;
            renameInput.textComponent = Label("", entry.transform, 22, Ink);
            renameInput.textComponent.supportRichText = false;
            Stretch(renameInput.textComponent.rectTransform, 12, 2, 12, 2);

            renameError = Label("", card, 15, Muted);
            SpanTop(renameError.rectTransform, 119, 24, 24, 28);
            renameCancel = ActionButton("Cancel Name", card, "취소", Paper, Ink);
            renameApply = ActionButton("Save Name", card, "저장", Forest, Ivory);
            Right(renameCancel, 118, 160, 82, 42);
            Right(renameApply, 24, 160, 82, 42);
            renameOverlay.gameObject.SetActive(false);
        }

        private void UpdateRenameButton(OptionRow row)
        {
            bool renamable = row.Option.Rename != null;
            if (row.RenameButton.gameObject.activeSelf == renamable)
                return;
            row.RenameButton.gameObject.SetActive(renamable);
            var action = (RectTransform)row.Button.transform;
            var templateAction = (RectTransform)optionTemplate.Find("Option Action");
            action.anchoredPosition = templateAction.anchoredPosition + (renamable ? Vector2.up * 14f : Vector2.zero);
            action.sizeDelta = templateAction.sizeDelta - (renamable ? Vector2.up * 8f : Vector2.zero);
        }

        private void OpenRename(FarmOption option)
        {
            if (option?.Rename == null)
                return;
            renamedWorker = option;
            renameOverlay.gameObject.SetActive(true);
            renameInput.SetTextWithoutNotify(option.EditableName);
            renameError.text = "";
            renameInput.Select();
            renameInput.ActivateInputField();
        }

        private void ApplyRename()
        {
            if (renamedWorker?.Rename(renameInput.text) != true)
            {
                renameError.text = $"이름을 1~{FarmActors.WorkerNameLimit}자로 입력해 주세요.";
                return;
            }
            CloseRename();
            nextRefresh = 0f;
        }

        private void CloseRename()
        {
            renamedWorker = null;
            renameInput.DeactivateInputField();
            renameOverlay.gameObject.SetActive(false);
        }
    }
}
