using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GridFarm
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(FarmGame))]
    public sealed partial class FarmUI : MonoBehaviour
    {
        private static readonly Color Forest = Hex(0x19392F);
        private static readonly Color Pine = Hex(0x244B3D);
        private static readonly Color Ink = Hex(0x243C33);
        private static readonly Color Muted = Hex(0x5C6B60);
        private static readonly Color Cream = Hex(0xFBF5E8);
        private static readonly Color Paper = Hex(0xEFE7D5);
        private static readonly Color Ivory = Hex(0xFFFCF2);
        private static readonly Color Amber = Hex(0xF3CD79);
        private static readonly Color Sage = Hex(0xB8CFB5);
        private static readonly Color CardShadow = new Color(0.06f, 0.13f, 0.10f, 0.26f);

        private FarmGame farm;
        [SerializeField] private RectTransform optionTemplate;
        [SerializeField] private Button closeButton, resumeButton, saveButton, loadButton, quitButton;
        [SerializeField, Min(0)] private float rowGap = 9f;
        [SerializeField] private Color disabledOptionText = new(0.36f, 0.42f, 0.38f);
        [SerializeField] private Color disabledOptionFill = new(0.94f, 0.91f, 0.84f);
        private Font font;
        private Font ownedFont;
        private Sprite roundedSprite;
        private Texture2D roundedTexture;
        [SerializeField] private RectTransform screen;
        [SerializeField] private CanvasGroup hud;
        [SerializeField] private RectTransform crosshair;
        [SerializeField] private RectTransform prompt;
        [SerializeField] private Text promptLabel;
        [SerializeField] private Text controlsLabel;
        [SerializeField] private Text remainingValue;
        [SerializeField] private Text walletValue;
        [SerializeField] private Text bagValue;
        [SerializeField] private Text toolValue;
        [SerializeField] private Text resetValue;
        [SerializeField] private RectTransform drivingCard;
        [SerializeField] private Text drivingValue;
        [SerializeField] private RectTransform cropProgress;
        [SerializeField] private RectTransform bagProgress;
        [SerializeField] private CanvasGroup toast;
        [SerializeField] private Text toastLabel;

        [SerializeField] private RectTransform stationOverlay;
        private RectTransform stationCard;
        [SerializeField] private Text stationTitle;
        [SerializeField] private Text stationStatus;
        [SerializeField] private Text stationFooter;
        [SerializeField] private Image stationAccent;
        [SerializeField] private ScrollRect stationScroll;
        [SerializeField] private RectTransform stationScrollbar;
        [SerializeField] private RectTransform stationOptions;
        private FarmStation displayedStation;
        private readonly List<OptionRow> rows = new List<OptionRow>();
        private bool optionsDirty;

        [SerializeField] private RectTransform pauseOverlay;
        private RectTransform pauseCard;
        [SerializeField] private Text pauseStatus;
        [SerializeField] private RectTransform bagOverlay;
        [SerializeField] private Text bagSize, bagContents;
        [SerializeField] private Button bagCloseButton;
        private readonly StringBuilder bagText = new();
        private float nextRefresh;

        private sealed class OptionRow
        {
            public RectTransform Root;
            public Text Title;
            public Text Detail;
            public Text Action;
            public Button Button;
            public Button RenameButton;
            public Image Fill;
            public FarmOption Option;
            public Color EnabledText, EnabledFill;
        }

        private void Awake()
        {
            farm = GetComponent<FarmGame>();
            ownedFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 18);
            font = ownedFont != null ? ownedFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var fallbackFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (screen == null)
            {
                roundedSprite = CreatePanelSprite();
                BuildCanvas();
            }
            else
            {
                if (bagOverlay == null || pauseMainButton == null || renameOverlay == null)
                {
                    roundedSprite = CreatePanelSprite();
                    BuildAdditionalPanels();
                }
                foreach (Text label in screen.GetComponentsInChildren<Text>(true))
                {
                    if (label.font == null || label.font == fallbackFont)
                        label.font = font;
                }
            }

            closeButton.onClick.AddListener(farm.ClosePanel);
            resumeButton.onClick.AddListener(farm.TogglePause);
            saveButton.onClick.AddListener(farm.Save);
            loadButton.onClick.AddListener(farm.Restart);
            quitButton.onClick.AddListener(farm.Quit);
            bagCloseButton.onClick.AddListener(farm.CloseBag);
            WireAdditionalPanels();
            EnsureEventSystem();
        }

