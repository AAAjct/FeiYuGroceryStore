using System;
using System.Collections.Generic;
using DG.Tweening;
using FeiYu.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace FeiYu
{
    internal sealed class ShopPanel
    {
        private static readonly Color Paper = new(.94f, .91f, .80f);
        private static readonly Color Ink = new(.11f, .20f, .23f);
        private static readonly Color Panel = new(.09f, .17f, .20f, .98f);
        private static readonly Color Control = new(.17f, .30f, .32f);
        private static readonly Color Accent = new(.82f, .72f, .49f);
        private static readonly Color Sheet = new(.94f, .91f, .81f);
        private static readonly Color Muted = new(.29f, .38f, .34f);
        private static readonly Color Teal = new(.17f, .37f, .35f);
        private static readonly Color WindowBorder = new(.14f, .27f, .49f);
        private const int BagCellSize = 66;
        private const int WindowHeaderHeight = 40;
        private const int WindowInset = 5;
        private const int BoxGridGap = 14;
        private const int BoxGridLabel = 28;
        private readonly Dictionary<string, Sprite> icons = new();
        private RectTransform titleIcon;
        private RectTransform tabBar;
        private RectTransform tip;
        private Text tipTitle;
        private Text tipDetails;
        private GameObject menuLayer;
        private Vector2 pageSize;
        private readonly Font font;
        private readonly Canvas canvas;
        private readonly GraphicRaycaster raycaster;
        private readonly List<RaycastResult> pointerHits = new();
        private readonly PointerEventData pointer;
        private readonly TownAudio audio;
        private readonly RectTransform dialogFrame;
        private readonly RectTransform dialogRect;
        private readonly GameObject dialog;
        private readonly CanvasGroup dialogOpacity;
        private readonly VerticalLayoutGroup dialogLayout;
        private readonly Image titleBar;
        private readonly RectTransform standardClose;
        private readonly RectTransform windowClose;
        private readonly RectTransform scrollArea;
        private readonly RectTransform bagSurface;
        private readonly RectTransform content;
        private readonly ScrollRect scroll;
        private readonly Image nightShade;
        private readonly Image daypartIcon;
        private readonly Text clock;
        private readonly Text money;
        private readonly Text business;
        private readonly Text notice;
        private readonly RectTransform controlStrip;
        private Tween dialogTween;
        private bool dialogOpen;
        private bool worldTip;
        private float noticeUntil;
        private Text heading;
        private Text feedback;
        private Action dismiss;

        public ShopPanel(Transform parent, TownAudio audio)
        {
            this.audio = audio;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimSun" }, 24);
            var go = new GameObject("经营界面", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            canvas = go.GetComponent<Canvas>();
            raycaster = go.GetComponent<GraphicRaycaster>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            foreach (Sprite sprite in Resources.LoadAll<Sprite>("ShopIcons"))
                icons[sprite.name] = sprite;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = .5f;
            if (!EventSystem.current)
            {
                var events = new GameObject("界面输入", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(parent, false);
            }
            pointer = new PointerEventData(EventSystem.current);
            nightShade = Stretch(new GameObject("地图夜色", typeof(RectTransform), typeof(Image)), canvas.transform)
                .GetComponent<Image>();
            nightShade.raycastTarget = false;
            nightShade.enabled = false;

            RectTransform summary = Place(new GameObject("门店状态", typeof(RectTransform)),
                canvas.transform, new Vector2(0, 1), new Vector2(18, -16), new Vector2(0, 48));
            RowLayout(summary.gameObject, 8);
            summary.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var summaryLayout = summary.GetComponent<HorizontalLayoutGroup>();
            summaryLayout.childAlignment = TextAnchor.MiddleLeft;
            summaryLayout.childForceExpandHeight = false;
            daypartIcon = HudIcon(summary, "时段", "Sun");
            clock = HudText(summary, "时间");
            HudIcon(summary, "金币", "Coin");
            money = HudText(summary, "现金");
            business = HudText(summary, "营业状态");
            RectTransform message = Place(new GameObject("操作提示", typeof(RectTransform), typeof(Image)), canvas.transform,
                new Vector2(.5f, 0), Vector2.up * 26, new Vector2(432, 36));
            var background = message.GetComponent<Image>();
            background.color = Panel;
            background.raycastTarget = false;
            notice = TextAt(message, "", 17, Paper);
            notice.alignment = TextAnchor.MiddleCenter;
            message.gameObject.SetActive(false);
            controlStrip = Place(new GameObject("手机和背包", typeof(RectTransform)), canvas.transform, new Vector2(1, 1),
                new Vector2(-18, -16), new Vector2(184, 88));
            RowLayout(controlStrip.gameObject, 8);
            Button(controlStrip, "手机", () => OpenPhone?.Invoke(), 88, icon: icons["Phone"], iconSize: 64, shortcut: "P");
            Button(controlStrip, "背包", () => OpenBag?.Invoke(), 88, icon: icons["Bag"], iconSize: 64, shortcut: "B");

            dialogFrame = Place(new GameObject("面板容器", typeof(RectTransform)), canvas.transform,
                Vector2.one * .5f, Vector2.zero, new Vector2(700, 560));
            dialog = new GameObject("经营面板", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            dialog.SetActive(false);
            RectTransform rect = dialogRect = Stretch(dialog, dialogFrame);
            dialogOpacity = dialog.GetComponent<CanvasGroup>();
            dialog.GetComponent<Image>().color = Panel;
            var shadow = dialog.AddComponent<Shadow>();
            shadow.effectColor = new Color(.04f, .08f, .09f, .6f);
            shadow.effectDistance = new Vector2(4, -5);
            dialogLayout = ColumnLayout(dialog, 8, 10);
            dialogLayout.childForceExpandHeight = false;
            var header = Element("页眉", rect, 48);
            titleBar = header.gameObject.AddComponent<Image>();
            if (icons.TryGetValue("WindowTitle", out Sprite headerArt))
                titleBar.sprite = headerArt;
            else
                titleBar.color = WindowBorder;
            RowLayout(header.gameObject, 10);
            var headerLayout = header.GetComponent<HorizontalLayoutGroup>();
            headerLayout.childAlignment = TextAnchor.MiddleLeft;
            headerLayout.childForceExpandHeight = false;
            headerLayout.padding = new RectOffset(7, 0, 0, 0);
            titleIcon = Element("页标", header, 26);
            var titleImage = titleIcon.gameObject.AddComponent<Image>();
            titleImage.preserveAspect = true;
            titleImage.raycastTarget = false;
            titleIcon.GetComponent<LayoutElement>().preferredWidth = 26;
            heading = TextAt(header, "", 22, Paper);
            standardClose = Button(header, "关闭", () => dismiss?.Invoke(), 76);
            standardClose.GetComponent<LayoutElement>().preferredHeight = 48;
            windowClose = Place(new GameObject("窗口关闭", typeof(RectTransform), typeof(LayoutElement)), header,
                Vector2.one, new Vector2(-4, -4), new Vector2(34, 32));
            windowClose.GetComponent<LayoutElement>().ignoreLayout = true;
            icons.TryGetValue("Close", out Sprite closeArt);
            Button(windowClose, "×", () => dismiss?.Invoke(), 0, fill: new Color(.83f, .30f, .23f), icon: closeArt, iconSize: 17);
            tabBar = Element("手机分页", rect, 36);
            RowLayout(tabBar.gameObject, 4);
            feedback = TextAt(Element("状态", rect, 28), "", 17, Accent);

            scrollArea = Element("内容", rect, 1);
            scrollArea.GetComponent<LayoutElement>().flexibleHeight = 1;
            scroll = scrollArea.gameObject.AddComponent<ScrollRect>();
            var viewport = new GameObject("可见范围", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            RectTransform viewportRect = Stretch(viewport, scrollArea);
            viewport.GetComponent<Image>().color = Sheet;
            content = new GameObject("内容列表", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewportRect, false);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(.5f, 1);
            content.sizeDelta = Vector2.zero;
            var list = ColumnLayout(content.gameObject, 7, 14);
            list.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewportRect;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40;
            bagSurface = Element("背包网格", rect, Carrying.Height * BagCellSize);
            bagSurface.gameObject.AddComponent<Image>().color = WindowBorder;
            bagSurface.gameObject.SetActive(false);
            tip = Place(new GameObject("物品信息", typeof(RectTransform), typeof(Image)), canvas.transform,
                new Vector2(.5f, .5f), Vector2.zero, new Vector2(246, 100));
            tip.pivot = new Vector2(0, 1);
            tip.GetComponent<Image>().color = Panel;
            tip.GetComponent<Image>().raycastTarget = false;
            ColumnLayout(tip.gameObject, 0, 9);
            tipTitle = TextAt(Element("品名", tip, 25), "", 18, Paper);
            tipDetails = TextAt(tip, "", 15, Accent);
            tip.gameObject.SetActive(false);
        }

        public Action OpenPhone { get; set; }
        public Action OpenBag { get; set; }
        public bool HasMenu => menuLayer;

        public bool IsPointerOnUi
        {
            get
            {
                if (Mouse.current == null)
                    return false;
                pointer.position = Mouse.current.position.ReadValue();
                pointerHits.Clear();
                raycaster.Raycast(pointer, pointerHits);
                return pointerHits.Count > 0;
            }
        }

        public void SetSummary(int cash, int day, double time, bool open, bool controls)
        {
            if (dialog.activeSelf)
                FitDialog();
            float timeOfDay = (float)((time % ShopLedger.DaySeconds * 1440 / ShopLedger.DaySeconds + 480) % 1440);
            int minutes = (int)timeOfDay;
            float dusk = Mathf.InverseLerp(18 * 60, 19 * 60, timeOfDay);
            float beforeDawn = 1f - Mathf.InverseLerp(5 * 60, 6 * 60, timeOfDay);
            float darkness = Mathf.Max(dusk, beforeDawn);
            nightShade.enabled = darkness > 0;
            if (nightShade.enabled)
                nightShade.color = new Color(.04f, .07f, .13f, darkness * .30f);
            daypartIcon.sprite = icons[minutes >= 360 && minutes < 1080 ? "Sun" : "Moon"];
            clock.text = $"第 {day} 天  {minutes / 60:00}:{minutes % 60:00}";
            money.text = $"¥{cash}";
            business.text = open ? "营业中" : "已打烊";
            controlStrip.gameObject.SetActive(controls);
            if (notice.transform.parent.gameObject.activeSelf && Time.unscaledTime >= noticeUntil)
                notice.transform.parent.gameObject.SetActive(false);
        }

        public void Notify(string text)
        {
            notice.text = text;
            noticeUntil = Time.unscaledTime + 3.5f;
            notice.transform.parent.gameObject.SetActive(true);
        }

        public void Open(string title, Action close, string status, bool phone, bool bag, bool box)
        {
            bool scrollToTop = !dialogOpen || heading.text != title;
            CloseOverlays();
            ClearChildren(tabBar);
            tabBar.gameObject.SetActive(phone);
            bool inventory = bag || box;
            bool window = phone || inventory;
            dialog.GetComponent<Image>().color = window ? WindowBorder : Panel;
            dialogLayout.padding = window ? new RectOffset(WindowInset, WindowInset, WindowInset, WindowInset) : new RectOffset(10, 10, 10, 10);
            dialogLayout.spacing = window ? WindowInset : 8;
            titleBar.enabled = window;
            titleBar.GetComponent<LayoutElement>().preferredHeight = window ? WindowHeaderHeight : 48;
            standardClose.gameObject.SetActive(!window);
            windowClose.gameObject.SetActive(window);
            titleIcon.gameObject.SetActive(window);
            heading.gameObject.SetActive(!bag);
            if (window)
                titleIcon.GetComponent<Image>().sprite = icons[phone ? "Phone" : "Bag"];
            scrollArea.gameObject.SetActive(!inventory);
            bagSurface.gameObject.SetActive(inventory);
            float gridHeight = Carrying.Height * BagCellSize + (box ? BoxGridLabel : 0);
            bagSurface.GetComponent<LayoutElement>().preferredHeight = gridHeight;
            pageSize = inventory ? new Vector2(Carrying.Width * BagCellSize + WindowInset * 2 + (box ? 4 * BagCellSize + BoxGridGap : 0),
                gridHeight + WindowHeaderHeight + WindowInset * 3)
                : phone ? new Vector2(470, 558) : new Vector2(700, 540);
            FitDialog();
            ClearChildren(content);
            ClearChildren(bagSurface);
            dismiss = close;
            heading.text = title;
            feedback.text = status ?? "";
            feedback.transform.parent.gameObject.SetActive(!inventory && !string.IsNullOrEmpty(status));
            if (!dialogOpen)
            {
                dialogTween?.Kill();
                if (!dialog.activeSelf)
                {
                    dialog.transform.localScale = Vector3.one * .94f;
                    dialogRect.anchoredPosition = Vector2.down * 12;
                    dialogOpacity.alpha = 0;
                    dialog.SetActive(true);
                }
                dialogOpen = true;
                dialogOpacity.blocksRaycasts = false;
                dialogOpacity.interactable = false;
                dialogTween = DOTween.Sequence().SetLink(dialog).SetUpdate(true)
                    .Append(dialog.transform.DOScale(1f, .24f).SetEase(Ease.OutBack, 1.28f))
                    .Join(dialogRect.DOAnchorPos(Vector2.zero, .22f).SetEase(Ease.OutCubic))
                    .Join(dialogOpacity.DOFade(1f, .17f).SetEase(Ease.OutQuad))
                    .OnComplete(() =>
                    {
                        dialogOpacity.blocksRaycasts = true;
                        dialogOpacity.interactable = true;
                    })
                    .OnKill(() => dialogTween = null);
                audio?.Play(TownAudio.Cue.PanelOpen);
            }
            if (scrollToTop)
                scroll.verticalNormalizedPosition = 1;
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private static void ClearChildren(RectTransform root)
        {
            foreach (Transform child in root)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        private void FitDialog()
        {
            dialogFrame.sizeDelta = pageSize;
            Vector2 screen = ((RectTransform)canvas.transform).rect.size;
            dialogFrame.localScale = Vector3.one * Mathf.Min(1, (screen.x - 12) / pageSize.x, (screen.y - 12) / pageSize.y);
        }

        public void Hide()
        {
            CloseOverlays();
            if (!dialogOpen)
                return;
            dialogOpen = false;
            dialogOpacity.blocksRaycasts = false;
            dialogOpacity.interactable = false;
            EventSystem.current?.SetSelectedGameObject(null);
            dialogTween?.Kill();
            dialogTween = DOTween.Sequence().SetLink(dialog).SetUpdate(true)
                .Append(dialog.transform.DOScale(.96f, .15f).SetEase(Ease.InQuad))
                .Join(dialogRect.DOAnchorPos(Vector2.down * 8, .15f).SetEase(Ease.InQuad))
                .Join(dialogOpacity.DOFade(0f, .15f).SetEase(Ease.InQuad))
                .OnComplete(() => dialog.SetActive(false))
                .OnKill(() => dialogTween = null);
            audio?.Play(TownAudio.Cue.PanelClose);
        }

        public void Tab(string label, bool current, Action click)
        {
            var tab = Element(label, tabBar, 36);
            tab.GetComponent<LayoutElement>().flexibleWidth = 1;
            Button(tab, label, click, 0);
            if (current)
            {
                var mark = Place(new GameObject("当前页", typeof(RectTransform), typeof(Image)), tab, new Vector2(.5f, 0),
                    Vector2.zero, new Vector2(30, 3));
                mark.GetComponent<Image>().color = Accent;
                mark.GetComponent<Image>().raycastTarget = false;
            }
        }

        public void Section(string label) => TextAt(Element(label, content, 28), label, 18, Teal);

        public void Sales(int count, int revenue)
        {
            var card = Element("今日销售", content, 112);
            card.gameObject.AddComponent<Image>().color = Teal;
            ColumnLayout(card.gameObject, 3, 10);
            TextAt(Element("金额", card, 36), $"¥{revenue}   营业额", 25, Paper);
            int goal = ShopLedger.DailySalesGoal;
            TextAt(Element("销售进度", card, 26), $"今日售出 {count} 件    /    {(count >= goal ? "目标已达成" : $"目标 {goal} 件")}", 17, Paper);
            var bar = Element("销售刻度", card, 8);
            RowLayout(bar.gameObject, 4);
            for (int i = 0; i < goal; i++)
            {
                var tick = Element("刻度", bar, 8);
                tick.GetComponent<LayoutElement>().flexibleWidth = 1;
                tick.gameObject.AddComponent<Image>().color = i < count ? Accent : Control;
            }
        }

        public void TailBanner(string subtitle)
        {
            var card = Element("尾货仓", content, 134);
            var image = card.gameObject.AddComponent<Image>();
            if (icons.TryGetValue("TailBanner", out Sprite art))
                image.sprite = art;
            else
                image.color = Teal;
            image.raycastTarget = false;
            var title = Place(new GameObject("标题", typeof(RectTransform)), card,
                new Vector2(0, .5f), new Vector2(24, -1), new Vector2(180, 40));
            TextAt(title, "尾货仓", 30, Paper);
            var meta = Place(new GameObject("仓位", typeof(RectTransform)), card,
                new Vector2(0, .5f), new Vector2(24, -31), new Vector2(235, 27));
            TextAt(meta, subtitle, 15, Paper);
        }

        public void TailTabs(int current, Action<int> select)
        {
            var row = Element("尾货导航", content, 36);
            RowLayout(row.gameObject, 5);
            string[] labels = { "收货", "加工", "出货", "账本" };
            for (int index = 0; index < labels.Length; index++)
            {
                int page = index;
                var tab = Button(row, labels[index], () => select(page), 0);
                tab.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                if (index != current)
                    continue;
                var mark = Place(new GameObject("当前页", typeof(RectTransform), typeof(Image)), tab,
                    new Vector2(.5f, 0), new Vector2(-14, 0), new Vector2(28, 3)).GetComponent<Image>();
                mark.color = Accent;
                mark.raycastTarget = false;
            }
        }

        public void ScrollToTop()
        {
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1;
        }

        public void TailActions(params (string label, Action click, bool enabled)[] actions)
        {
            var row = Element("出货操作", content, 39);
            RowLayout(row.gameObject, 6);
            foreach (var action in actions)
            {
                var button = Button(row, action.label, action.click, 0, action.enabled);
                button.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            }
        }

        public void Line(string text) => TextAt(Element("项目", content, 30), text, 18, Ink);
        public void Action(string label, Action click, bool available = true) =>
            Button(Element("操作", content, 38), label, click, 0, available);

        public void Row(string text, params (string label, Action click)[] actions)
        {
            var row = Element("项目", content, 39);
            RowLayout(row.gameObject, 6);
            TextAt(row, text, 18, Ink);
            foreach (var action in actions)
                Button(row, action.label, action.click, 82);
        }

        public void Price(string label, int price, int max, Action<int> apply)
        {
            var row = Element("定价", content, 39);
            RowLayout(row.gameObject, 6);
            TextAt(row, label, 18, Ink);
            var field = Element("售价", row, 33);
            field.GetComponent<LayoutElement>().preferredWidth = 86;
            field.gameObject.AddComponent<Image>().color = Ink;
            var input = field.gameObject.AddComponent<InputField>();
            var value = TextAt(field, price.ToString(), 18, Paper);
            value.alignment = TextAnchor.MiddleCenter;
            input.textComponent = value;
            input.contentType = InputField.ContentType.IntegerNumber;
            input.characterLimit = 6;
            input.text = price.ToString();
            input.navigation = new Navigation { mode = Navigation.Mode.None };
            Button(row, $"改价 ≤ {max}", () => apply(int.TryParse(input.text, out int amount) ? amount : 0), 106);
        }

        public void GridLabels(string box, string bag)
        {
            var anchor = new Vector2(0, 1);
            var first = Place(new GameObject("箱内格子", typeof(RectTransform)), bagSurface, anchor,
                Vector2.zero, new Vector2(4 * BagCellSize, BoxGridLabel));
            var second = Place(new GameObject("随身格子", typeof(RectTransform)), bagSurface, anchor,
                Vector2.right * (4 * BagCellSize + BoxGridGap), new Vector2(Carrying.Width * BagCellSize, BoxGridLabel));
            TextAt(first, box, 16, Paper).alignment = TextAnchor.MiddleCenter;
            TextAt(second, bag, 16, Paper).alignment = TextAnchor.MiddleCenter;
        }

        public void Grid(Carrying cargo, BagSlot selected, Action<int, int> click, Action<BagSlot, int, int, bool> drop,
            Action<BagSlot> rotate, int column, Func<BagSlot, (string, Action, bool)[]> actions)
        {
            const int cell = BagCellSize;
            float offset = column == 0 ? 0 : 4 * cell + BoxGridGap;
            float top = cargo.columns == 4 || column > 0 ? -BoxGridLabel : 0;
            var grid = Place(new GameObject("格子", typeof(RectTransform)), bagSurface, new Vector2(0, 1),
                new Vector2(offset, top), new Vector2(cell * cargo.columns, cell * Carrying.Height));
            for (int y = 0; y < Carrying.Height; y++)
            for (int x = 0; x < cargo.columns; x++)
            {
                int col = x, line = y;
                var box = Place(new GameObject("背包格", typeof(RectTransform)), grid, new Vector2(0, 1),
                    new Vector2(x * cell, -y * cell), new Vector2(cell - 2, cell - 2));
                Button(box, "", () => click(col, line), 0, true, new Color(.34f, .43f, .50f));
            }
            var preview = Place(new GameObject("落点", typeof(RectTransform), typeof(Image)), grid, new Vector2(0, 1),
                Vector2.zero, Vector2.zero).GetComponent<Image>();
            preview.raycastTarget = false;
            preview.gameObject.SetActive(false);
            foreach (BagSlot slot in cargo.bag)
            {
                var box = Place(new GameObject(ShopLedger.Name(slot.parcel.goods), typeof(RectTransform), typeof(Image),
                    typeof(CanvasGroup)), grid, new Vector2(0, 1), new Vector2(slot.x * cell, -slot.y * cell),
                    new Vector2(slot.Width * cell - 2, slot.Height * cell - 2));
                box.GetComponent<Image>().color = slot == selected ? Accent : new Color(.49f, .56f, .45f);
                var inner = Stretch(new GameObject("衬底", typeof(RectTransform), typeof(Image)), box);
                inner.offsetMin = Vector2.one * 2;
                inner.offsetMax = -Vector2.one * 2;
                inner.GetComponent<Image>().color = new Color(.36f, .45f, .38f);
                inner.GetComponent<Image>().raycastTarget = false;
                RectTransform art = DrawProduct(box, slot.parcel, slot.rotated, cell - 8);
                var count = Place(new GameObject("数量", typeof(RectTransform), typeof(Image)), box, new Vector2(1, 0),
                    new Vector2(-2, 2), new Vector2(28, 17));
                count.GetComponent<Image>().color = Ink;
                count.GetComponent<Image>().raycastTarget = false;
                TextAt(count, $"×{slot.parcel.quantity}", 13, Paper).alignment = TextAnchor.MiddleCenter;
                box.gameObject.AddComponent<BagItemDrag>().Bind(grid, preview, art, cargo, slot, cell,
                    () => click(slot.x, slot.y), drop);
                var menu = new List<(string, Action, bool)>(actions(slot))
                {
                    ("旋转 90°", () => rotate(slot), cargo.Fits(slot, slot.x, slot.y, !slot.rotated))
                };
                BindInfo(box, slot.parcel, slot.Width, slot.Height, menu.ToArray());
            }
        }

        public void ProductRow(Parcel parcel, string label, params (string label, Action click)[] actions)
        {
            var row = Element(ShopLedger.Name(parcel.goods), content, 48);
            RowLayout(row.gameObject, 6);
            var thumb = ProductThumb(row, parcel);
            var menu = Array.ConvertAll(actions, a => (a.label, a.click, true));
            BindInfo(thumb, parcel, parcel.width, parcel.height, menu);
            TextAt(row, label, 17, Ink);
            foreach (var action in actions)
                Button(row, action.label, action.click, 82);
        }

        private RectTransform ProductThumb(RectTransform parent, Parcel item)
        {
            var thumb = Element("商品图", parent, 44);
            thumb.GetComponent<LayoutElement>().preferredWidth = 48;
            thumb.gameObject.AddComponent<Image>().color = new Color(.82f, .84f, .72f);
            DrawProduct(thumb, item, false, 42 / Mathf.Max(item.width, item.height));
            return thumb;
        }

        private RectTransform DrawProduct(RectTransform box, Parcel item, bool rotated, int unit)
        {
            string key = item.goods == Goods.Box ? "WaterPack" : item.goods.ToString() + (item.boxed ? "Pack" : "");
            if (!icons.TryGetValue(key, out Sprite icon))
                icon = icons[item.goods.ToString()];
            Vector2 size = new(item.width * unit, item.height * unit);
            var art = Place(new GameObject("像素图", typeof(RectTransform)), box, Vector2.one * .5f, Vector2.zero, size);
            if (rotated)
                art.localRotation = Quaternion.Euler(0, 0, -90);
            bool single = item.boxed || item.goods == Goods.Oven || item.goods == Goods.Box;
            int cols = single ? 1 : item.width;
            int rows = single ? 1 : item.height;
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                var image = Place(new GameObject(key, typeof(RectTransform), typeof(Image)), art, new Vector2(0, 1),
                    new Vector2(x * size.x / cols, -y * size.y / rows), new Vector2(size.x / cols, size.y / rows)).GetComponent<Image>();
                image.sprite = icon;
                image.preserveAspect = true;
                image.raycastTarget = false;
            }
            return art;
        }

        private void BindInfo(RectTransform target, Parcel item, int width, int height,
            params (string label, Action click, bool enabled)[] actions)
        {
            if (!target.TryGetComponent(out ItemPointer pointer))
                pointer = target.gameObject.AddComponent<ItemPointer>();
            pointer.Hover = position =>
            {
                if (menuLayer)
                    return;
                tipTitle.text = ShopLedger.Name(item.goods) + (item.boxed ? "  ·  整箱" : "");
                string usage = item.boxed ? "右键拆箱，取出商品并保留收纳箱。" : item.goods switch
                {
                    Goods.Box => $"内部 4×4 格，装有 {item.contents.bag.Count} 件物品。",
                    Goods.Oven => "在生产区摆放，用于烘焙饼干。",
                    Goods.Flour or Goods.Sugar => "可以上架，也可作为烘焙原料。",
                    _ => "可在店内货架上架出售。"
                };
                tipDetails.text = $"数量 {item.quantity}    占格 {width} × {height}\n{usage}";
                tip.gameObject.SetActive(true);
                PositionOverlay(tip, position, new Vector2(14, -14));
            };
            pointer.Leave = () => tip.gameObject.SetActive(false);
            if (actions.Length > 0)
                pointer.Menu = position => OpenMenu(ShopLedger.Name(item.goods), position, actions);
        }

        public void SetWorldHint(string title, string details, Vector2 position)
        {
            if (title == null || dialogOpen || HasMenu)
            {
                if (worldTip)
                    tip.gameObject.SetActive(false);
                worldTip = false;
                return;
            }

            worldTip = true;
            tipTitle.text = title;
            tipDetails.text = details;
            tip.gameObject.SetActive(true);
            PositionOverlay(tip, position, new Vector2(14, -14));
        }

        public void OpenMenu(string title, Vector2 position, params (string label, Action click, bool enabled)[] actions)
        {
            CloseOverlays();
            menuLayer = new GameObject("菜单遮罩", typeof(RectTransform), typeof(Image), typeof(Button));
            RectTransform layer = Stretch(menuLayer, canvas.transform);
            menuLayer.GetComponent<Image>().color = Color.clear;
            var backdrop = menuLayer.GetComponent<Button>();
            backdrop.navigation = new Navigation { mode = Navigation.Mode.None };
            backdrop.onClick.AddListener(CloseOverlays);
            var menu = Place(new GameObject("操作菜单", typeof(RectTransform), typeof(Image)), layer,
                Vector2.one * .5f, Vector2.zero, new Vector2(204, 36 + actions.Length * 36));
            menu.pivot = new Vector2(0, 1);
            menu.GetComponent<Image>().color = Panel;
            ColumnLayout(menu.gameObject, 3, 5);
            TextAt(Element("名称", menu, 25), title, 16, Accent);
            foreach (var action in actions)
                Button(Element(action.label, menu, 33), action.label, () => { CloseOverlays(); action.click(); }, 0, action.enabled);
            PositionOverlay(menu, position, new Vector2(2, -2));
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void PositionOverlay(RectTransform overlay, Vector2 pointer, Vector2 offset)
        {
            var screen = (RectTransform)canvas.transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(screen, pointer, null, out Vector2 local);
            local += offset;
            Rect bounds = screen.rect;
            local.x = Mathf.Clamp(local.x, bounds.xMin, bounds.xMax - overlay.rect.width);
            local.y = Mathf.Clamp(local.y, bounds.yMin + overlay.rect.height, bounds.yMax);
            overlay.anchoredPosition = local;
        }

        public bool DismissMenu()
        {
            if (!menuLayer)
                return false;
            CloseOverlays();
            return true;
        }

        private void CloseOverlays()
        {
            worldTip = false;
            tip.gameObject.SetActive(false);
            if (!menuLayer)
                return;
            menuLayer.SetActive(false);
            UnityEngine.Object.Destroy(menuLayer);
            menuLayer = null;
        }

        private Image HudIcon(RectTransform parent, string name, string sprite)
        {
            RectTransform slot = Element(name, parent, 24);
            slot.GetComponent<LayoutElement>().preferredWidth = 24;
            RectTransform art = Place(new GameObject("像素图标", typeof(RectTransform), typeof(Image)),
                slot, Vector2.one * .5f, Vector2.down * 2, Vector2.one * 24);
            var image = art.GetComponent<Image>();
            image.sprite = icons[sprite];
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private Text HudText(RectTransform parent, string name)
        {
            var text = TextAt(parent, "", 22, Paper);
            text.gameObject.name = name;
            text.GetComponent<LayoutElement>().flexibleWidth = 0;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            StyleHudText(text);
            return text;
        }

        private static void StyleHudText(Text text)
        {
            text.fontStyle = FontStyle.Bold;
            text.color = new Color32(255, 248, 221, 255);
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(19, 22, 31, 255);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }

        private static RectTransform Element(string name, Transform parent, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var layout = go.GetComponent<LayoutElement>();
            layout.preferredHeight = height;
            layout.flexibleHeight = 0;
            return go.GetComponent<RectTransform>();
        }

        private Text TextAt(RectTransform parent, string label, int size, Color color)
        {
            var go = new GameObject(label != "" ? label : "文字", typeof(RectTransform), typeof(Text));
            RectTransform rect = Stretch(go, parent);
            var layout = go.AddComponent<LayoutElement>();
            layout.flexibleWidth = 1f;
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.text = label;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        private RectTransform Button(RectTransform parent, string label, Action click, float width, bool enabled = true,
            Color? fill = null, Sprite icon = null, int iconSize = 24, string shortcut = null)
        {
            bool hudShortcut = shortcut != null;
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), hudShortcut ? typeof(HudShortcutButton) : typeof(Button));
            RectTransform rect = Stretch(go, parent);
            if (width > 0)
                go.AddComponent<LayoutElement>().preferredWidth = width;
            Image image = go.GetComponent<Image>();
            image.color = hudShortcut ? Color.clear : fill ?? Control;
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (hudShortcut)
                button.transition = Selectable.Transition.None;
            var colors = button.colors;
            colors.normalColor = icon && !fill.HasValue ? new Color(1, 1, 1, 0) : Color.white;
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = new Color(.72f, .91f, .79f);
            colors.pressedColor = colors.highlightedColor;
            colors.disabledColor = new Color(.63f, .63f, .63f);
            button.colors = colors;
            button.interactable = enabled;
            if (icon)
            {
                RectTransform art = Place(new GameObject("像素图标", typeof(RectTransform), typeof(Image)), rect,
                    Vector2.one * .5f, Vector2.zero, Vector2.one * iconSize);
                var iconImage = art.GetComponent<Image>();
                iconImage.sprite = icon;
                iconImage.preserveAspect = true;
                iconImage.raycastTarget = false;
                if (button is HudShortcutButton shortcutButton)
                {
                    RectTransform hint = Place(new GameObject("快捷键提示", typeof(RectTransform), typeof(CanvasGroup)),
                        rect, new Vector2(.5f, 0), new Vector2(0, -14), new Vector2(88, 22));
                    var hintText = TextAt(hint, $"{label} [{shortcut}]", 18, Paper);
                    hintText.alignment = TextAnchor.MiddleCenter;
                    StyleHudText(hintText);
                    shortcutButton.Bind(art, hint.GetComponent<CanvasGroup>());
                }
                button.onClick.AddListener(() =>
                {
                    art.DOKill();
                    art.localScale = Vector3.one;
                    art.DOPunchScale(Vector3.one * -.16f, .24f, 5, .6f).SetLink(go).SetUpdate(true);
                });
            }
            else if (label.Length > 0)
                TextAt(rect, label, 17, Paper).alignment = TextAnchor.MiddleCenter;
            button.onClick.AddListener(() =>
            {
                audio?.Play(TownAudio.Cue.Button);
                click?.Invoke();
            });
            return rect;
        }

        private static RectTransform Place(GameObject go, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }

        private static RectTransform Stretch(GameObject go, Transform parent)
        {
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static void RowLayout(GameObject obj, int spacing)
        {
            var layout = obj.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
        }

        private static VerticalLayoutGroup ColumnLayout(GameObject obj, int spacing, int padding)
        {
            var layout = obj.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childControlWidth = layout.childControlHeight = true;
            return layout;
        }
    }

    internal sealed class HudShortcutButton : Button
    {
        private RectTransform icon;
        private CanvasGroup hint;
        private Tween hoverTween;

        internal void Bind(RectTransform art, CanvasGroup label)
        {
            icon = art;
            hint = label;
            hint.alpha = 0;
            hint.blocksRaycasts = false;
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (IsInteractable())
                AnimateHover(true);
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            base.OnPointerExit(eventData);
            AnimateHover(false);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (!icon)
                return;
            hoverTween?.Kill();
            icon.DOKill();
            icon.anchoredPosition = Vector2.zero;
            icon.localScale = Vector3.one;
            hint.alpha = 0;
        }

        private void AnimateHover(bool hovered)
        {
            hoverTween?.Kill();
            float duration = hovered ? .19f : .14f;
            hoverTween = DOTween.Sequence().SetLink(gameObject).SetUpdate(true)
                .Append(icon.DOAnchorPosY(hovered ? 6f : 0f, duration).SetEase(Ease.OutCubic))
                .Join(hint.DOFade(hovered ? 1f : 0f, duration).SetEase(Ease.OutQuad))
                .OnKill(() => hoverTween = null);
        }
    }
}
