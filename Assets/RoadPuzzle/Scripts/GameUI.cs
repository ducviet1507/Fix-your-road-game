using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RoadPuzzle
{
    /// <summary>
    /// Builds the portrait mobile UI in code. Layout follows the original game:
    /// a dark translucent tool bar along the bottom (tool slots with "uses left" dots, undo/restart on the right),
    /// a hint bubble above it, and level info at the top.
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        public const float BarHeight = 236f;
        // room above the cards for the uses-left dots (the selected card pops up), so they never touch the bar's top edge
        const float BarTopPad = 26f;
        const float BarSide = 150f;   // width reserved for Restart (right) in the tool bar
        const float BarLeftFull = 236f;   // Undo + Redo (left)
        /// <summary>Undo / Redo buttons in the bar. Hidden for now (the cards get the room); GameManager.Undo / Redo still work.</summary>
        const bool ShowUndoRedo = false;
        static float BarLeft => ShowUndoRedo ? BarLeftFull : 0f;

        RoadGameManager gm;
        UiSkin skin;
        Font font;
        Sprite rounded, circle, vignette;
        public RectTransform CanvasRect { get; private set; }

        Text levelNumber, levelSmall, levelTitle, hintText, toastText;
        RectTransform hintBubble, bar, toolRow, toast;
        Image soundIcon;
        // step hint: [tool chip] text [step pips] [cancel]
        Image hintChip, hintChipIcon;
        RectTransform hintPips, hintCancel, hintConfirm;
        Image hintConfirmBg;
        readonly List<Image> pipImages = new List<Image>();

        class ToolSlot
        {
            public ToolType tool;
            public RectTransform root, body, badge, dots;
            public Image tile, icon, underline, badgeFace, badgeShade;
            public Text count;
            public int lastCount = -1;
            public RectTransform art;
            public float tileSize;
            public int artRot, artFlip = -1;
        }
        readonly List<ToolSlot> slots = new List<ToolSlot>();
        readonly RectTransform[] arrows = new RectTransform[4];
        readonly RectTransform[] arrowIcons = new RectTransform[4];

        GameObject winPanel, newToolPanel, levelPanel, settingsPanel, timeUpPanel, loadingPanel;
        Text timerText, diffText, loadingTip;
        Image diffPill, timerPill;
        RectTransform levelContent, loadingFill;
        ScrollRect levelScroll;
        CanvasGroup loadingGroup;
        Button timeUpButton;
        bool lowTime;
        Action refreshSettings;
        Text winTitle, winSub, winButtonText, newToolTitle;
        Button winButton, newToolButton;
        RectTransform newToolList, levelGrid;
        float toastTime;

        // ------------------------------------------------------------ setup
        public void Build(RoadGameManager manager, UiSkin uiSkin)
        {
            gm = manager;
            skin = uiSkin ? uiSkin : ScriptableObject.CreateInstance<UiSkin>();
            font = skin.font ? skin.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rounded = MakeRounded(96, 34);
            circle = MakeRounded(128, 64);
            vignette = MakeVignette(128);

            if (!FindAnyObjectByType<EventSystem>())
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                es.transform.SetParent(transform, false);
            }

            var canvasGo = new GameObject("GameCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f; // portrait: scale by width
            CanvasRect = canvasGo.GetComponent<RectTransform>();

            // dark vignette around the map (behind all UI)
            var vig = Rect("Vignette", CanvasRect);
            Stretch(vig);
            var vigImg = vig.gameObject.AddComponent<Image>();
            vigImg.sprite = vignette; vigImg.color = new Color(0f, 0f, 0f, 0.55f); vigImg.raycastTarget = false;

            var safe = Rect("SafeArea", CanvasRect);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeArea>();
            safeArea = safe;

            BuildTopBar(safe);
            BuildBottomBar(safe);
            BuildHint(safe);
            BuildArrows();
            BuildToast();
            BuildWinPanel();
            BuildNewToolPanel();
            BuildLevelPanel();
            BuildSettingsPanel();
            BuildTimeUpPanel();
            BuildLoadingPanel();
        }

        void Update()
        {
            if (toast && toast.gameObject.activeSelf && Time.unscaledTime > toastTime) toast.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ top
        void BuildTopBar(RectTransform safe)
        {
            const float size = 104f, margin = 28f, top = -26f, gap = 14f;

            var levels = IconButton(safe, "Btn_Levels", skin.iconLevels, size, () => { SfxPlayer.Play(Sfx.UIButton); ShowLevelSelect(); });
            levels.anchorMin = levels.anchorMax = new Vector2(0, 1); levels.pivot = new Vector2(0, 1);
            levels.anchoredPosition = new Vector2(margin, top);

            // right: settings (undo / restart live in the tool bar, within thumb reach)
            var settings = IconButton(safe, "Btn_Settings", skin.iconSettings ? skin.iconSettings : skin.iconLevels, size, () => { SfxPlayer.Play(Sfx.UIButton); ShowSettings(); });
            settings.anchorMin = settings.anchorMax = new Vector2(1, 1); settings.pivot = new Vector2(1, 1);
            settings.anchoredPosition = new Vector2(-margin, top);

            // level title plate between the left and right buttons
            float left = margin + size + gap;
            float right = margin + size + gap;
            float plateW = 1080f - left - right;
            var plate = Chunky(safe, "TitlePlate", new Vector2(plateW, size), skin.paper, skin.paperShade, 10, out var plateFace, out _, false);
            plate.anchorMin = plate.anchorMax = new Vector2(0, 1); plate.pivot = new Vector2(0, 1);
            plate.anchoredPosition = new Vector2(left, top);

            var badge = Img("Badge", plateFace, circle, skin.primary);
            Anchor(badge.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(70, 70));
            levelNumber = Label("Num", badge.transform, "1", 40, Color.white, TextAnchor.MiddleCenter);
            Stretch(levelNumber.rectTransform); AddShadow(levelNumber);

            levelSmall = Label("Small", plateFace, "LEVEL 1 OF 15", 22, new Color(0.45f, 0.52f, 0.66f), TextAnchor.LowerLeft);
            Stretch(levelSmall.rectTransform);
            levelSmall.rectTransform.offsetMin = new Vector2(96, 50); levelSmall.rectTransform.offsetMax = new Vector2(-12, -6);
            levelTitle = Label("Title", plateFace, "Level", 36, skin.ink, TextAnchor.UpperLeft);
            Stretch(levelTitle.rectTransform);
            levelTitle.rectTransform.offsetMin = new Vector2(96, 2); levelTitle.rectTransform.offsetMax = new Vector2(-12, -46);
            levelTitle.horizontalOverflow = HorizontalWrapMode.Overflow;

            // status row: difficulty pill + countdown
            var status = Rect("StatusRow", safe);
            status.anchorMin = status.anchorMax = new Vector2(0.5f, 1); status.pivot = new Vector2(0.5f, 1);
            status.anchoredPosition = new Vector2(0, top - size - 28); status.sizeDelta = new Vector2(420, 60);   // centred on the turn buttons beside it
            var sl = status.gameObject.AddComponent<HorizontalLayoutGroup>();
            sl.spacing = 14; sl.childAlignment = TextAnchor.MiddleCenter;
            sl.childControlWidth = sl.childControlHeight = false; sl.childForceExpandWidth = sl.childForceExpandHeight = false;
            diffPill = Img("Difficulty", status, rounded, DifficultyInfo.Color(Difficulty.Normal));
            diffPill.rectTransform.sizeDelta = new Vector2(190, 58); diffPill.raycastTarget = false;
            diffText = Label("T", diffPill.transform, "NORMAL", 30, Color.white, TextAnchor.MiddleCenter);
            Stretch(diffText.rectTransform); AddShadow(diffText);
            timerPill = Img("Timer", status, rounded, new Color(0.05f, 0.07f, 0.12f, 0.72f));
            timerPill.rectTransform.sizeDelta = new Vector2(190, 58); timerPill.raycastTarget = false;
            timerText = Label("T", timerPill.transform, "2:00", 36, Color.white, TextAnchor.MiddleCenter);
            Stretch(timerText.rectTransform);

            // turn the map a quarter turn (drag or twist with two fingers works too)
            const float rot = 88f;
            float rotY = top - size - 14f;
            var turnL = IconButton(safe, "Btn_TurnLeft", skin.iconRotate, rot, () => gm.RotateView(-1));
            turnL.anchorMin = turnL.anchorMax = new Vector2(0, 1); turnL.pivot = new Vector2(0, 1);
            turnL.anchoredPosition = new Vector2(margin + (size - rot) * 0.5f, rotY);
            var turnR = IconButton(safe, "Btn_TurnRight", skin.iconRotate, rot, () => gm.RotateView(1));
            turnR.anchorMin = turnR.anchorMax = new Vector2(1, 1); turnR.pivot = new Vector2(1, 1);
            turnR.anchoredPosition = new Vector2(-margin - (size - rot) * 0.5f, rotY);
            turnR.Find("Face/Icon").localScale = new Vector3(-1, 1, 1);   // mirrored = clockwise
            // the map is locked like the original's: no turning
            turnL.gameObject.SetActive(false);
            turnR.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ bottom bar (like the original)
        void BuildBottomBar(RectTransform safe)
        {
            bar = Rect("ToolBar", safe);
            bar.anchorMin = new Vector2(0, 0); bar.anchorMax = new Vector2(1, 0); bar.pivot = new Vector2(0.5f, 0);
            bar.anchoredPosition = Vector2.zero; bar.sizeDelta = new Vector2(0, BarHeight);
            var bg = bar.gameObject.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.07f, 0.12f, 0.72f);
            // thin light line on top of the bar
            var line = Img("TopLine", bar, null, new Color(1f, 1f, 1f, 0.12f));
            line.rectTransform.anchorMin = new Vector2(0, 1); line.rectTransform.anchorMax = new Vector2(1, 1);
            line.rectTransform.pivot = new Vector2(0.5f, 1); line.rectTransform.sizeDelta = new Vector2(0, 3); line.rectTransform.anchoredPosition = Vector2.zero;

            // undo + redo (left) and restart (right), flat white icons like the original's bar
            var undo = BarButton(bar, "Btn_Undo", skin.iconUndo, "UNDO", 0f, () => gm.Undo(), BarLeftFull * 0.5f, 0f);
            var redo = BarButton(bar, "Btn_Redo", skin.iconUndo, "REDO", 0f, () => gm.Redo(), BarLeftFull * 0.5f, BarLeftFull * 0.5f);
            redo.Find("Icon").localScale = new Vector3(-1, 1, 1);   // mirrored undo arrow
            undo.gameObject.SetActive(ShowUndoRedo);
            redo.gameObject.SetActive(ShowUndoRedo);
            BarButton(bar, "Btn_Restart", skin.iconRestart, "RESTART", 1f, () => gm.Restart(), BarSide, 0f);
            for (int i = 0; i < 2; i++)
            {
                var sep = Img("Sep" + i, bar, null, new Color(1f, 1f, 1f, 0.12f));
                sep.raycastTarget = false;
                if (i == 0 && !ShowUndoRedo) sep.gameObject.SetActive(false);
                Anchor(sep.rectTransform, new Vector2(i, 0.5f), new Vector2(i, 0.5f), new Vector2(i == 0 ? BarLeft : -BarSide, -BarTopPad * 0.5f), new Vector2(3, (BarHeight - BarTopPad) * 0.55f));
            }

            // card row between them
            toolRow = Rect("Tools", bar);
            toolRow.anchorMin = new Vector2(0, 0); toolRow.anchorMax = new Vector2(1, 1);
            toolRow.offsetMin = new Vector2(BarLeft + 8, 8); toolRow.offsetMax = new Vector2(-BarSide - 8, -6 - BarTopPad);
            var hl = toolRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8; hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = hl.childControlHeight = false; hl.childForceExpandWidth = hl.childForceExpandHeight = false;
        }

        RectTransform BarButton(Transform parent, string name, Sprite icon, string label, float side, Action onClick, float width, float offset)
        {
            var r = Rect(name, parent);
            r.anchorMin = r.anchorMax = new Vector2(side, 0.5f);
            r.pivot = new Vector2(side, 0.5f);
            r.sizeDelta = new Vector2(width, BarHeight - 20f - BarTopPad); r.anchoredPosition = new Vector2(side == 0f ? offset : -offset, -BarTopPad * 0.5f);
            var hit = r.gameObject.AddComponent<Image>(); hit.color = new Color(1, 1, 1, 0.001f);
            var ic = Icon(r, icon, 64, new Color(1f, 1f, 1f, 0.92f));
            ic.name = "Icon";
            ic.rectTransform.anchoredPosition = new Vector2(0, 16);
            var t = Label("L", r, label, 24, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleCenter);
            Anchor(t.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 28), new Vector2(0, 30));
            var b = r.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.targetGraphic = hit;
            b.onClick.AddListener(() => onClick());
            r.gameObject.AddComponent<PressScale>();
            return r;
        }

        void BuildHint(RectTransform safe)
        {
            hintBubble = Rect("Hint", safe);
            hintBubble.anchorMin = hintBubble.anchorMax = new Vector2(0.5f, 0);
            hintBubble.pivot = new Vector2(0.5f, 0);
            hintBubble.anchoredPosition = new Vector2(0, BarHeight + 22);
            var bg = hintBubble.gameObject.AddComponent<Image>();
            bg.sprite = rounded; bg.type = Image.Type.Sliced; bg.color = new Color(0.05f, 0.07f, 0.12f, 0.8f);
            bg.raycastTarget = false;
            var lg = hintBubble.gameObject.AddComponent<HorizontalLayoutGroup>();
            lg.padding = new RectOffset(12, 30, 10, 10);
            lg.spacing = 18; lg.childAlignment = TextAnchor.MiddleLeft;
            lg.childControlWidth = lg.childControlHeight = true;
            lg.childForceExpandWidth = lg.childForceExpandHeight = false;
            var fit = hintBubble.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // tool chip: the active tool's colour + icon, so the hint visibly belongs to it
            hintChip = Img("Chip", hintBubble, circle, Color.white);
            hintChip.raycastTarget = false;
            Fixed(hintChip.gameObject, 72, 72);
            hintChipIcon = Icon(hintChip.transform, null, 44, Color.white);

            hintText = Label("Text", hintBubble, "", 36, Color.white, TextAnchor.MiddleLeft);
            hintText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // step pips (● ○) for two-step tools
            hintPips = Rect("Pips", hintBubble);
            var pl = hintPips.gameObject.AddComponent<HorizontalLayoutGroup>();
            pl.spacing = 8; pl.childAlignment = TextAnchor.MiddleCenter;
            pl.childControlWidth = pl.childControlHeight = false; pl.childForceExpandWidth = pl.childForceExpandHeight = false;
            Fixed(hintPips.gameObject, 2 * 18 + 8, 64);
            for (int i = 0; i < 2; i++)
            {
                var pip = Img("Pip" + i, hintPips, circle, Color.white);
                pip.rectTransform.sizeDelta = new Vector2(18, 18); pip.raycastTarget = false;
                pipImages.Add(pip);
            }

            // ✕ puts a lifted tile back
            hintCancel = Rect("Cancel", hintBubble);
            Fixed(hintCancel.gameObject, 84, 84);   // thumb-sized
            var cancelBg = hintCancel.gameObject.AddComponent<Image>();
            cancelBg.sprite = circle; cancelBg.color = new Color(1f, 1f, 1f, 0.16f);
            Icon(hintCancel, skin.iconClose, 40, Color.white);
            var cb = hintCancel.gameObject.AddComponent<Button>();
            cb.transition = Selectable.Transition.None; cb.targetGraphic = cancelBg;
            cb.onClick.AddListener(() => gm.CancelAim());
            hintCancel.gameObject.AddComponent<PressScale>();

            // ✓ uses an armed one-tap tool without reaching up to the map
            hintConfirm = Rect("Confirm", hintBubble);
            Fixed(hintConfirm.gameObject, 96, 84);
            hintConfirmBg = hintConfirm.gameObject.AddComponent<Image>();
            hintConfirmBg.sprite = rounded; hintConfirmBg.type = Image.Type.Sliced; hintConfirmBg.color = Color.white;
            Icon(hintConfirm, skin.iconCheck, 46, Color.white);
            var okb = hintConfirm.gameObject.AddComponent<Button>();
            okb.transition = Selectable.Transition.None; okb.targetGraphic = hintConfirmBg;
            okb.onClick.AddListener(() => gm.ConfirmAim());
            hintConfirm.gameObject.AddComponent<PressScale>();
            hintConfirm.gameObject.SetActive(false);

            // turn / flip the card's pattern (the original's Q / E / F keys), just above the hint
            aimRow = Rect("AimControls", safe);
            aimRow.anchorMin = aimRow.anchorMax = new Vector2(0.5f, 0);
            aimRow.pivot = new Vector2(0.5f, 0);
            aimRow.anchoredPosition = new Vector2(0, BarHeight + 22 + 104 + 18);
            aimRow.sizeDelta = new Vector2(3 * 112 + 2 * 22, 112);
            var al = aimRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            al.spacing = 22; al.childAlignment = TextAnchor.MiddleCenter;
            al.childControlWidth = al.childControlHeight = false; al.childForceExpandWidth = al.childForceExpandHeight = false;
            turnLeftBtn = AimButton("TurnLeft", skin.iconRotate, false, () => gm.TurnAim(-1));
            flipBtn = AimButton("Flip", skin.iconSwap, false, () => gm.FlipAim());
            turnRightBtn = AimButton("TurnRight", skin.iconRotate, true, () => gm.TurnAim(1));
            aimRow.gameObject.SetActive(false);
        }

        RectTransform aimRow, turnLeftBtn, turnRightBtn, flipBtn;

        RectTransform AimButton(string name, Sprite icon, bool mirror, Action onClick)
        {
            var col = new Color(0.05f, 0.07f, 0.12f, 0.85f);
            var r = Chunky(aimRow, name, new Vector2(112, 112), col, new Color(0f, 0f, 0f, 0.6f), 8, out var face, out var faceImg, true, circle);
            var ic = Icon(face, icon, 60, Color.white);
            if (mirror) ic.rectTransform.localScale = new Vector3(-1, 1, 1);
            var b = r.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None; b.targetGraphic = faceImg;
            b.onClick.AddListener(() => onClick());
            return r;
        }

        static void Fixed(GameObject go, float w, float h)
        {
            var le = go.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = w; le.minHeight = le.preferredHeight = h;
        }

        void BuildArrows()
        {
            var push = ToolInfo.Color(ToolType.Push);
            for (int i = 0; i < 4; i++)
            {
                int d = i;
                var a = Chunky(CanvasRect, "Arrow" + (Dir)i, new Vector2(116, 116), push, Shade(push), 9, out var face, out var faceImg, true, circle);
                var icon = Icon(face, skin.iconArrow, 60, Color.white);
                arrowIcons[i] = icon.rectTransform;
                var b = a.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None; b.targetGraphic = faceImg;
                b.onClick.AddListener(() => { });
                a.gameObject.AddComponent<CanvasGroup>();
                a.gameObject.SetActive(false);
                arrows[i] = a;
            }
        }

        static readonly Color ToastError = new Color(0.86f, 0.27f, 0.3f, 0.95f), ToastInfo = new Color(0.16f, 0.17f, 0.24f, 0.9f);
        Image toastImg;
        RectTransform safeArea;

        void BuildToast()
        {
            toast = Rect("Toast", CanvasRect);
            // sits below the top bar + difficulty/timer row (inside the safe area) so it never covers them
            toast.SetParent(safeArea ? safeArea : CanvasRect, false);
            Anchor(toast, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -330), new Vector2(860, 120));
            toastImg = toast.gameObject.AddComponent<Image>();
            toastImg.sprite = rounded; toastImg.type = Image.Type.Sliced; toastImg.color = ToastError; toastImg.raycastTarget = false;
            toastText = Label("Text", toast, "", 34, Color.white, TextAnchor.MiddleCenter);
            Stretch(toastText.rectTransform); toastText.rectTransform.offsetMin = new Vector2(28, 8); toastText.rectTransform.offsetMax = new Vector2(-28, -8);
            toastText.horizontalOverflow = HorizontalWrapMode.Wrap; toastText.resizeTextForBestFit = true; toastText.resizeTextMinSize = 24; toastText.resizeTextMaxSize = 34;
            AddShadow(toastText);
            toast.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ public API
        public void SetLevel(int index, int total, string title)
        {
            levelNumber.text = (index + 1).ToString();
            levelSmall.text = $"LEVEL {index + 1} OF {total}";
            levelTitle.text = title;
        }

        public void SetDifficulty(Difficulty d)
        {
            diffPill.color = DifficultyInfo.Color(d);
            diffText.text = DifficultyInfo.Name(d);
        }

        public void SetTimer(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            timerText.text = $"{s / 60}:{s % 60:00}";
            lowTime = s <= 15;
            timerPill.color = lowTime ? new Color(0.86f, 0.22f, 0.25f, 0.92f) : new Color(0.05f, 0.07f, 0.12f, 0.72f);
            float pulse = lowTime ? 1f + Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f)) * 0.08f : 1f;
            timerPill.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
        }

        public void ShowTimeUp(Action onRetry)
        {
            timeUpButton.onClick.RemoveAllListeners();
            timeUpButton.onClick.AddListener(() => { SfxPlayer.Play(Sfx.UIButton); timeUpPanel.SetActive(false); onRetry(); });
            timeUpPanel.SetActive(true);
            timeUpPanel.transform.SetAsLastSibling();
        }

        public bool IsLoading => loadingPanel && loadingPanel.activeSelf;

        public void ShowLoading()
        {
            loadingPanel.SetActive(true);
            loadingGroup.alpha = 1f;
            loadingPanel.transform.SetAsLastSibling();
            SetLoadingProgress(0f);
        }

        public void SetLoadingProgress(float p)
        {
            loadingFill.anchorMax = new Vector2(Mathf.Clamp01(p), 1f);
            loadingPanel.transform.SetAsLastSibling();
        }

        public System.Collections.IEnumerator HideLoading()
        {
            float k = 0f;
            while (k < 1f)
            {
                k += Time.unscaledDeltaTime / 0.45f;
                loadingGroup.alpha = 1f - Mathf.Clamp01(k);
                yield return null;
            }
            loadingPanel.SetActive(false);
        }

        /// <summary>Step hint above the tool bar: tool chip, instruction, "step n of m" pips and a cancel button.</summary>
        // ------------------------------------------------------------ dragged tool card
        RectTransform ghost;
        Image ghostTile, ghostIcon;
        CanvasGroup ghostGroup;
        Coroutine ghostAnim;
        float ghostScale = 1f;

        public bool IsOverToolbar(Vector2 screen) => bar && RectTransformUtility.RectangleContainsScreenPoint(bar, screen, null);

        Vector2 CanvasPoint(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, screen, null, out var p);
            return p;
        }

        /// <summary>A copy of the card follows the finger (a little above it, so the finger never hides the target).</summary>
        // The original shows no card under the finger: the piece itself floats over the island. These stay as no-ops.
        public void ShowCardGhost(ToolType t, Vector2 screen) { }
        public void MoveCardGhost(Vector2 screen, bool onTarget) { }
        public void EndCardGhost(ToolType t, bool used) { }

        void ShowCardGhostOld(ToolType t, Vector2 screen)
        {
            if (!ghost)
            {
                ghost = Rect("CardGhost", CanvasRect);
                ghost.anchorMin = ghost.anchorMax = new Vector2(0.5f, 0.5f);
                ghost.sizeDelta = new Vector2(132, 132);
                ghostGroup = ghost.gameObject.AddComponent<CanvasGroup>();
                ghostGroup.blocksRaycasts = false; ghostGroup.interactable = false;
                var sh = Img("Shadow", ghost, rounded, new Color(0f, 0f, 0f, 0.25f));
                sh.type = Image.Type.Sliced; sh.raycastTarget = false;
                Anchor(sh.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(6, -10), new Vector2(132, 132));
                ghostTile = Img("Tile", ghost, rounded, Color.white);
                ghostTile.type = Image.Type.Sliced; ghostTile.raycastTarget = false;
                Stretch(ghostTile.rectTransform);
                ghostIcon = Icon(ghostTile.transform, null, 78, Color.white);
                ghostIcon.raycastTarget = false;
            }
            if (ghostAnim != null) StopCoroutine(ghostAnim);
            ghost.SetAsLastSibling();
            ghost.gameObject.SetActive(true);
            ghostTile.color = ToolInfo.Color(t);
            ghostIcon.sprite = ToolIcon(t);
            ghostIcon.rectTransform.localScale = t == ToolType.Rotate ? new Vector3(-1, 1, 1) : Vector3.one;
            ghostGroup.alpha = 1f;
            ghostScale = 1.15f;
            ghost.localScale = Vector3.one * ghostScale;
            ghost.anchoredPosition = CanvasPoint(screen + Vector2.up * (Screen.height * 0.06f)) - CanvasRect.rect.center;
        }

        /// <summary>Over a valid tile the card shrinks and fades so the plate on the map takes over.</summary>
        void MoveCardGhostOld(Vector2 screen, bool onTarget)
        {
            if (!ghost) return;
            ghost.anchoredPosition = CanvasPoint(screen + Vector2.up * (Screen.height * 0.06f)) - CanvasRect.rect.center;
            float want = onTarget ? 0.55f : 1.15f;
            ghostScale = Mathf.Lerp(ghostScale, want, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            ghost.localScale = Vector3.one * ghostScale;
            ghostGroup.alpha = Mathf.Lerp(ghostGroup.alpha, onTarget ? 0.35f : 1f, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
        }

        /// <summary>Used: the card vanishes into the map. Not used: it flies back to its slot.</summary>
        void EndCardGhostOld(ToolType t, bool used)
        {
            if (!ghost) return;
            if (ghostAnim != null) StopCoroutine(ghostAnim);
            ghostAnim = StartCoroutine(GhostHome(t, used));
        }

        System.Collections.IEnumerator GhostHome(ToolType t, bool used)
        {
            Vector2 from = ghost.anchoredPosition, to = from;

            float s0 = ghost.localScale.x, a0 = ghostGroup.alpha;
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.unscaledDeltaTime / (used ? 0.12f : 0.2f));
                float e = 1f - (1f - k) * (1f - k);
                ghost.anchoredPosition = Vector2.Lerp(from, to, e);
                ghost.localScale = Vector3.one * Mathf.Lerp(s0, used ? 0.2f : 1f, e);
                ghostGroup.alpha = Mathf.Lerp(a0, used ? 0f : 0.6f, e);
                yield return null;
            }
            ghost.gameObject.SetActive(false);
            ghostAnim = null;
        }

        public void SetStep(ToolType? tool, int step, int steps, string text, bool canCancel, bool canConfirm = false, bool canTurn = false, bool canFlip = false)
        {
            // like the original: no on-screen turn buttons and no step bubble (cards go down exactly as printed;
            // tap the same spot again to use it)
            if (aimRow) aimRow.gameObject.SetActive(false);
            if (hintBubble) hintBubble.gameObject.SetActive(false);
        }

        void SetStepOld(ToolType? tool, int step, int steps, string text, bool canCancel, bool canConfirm = false, bool canTurn = false, bool canFlip = false)
        {
            if (aimRow)
            {
                aimRow.gameObject.SetActive(canTurn || canFlip);
                turnLeftBtn.gameObject.SetActive(canTurn);
                turnRightBtn.gameObject.SetActive(canTurn);
                flipBtn.gameObject.SetActive(canFlip);
            }
            hintText.text = text;
            hintBubble.gameObject.SetActive(!string.IsNullOrEmpty(text));
            hintChip.gameObject.SetActive(tool.HasValue);
            if (tool.HasValue)
            {
                hintChip.color = ToolInfo.Color(tool.Value);
                hintChipIcon.sprite = ToolIcon(tool.Value);
                hintChipIcon.rectTransform.localScale = tool.Value == ToolType.Rotate ? new Vector3(-1, 1, 1) : Vector3.one;
            }
            hintPips.gameObject.SetActive(steps > 1);
            var accent = tool.HasValue ? Color.Lerp(ToolInfo.Color(tool.Value), Color.white, 0.2f) : Color.white;
            for (int i = 0; i < pipImages.Count; i++)
            {
                bool done = i < step;
                pipImages[i].color = done ? accent : new Color(1f, 1f, 1f, 0.25f);
                pipImages[i].rectTransform.sizeDelta = Vector2.one * (i == step - 1 ? 20f : 14f);
            }
            hintCancel.gameObject.SetActive(canCancel);
            hintConfirm.gameObject.SetActive(canConfirm && tool.HasValue);
            if (canConfirm && tool.HasValue) hintConfirmBg.color = ToolInfo.Color(tool.Value);
            hintBubble.GetComponent<HorizontalLayoutGroup>().padding.left = tool.HasValue ? 12 : 36;
            LayoutRebuilder.MarkLayoutForRebuild(hintBubble);
        }

        /// <param name="info">A hint / note (calm colour) rather than a problem (red).</param>
        /// <summary>Removes a toast that is still showing (a new level must not carry the last level's note).</summary>
        public void HideToast()
        {
            if (toast) toast.gameObject.SetActive(false);
            toastTime = 0f;
        }

        public void Toast(string text, float seconds = 1.6f, bool info = false)
        {
            toastText.text = text;
            if (toastImg) toastImg.color = info ? ToastInfo : ToastError;
            toast.gameObject.SetActive(true);
            toast.SetAsLastSibling();
            toastTime = Time.unscaledTime + seconds;
        }

        Coroutine toolbarAnim;

        public void SetToolbarVisible(bool v)
        {
            if (toolbarAnim != null) { StopCoroutine(toolbarAnim); toolbarAnim = null; }
            var cg = toolRow.GetComponent<CanvasGroup>();
            if (cg) cg.alpha = 1f;
            toolRow.localScale = Vector3.one;
            toolRow.gameObject.SetActive(v);
        }

        /// <summary>Shows the tool bar with a short fade and pop (after a level transition).</summary>
        public void ShowToolbarAnimated()
        {
            SetToolbarVisible(true);
            toolbarAnim = StartCoroutine(ToolbarIn());
        }

        System.Collections.IEnumerator ToolbarIn()
        {
            var cg = toolRow.GetComponent<CanvasGroup>();
            if (!cg) cg = toolRow.gameObject.AddComponent<CanvasGroup>();
            for (float t = 0f; t < 1f;)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f) / 0.35f;
                float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(t), 3f);
                cg.alpha = e;
                float sc = Mathf.Lerp(0.85f, 1f, e);
                toolRow.localScale = new Vector3(sc, sc, 1f);
                yield return null;
            }
            cg.alpha = 1f;
            toolRow.localScale = Vector3.one;
            toolbarAnim = null;
        }

        /// <summary>The card bar, like the original: each card shows its tool and its pattern (Insert: the road piece),
        /// dots above it count the uses left, the selected card pops up with an underline.</summary>
        public void BuildCards(IList<Card> cards)
        {
            foreach (Transform c in toolRow) Destroy(c.gameObject);
            slots.Clear();
            float avail = 1080f - BarLeft - BarSide - 16f;
            float w = Mathf.Min(150f, (avail - 8f * (cards.Count - 1)) / Mathf.Max(1, cards.Count));
            for (int ci = 0; ci < cards.Count; ci++)
            {
                int index = ci;
                var card = cards[ci];
                var t = card.tool;
                var root = Rect("Card_" + ci + "_" + t, toolRow);
                root.sizeDelta = new Vector2(w, BarHeight - 14f - BarTopPad);
                var body = Rect("Body", root); Stretch(body);

                float tileSize = Mathf.Min(w - 12f, 132f);
                // the original's card: a dark square, the tool in white with its pattern beside it (Insert: the piece itself)
                var tile = Img("Tile", body, rounded, new Color(1, 1, 1, 0.07f));
                Anchor(tile.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(tileSize, tileSize));
                var art = Rect("Art", tile.transform); Stretch(art);

                const float bs = 50f;
                var badge = Rect("CountBadge", tile.transform);
                Anchor(badge, new Vector2(1, 1), new Vector2(1, 1), new Vector2(14, 12), new Vector2(bs, bs + 5f));
                var bShade = Img("Shade", badge, circle, skin.paperShade);
                Anchor(bShade.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(bs, bs));
                bShade.rectTransform.pivot = new Vector2(0.5f, 0);
                var bFace = Img("Face", badge, circle, Color.white);
                Anchor(bFace.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(bs, bs));
                bFace.rectTransform.pivot = new Vector2(0.5f, 1);
                bShade.raycastTarget = bFace.raycastTarget = false;
                var count = Label("Count", bFace.transform, "1", 32, skin.ink, TextAnchor.MiddleCenter);
                Stretch(count.rectTransform);
                var slot = new ToolSlot { tool = t };

                var underline = Img("Underline", body, null, new Color32(56, 150, 255, 255));
                Anchor(underline.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, -6), new Vector2(tileSize, 6));
                underline.raycastTarget = false;
                var notch = Img("Notch", underline.transform, null, new Color32(56, 150, 255, 255));
                Anchor(notch.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, 0), new Vector2(16, 16));
                notch.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                notch.raycastTarget = false;

                var dots = Rect("Dots", body);
                Anchor(dots, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -4), new Vector2(tileSize, 18));
                dots.pivot = new Vector2(0.5f, 1);
                var dl = dots.gameObject.AddComponent<HorizontalLayoutGroup>();
                dl.spacing = 7; dl.childAlignment = TextAnchor.MiddleCenter;
                dl.childControlWidth = dl.childControlHeight = false; dl.childForceExpandWidth = dl.childForceExpandHeight = false;
                slot.dots = dots;

                var hit = root.gameObject.AddComponent<Image>(); hit.color = new Color(1, 1, 1, 0.001f);
                var drag = root.gameObject.AddComponent<CardDrag>();
                drag.gm = gm; drag.ui = this; drag.index = index; drag.tool = t;
                root.gameObject.AddComponent<PressScale>();
                slot.root = root; slot.body = body; slot.tile = tile; slot.underline = underline;
                slot.art = art; slot.tileSize = tileSize;
                DrawArt(slot, card, 0, false);
                slot.badge = badge; slot.badgeFace = bFace; slot.badgeShade = bShade; slot.count = count;
                slots.Add(slot);
            }
        }

        /// <summary>The card's picture, turned / flipped the way the card is aimed: the road piece as a little 3D block
        /// (Insert), otherwise the tool icon with its footprint.</summary>
        void DrawArt(ToolSlot s, Card card, int rot, bool flip)
        {
            int f = flip ? 1 : 0;
            if (s.artRot == rot && s.artFlip == f) return;
            s.artRot = rot; s.artFlip = f;
            foreach (Transform c in s.art) Destroy(c.gameObject);
            float tileSize = s.tileSize;
            var t = card.tool;
            var turned = card.Clone();
            turned.shape = Shapes.Turn(card.shape, rot, flip);
            if (card.piece != null)
            {
                turned.piece = new Cell[card.piece.Length];
                for (int i = 0; i < card.piece.Length; i++) turned.piece[i] = Shapes.Turn(card.piece[i], rot, flip);
            }
            // like the original's road cards: one road block (the piece's first tile) with the piece's footprint
            // pattern beside it, laid out like the bomb card (icon left, pattern right)
            Texture thumb = null;
            if (t == ToolType.Insert && turned.piece != null && turned.piece.Length > 0)
            {
                var one = turned.Clone();
                one.shape = new[] { Vector2Int.zero };
                one.piece = new[] { turned.piece[0] };
                thumb = gm.CardThumb(one);
            }
            if (thumb)
            {
                s.icon = null;
                var raw = new GameObject("Piece", typeof(RectTransform)).AddComponent<RawImage>();
                raw.transform.SetParent(s.art, false);
                raw.texture = thumb; raw.raycastTarget = false;
                bool single = turned.shape.Length <= 1;   // a one-tile piece: just the block, full size
                if (single)
                    Anchor(raw.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * tileSize * 0.86f);
                else
                {
                    Anchor(raw.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-tileSize * 0.17f, 0f), Vector2.one * tileSize * 0.6f);
                    DrawPattern(s.art, turned.shape, new Vector2(tileSize * 0.24f, 0f), tileSize * 0.34f, Color.white);
                }
            }
            else if (t == ToolType.Insert)
            {
                s.icon = null;
                DrawPiece(s.art, turned, tileSize * 0.8f);
            }
            else
            {
                s.icon = Icon(s.art, ToolIcon(t), tileSize * 0.4f, Color.white);
                s.icon.rectTransform.anchoredPosition = new Vector2(-tileSize * 0.2f, 0f);
                if (t == ToolType.Rotate) s.icon.rectTransform.localScale = new Vector3(-1, 1, 1);
                DrawPattern(s.art, turned.shape, new Vector2(tileSize * 0.22f, 0f), tileSize * 0.36f, Color.white);
            }
        }

        /// <summary>The card's pattern as little white tiles seen at an angle, like the original's card art.</summary>
        void DrawPattern(RectTransform parent, Vector2Int[] shape, Vector2 center, float box, Color col)
        {
            int minX = 0, maxX = 0, minY = 0, maxY = 0;
            foreach (var o in shape) { minX = Mathf.Min(minX, o.x); maxX = Mathf.Max(maxX, o.x); minY = Mathf.Min(minY, o.y); maxY = Mathf.Max(maxY, o.y); }
            int n = Mathf.Max(maxX - minX + 1, maxY - minY + 1, 2);
            float cell = box / n;
            var mid = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            // squash, then turn 45°: a flat grid seen from the island camera's angle
            var iso = Rect("Iso", parent);
            Anchor(iso, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), center, Vector2.one * box);
            iso.localScale = new Vector3(1f, 0.62f, 1f);
            var rot = Rect("Turn", iso);
            Anchor(rot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * box);
            rot.localRotation = Quaternion.Euler(0, 0, 45);
            rot.localScale = Vector3.one * 1.2f;
            foreach (var o in shape)
            {
                var sq = Img("Dot", rot, null, col);
                sq.raycastTarget = false;
                Anchor(sq.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), ((Vector2)o - mid) * cell, Vector2.one * cell * 0.8f);
            }
        }

        /// <summary>An Insert card: its road piece drawn as tiles with road lines (ramps / raised pieces darker).</summary>
        void DrawPiece(RectTransform parent, Card card, float box)
        {
            int minX = 0, maxX = 0, minY = 0, maxY = 0;
            foreach (var o in card.shape) { minX = Mathf.Min(minX, o.x); maxX = Mathf.Max(maxX, o.x); minY = Mathf.Min(minY, o.y); maxY = Mathf.Max(maxY, o.y); }
            int n = Mathf.Max(maxX - minX + 1, maxY - minY + 1);
            float cell = Mathf.Min(box / n, box * 0.62f);
            var mid = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            for (int i = 0; i < card.shape.Length; i++)
            {
                var o = card.shape[i];
                var c = card.piece[i];
                var pos = ((Vector2)o - mid) * cell;
                var ground = Img("Tile", parent, rounded, c.height > 1 || c.isRamp ? (Color)new Color32(96, 168, 92, 255) : (Color)new Color32(124, 204, 108, 255));
                ground.type = Image.Type.Simple; ground.raycastTarget = false;
                Anchor(ground.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, Vector2.one * cell * 0.94f);
                int m = c.Mask;
                var roadCol = new Color32(64, 70, 84, 255);
                float rw = cell * 0.36f;
                var core = Img("Road", ground.transform, null, roadCol); core.raycastTarget = false;
                Anchor(core.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * rw);
                for (int d = 0; d < 4; d++)
                {
                    if ((m & (1 << d)) == 0) continue;
                    var dv = DirUtil.Delta[d];
                    var arm = Img("Arm", ground.transform, null, roadCol); arm.raycastTarget = false;
                    Anchor(arm.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), (Vector2)dv * cell * 0.25f, d % 2 == 1 ? new Vector2(cell * 0.5f, rw) : new Vector2(rw, cell * 0.5f));
                }
                if (c.isRamp)
                {
                    var up = Img("Up", ground.transform, null, Color.white); up.raycastTarget = false;
                    Anchor(up.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), (Vector2)DirUtil.Delta[(int)c.rampUp] * cell * 0.3f, Vector2.one * cell * 0.14f);
                    up.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                }
            }
        }

        public void RefreshCards(IList<Card> cards, int active, int rot = 0, bool flip = false)
        {
            for (int i = 0; i < slots.Count && i < cards.Count; i++)
            {
                if (i == active) DrawArt(slots[i], cards[i], rot, flip);
                else DrawArt(slots[i], cards[i], 0, false);
                int n = cards[i].uses;
                bool sel = i == active;
                bool any = active >= 0;
                var s = slots[i];
                var col = ToolInfo.Color(s.tool);

                s.tile.color = new Color(1f, 1f, 1f, n == 0 ? 0.03f : sel ? 0.16f : 0.07f);
                if (s.icon) s.icon.color = new Color(1f, 1f, 1f, n == 0 ? 0.3f : sel ? 1f : 0.85f);
                var cg = s.tile.GetComponent<CanvasGroup>();
                if (!cg) cg = s.tile.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = n == 0 ? 0.35f : 1f;
                s.underline.gameObject.SetActive(sel);
                s.body.localScale = Vector3.one;
                s.body.anchoredPosition = Vector2.zero;

                s.count.text = n.ToString();
                s.badgeFace.color = n == 0 ? new Color32(150, 158, 176, 255) : Color.white;
                s.badgeShade.color = n == 0 ? new Color32(104, 112, 130, 255) : sel ? Shade(col) : skin.paperShade;
                s.count.color = n == 0 ? Color.white : sel ? Color.Lerp(col, Color.black, 0.15f) : skin.ink;

                bool useDots = n > 0 && n <= 6;
                s.badge.gameObject.SetActive(!useDots && n > 0);
                if (s.dots)
                {
                    s.dots.gameObject.SetActive(useDots);
                    while (s.dots.childCount < n) { var d = Img("Dot", s.dots, null, Color.white); d.rectTransform.sizeDelta = new Vector2(12, 12); d.rectTransform.localRotation = Quaternion.Euler(0, 0, 45); d.raycastTarget = false; }
                    for (int k = s.dots.childCount - 1; k >= n; k--) DestroyImmediate(s.dots.GetChild(k).gameObject);
                    Color dc = sel ? (Color)new Color32(70, 165, 255, 255) : (Color)new Color32(52, 92, 150, 255);
                    foreach (Transform d in s.dots) d.GetComponent<Image>().color = dc;
                }
                if (s.lastCount >= 0 && n < s.lastCount)
                {
                    var pop = s.dots.GetComponent<PopIn>();
                    if (!pop) pop = s.dots.gameObject.AddComponent<PopIn>();
                    pop.enabled = false; pop.enabled = true;
                }
                s.lastCount = n;
            }
        }

        public void ShowPushArrows(Func<Dir, Vector2> screenPos, Func<Dir, Vector2> screenDir, Func<Dir, bool> valid)
        {
            for (int i = 0; i < 4; i++)
            {
                var d = (Dir)i;
                var a = arrows[i];
                a.gameObject.SetActive(true);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, screenPos(d), null, out var local);
                a.anchorMin = a.anchorMax = new Vector2(0.5f, 0.5f);
                a.anchoredPosition = local;
                var v = screenDir(d);
                arrowIcons[i].localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90f);
                bool ok = valid(d);
                a.GetComponent<Button>().interactable = ok;
                a.GetComponent<CanvasGroup>().alpha = ok ? 1f : 0.35f;
                a.SetAsLastSibling();
            }
        }

        public void HidePushArrows() { foreach (var a in arrows) if (a) a.gameObject.SetActive(false); }

        public void ShowWin(bool lastLevel, Action onNext)
        {
            winTitle.text = lastLevel ? "ALL ROADS FIXED!" : "ROAD FIXED!";
            winSub.text = lastLevel ? "You finished every level!" : $"Level {gm.LevelIndex + 1} complete";
            winButtonText.text = lastLevel ? "PLAY AGAIN" : "NEXT";
            winButton.onClick.RemoveAllListeners();
            winButton.onClick.AddListener(() => { SfxPlayer.Play(Sfx.UIButton); winPanel.SetActive(false); onNext(); });
            winPanel.SetActive(true);
            winPanel.transform.SetAsLastSibling();
        }

        public void HideOverlays()
        {
            winPanel.SetActive(false); newToolPanel.SetActive(false); levelPanel.SetActive(false); settingsPanel.SetActive(false); timeUpPanel.SetActive(false);
        }

        public void ShowNewTools(ToolType[] tools, Action onClose)
        {
            if (tools == null || tools.Length == 0) { onClose?.Invoke(); return; }
            foreach (Transform c in newToolList) Destroy(c.gameObject);
            newToolTitle.text = tools.Length > 1 ? "NEW TOOLS!" : "NEW TOOL!";
            foreach (var t in tools)
            {
                var row = Rect("Row_" + t, newToolList);
                row.sizeDelta = new Vector2(880, tools.Length > 1 ? 170 : 220);
                var col = ToolInfo.Color(t);
                var sq = Chunky(row, "IconBox", new Vector2(128, 128), col, Shade(col), 10, out var face, out _, false);
                sq.anchorMin = sq.anchorMax = new Vector2(0, 0.5f); sq.pivot = new Vector2(0, 0.5f); sq.anchoredPosition = new Vector2(0, 0);
                var ic = Icon(face, ToolIcon(t), 76, Color.white);
                if (t == ToolType.Rotate) ic.rectTransform.localScale = new Vector3(-1, 1, 1);
                var nm = Label("Name", row, ToolInfo.Name(t), 44, col, TextAnchor.UpperLeft);
                Stretch(nm.rectTransform);
                nm.rectTransform.offsetMin = new Vector2(160, 0); nm.rectTransform.offsetMax = new Vector2(0, -10);
                var ds = Label("Desc", row, ToolInfo.Description(t), 30, new Color(0.36f, 0.41f, 0.53f), TextAnchor.UpperLeft);
                Stretch(ds.rectTransform);
                ds.rectTransform.offsetMin = new Vector2(160, 0); ds.rectTransform.offsetMax = new Vector2(-6, -60);
            }
            newToolButton.onClick.RemoveAllListeners();
            newToolButton.onClick.AddListener(() => { SfxPlayer.Play(Sfx.UIButton); newToolPanel.SetActive(false); onClose?.Invoke(); });
            newToolPanel.SetActive(true);
            newToolPanel.transform.SetAsLastSibling();
        }

        public void ShowLevelSelect()
        {
            foreach (Transform c in levelGrid) Destroy(c.gameObject);
            int total = LevelLibrary.Levels.Length;
            for (int i = 0; i < total; i++)
            {
                int idx = i;
                bool open = i < gm.UnlockedCount;
                bool current = i == gm.LevelIndex;
                var th = gm.ThemeForLevel(i);
                Color worldCol = th ? Color.Lerp(th.groundA, Color.black, 0.12f) : skin.primary;
                var faceCol = open ? worldCol : (Color)new Color32(176, 182, 196, 255);
                var cell = Rect("Level" + i, levelGrid);
                if (current)
                {
                    var ring = Img("Ring", cell, rounded, skin.highlight);
                    Stretch(ring.rectTransform); ring.rectTransform.offsetMin = new Vector2(-9, -9); ring.rectTransform.offsetMax = new Vector2(9, 9);
                    ring.raycastTarget = false;
                }
                var b = Chunky(cell, "Button", Vector2.zero, faceCol, Shade(faceCol), 12, out var face, out var faceImg, true);
                Stretch(b);
                if (open)
                {
                    var t = Label("N", face, (i + 1).ToString(), 58, Color.white, TextAnchor.MiddleCenter);
                    Stretch(t.rectTransform); AddShadow(t);
                }
                else Icon(face, skin.iconLocked, 62, new Color(1, 1, 1, 0.9f));
                var strip = Img("Diff", face, rounded, open ? DifficultyInfo.Color(LevelLibrary.Levels[i].difficulty) : new Color(1, 1, 1, 0.25f));
                strip.type = Image.Type.Simple; strip.raycastTarget = false;
                Anchor(strip.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(70, 10));
                var btn = b.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None; btn.targetGraphic = faceImg; btn.interactable = open;
                btn.onClick.AddListener(() => { SfxPlayer.Play(Sfx.UIButton); levelPanel.SetActive(false); gm.GoToLevel(idx); });
            }
            levelPanel.SetActive(true);
            levelPanel.transform.SetAsLastSibling();
            // scroll so the current level is visible
            Canvas.ForceUpdateCanvases();
            int rowIdx = gm.LevelIndex / 5, rowsTotal = Mathf.CeilToInt(total / 5f);
            levelScroll.verticalNormalizedPosition = rowsTotal <= 1 ? 1f : 1f - Mathf.Clamp01((rowIdx - 1) / (float)Mathf.Max(1, rowsTotal - 4));
        }

        public bool AnyOverlayOpen => winPanel.activeSelf || newToolPanel.activeSelf || levelPanel.activeSelf || settingsPanel.activeSelf || timeUpPanel.activeSelf || IsLoading;

        // ------------------------------------------------------------ overlays
        RectTransform Dim(string name)
        {
            var d = Rect(name, CanvasRect);
            var img = d.gameObject.AddComponent<Image>();
            img.color = new Color(0.04f, 0.05f, 0.1f, 0.6f);
            Stretch(d);
            return d;
        }

        RectTransform PanelCard(RectTransform parent, Vector2 size, Color header, out Text title)
        {
            var card = Chunky(parent, "Card", size, skin.paper, skin.paperShade, 16, out var face, out _, false);
            Anchor(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -10), size);
            card.gameObject.AddComponent<PopIn>();
            var rib = Img("Header", face, rounded, header);
            Anchor(rib.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -16), new Vector2(-32, 116));
            rib.rectTransform.pivot = new Vector2(0.5f, 1);
            title = Label("Title", rib.transform, "", 60, Color.white, TextAnchor.MiddleCenter);
            Stretch(title.rectTransform); AddShadow(title);
            return face;
        }

        void BuildWinPanel()
        {
            var dim = Dim("WinPanel");
            var face = PanelCard(dim, new Vector2(900, 600), skin.success, out winTitle);
            var star = Icon(face, skin.iconStar, 160, skin.highlight);
            star.rectTransform.anchoredPosition = new Vector2(0, 70);
            star.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(0, -6);
            star.gameObject.AddComponent<Spin>();
            winSub = Label("Sub", face, "", 38, new Color(0.36f, 0.41f, 0.53f), TextAnchor.MiddleCenter);
            Anchor(winSub.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -50), new Vector2(0, 60));
            winButton = TextButton(face, "Btn_Next", "NEXT", skin.iconNext, skin.success, new Vector2(440, 130), out winButtonText);
            Anchor((RectTransform)winButton.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 44), new Vector2(440, 130));
            ((RectTransform)winButton.transform).pivot = new Vector2(0.5f, 0);
            winPanel = dim.gameObject;
            winPanel.SetActive(false);
        }

        void BuildNewToolPanel()
        {
            var dim = Dim("NewToolPanel");
            var face = PanelCard(dim, new Vector2(980, 760), skin.primary, out newToolTitle);
            newToolList = Rect("List", face);
            Stretch(newToolList);
            newToolList.offsetMin = new Vector2(50, 200); newToolList.offsetMax = new Vector2(-50, -160);
            var vl = newToolList.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 16; vl.childAlignment = TextAnchor.MiddleCenter;
            vl.childControlWidth = vl.childControlHeight = false; vl.childForceExpandWidth = vl.childForceExpandHeight = false;
            newToolButton = TextButton(face, "Btn_GotIt", "GOT IT", skin.iconCheck, skin.success, new Vector2(420, 130), out _);
            Anchor((RectTransform)newToolButton.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 44), new Vector2(420, 130));
            ((RectTransform)newToolButton.transform).pivot = new Vector2(0.5f, 0);
            newToolPanel = dim.gameObject;
            newToolPanel.SetActive(false);
        }

        void BuildLevelPanel()
        {
            var dim = Dim("LevelPanel");
            var face = PanelCard(dim, new Vector2(960, 1460), skin.primary, out var title);
            title.text = "LEVELS";

            var view = Rect("Viewport", face);
            Stretch(view); view.offsetMin = new Vector2(30, 30); view.offsetMax = new Vector2(-30, -150);
            view.gameObject.AddComponent<RectMask2D>();
            var hit = view.gameObject.AddComponent<Image>(); hit.color = new Color(1, 1, 1, 0.001f);

            levelContent = Rect("Content", view);
            levelContent.anchorMin = new Vector2(0, 1); levelContent.anchorMax = new Vector2(1, 1); levelContent.pivot = new Vector2(0.5f, 1);
            levelContent.anchoredPosition = Vector2.zero; levelContent.sizeDelta = new Vector2(0, 0);
            var gl = levelContent.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(134, 134); gl.spacing = new Vector2(26, 30);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 5;
            gl.childAlignment = TextAnchor.UpperCenter; gl.padding = new RectOffset(0, 0, 20, 30);
            var fit = levelContent.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            levelGrid = levelContent;

            levelScroll = view.gameObject.AddComponent<ScrollRect>();
            levelScroll.content = levelContent; levelScroll.viewport = view;
            levelScroll.horizontal = false; levelScroll.vertical = true;
            levelScroll.movementType = ScrollRect.MovementType.Elastic; levelScroll.scrollSensitivity = 40f;

            var close = IconButton(face.parent, "Btn_Close", skin.iconClose, 100, () => { SfxPlayer.Play(Sfx.UIButton); levelPanel.SetActive(false); });
            close.anchorMin = close.anchorMax = new Vector2(1, 1);
            close.anchoredPosition = new Vector2(-10, -10);
            levelPanel = dim.gameObject;
            levelPanel.SetActive(false);
        }

        void BuildTimeUpPanel()
        {
            var dim = Dim("TimeUpPanel");
            var face = PanelCard(dim, new Vector2(900, 600), new Color32(238, 82, 83, 255), out var title);
            title.text = "TIME'S UP!";
            var ic = Icon(face, skin.iconRestart, 140, new Color32(238, 82, 83, 255));
            ic.rectTransform.anchoredPosition = new Vector2(0, 70);
            var sub = Label("Sub", face, "Out of time – try again!", 38, new Color(0.36f, 0.41f, 0.53f), TextAnchor.MiddleCenter);
            Anchor(sub.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -50), new Vector2(0, 60));
            timeUpButton = TextButton(face, "Btn_Retry", "RETRY", skin.iconRestart, new Color32(255, 159, 67, 255), new Vector2(440, 130), out _);
            Anchor((RectTransform)timeUpButton.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 44), new Vector2(440, 130));
            ((RectTransform)timeUpButton.transform).pivot = new Vector2(0.5f, 0);
            timeUpPanel = dim.gameObject;
            timeUpPanel.SetActive(false);
        }

        static readonly string[] Tips =
        {
            "Tip: tap a lifted tile again to put it back.",
            "Tip: undo is free, but the clock keeps ticking!",
            "Tip: push a tile into water to build a bridge.",
            "Tip: ramps only connect one level up.",
            "Tip: a copy keeps the tile's height too.",
        };

        void BuildLoadingPanel()
        {
            var root = Rect("LoadingPanel", CanvasRect);
            Stretch(root);
            loadingGroup = root.gameObject.AddComponent<CanvasGroup>();
            var bg = root.gameObject.AddComponent<Image>();
            bg.color = new Color32(92, 172, 232, 255);
            var vig = Img("Vignette", root, vignette, new Color(0f, 0f, 0f, 0.45f)); Stretch(vig.rectTransform); vig.raycastTarget = false;

            // three bouncing tool tiles
            var tiles = Rect("Tiles", root);
            Anchor(tiles, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 280), new Vector2(420, 160));
            var tl = tiles.gameObject.AddComponent<HorizontalLayoutGroup>();
            tl.spacing = 30; tl.childAlignment = TextAnchor.MiddleCenter; tl.childControlWidth = tl.childControlHeight = false; tl.childForceExpandWidth = tl.childForceExpandHeight = false;
            var tt = new[] { ToolType.Push, ToolType.Swap, ToolType.Rotate };
            for (int i = 0; i < tt.Length; i++)
            {
                var col = ToolInfo.Color(tt[i]);
                var holder = Rect("T" + i, tiles); holder.sizeDelta = new Vector2(110, 110);
                var tile = Chunky(holder, "Tile", new Vector2(110, 110), col, Shade(col), 10, out var tf, out _, false);
                var icn = Icon(tf, ToolIcon(tt[i]), 60, Color.white);
                if (tt[i] == ToolType.Rotate) icn.rectTransform.localScale = new Vector3(-1, 1, 1);
                tile.gameObject.AddComponent<LoadingBounce>().delay = i * 0.18f;
            }

            var title = Label("Title", root, "FIX YOUR ROAD", 112, Color.white, TextAnchor.MiddleCenter);
            Anchor(title.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 80), new Vector2(0, 150));
            var ts = title.gameObject.AddComponent<Shadow>(); ts.effectColor = new Color(0.05f, 0.15f, 0.35f, 0.6f); ts.effectDistance = new Vector2(0, -8);
            var sub = Label("Sub", root, "a road-fixing puzzle", 40, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter);
            Anchor(sub.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -10), new Vector2(0, 60));

            var barBg = Img("Bar", root, rounded, new Color(0.05f, 0.12f, 0.25f, 0.45f));
            Anchor(barBg.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 360), new Vector2(640, 40));
            var fill = Img("Fill", barBg.transform, rounded, Color.white);
            loadingFill = fill.rectTransform;
            loadingFill.anchorMin = Vector2.zero; loadingFill.anchorMax = new Vector2(0f, 1f);
            loadingFill.offsetMin = new Vector2(6, 6); loadingFill.offsetMax = new Vector2(-6, -6);
            var loadTxt = Label("Loading", root, "LOADING...", 34, Color.white, TextAnchor.MiddleCenter);
            Anchor(loadTxt.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 430), new Vector2(0, 50));
            loadingTip = Label("Tip", root, Tips[UnityEngine.Random.Range(0, Tips.Length)], 32, new Color(1f, 1f, 1f, 0.8f), TextAnchor.MiddleCenter);
            Anchor(loadingTip.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 270), new Vector2(-120, 80));

            loadingPanel = root.gameObject;
            loadingPanel.SetActive(false);
        }

        // ------------------------------------------------------------ settings
        public void ShowSettings()
        {
            refreshSettings?.Invoke();
            settingsPanel.SetActive(true);
            settingsPanel.transform.SetAsLastSibling();
        }

        void BuildSettingsPanel()
        {
            var dim = Dim("SettingsPanel");
            var face = PanelCard(dim, new Vector2(900, 950), skin.primary, out var title);
            title.text = "SETTINGS";

            var soundToggle = SettingRow(face, "SOUND", skin.iconSoundOn, -230, () => SfxPlayer.Muted = !SfxPlayer.Muted, () => !SfxPlayer.Muted);
            var hapticToggle = SettingRow(face, "VIBRATION", skin.iconSettings, -380, () => Haptics.Enabled = !Haptics.Enabled, () => Haptics.Enabled);

            bool armed = false;
            var reset = TextButton(face, "Btn_Reset", "RESET PROGRESS", null, new Color32(238, 82, 83, 255), new Vector2(560, 110), out var resetText);
            resetText.fontSize = 40;
            Anchor((RectTransform)reset.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(560, 110));
            ((RectTransform)reset.transform).pivot = new Vector2(0.5f, 0);
            reset.onClick.AddListener(() =>
            {
                SfxPlayer.Play(Sfx.UIButton);
                if (!armed) { armed = true; resetText.text = "TAP AGAIN TO CONFIRM"; return; }
                armed = false; resetText.text = "RESET PROGRESS";
                settingsPanel.SetActive(false);
                gm.ResetProgress();
                Toast("Progress reset");
            });

            // consent message again (EEA / UK / US states): only when the ads SDK says the player must be able to reach it
            var privacy = TextButton(face, "Btn_Privacy", "PRIVACY OPTIONS", null, new Color32(84, 160, 255, 255), new Vector2(560, 100), out var privacyText);
            privacyText.fontSize = 38;
            Anchor((RectTransform)privacy.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 200), new Vector2(560, 100));
            ((RectTransform)privacy.transform).pivot = new Vector2(0.5f, 0);
            privacy.onClick.AddListener(() => { SfxPlayer.Play(Sfx.UIButton); AdsManager.ShowPrivacyOptions(); });

            var close = IconButton(face.parent, "Btn_Close", skin.iconClose, 100, () => { SfxPlayer.Play(Sfx.UIButton); settingsPanel.SetActive(false); });
            close.anchorMin = close.anchorMax = new Vector2(1, 1);
            close.anchoredPosition = new Vector2(-10, -10);

            refreshSettings = () => { soundToggle(); hapticToggle(); armed = false; resetText.text = "RESET PROGRESS"; privacy.gameObject.SetActive(AdsManager.PrivacyOptionsRequired); };
            settingsPanel = dim.gameObject;
            settingsPanel.SetActive(false);
        }

        /// <summary>One settings row: icon + label on the left, ON/OFF switch on the right. Returns a refresh action.</summary>
        Action SettingRow(RectTransform face, string label, Sprite icon, float y, Action toggle, Func<bool> isOn)
        {
            var row = Rect("Row_" + label, face);
            Anchor(row, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, y), new Vector2(-100, 120));
            var ic = Icon(row, icon, 64, skin.ink);
            ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(0, 0.5f);
            ic.rectTransform.anchoredPosition = new Vector2(40, 0);
            var t = Label("Label", row, label, 46, skin.ink, TextAnchor.MiddleLeft);
            Stretch(t.rectTransform); t.rectTransform.offsetMin = new Vector2(100, 0);

            var sw = Chunky(row, "Switch", new Vector2(200, 96), skin.success, Shade(skin.success), 10, out var swFace, out var swImg, true);
            sw.anchorMin = sw.anchorMax = new Vector2(1, 0.5f); sw.pivot = new Vector2(1, 0.5f); sw.anchoredPosition = Vector2.zero;
            var swShade = sw.Find("Shade").GetComponent<Image>();
            var swText = Label("T", swFace, "ON", 44, Color.white, TextAnchor.MiddleCenter);
            Stretch(swText.rectTransform); AddShadow(swText);
            Action refresh = () =>
            {
                bool on = isOn();
                Color c = on ? skin.success : (Color)new Color32(176, 182, 196, 255);
                swImg.color = c; swShade.color = Shade(c);
                swText.text = on ? "ON" : "OFF";
            };
            var b = sw.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None; b.targetGraphic = swImg;
            b.onClick.AddListener(() => { toggle(); refresh(); SfxPlayer.Play(Sfx.UIButton); });
            return refresh;
        }

        // ------------------------------------------------------------ widgets
        Sprite ToolIcon(ToolType t)
        {
            switch (t)
            {
                case ToolType.Push: return skin.iconPush;
                case ToolType.Rotate: return skin.iconRotate;
                case ToolType.Swap: return skin.iconSwap;
                case ToolType.Copy: return skin.iconCopy;
                case ToolType.Destroy: return skin.iconDestroy;
                case ToolType.Raise: return skin.iconRaise;
                case ToolType.Slide: return skin.iconArrow;
                case ToolType.Insert: return skin.iconCheck;
                default: return skin.iconLower;
            }
        }

        static Color Shade(Color c) => new Color(c.r * 0.72f, c.g * 0.72f, c.b * 0.72f, c.a);

        RectTransform Chunky(Transform parent, string name, Vector2 size, Color faceColor, Color shadeColor, float depth,
            out RectTransform face, out Image faceImg, bool pressable, Sprite shape = null)
        {
            var root = Rect(name, parent);
            root.sizeDelta = size;
            var sh = Img("Shade", root, shape ? shape : rounded, shadeColor);
            Stretch(sh.rectTransform);
            faceImg = Img("Face", root, shape ? shape : rounded, faceColor);
            face = faceImg.rectTransform;
            Stretch(face);
            face.offsetMin = new Vector2(0, depth);
            if (pressable)
            {
                var p = root.gameObject.AddComponent<ChunkyPress>();
                p.face = face; p.depth = depth;
            }
            return root;
        }

        RectTransform IconButton(Transform parent, string name, Sprite icon, float size, Action onClick)
        {
            var root = Chunky(parent, name, new Vector2(size, size), skin.paper, skin.paperShade, 10, out var face, out var faceImg, true);
            Icon(face, icon, size * 0.52f, skin.ink);
            var b = root.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None; b.targetGraphic = faceImg;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            return root;
        }

        Button TextButton(Transform parent, string name, string text, Sprite icon, Color color, Vector2 size, out Text label)
        {
            var root = Chunky(parent, name, size, color, Shade(color), 12, out var face, out var faceImg, true);
            label = Label("T", face, text, 54, Color.white, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform); AddShadow(label);
            if (icon)
            {
                label.rectTransform.offsetMax = new Vector2(-60, 0);
                var ic = Icon(face, icon, 58, Color.white);
                ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(1, 0.5f);
                ic.rectTransform.anchoredPosition = new Vector2(-70, 0);
            }
            var b = root.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None; b.targetGraphic = faceImg;
            return b;
        }

        RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        Image Img(string name, Transform parent, Sprite sprite, Color color)
        {
            var r = Rect(name, parent);
            var img = r.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite == null || sprite == circle ? Image.Type.Simple : Image.Type.Sliced;
            img.color = color;
            return img;
        }

        Image Icon(Transform parent, Sprite sprite, float size, Color color)
        {
            var r = Rect("Icon", parent);
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(size, size);
            var img = r.gameObject.AddComponent<Image>();
            img.sprite = sprite; img.color = color; img.preserveAspect = true; img.raycastTarget = false;
            return img;
        }

        Text Label(string name, Transform parent, string text, int size, Color color, TextAnchor align)
        {
            var r = Rect(name, parent);
            var t = r.gameObject.AddComponent<Text>();
            t.font = font; t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static void AddShadow(Text t)
        {
            var s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0, 0, 0, 0.28f);
            s.effectDistance = new Vector2(0, -3);
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        }

        static void Anchor(RectTransform r, Vector2 min, Vector2 max, Vector2 pos, Vector2 size)
        {
            r.anchorMin = min; r.anchorMax = max; r.pivot = new Vector2((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f);
            r.anchoredPosition = pos; r.sizeDelta = size;
        }

        static Sprite MakeRounded(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect,
                new Vector4(radius, radius, radius, radius));
        }

        /// <summary>Radial dark-edge texture: transparent centre, darker towards the corners.</summary>
        static Sprite MakeVignette(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(u * u * 0.9f + v * v * 0.75f);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.25f, d));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }
    }

    /// <summary>Pushes a chunky button's face down while pressed.</summary>
    /// <summary>Lets a tool card be dragged out of the bar and dropped on a tile (a tap still just selects it).</summary>
    /// <summary>A card in the bar: tap to pick it (the push card: tap again to turn its arrow), or drag it onto
    /// the island (its piece follows the finger, letting go uses it).</summary>
    public class CardDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RoadGameManager gm;
        public GameUI ui;
        public int index;
        public ToolType tool;
        bool on, held, dragged, longDone;
        float downAt;

        public void OnPointerDown(PointerEventData e) { held = true; dragged = false; longDone = false; downAt = Time.unscaledTime; }
        public void OnPointerUp(PointerEventData e) { held = false; }

        void Update()
        {
            if (!held || dragged || longDone || Time.unscaledTime - downAt < 0.55f) return;
            longDone = true;
            gm.HoldCard(index);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (dragged || longDone) return;
            gm.SelectCard(index);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            dragged = true;
            if (longDone) return;
            on = gm.BeginCardDrag(index);
            if (on) ui.ShowCardGhost(tool, e.position);
        }

        public void OnDrag(PointerEventData e)
        {
            if (on) ui.MoveCardGhost(e.position, gm.CardDragMove(e.position));
        }

        public void OnEndDrag(PointerEventData e)
        {
            held = false;
            if (!on) return;
            on = false;
            gm.EndCardDrag(e.position);
            ui.EndCardGhost(tool, true);
        }
    }

    public class ChunkyPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public RectTransform face;
        public float depth = 10f;
        Button button;

        void Awake() { button = GetComponent<Button>(); }

        public void OnPointerDown(PointerEventData e)
        {
            if (!button) button = GetComponent<Button>();
            if (button && !button.interactable) return;
            face.offsetMin = new Vector2(0, depth * 0.25f);
            face.offsetMax = new Vector2(0, -depth * 0.75f);
        }

        public void OnPointerUp(PointerEventData e) => Release();
        public void OnPointerExit(PointerEventData e) => Release();

        void Release()
        {
            face.offsetMin = new Vector2(0, depth);
            face.offsetMax = Vector2.zero;
        }
    }

    /// <summary>Hop animation for the loading screen tiles.</summary>
    public class LoadingBounce : MonoBehaviour
    {
        public float delay;
        Vector2 basePos; bool init;
        void Update()
        {
            var r = (RectTransform)transform;
            if (!init) { basePos = r.anchoredPosition; init = true; }
            float t = Mathf.Repeat(Time.unscaledTime * 1.6f - delay, 1f);
            float hop = Mathf.Max(0f, Mathf.Sin(t * Mathf.PI * 2f)) * 40f;
            r.anchoredPosition = basePos + new Vector2(0, hop);
        }
    }

    /// <summary>Shrinks a flat button slightly while pressed.</summary>
    public class PressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public void OnPointerDown(PointerEventData e) => transform.localScale = Vector3.one * 0.92f;
        public void OnPointerUp(PointerEventData e) => transform.localScale = Vector3.one;
        public void OnPointerExit(PointerEventData e) => transform.localScale = Vector3.one;
    }

    /// <summary>Bouncy scale-in when a panel appears.</summary>
    public class PopIn : MonoBehaviour
    {
        float t;
        void OnEnable() { t = 0f; transform.localScale = Vector3.one * 0.85f; }
        void Update()
        {
            if (t >= 1f) return;
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.25f);
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float e = 1f + c3 * Mathf.Pow(t - 1f, 3) + c1 * Mathf.Pow(t - 1f, 2);
            transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.85f, 1f, e);
        }
    }

    /// <summary>Gentle wobble for the win star.</summary>
    public class Spin : MonoBehaviour
    {
        void Update()
        {
            float s = 1f + Mathf.Sin(Time.unscaledTime * 4f) * 0.06f;
            transform.localScale = new Vector3(s, s, 1f);
            transform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.unscaledTime * 2.2f) * 8f);
        }
    }

    /// <summary>Keeps UI inside the device safe area (notches, rounded corners).</summary>
    public class SafeArea : MonoBehaviour
    {
        Rect last;
        void Update()
        {
            var sa = Screen.safeArea;
            if (sa == last || Screen.width == 0) return;
            last = sa;
            var r = (RectTransform)transform;
            r.anchorMin = new Vector2(sa.xMin / Screen.width, sa.yMin / Screen.height);
            r.anchorMax = new Vector2(sa.xMax / Screen.width, sa.yMax / Screen.height);
            r.offsetMin = r.offsetMax = Vector2.zero;
        }
    }
}