#if UNITY_EDITOR
        public void CreateEditableCanvas(Sprite panelSprite)
        {
            farm = GetComponent<FarmGame>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            roundedSprite = panelSprite;
            if (screen == null)
                BuildCanvas();
            else
                BuildAdditionalPanels();
            EnsureEventSystem();
            roundedSprite = null;
        }
#endif

        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("Farm UI Events", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
            }
        }

        private void BuildCanvas()
        {
            screen = Node("Farm Canvas", transform);
            Canvas canvas = screen.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            CanvasScaler scaler = screen.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.55f;
            screen.gameObject.AddComponent<GraphicRaycaster>();

            BuildHud();
            BuildStationPanel();
            BuildPausePanel();
            BuildToast();
            optionTemplate = BuildOptionTemplate();
            BuildAdditionalPanels();
        }

        private void OnDestroy()
        {
            if (roundedSprite != null)
                Destroy(roundedSprite);
            if (roundedTexture != null)
                Destroy(roundedTexture);
            if (ownedFont != null)
                Destroy(ownedFont);
        }

        private void LateUpdate()
        {
            FarmStation active = farm.ActiveStation;
            bool showMain = farm.AtMainMenu;
            bool showStation = active != null && !farm.Paused && !showMain;
            bool showPause = farm.Paused && !showMain;
            bool showBag = farm.BagOpen && !showPause && !showMain;
            bool modal = showStation || showPause || showBag;

            hud.gameObject.SetActive(!showMain);
            stationOverlay.gameObject.SetActive(showStation);
            if (!showStation && renameOverlay.gameObject.activeSelf)
                CloseRename();
            pauseOverlay.gameObject.SetActive(showPause);
            bool bagChanged = bagOverlay.gameObject.activeSelf != showBag;
            bagOverlay.gameObject.SetActive(showBag);
            crosshair.gameObject.SetActive(!modal && !farm.IsDriving);
            drivingCard.gameObject.SetActive(farm.IsDriving && !modal);
            hud.alpha = modal ? 0.4f : 1f;

            string focus = farm.FocusExtra;
            if (string.IsNullOrEmpty(focus) && farm.FocusStation != null)
                focus = farm.FocusStation.title;
            bool showPrompt = !showMain && !modal && !farm.IsDriving && !string.IsNullOrEmpty(focus);
            prompt.gameObject.SetActive(showPrompt);
            if (showPrompt)
                promptLabel.text = focus;

            float toastTime = farm.NoticeUntil - Time.unscaledTime;
            bool showToast = toastTime > 0f && !string.IsNullOrEmpty(farm.Notice);
            toast.gameObject.SetActive(showToast);
            if (showToast)
            {
                toastLabel.text = farm.Notice;
                toast.alpha = Mathf.Clamp01(toastTime / 0.35f);
            }

            bool stationChanged = active != displayedStation;
            if (stationChanged)
            {
                displayedStation = active;
                optionsDirty = true;
            }

            if (Time.unscaledTime < nextRefresh && !optionsDirty && !bagChanged)
                return;

            nextRefresh = Time.unscaledTime + 0.15f;
            UpdateHud();
            if (showStation)
                UpdateStation(active, optionsDirty);
            if (showBag)
                UpdateBag();
            if (showPause)
                pauseStatus.text = $"남은 작물 {farm.RemainingCells:N0}칸   ·   보유 자금 {farm.Money:N0} G";
            optionsDirty = false;
        }

        private void BuildHud()
        {
            RectTransform layer = Node("HUD", screen);
            Stretch(layer, 0, 0, 0, 0);
            hud = layer.gameObject.AddComponent<CanvasGroup>();
            hud.blocksRaycasts = false;

            RectTransform farmCard = Card("Field Summary", layer, Forest);
            At(farmCard, 0, 1, 0, 1, 30, -30, 338, 138);
            Left(Label("남은 작물", farmCard, 17, Sage), 20, 12, 122, 27);
            remainingValue = Label("", farmCard, 28, Ivory, TextAnchor.MiddleRight, true);
            SpanTop(remainingValue.rectTransform, 10, 128, 20, 36);
            RectTransform track = Surface("Field Track", farmCard, Pine, false).rectTransform;
            Left(track, 20, 50, 298, 5);
            cropProgress = FillBar(track, Amber);
            toolValue = Label("", farmCard, 22, Ivory, TextAnchor.MiddleLeft, true);
            Left(toolValue, 20, 64, 298, 30);
            resetValue = Label("", farmCard, 15, Sage);
            Left(resetValue, 20, 98, 298, 24);

            RectTransform wallet = Card("Wallet and Bag", layer, Forest);
            At(wallet, 1, 1, 1, 1, -30, -30, 238, 112);
            Left(Label("보유 자금", wallet, 16, Sage), 17, 13, 86, 22);
            walletValue = Label("", wallet, 25, Amber, TextAnchor.MiddleRight, true);
            Right(walletValue, 17, 8, 120, 31);
            Left(Label("가방", wallet, 16, Sage), 17, 54, 64, 24);
            bagValue = Label("", wallet, 20, Ivory, TextAnchor.MiddleRight, true);
            Right(bagValue, 17, 50, 124, 28);
            RectTransform bagTrack = Surface("Bag Track", wallet, Pine, false).rectTransform;
            Left(bagTrack, 17, 87, 204, 5);
            bagProgress = FillBar(bagTrack, Sage);

            controlsLabel = Label("", layer, 16, Ivory, TextAnchor.MiddleLeft, true);
            At(controlsLabel.rectTransform, 0, 0, 0, 0, 34, 25, 560, 30);
            AddTextShadow(controlsLabel, 0.8f);

            drivingCard = Card("Vehicle Summary", layer, Forest);
            At(drivingCard, 0, 0, 0, 0, 30, 68, 445, 53);
            drivingValue = Label("", drivingCard, 19, Ivory, TextAnchor.MiddleLeft, true);
            Stretch(drivingValue.rectTransform, 17, 4, 17, 4);
            drivingCard.gameObject.SetActive(false);

            crosshair = Node("Aim", layer);
            At(crosshair, 0.5f, 0.5f, 0.5f, 0.5f, 0, 0, 34, 34);
            BuildCrosshair(crosshair, new Color(0.08f, 0.17f, 0.13f, 0.8f), 10f, 3f);
            BuildCrosshair(crosshair, Ivory, 8f, 1.5f);

            prompt = Card("Interaction Prompt", layer, Forest);
            At(prompt, 0.5f, 0, 0.5f, 0, 0, 88, 350, 56);
            RectTransform key = Surface("Interaction Key", prompt, Amber).rectTransform;
            Left(key, 10, 9, 41, 38);
            Stretch(Label("E", key, 20, Forest, TextAnchor.MiddleCenter, true).rectTransform, 0, 0, 0, 0);
            promptLabel = Label("", prompt, 20, Ivory, TextAnchor.MiddleLeft, true);
            Stretch(promptLabel.rectTransform, 64, 3, 14, 3);
            prompt.gameObject.SetActive(false);
        }

        private void BuildStationPanel()
        {
            stationOverlay = Overlay("Station Screen");
            stationCard = Card("Station Card", stationOverlay, Cream);
            At(stationCard, 0.5f, 0.5f, 0.5f, 0.5f, 0, 0, 710, 648);

            stationAccent = Surface("Station Accent", stationCard, Amber, false);
            SpanTop(stationAccent.rectTransform, 0, 15, 15, 5);
            stationTitle = Label("", stationCard, 39, Ink, TextAnchor.MiddleLeft, true);
            SpanTop(stationTitle.rectTransform, 22, 30, 110, 57);
            stationStatus = Label("", stationCard, 17, Muted);
            SpanTop(stationStatus.rectTransform, 80, 32, 28, 34);

            closeButton = ActionButton("Station Close", stationCard, "닫기", Paper, Ink);
            Right(closeButton, 24, 36, 68, 42);
            Image divider = Surface("Station Divider", stationCard, Paper, false);
            SpanTop(divider.rectTransform, 124, 28, 28, 1);

            RectTransform view = Node("Options Scroll", stationCard);
            Stretch(view, 28, 137, 28, 77);
            stationScroll = view.gameObject.AddComponent<ScrollRect>();
            stationScroll.horizontal = false;
            stationScroll.movementType = ScrollRect.MovementType.Clamped;
            stationScroll.scrollSensitivity = 30f;
            Image target = Surface(view, new Color(0f, 0f, 0f, 0f), false);
            target.raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();

            stationOptions = Node("Station Options", view);
            stationOptions.anchorMin = new Vector2(0, 1);
            stationOptions.anchorMax = new Vector2(1, 1);
            stationOptions.pivot = new Vector2(0.5f, 1);
            stationOptions.anchoredPosition = Vector2.zero;
            stationOptions.sizeDelta = new Vector2(0, 94f);
            stationScroll.viewport = view;
            stationScroll.content = stationOptions;

            Image scrollTrack = Surface("Options Scrollbar", stationCard, Paper);
            stationScrollbar = scrollTrack.rectTransform;
            stationScrollbar.anchorMin = new Vector2(1, 0);
            stationScrollbar.anchorMax = new Vector2(1, 1);
            stationScrollbar.offsetMin = new Vector2(-21, 78);
            stationScrollbar.offsetMax = new Vector2(-13, -139);
            scrollTrack.raycastTarget = true;
            RectTransform slide = Node("Sliding Area", stationScrollbar);
            Stretch(slide, 0, 2, 0, 2);
            Image scrollHandle = Surface("Handle", slide, Muted, false);
            Stretch(scrollHandle.rectTransform, 1, 0, 1, 0);
            scrollHandle.raycastTarget = true;
            Scrollbar scrollbar = stationScrollbar.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = scrollHandle.rectTransform;
            scrollbar.targetGraphic = scrollHandle;
            stationScroll.verticalScrollbar = scrollbar;
            stationScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            stationScrollbar.gameObject.SetActive(false);

            RectTransform footer = Surface("Station Inventory", stationCard, Paper).rectTransform;
            footer.anchorMin = new Vector2(0, 0);
            footer.anchorMax = new Vector2(1, 0);
            footer.offsetMin = new Vector2(28, 20);
            footer.offsetMax = new Vector2(-28, 65);
            stationFooter = Label("", footer, 16, Ink);
            Stretch(stationFooter.rectTransform, 14, 4, 14, 4);
            stationOverlay.gameObject.SetActive(false);
        }

        private void BuildPausePanel()
        {
            pauseOverlay = Overlay("Pause Screen");
            pauseCard = Card("Pause Card", pauseOverlay, Cream);
            At(pauseCard, 0.5f, 0.5f, 0.5f, 0.5f, 0, 0, 460, 462);
            SpanTop(Surface("Pause Accent", pauseCard, Amber, false).rectTransform, 0, 15, 15, 5);
            SpanTop(Label("일시 정지", pauseCard, 40, Ink, TextAnchor.MiddleLeft, true).rectTransform,
                26, 32, 32, 61);
            pauseStatus = Label("", pauseCard, 17, Muted);
            SpanTop(pauseStatus.rectTransform, 82, 34, 34, 36);

            resumeButton = ActionButton("Resume", pauseCard, "계속하기", Forest, Ivory);
            saveButton = ActionButton("Save", pauseCard, "농장 저장", Paper, Ink);
            loadButton = ActionButton("Load", pauseCard, "마지막 저장 불러오기", Paper, Ink);
            quitButton = ActionButton("Quit", pauseCard, "게임 종료", Paper, Ink);
            Text hint = Label("Esc   계속하기", pauseCard, 15, Muted, TextAnchor.MiddleCenter);
            hint.rectTransform.anchorMin = new Vector2(0, 0);
            hint.rectTransform.anchorMax = new Vector2(1, 0);
            hint.rectTransform.offsetMin = new Vector2(30, 18);
            hint.rectTransform.offsetMax = new Vector2(-30, 48);
            pauseOverlay.gameObject.SetActive(false);
        }

        private void BuildToast()
        {
            RectTransform bar = Card("Farm Notice", screen, Forest);
            At(bar, 0.5f, 1, 0.5f, 1, 0, -29, 445, 52);
            toast = bar.gameObject.AddComponent<CanvasGroup>();
            toast.blocksRaycasts = false;
            toastLabel = Label("", bar, 17, Ivory, TextAnchor.MiddleCenter, true);
            Stretch(toastLabel.rectTransform, 16, 2, 16, 2);
            bar.gameObject.SetActive(false);
        }

        private void BuildBagPanel()
        {
            bagOverlay = Overlay("Bag Screen");
            RectTransform card = Card("Bag Card", bagOverlay, Cream);
            At(card, .5f, .5f, .5f, .5f, 0, 0, 440, 376);
            SpanTop(Label("가방", card, 38, Ink, TextAnchor.MiddleLeft, true).rectTransform, 23, 28, 112, 50);
            bagCloseButton = ActionButton("Bag Close", card, "닫기", Paper, Ink);
            Right(bagCloseButton, 24, 28, 68, 40);
            bagSize = Label("가방 용량 0 / 20", card, 20, Muted);
            SpanTop(bagSize.rectTransform, 78, 30, 30, 35);
            SpanTop(Surface("Bag Divider", card, Paper, false).rectTransform, 122, 28, 28, 2);
            bagContents = Label("가방이 비어 있습니다.", card, 22, Ink, TextAnchor.UpperLeft);
            bagContents.lineSpacing = 1.3f;
            Stretch(bagContents.rectTransform, 30, 146, 30, 24);
            bagOverlay.gameObject.SetActive(false);
        }

        private void UpdateBag()
        {
            bagSize.text = $"가방 용량  {farm.BagCount:N0} / {farm.BagCapacity:N0}";
            bagText.Clear();
            foreach (var crop in farm.crops)
            {
                if (crop == null)
                    continue;
                int count = farm.BagQuantity(crop.id);
                if (count <= 0)
                    continue;
                if (bagText.Length > 0)
                    bagText.AppendLine();
                bagText.Append(crop.title).Append("  ").Append(count.ToString("N0"));
            }
            bagContents.text = bagText.Length > 0 ? bagText.ToString() : "가방이 비어 있습니다.";
        }

        private void UpdateHud()
        {
            remainingValue.text = $"{farm.RemainingCells:N0} / {farm.TotalCells:N0}";
            walletValue.text = $"{farm.Money:N0} G";
            bagValue.text = $"{farm.BagCount:N0} / {farm.BagCapacity:N0}";
            toolValue.text = farm.IsDriving ? "수확 차량 운전 중" : farm.ToolName;
            resetValue.text = ResetStatus();
            drivingValue.text = farm.DrivingStatus;
            SetBar(cropProgress, farm.RemainingCells, farm.TotalCells);
            SetBar(bagProgress, farm.BagCount, farm.BagCapacity);
            controlsLabel.text = farm.IsDriving
                ? "WASD 운전   Space 브레이크   V 시점   E 하차   Q 가방   Esc 메뉴"
                : "WASD 이동   왼쪽 Shift 달리기   좌클릭 수확   E 상호작용   Q 가방   Esc 메뉴";
        }

        private void UpdateStation(FarmStation station, bool resetScroll)
        {
            stationTitle.text = station.title;
            stationAccent.color = station.accent.a > 0f ? station.accent : Amber;
            stationStatus.text = StationStatus(station.kind);
            stationFooter.text = station.kind == FarmStationKind.Sale || station.kind == FarmStationKind.Craft
                ? $"가방  ·  {farm.GetInventorySummary()}"
                : $"{farm.Money:N0} G  ·  가방 {farm.BagCount:N0}/{farm.BagCapacity:N0}  ·  농지 {farm.FieldWidth}×{farm.FieldDepth}";

            IReadOnlyList<FarmOption> options = farm.GetOptions(station.kind);
            int count = options?.Count ?? 0;
            float rowHeight = optionTemplate.rect.height;
            stationOptions.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Max(0f, count * (rowHeight + rowGap) - rowGap));
            stationScrollbar.gameObject.SetActive(stationOptions.rect.height > stationScroll.viewport.rect.height + 1f);

            for (int index = 0; index < count; index++)
            {
                if (index == rows.Count)
                    rows.Add(BuildOptionRow());
                OptionRow row = rows[index];
                FarmOption option = options[index];
                row.Option = option;
                row.Root.gameObject.SetActive(true);
                row.Root.anchoredPosition = optionTemplate.anchoredPosition + Vector2.down * (index * (rowHeight + rowGap));
                row.Title.text = option.Title;
                row.Detail.text = option.Detail;
                row.Action.text = option.ActionLabel;
                UpdateRenameButton(row);
                row.Button.interactable = option.Enabled && option.Execute != null;
                row.Action.color = row.Button.interactable ? row.EnabledText : disabledOptionText;
                row.Fill.color = row.Button.interactable ? row.EnabledFill : disabledOptionFill;
            }

            for (int index = count; index < rows.Count; index++)
                rows[index].Root.gameObject.SetActive(false);

            if (resetScroll)
            {
                stationScroll.StopMovement();
                stationOptions.anchoredPosition = Vector2.zero;
            }
        }

        private RectTransform BuildOptionTemplate()
        {
            RectTransform root = Surface("Station Option Template", stationOptions, Ivory).rectTransform;
            SpanTop(root, 0, 0, 0, 94f);

            Text title = Label("항목 이름", root, 23, Ink, TextAnchor.MiddleLeft, true);
            title.name = "Title";
            SpanTop(title.rectTransform, 7, 15, 152, 37);
            Text detail = Label("항목 설명", root, 16, Muted, TextAnchor.UpperLeft);
            detail.name = "Detail";
            SpanTop(detail.rectTransform, 44, 15, 152, 44);

            Button button = ActionButton("Option Action", root, "선택", Forest, Ivory);
            Right(button, 12, 24, 123, 46);
            root.gameObject.SetActive(false);
            return root;
        }

        private OptionRow BuildOptionRow()
        {
            RectTransform root = Instantiate(optionTemplate, stationOptions, false);
            var row = new OptionRow
            {
                Root = root,
                Title = root.Find("Title").GetComponent<Text>(),
                Detail = root.Find("Detail").GetComponent<Text>(),
                Button = root.Find("Option Action").GetComponent<Button>(),
                RenameButton = root.Find("Rename Worker").GetComponent<Button>()
            };
            row.Action = row.Button.GetComponentInChildren<Text>(true);
            row.Fill = (Image)row.Button.targetGraphic;
            row.EnabledText = row.Action.color;
            row.EnabledFill = row.Fill.color;
            row.Button.onClick.AddListener(() =>
            {
                FarmOption option = row.Option;
                if (option == null || !option.Enabled)
                    return;
                option.Execute?.Invoke();
                nextRefresh = 0f;
            });
            row.RenameButton.onClick.AddListener(() => OpenRename(row.Option));
            return row;
        }

        private string StationStatus(FarmStationKind kind)
        {
            return kind switch
            {
                FarmStationKind.Reset => $"남은 작물 {farm.RemainingCells:N0}/{farm.TotalCells:N0}  ·  {ResetStatus()}",
                FarmStationKind.Sale => $"자동 적재 원에 서면 작물이 옮겨집니다.  ·  손수확 {farm.HandStock:N0}개  ·  차량 {farm.VehicleStock:N0}개",
                FarmStationKind.Craft => $"장착 장비  ·  {farm.ToolName}",
                FarmStationKind.Expansion => $"{farm.FieldWidth}×{farm.FieldDepth}  ·  확장 {farm.FieldLevel}단계  ·  전체 {farm.TotalCells:N0}칸",
                FarmStationKind.Workers => farm.AutoResetUnlocked
                    ? $"자동 재생  ·  {(farm.AutoResetEnabled ? "사용 중" : "사용 안 함")}" : "주민을 고용해 수확과 판매를 맡길 수 있습니다.",
                FarmStationKind.Unload => $"차량 적재함 {farm.VehicleStock:N0}개",
                _ => $"보유 자금 {farm.Money:N0} G"
            };
        }

        private string ResetStatus()
        {
            if (farm.ExpansionResetPending)
                return $"확장 후 재생까지 {Mathf.CeilToInt(farm.ResetRemaining)}초";
            return farm.CanReset ? "농지 재생 가능" : $"재생까지 {Mathf.CeilToInt(farm.ResetRemaining)}초";
        }

        private Button ActionButton(string name, Transform parent, string title, Color fill, Color ink)
        {
            Image image = Surface(name, parent, fill);
            image.raycastTarget = true;
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = Hex(0xD6E3D6),
                selectedColor = Hex(0xD6E3D6),
                pressedColor = Hex(0xADBEAC),
                disabledColor = Color.white,
                colorMultiplier = 1f,
                fadeDuration = 0.1f
            };
            Text text = Label(title, image.transform, 19, ink, TextAnchor.MiddleCenter, true);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 13;
            text.resizeTextMaxSize = 19;
            Stretch(text.rectTransform, 6, 2, 6, 2);
            return button;
        }

        private RectTransform Overlay(string name)
        {
            Image image = Surface(name, screen, new Color(0.06f, 0.13f, 0.10f, 0.68f), false);
            image.raycastTarget = true;
            Stretch(image.rectTransform, 0, 0, 0, 0);
            return image.rectTransform;
        }

        private RectTransform Card(string name, Transform parent, Color fill)
        {
            RectTransform card = Node(name, parent);
            Image shadow = Surface("Shadow", card, CardShadow);
            Stretch(shadow.rectTransform, -2, 6, -2, -9);
            Stretch(Surface("Background", card, fill).rectTransform, 0, 0, 0, 0);
            return card;
        }

        private RectTransform FillBar(RectTransform parent, Color color)
        {
            RectTransform bar = Surface("Fill", parent, color, false).rectTransform;
            Stretch(bar, 0, 0, 0, 0);
            return bar;
        }

        private static void SetBar(RectTransform bar, int count, int max)
        {
            if (bar == null)
                return;
            float amount = max > 0 ? Mathf.Clamp01((float)count / max) : 0f;
            bar.anchorMax = new Vector2(amount, 1f);
        }

        private void BuildCrosshair(RectTransform parent, Color color, float length, float thickness)
        {
            At(Surface("Left", parent, color, false).rectTransform, 0.5f, 0.5f, 0.5f, 0.5f, -10, 0, length, thickness);
            At(Surface("Right", parent, color, false).rectTransform, 0.5f, 0.5f, 0.5f, 0.5f, 10, 0, length, thickness);
            At(Surface("Up", parent, color, false).rectTransform, 0.5f, 0.5f, 0.5f, 0.5f, 0, 10, thickness, length);
            At(Surface("Down", parent, color, false).rectTransform, 0.5f, 0.5f, 0.5f, 0.5f, 0, -10, thickness, length);
        }

        private Text Label(string value, Transform parent, int size, Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft, bool bold = false)
        {
            RectTransform rect = Node("Text", parent);
            Text label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = color;
            label.alignment = alignment;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            label.text = value;
            return label;
        }

        private static void AddTextShadow(Text label, float alpha)
        {
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(1f, -2f);
            shadow.effectColor = new Color(0.05f, 0.13f, 0.08f, alpha);
        }

        private Image Surface(string name, Transform parent, Color color, bool round = true)
        {
            return Surface(Node(name, parent), color, round);
        }

        private Image Surface(RectTransform rect, Color color, bool round)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (round)
            {
                image.sprite = roundedSprite;
                image.type = Image.Type.Sliced;
            }
            return image;
        }

        private Sprite CreatePanelSprite()
        {
            roundedTexture = CreatePanelTexture();
            return Sprite.Create(roundedTexture, new Rect(0, 0, roundedTexture.width, roundedTexture.height),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(15, 15, 15, 15));
        }

        public static Texture2D CreatePanelTexture()
        {
            const int size = 48;
            const float radius = 13f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Farm Rounded Panel",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float cornerX = Mathf.Max(radius - Mathf.Min(x + 0.5f, size - x - 0.5f), 0f);
                    float cornerY = Mathf.Max(radius - Mathf.Min(y + 0.5f, size - y - 0.5f), 0f);
                    float edge = radius - Mathf.Sqrt(cornerX * cornerX + cornerY * cornerY);
                    byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(edge + 0.5f));
                    pixels[x + y * size] = new Color32(255, 255, 255, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static RectTransform Node(string name, Transform parent)
        {
            var node = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static void SpanTop(RectTransform rect, float top, float left, float right, float height)
        {
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(1, 1);
            rect.offsetMin = new Vector2(left, -top - height);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static void At(RectTransform rect, float anchorX, float anchorY, float pivotX, float pivotY,
            float x, float y, float width, float height)
        {
            rect.anchorMin = new Vector2(anchorX, anchorY);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = new Vector2(pivotX, pivotY);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static void Left(Component component, float x, float y, float width, float height)
        {
            At((RectTransform)component.transform, 0, 1, 0, 1, x, -y, width, height);
        }

        private static void Right(Component component, float x, float y, float width, float height)
        {
            At((RectTransform)component.transform, 1, 1, 1, 1, -x, -y, width, height);
        }

        private static Color Hex(uint rgb)
        {
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }
    }
}
