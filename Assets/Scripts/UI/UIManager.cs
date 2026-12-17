using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Core;
using WarehouseTycoon.Education;
using WarehouseTycoon.Inputs;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Logistics;
using WarehouseTycoon.Missions;
using WarehouseTycoon.Warehouse;

namespace WarehouseTycoon.UI
{
    /// <summary>
    /// Builds the whole HUD/modals from code: safe-area container, top bar, mission panel
    /// (RTL right side), scrollable orders + stock panels, location inspect card,
    /// contextual action bar, touch utility bar, education toasts, settings, and reports.
    /// </summary>
    public class UIManager : MonoBehaviour
    {
        public static UIManager Instance { get; private set; }

        Canvas _canvas;
        RectTransform _safeRoot;
        Rect _lastSafeArea;
        int _lastScreenW, _lastScreenH;

        Text _moneyText, _clockText, _utilText, _accText, _satText, _speedLabel;
        Text _missionCode, _missionTitle;
        Text _ordersHeader, _stockHeader, _inspectHeader, _inspectBody;
        Text _saveBtnLabel, _reportBtnLabel, _settingsBtnLabel, _pauseBtnLabel;
        Text _toolStockLabel, _toolLeftLabel, _toolRightLabel, _toolFollowLabel;
        RectTransform _objectivesBox, _actionsBox, _ordersBox, _stockBox, _toastBox;
        RectTransform _stockPanelRt, _inspectPanelRt, _progressRt;

        readonly Dictionary<int, ObjectiveProgress> _objectiveCache = new Dictionary<int, ObjectiveProgress>();
        readonly List<UIActionSpec> _lastActions = new List<UIActionSpec>();
        int _missionIndex = -1;
        double _lastUtil, _lastAcc = 100.0, _lastSat = 100.0, _lastMoney;

        GameObject _modal;
        bool _modalBlocking;
        float _clockTimer;
        StorageLocation _inspectedLoc;

        public bool HasOpenModal => _modal != null;

        // ==================================================================
        public void Initialize()
        {
            Instance = this;
            UiFont.DetectShaping();
            LoadPrefs();

            var canvasGo = new GameObject("Canvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var safeGo = new GameObject("SafeArea", typeof(RectTransform));
            _safeRoot = (RectTransform)safeGo.transform;
            _safeRoot.SetParent(_canvas.transform, false);
            _safeRoot.anchorMin = Vector2.zero;
            _safeRoot.anchorMax = Vector2.one;
            _safeRoot.offsetMin = Vector2.zero;
            _safeRoot.offsetMax = Vector2.zero;
            ApplySafeArea(force: true);

            BuildTopBar();
            BuildMissionPanel();
            BuildInspectPanel();
            BuildOrdersPanel();
            BuildStockPanel();
            BuildActionBar();
            BuildTouchTools();
            BuildToastArea();

            Subscribe();
            ApplyQuality(PlayerPrefs.GetInt("wt_quality", 2), silent: true);
        }

        void ApplySafeArea(bool force = false)
        {
            if (_safeRoot == null) return;
            int w = Mathf.Max(1, Screen.width);
            int h = Mathf.Max(1, Screen.height);
            Rect sa = Screen.safeArea;
            if (!force && sa == _lastSafeArea && w == _lastScreenW && h == _lastScreenH) return;
            _lastSafeArea = sa;
            _lastScreenW = w;
            _lastScreenH = h;

            Vector2 min = sa.position;
            Vector2 max = sa.position + sa.size;
            min.x /= w; min.y /= h;
            max.x /= w; max.y /= h;
            _safeRoot.anchorMin = new Vector2(Mathf.Clamp01(min.x), Mathf.Clamp01(min.y));
            _safeRoot.anchorMax = new Vector2(Mathf.Clamp01(max.x), Mathf.Clamp01(max.y));
        }

        // ==================================================================
        // HUD construction
        // ==================================================================
        void BuildTopBar()
        {
            var bar = UIFactory.Panel(_safeRoot, "TopBar",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -64), Vector2.zero, Theme.Navy);
            var barImg = bar.GetComponent<Image>();
            barImg.sprite = null;
            barImg.color = Theme.Navy;

            // day progress line
            var progBg = UIFactory.Panel(bar, "progress-bg", new Vector2(0, 0), new Vector2(1, 0),
                new Vector2(0, -3), Vector2.zero, new Color(0, 0, 0, 0.4f), blocker: false);
            _progressRt = UIFactory.Panel(progBg, "fill", new Vector2(0, 0), new Vector2(0, 1),
                Vector2.zero, Vector2.zero, Theme.Teal, blocker: false);

            // right side: compact brand
            var brand = UIFactory.Panel(bar, "brand", new Vector2(1, 0), new Vector2(1, 1),
                new Vector2(-236, 4), new Vector2(-10, -4), new Color(0, 0, 0, 0), blocker: false);
            UIFactory.Label(brand,
                "<b>WAREHOUSE TYCOON</b>\n<size=11><color=#19B5A5>BUILD · ORGANIZE · MASTER</color></size>",
                16, Theme.Text, TextAnchor.MiddleRight, UiFont.Bold);

            // left side: controls
            var controls = UIFactory.Panel(bar, "controls", new Vector2(0, 0), new Vector2(0, 1),
                new Vector2(8, 8), new Vector2(490, -8), new Color(0, 0, 0, 0), blocker: false);
            var cl = controls.gameObject.AddComponent<HorizontalLayoutGroup>();
            cl.spacing = 6;
            cl.childControlWidth = true;
            cl.childControlHeight = true;
            cl.childForceExpandWidth = false;
            cl.childForceExpandHeight = true;
            cl.childAlignment = TextAnchor.MiddleLeft;

            AddTopButton(controls, "×1", "×1", 44f, () => SetSpeed(1));
            AddTopButton(controls, "×2", "×2", 44f, () => SetSpeed(2));
            AddTopButton(controls, "×4", "×4", 44f, () => SetSpeed(4));
            _saveBtnLabel = AddTopButton(controls, "ذخیره", "Save", 72f, () => GameManager.Instance?.Save.SaveGame());
            _reportBtnLabel = AddTopButton(controls, "گزارش", "Report", 76f, ShowReportModal);
            _settingsBtnLabel = AddTopButton(controls, "تنظیمات", "Settings", 86f, ShowSettings);
            _pauseBtnLabel = AddTopButton(controls, "توقف", "Pause", 72f, () => GameManager.Instance?.TogglePause());

            // center: metric chips stretching between controls and brand (no overlap)
            var chips = UIFactory.Panel(bar, "chips", new Vector2(0, 0), new Vector2(1, 1),
                new Vector2(502, 8), new Vector2(-246, -8), new Color(0, 0, 0, 0), blocker: false);
            var hlg = chips.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            hlg.childAlignment = TextAnchor.MiddleCenter;

            _moneyText = MakeChip(chips, "chip-money", new Color(0.75f, 0.49f, 0.08f, 0.95f), 110f);
            _clockText = MakeChip(chips, "chip-clock", Theme.Glass, 130f);
            _utilText = MakeChip(chips, "chip-util", Theme.Glass, 100f);
            _accText = MakeChip(chips, "chip-acc", Theme.Glass, 100f);
            _satText = MakeChip(chips, "chip-sat", Theme.Glass, 100f);
            _speedLabel = MakeChip(chips, "chip-speed", Theme.Navy2, 54f, flex: 0.45f);
            _speedLabel.text = "×1";

            _moneyText.text = "$0";
            _clockText.text = UIFactory.Wrap(Loc.T("روز 1", "Day 1"));
        }

        Text AddTopButton(Transform parent, string fa, string en, float width, Action onClick)
        {
            var holder = new GameObject("btn-holder", typeof(RectTransform));
            holder.transform.SetParent(parent, false);
            var le = holder.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            var btn = UIFactory.MakeButton(holder.transform, "btn", fa, en, onClick, Theme.Navy2, Theme.Text, 14);
            return btn.GetComponentInChildren<Text>();
        }

        Text MakeChip(Transform parent, string name, Color bg, float prefWidth, float flex = 1f)
        {
            var holder = new GameObject(name, typeof(RectTransform));
            holder.transform.SetParent(parent, false);
            var le = holder.AddComponent<LayoutElement>();
            le.minWidth = 48f;
            le.preferredWidth = prefWidth;
            le.flexibleWidth = flex;
            var rt = UIFactory.Panel(holder.transform, "bg", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, bg, blocker: false);
            var t = UIFactory.Label(rt, "—", 14, Theme.Text, TextAnchor.MiddleCenter, UiFont.Bold);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 10;
            t.resizeTextMaxSize = 15;
            t.rectTransform.offsetMin = new Vector2(4, 2);
            t.rectTransform.offsetMax = new Vector2(-4, -2);
            return t;
        }

        void BuildMissionPanel()
        {
            var p = UIFactory.Panel(_safeRoot, "MissionPanel",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-346, -394), new Vector2(-10, -74), Theme.Panel);
            var head = UIFactory.Panel(p, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(8, -46), new Vector2(-8, -8), Theme.Navy2, blocker: false);

            var codeRt = UIFactory.Panel(head, "code", new Vector2(0, 0), new Vector2(0, 1),
                new Vector2(4, 4), new Vector2(62, -4), Theme.Navy, blocker: false);
            _missionCode = UIFactory.Label(codeRt, "M01", 13, Theme.Teal, TextAnchor.MiddleCenter, UiFont.Bold);

            _missionTitle = UIFactory.Label(head, UIFactory.Wrap(Loc.T("مأموریت در انتظار…", "Waiting…")),
                15, Theme.Text, TextAnchor.MiddleRight, UiFont.Bold);
            _missionTitle.rectTransform.offsetMin = new Vector2(68, 2);
            _missionTitle.rectTransform.offsetMax = new Vector2(-10, -2);

            var scroll = UIFactory.Scroll(p, "objectives-scroll");
            var srt = (RectTransform)scroll.transform;
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(4, 6);
            srt.offsetMax = new Vector2(-4, -52);
            _objectivesBox = scroll.content;
        }

        void BuildInspectPanel()
        {
            var p = UIFactory.Panel(_safeRoot, "InspectPanel",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-346, -610), new Vector2(-10, -404), Theme.Panel);
            p.gameObject.SetActive(false);
            _inspectPanelRt = p;

            var head = UIFactory.Panel(p, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(8, -36), new Vector2(-8, -6), Theme.Navy2, blocker: false);
            _inspectHeader = UIFactory.Label(head, "", 14, Theme.TealBright, TextAnchor.MiddleCenter, UiFont.Bold);

            _inspectBody = UIFactory.Label(p, "", 13, Theme.Text, TextAnchor.UpperRight);
            _inspectBody.rectTransform.offsetMin = new Vector2(10, 8);
            _inspectBody.rectTransform.offsetMax = new Vector2(-10, -42);
            _inspectBody.lineSpacing = 1.15f;
        }

        void BuildOrdersPanel()
        {
            var p = UIFactory.Panel(_safeRoot, "OrdersPanel",
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -454), new Vector2(304, -74), Theme.Panel);
            var head = UIFactory.Panel(p, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(8, -40), new Vector2(-8, -6), Theme.Navy2, blocker: false);
            _ordersHeader = UIFactory.Label(head, UIFactory.Wrap(Loc.T("سفارش‌های فعال", "Active Orders")),
                15, Theme.Amber, TextAnchor.MiddleCenter, UiFont.Bold);

            var scroll = UIFactory.Scroll(p, "orders-scroll");
            var srt = (RectTransform)scroll.transform;
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(4, 6);
            srt.offsetMax = new Vector2(-4, -46);
            _ordersBox = scroll.content;
        }

        void BuildStockPanel()
        {
            var p = UIFactory.Panel(_safeRoot, "StockPanel",
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -830), new Vector2(304, -464), Theme.Panel);
            p.gameObject.SetActive(false);
            _stockPanelRt = p;

            var head = UIFactory.Panel(p, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(8, -40), new Vector2(-8, -6), Theme.Navy2, blocker: false);
            _stockHeader = UIFactory.Label(head, UIFactory.Wrap(Loc.T("موجودی کالاها (I)", "Stock (I)")),
                15, Theme.TealBright, TextAnchor.MiddleCenter, UiFont.Bold);

            var scroll = UIFactory.Scroll(p, "stock-scroll");
            var srt = (RectTransform)scroll.transform;
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(4, 6);
            srt.offsetMax = new Vector2(-4, -46);
            _stockBox = scroll.content;
        }

        void BuildActionBar()
        {
            var p = UIFactory.Panel(_safeRoot, "ActionBar",
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-360, 10), new Vector2(360, 74),
                new Color(0, 0, 0, 0), blocker: false);
            var lg = p.gameObject.AddComponent<HorizontalLayoutGroup>();
            lg.spacing = 10;
            lg.childControlWidth = true;
            lg.childControlHeight = true;
            lg.childForceExpandWidth = false;
            lg.childForceExpandHeight = true;
            lg.childAlignment = TextAnchor.MiddleCenter;
            _actionsBox = p;
        }

        void BuildTouchTools()
        {
            var p = UIFactory.Panel(_safeRoot, "TouchTools",
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(-366, 10), new Vector2(-10, 62),
                new Color(0, 0, 0, 0), blocker: false);
            var lg = p.gameObject.AddComponent<HorizontalLayoutGroup>();
            lg.spacing = 6;
            lg.childControlWidth = true;
            lg.childControlHeight = true;
            lg.childForceExpandWidth = true;
            lg.childForceExpandHeight = true;
            lg.childAlignment = TextAnchor.MiddleRight;

            Text ToolBtn(string fa, string en, Action onClick)
            {
                var holder = new GameObject("tool", typeof(RectTransform));
                holder.transform.SetParent(p, false);
                var btn = UIFactory.MakeButton(holder.transform, "tbtn", fa, en, onClick, Theme.Panel, Theme.Text, 13);
                return btn.GetComponentInChildren<Text>();
            }

            _toolLeftLabel = ToolBtn("چپ", "Rot L", () => CameraController.Instance?.RotateBy(-15f));
            _toolRightLabel = ToolBtn("راست", "Rot R", () => CameraController.Instance?.RotateBy(15f));
            _toolFollowLabel = ToolBtn("دوربین", "Follow", () => CameraController.Instance?.ToggleFollow());
            _toolStockLabel = ToolBtn("موجودی", "Stock", ToggleStockPanel);
        }

        void BuildToastArea()
        {
            var p = UIFactory.Panel(_safeRoot, "ToastArea",
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(-460, 74), new Vector2(-10, 276),
                new Color(0, 0, 0, 0), blocker: false);
            var lg = p.gameObject.AddComponent<VerticalLayoutGroup>();
            lg.spacing = 6;
            lg.childControlWidth = true;
            lg.childControlHeight = true;
            lg.childForceExpandWidth = true;
            lg.childForceExpandHeight = false;
            lg.childAlignment = TextAnchor.LowerRight;
            _toastBox = p;
        }

        // ==================================================================
        // Subscriptions
        // ==================================================================
        void Subscribe()
        {
            GameEvents.MoneyChanged += OnMoney;
            GameEvents.DayChanged += OnDay;
            GameEvents.MetricChanged += OnMetric;
            GameEvents.OrdersChanged += OnOrders;
            GameEvents.MissionStateChanged += OnMission;
            GameEvents.ObjectiveProgressed += OnObjective;
            GameEvents.FeedbackShown += OnFeedback;
            GameEvents.ToastRaised += OnToast;
            GameEvents.ActionsChanged += OnActions;
            GameEvents.StockChanged += OnStock;
            GameEvents.SpeedChanged += OnSpeedChanged;
            GameEvents.SaveCompleted += OnSaveCompleted;

            var input = PlatformInputManager.Instance;
            if (input != null) input.KeyPressed += OnKey;
        }

        void OnSpeedChanged(int s)
        {
            if (_speedLabel != null) _speedLabel.text = "×" + s;
        }

        void OnSaveCompleted() => SimpleToast(Loc.T("بازی ذخیره شد.", "Game saved."));

        void OnKey(string key)
        {
            switch (key)
            {
                case "escape":
                case "space":
                    if (_modal != null && !_modalBlocking) CloseModal();
                    else if (_modal == null) GameManager.Instance?.TogglePause();
                    break;
                case "f5": GameManager.Instance?.Save.SaveGame(); break;
                case "i": ToggleStockPanel(); break;
                case "1": SetSpeed(1); break;
                case "2": SetSpeed(2); break;
                case "3": SetSpeed(3); break;
                case "4": SetSpeed(4); break;
            }
        }

        void SetSpeed(int s)
        {
            GameManager.Instance?.SetSpeed(s);
            if (_speedLabel != null) _speedLabel.text = "×" + s;
        }

        public void ToggleStockPanel()
        {
            if (_stockPanelRt != null)
            {
                _stockPanelRt.gameObject.SetActive(!_stockPanelRt.gameObject.activeSelf);
                if (_stockPanelRt.gameObject.activeSelf) RebuildStock();
            }
        }

        // ==================================================================
        // Location inspect card (enables verifying FEFO/FIFO batch dates)
        // ==================================================================
        public void ShowLocationInfo(StorageLocation loc)
        {
            _inspectedLoc = loc;
            if (_inspectPanelRt == null) return;
            if (loc == null)
            {
                _inspectPanelRt.gameObject.SetActive(false);
                return;
            }

            _inspectPanelRt.gameObject.SetActive(true);
            string zoneLabel = ZoneLabel(loc.Zone);
            _inspectHeader.text = UIFactory.Wrap($"{zoneLabel} ({loc.Id})");

            var lots = loc.Lots;
            if (lots.Count == 0)
            {
                _inspectBody.text = UIFactory.Wrap(Loc.T("اسلات خالی است.", "Empty slot."));
                return;
            }

            var sb = new StringBuilder();
            int day = GameManager.Instance != null ? GameManager.Instance.Day : 1;
            var def = ItemCatalog.Get(lots[0].ItemId);
            string itemName = def != null ? Loc.T(def.NameFa, def.NameEn) : lots[0].ItemId;
            string cat = def != null ? def.Category : "-";
            sb.AppendLine(UIFactory.Wrap($"{itemName} | {Loc.T("کلاس", "Class")} {cat}"));
            sb.AppendLine(UIFactory.Wrap($"{Loc.T("جمع کل", "Total")}: {loc.TotalQty}"));
            if (def != null && def.ColdChain)
                sb.AppendLine(UIFactory.Wrap(Loc.T("زنجیره سرد (FEFO)", "Cold chain (FEFO)")));

            foreach (var l in lots.Take(4))
            {
                string exp = l.ExpiryDay == int.MaxValue
                    ? Loc.T("بدون انقضا", "No expiry")
                    : Loc.T($"انقضا: روز {l.ExpiryDay} ({l.DaysLeft(day)} روز)",
                            $"Exp: D{l.ExpiryDay} ({l.DaysLeft(day)}d)");
                string rec = Loc.T($"ورود: روز {l.ReceivedDay}", $"In: D{l.ReceivedDay}");
                string tag = l.Reserved ? Loc.T(" [رزرو]", " [RES]") : "";
                sb.AppendLine(UIFactory.Wrap($"{l.LotId}: {l.Qty} | {rec} | {exp}{tag}"));
            }
            _inspectBody.text = sb.ToString().TrimEnd();
        }

        static string ZoneLabel(Zone z)
        {
            switch (z)
            {
                case Zone.ReceivingDock: return Loc.T("بارانداز دریافت", "Receiving");
                case Zone.QualityControl: return Loc.T("کنترل کیفیت", "QC");
                case Zone.Storage: return Loc.T("انبار کفی", "Floor Storage");
                case Zone.HighRack: return Loc.T("قفسه بلند", "High Rack");
                case Zone.ColdStorage: return Loc.T("سردخانه", "Cold Room");
                case Zone.Picking: return Loc.T("ناحیه برداشت", "Picking");
                case Zone.Packing: return Loc.T("بسته‌بندی", "Packing");
                case Zone.ShippingDock: return Loc.T("بارانداز ارسال", "Shipping");
                case Zone.InventoryOffice: return Loc.T("دفتر موجودی", "Office");
                case Zone.Maintenance: return Loc.T("تعمیرات", "Maintenance");
                default: return z.ToString();
            }
        }

        // ==================================================================
        // Event handlers
        // ==================================================================
        void OnMoney(double v)
        {
            _lastMoney = v;
            if (_moneyText == null) return;
            string n = v.ToString("N0");
            _moneyText.text = Loc.Persian ? "$" + PersianText.ToPersianDigits(n) : "$" + n;
        }

        void OnDay(int d)
        {
            UpdateClockText();
            RebuildOrders();
            if (_stockPanelRt != null && _stockPanelRt.gameObject.activeSelf) RebuildStock();
            if (_inspectedLoc != null) ShowLocationInfo(_inspectedLoc);
        }

        void OnMetric(string key, double v)
        {
            switch (key)
            {
                case "utilization":
                    _lastUtil = v;
                    if (_utilText != null)
                        _utilText.text = UIFactory.Wrap(Loc.T($"فضا: {v:0.#}%", $"Space: {v:0.#}%"));
                    break;
                case "accuracy":
                    _lastAcc = v;
                    if (_accText != null)
                        _accText.text = UIFactory.Wrap(Loc.T($"دقت: {v:0.#}%", $"Acc: {v:0.#}%"));
                    break;
                case "satisfaction":
                    _lastSat = v;
                    if (_satText != null)
                        _satText.text = UIFactory.Wrap(Loc.T($"رضایت: {v:0.#}%", $"CSAT: {v:0.#}%"));
                    break;
            }
        }

        string Num(string s) => Loc.Persian ? PersianText.ToPersianDigits(s) : s;
        string Num(double v, string fmt = "0.#") => Loc.Persian ? PersianText.ToPersianDigits(v.ToString(fmt)) : v.ToString(fmt);

        void OnOrders() => RebuildOrders();

        void OnStock()
        {
            if (_stockPanelRt != null && _stockPanelRt.gameObject.activeSelf) RebuildStock();
            if (_inspectedLoc != null) ShowLocationInfo(_inspectedLoc);
        }

        void OnMission(MissionStateChanged m)
        {
            _missionIndex = m.missionIndex;
            _objectiveCache.Clear();
            if (_missionCode != null) _missionCode.text = m.code;
            if (_missionTitle != null) _missionTitle.text = UIFactory.Wrap(Loc.T(m.titleFa, m.titleEn));
            RebuildObjectives();
        }

        void OnObjective(ObjectiveProgress p)
        {
            bool wasDone = _objectiveCache.TryGetValue(p.objectiveIndex, out var prev) && prev.done;
            _objectiveCache[p.objectiveIndex] = p;
            if (p.done && !wasDone) AudioManager.I?.Play("objective");
            RebuildObjectives();
        }

        void OnActions(List<UIActionSpec> actions)
        {
            _lastActions.Clear();
            if (actions != null) _lastActions.AddRange(actions);
            RebuildActions();
        }

        void RebuildActions()
        {
            if (_actionsBox == null) return;
            foreach (Transform c in _actionsBox) Destroy(c.gameObject);
            foreach (var a in _lastActions)
            {
                var holder = new GameObject("action", typeof(RectTransform));
                holder.transform.SetParent(_actionsBox, false);
                string caption = Loc.T(a.labelFa, a.labelEn);
                var le = holder.AddComponent<LayoutElement>();
                le.preferredWidth = Mathf.Clamp(44f + caption.Length * 11f, 150f, 340f);
                var btn = UIFactory.MakeButton(holder.transform, a.id, a.labelFa, a.labelEn,
                    () => MissionManager.Instance?.OnAction(a.id),
                    a.enabled ? Theme.Teal : Theme.Navy2, a.enabled ? Color.white : Theme.TextDim, 16);
                btn.interactable = a.enabled;
            }
        }

        // ==================================================================
        // Rebuilders
        // ==================================================================
        void RebuildObjectives()
        {
            if (_objectivesBox == null) return;
            foreach (Transform c in _objectivesBox) Destroy(c.gameObject);

            if (_missionIndex >= 5)
            {
                var msg = UIFactory.Label(_objectivesBox,
                    UIFactory.Wrap(Loc.T("همه مأموریت‌ها کامل شد. مدیریت آزاد انبار فعال است.",
                                         "All missions complete. Free play active.")),
                    14, Theme.TealBright, TextAnchor.MiddleCenter);
                msg.gameObject.AddComponent<LayoutElement>().minHeight = 48f;
                return;
            }

            foreach (var kv in _objectiveCache.OrderBy(k => k.Key))
            {
                var o = kv.Value;
                var row = UIFactory.Row(_objectivesBox, "obj", 54);
                var bg = row.gameObject.GetComponent<Image>();
                bg.color = o.done ? new Color(0.10f, 0.30f, 0.24f, 0.72f) : Theme.Glass;

                string status = o.done ? "<color=#3DDC84>[OK]</color>" : "<color=#F5A623>[..]</color>";
                string counter = o.target > 1 ? $" ({o.current}/{o.target})" : "";
                string desc = UIFactory.Wrap(Loc.T(o.descFa, o.descEn) + counter);
                string body = Loc.Persian ? $"{desc}  {status}" : $"{status}  {desc}";
                var t = UIFactory.Label(row, body, 13, o.done ? Theme.TextDim : Theme.Text,
                    Loc.Persian ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                t.rectTransform.offsetMin = new Vector2(10, 6);
                t.rectTransform.offsetMax = new Vector2(-10, -4);

                var pb = UIFactory.Panel(row, "pb", new Vector2(0, 0), new Vector2(1, 0),
                    new Vector2(10, 2), new Vector2(-10, 5), new Color(0, 0, 0, 0.35f), blocker: false);
                float pct = o.target > 0 ? Mathf.Clamp01((float)o.current / o.target) : 0f;
                UIFactory.Panel(pb, "fill", new Vector2(0, 0), new Vector2(pct, 1),
                    Vector2.zero, Vector2.zero, o.done ? Theme.Success : Theme.Teal, blocker: false);
            }
        }

        void RebuildOrders()
        {
            if (_ordersBox == null) return;
            foreach (Transform c in _ordersBox) Destroy(c.gameObject);
            var om = OrderManager.Instance;
            if (om == null) return;

            var active = om.Active.ToList();
            foreach (var o in active)
            {
                float h = 50f + Mathf.Max(1, o.Lines.Count) * 20f;
                var row = UIFactory.Row(_ordersBox, "order", h);
                row.GetComponent<Image>().color = Theme.Glass;

                string headLine = o.State == OrderState.Late
                    ? UIFactory.Wrap($"#{o.Id} {o.CustomerFa} [{Loc.T("تأخیر", "LATE")}]")
                    : UIFactory.Wrap($"#{o.Id} {o.CustomerFa}");
                string headColor = o.State == OrderState.Late ? "#E4572E" : "#19B5A5";

                string linesTxt = string.Join("\n", o.Lines.Select(l =>
                {
                    var it = ItemCatalog.Get(l.ItemId);
                    string nm = it != null ? Loc.T(it.NameFa, it.NameEn) : l.ItemId;
                    return UIFactory.Wrap($"{l.Picked}/{l.Qty} × {nm}");
                }));

                string foot = UIFactory.Wrap(Loc.T($"استراتژی: {o.Strategy} · موعد: روز {o.DueDay}",
                                                   $"Strategy: {o.Strategy} · Due: D{o.DueDay}"));

                var t = UIFactory.Label(row,
                    $"<color={headColor}><b>{headLine}</b></color>\n<size=12>{linesTxt}</size>\n<size=11><color=#F5A623>{foot}</color></size>",
                    13, Theme.Text, Loc.Persian ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                t.rectTransform.offsetMin = new Vector2(8, 4);
                t.rectTransform.offsetMax = new Vector2(-8, -4);
            }

            if (active.Count == 0)
            {
                var empty = UIFactory.Label(_ordersBox, UIFactory.Wrap(Loc.T("سفارش فعالی نیست", "No active orders")),
                    13, Theme.TextDim, TextAnchor.MiddleCenter);
                empty.gameObject.AddComponent<LayoutElement>().minHeight = 40f;
            }
        }

        void RebuildStock()
        {
            if (_stockBox == null) return;
            foreach (Transform c in _stockBox) Destroy(c.gameObject);
            var inv = InventoryManager.Instance;
            if (inv == null) return;

            foreach (var it in ItemCatalog.Items)
            {
                int onHand = inv.OnHand(it.Id);
                int rop = inv.ReorderPoint(it.Id);
                bool low = onHand < rop;
                var row = UIFactory.Row(_stockBox, "item", 30);
                row.GetComponent<Image>().color = low
                    ? new Color(0.45f, 0.14f, 0.10f, 0.78f)
                    : new Color(0.07f, 0.18f, 0.29f, 0.78f);

                string clsColor = it.Category == "A" ? "#F5A623" : it.Category == "B" ? "#19B5A5" : "#9FB6C9";
                string cls = $"<color={clsColor}>[{it.Category}]</color>";
                string name = UIFactory.Wrap(Loc.T(it.NameFa, it.NameEn));
                string qtyStr = $"<b>{Num(onHand)}</b> <color=#9FB6C9>/ ROP {Num(rop)}</color>";
                var t = UIFactory.Label(row, $"{qtyStr}   {name} {cls}", 12, Theme.Text,
                    Loc.Persian ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                t.rectTransform.offsetMin = new Vector2(8, 2);
                t.rectTransform.offsetMax = new Vector2(-8, -2);
            }
        }

        // ==================================================================
        // Feedback toasts
        // ==================================================================
        void OnFeedback(Feedback f)
        {
            if (_toastBox == null) return;
            var color = f.verdict == "good" ? Theme.Success : f.verdict == "bad" ? Theme.Danger : Theme.Amber;
            var card = UIFactory.Panel(_toastBox, "edu", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Theme.Panel, blocker: false);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 112f;
            le.minHeight = 112f;

            UIFactory.Panel(card, "bar", new Vector2(1, 0), new Vector2(1, 1),
                new Vector2(-6, 8), new Vector2(-2, -8), color, blocker: false);

            var body = UIFactory.VStack(card, "body", 2, 10);
            body.offsetMin = new Vector2(10, 6);
            body.offsetMax = new Vector2(-12, -6);

            var term = UIFactory.Label(body,
                $"<b>{UIFactory.Wrap(f.termFa)}</b> <color=#9FB6C9><size=12>({f.termEn})</size></color>",
                14, color, TextAnchor.MiddleRight, UiFont.Bold);
            var reason = UIFactory.Label(body, UIFactory.Wrap(f.reason), 12, Theme.Text, TextAnchor.MiddleRight);
            var tip = UIFactory.Label(body, UIFactory.Wrap(f.tip), 12, Theme.Amber, TextAnchor.MiddleRight);
            term.gameObject.AddComponent<LayoutElement>().flexibleHeight = 0.7f;
            reason.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1.2f;
            tip.gameObject.AddComponent<LayoutElement>().flexibleHeight = 0.9f;

            Destroy(card.gameObject, 7.5f);
            TrimToasts();
        }

        void OnToast(string msg) => SimpleToast(msg);

        void SimpleToast(string msg)
        {
            if (_toastBox == null) return;
            var card = UIFactory.Panel(_toastBox, "toast", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Theme.Navy2, blocker: false);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 38f;
            le.minHeight = 38f;
            var t = UIFactory.Label(card, UIFactory.Wrap(msg), 13, Theme.Text, TextAnchor.MiddleCenter, UiFont.Bold);
            t.rectTransform.offsetMin = new Vector2(8, 2);
            t.rectTransform.offsetMax = new Vector2(-8, -2);
            Destroy(card.gameObject, 4f);
            TrimToasts();
        }

        void TrimToasts()
        {
            const int max = 3;
            var kids = new List<Transform>();
            foreach (Transform c in _toastBox) kids.Add(c);
            for (int i = 0; i < kids.Count - max; i++) Destroy(kids[i].gameObject);
        }

        // ==================================================================
        // Modals
        // ==================================================================
        public void ShowModal(string titleFa, string titleEn, List<string> bodyLines, List<UIButtonSpec> buttons,
            int width = 640, int height = 440, bool blocking = false, int maxButtonsPerRow = 4)
        {
            CloseModal();
            _modalBlocking = blocking;
            _modal = new GameObject("Modal", typeof(RectTransform));
            _modal.transform.SetParent(_safeRoot, false);
            var rt = (RectTransform)_modal.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            UIFactory.Panel(rt, "dim", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.01f, 0.04f, 0.08f, 0.78f));

            float clampedW = Mathf.Min(width, 960);
            float clampedH = Mathf.Min(height, 760);
            var panel = UIFactory.Panel(rt, "panel",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-clampedW / 2f, -clampedH / 2f), new Vector2(clampedW / 2f, clampedH / 2f), Theme.Panel);

            var head = UIFactory.Panel(panel, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(14, -58), new Vector2(-14, -14), Theme.Navy2, blocker: false);
            string title = Loc.Persian ? UIFactory.Wrap(titleFa) : titleEn;
            string sub = Loc.Persian && !string.IsNullOrEmpty(titleEn) && titleEn != titleFa
                ? $"  <color=#19B5A5><size=13>({titleEn})</size></color>"
                : "";
            UIFactory.Label(head, title + sub, 18, Theme.Text, TextAnchor.MiddleCenter, UiFont.Bold);

            int btnCount = buttons != null ? buttons.Count : 0;
            int rowCount = btnCount == 0 ? 0 : Mathf.CeilToInt((float)btnCount / Mathf.Max(1, maxButtonsPerRow));
            float btnAreaH = rowCount == 0 ? 16f : 14f + rowCount * 54f + (rowCount - 1) * 8f;

            var scroll = UIFactory.Scroll(panel, "scroll");
            var srt = (RectTransform)scroll.transform;
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(14, btnAreaH + 8f);
            srt.offsetMax = new Vector2(-14, -66);

            var lg = scroll.content.GetComponent<VerticalLayoutGroup>();
            lg.spacing = 6;
            lg.padding = new RectOffset(10, 10, 8, 8);

            foreach (var line in bodyLines)
            {
                string display = string.IsNullOrEmpty(line) ? " " : UIFactory.Wrap(line);
                var t = UIFactory.Label(scroll.content, display, 15, Theme.Text,
                    Loc.Persian ? TextAnchor.UpperRight : TextAnchor.UpperLeft);
                t.verticalOverflow = VerticalWrapMode.Overflow;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                var le = t.gameObject.AddComponent<LayoutElement>();
                le.minHeight = string.IsNullOrWhiteSpace(line) ? 10f : 22f;
            }

            if (rowCount > 0)
            {
                var btnArea = UIFactory.VStack(panel, "buttons", 8, 0);
                btnArea.anchorMin = new Vector2(0, 0);
                btnArea.anchorMax = new Vector2(1, 0);
                btnArea.offsetMin = new Vector2(16, 12);
                btnArea.offsetMax = new Vector2(-16, btnAreaH);

                for (int r = 0; r < rowCount; r++)
                {
                    var row = UIFactory.Row(btnArea, "btn-row", 50f);
                    var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                    hlg.spacing = 10;
                    hlg.childControlWidth = true;
                    hlg.childControlHeight = true;
                    hlg.childForceExpandWidth = true;
                    hlg.childForceExpandHeight = true;

                    int start = r * maxButtonsPerRow;
                    int end = Mathf.Min(btnCount, start + maxButtonsPerRow);
                    for (int i = start; i < end; i++)
                    {
                        var b = buttons[i];
                        var holder = new GameObject("b", typeof(RectTransform));
                        holder.transform.SetParent(row, false);
                        var bg = b.Primary ? Theme.Teal : Theme.Navy2;
                        UIFactory.MakeButton(holder.transform, "mb", b.Fa, b.En, () =>
                        {
                            CloseModal();
                            b.Click?.Invoke();
                        }, bg, Color.white, 15);
                    }
                }
            }
        }

        public void CloseModal()
        {
            if (_modal != null)
            {
                Destroy(_modal);
                _modal = null;
            }
            _modalBlocking = false;
        }

        /// <summary>Multiple-choice educational quiz used by missions.</summary>
        public void ShowQuiz(string titleFa, string titleEn, List<string> body, string[] options,
            int correctIndex, Action<bool> onAnswered, bool blocking = true)
        {
            var buttons = new List<UIButtonSpec>(options.Length);
            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                buttons.Add(new UIButtonSpec(options[i], options[i], () =>
                {
                    bool correct = idx == correctIndex;
                    AudioManager.I?.Play(correct ? "success" : "error");
                    onAnswered?.Invoke(correct);
                }, primary: false));
            }
            int h = Mathf.Clamp(220 + body.Count * 38 + options.Length * 62, 340, 680);
            ShowModal(titleFa, titleEn, body, buttons, width: 680, height: h, blocking: blocking, maxButtonsPerRow: 1);
        }

        public void ShowMissionReport(string code, string titleFa, int score, List<string> lines, Action onNext)
        {
            var body = new List<string> { $"{code} — {titleFa}", "" };
            body.AddRange(lines);
            body.Add("");
            body.Add(Loc.T("آیا می‌خواهید به مأموریت بعدی بروید؟", "Ready for the next mission?"));
            ShowModal(Loc.T("گزارش مأموریت", "Mission Report"), "Mission Report", body,
                new List<UIButtonSpec>
                {
                    new UIButtonSpec("مأموریت بعدی", "Next Mission", onNext, true)
                }, 620, 500, blocking: true);
        }

        public void ShowFinalReport(Dictionary<string, double> metrics, string grade,
            List<Feedback> glossary, Action onFreePlay, Action onRestart, bool blocking = false)
        {
            var body = new List<string>
            {
                Loc.T("گزارش تحلیلی عملکرد", "Performance Analysis"),
                "----------------------------------------",
            };
            foreach (var kv in metrics)
                body.Add($"{kv.Key}: {kv.Value:0.##}");
            body.Add("");
            body.Add($"{Loc.T("نمره نهایی", "Final grade")}: {grade}");
            body.Add("");
            body.Add(Loc.T("اصطلاحات کلیدی یادگرفته‌شده:", "Key terms learned:"));
            foreach (var g in glossary.AsEnumerable().Reverse().Take(8))
                body.Add($"- {g.termFa} ({g.termEn})");

            ShowModal(Loc.T("گزارش پایانی", "Final Report"), "Final Report", body,
                new List<UIButtonSpec>
                {
                    new UIButtonSpec(blocking ? "ادامه (حالت آزاد)" : "بستن",
                                     blocking ? "Free Play" : "Close", onFreePlay, true),
                    new UIButtonSpec("بازی جدید", "New Game", onRestart, false)
                }, 700, 620, blocking: blocking);
        }

        public void ShowReportModal()
        {
            if (_modal != null && _modalBlocking)
            {
                SimpleToast(Loc.T("ابتدا پنجره مأموریت فعلی را تکمیل کنید.", "Complete the current mission dialog first."));
                return;
            }
            var eco = Economy.EconomyManager.Instance;
            if (eco == null) return;
            ShowFinalReport(eco.ReportSnapshot(), eco.Grade(), EducationService.Glossary,
                () => { },
                () => GameManager.Instance.RestartGame(),
                blocking: false);
        }

        // ==================================================================
        // Settings / pause / intro
        // ==================================================================
        public void ShowSettings()
        {
            if (_modal != null && _modalBlocking)
            {
                SimpleToast(Loc.T("ابتدا پنجره مأموریت فعلی را تکمیل کنید.", "Complete the current mission dialog first."));
                return;
            }
            int q = Mathf.Clamp(PlayerPrefs.GetInt("wt_quality", 2), 0, 2);
            int lang = PlayerPrefs.GetInt("wt_lang", 1);
            int sound = PlayerPrefs.GetInt("wt_sound", 1);
            string[] qFa = { "کم", "متوسط", "زیاد" };
            string[] qEn = { "Low", "Medium", "High" };

            var body = new List<string>
            {
                Loc.T($"کیفیت گرافیکی: {qFa[q]}", $"Graphics quality: {qEn[q]}"),
                Loc.T($"زبان رابط: {(lang == 1 ? "فارسی" : "English")}", $"UI language: {(lang == 1 ? "Persian" : "English")}"),
                Loc.T($"صدا: {(sound == 1 ? "روشن" : "خاموش")}", $"Sound: {(sound == 1 ? "On" : "Off")}"),
                "",
                Loc.T("کنترل‌های ویندوز: چرخ ماوس = زوم · راست‌کلیک = جابه‌جایی · Q/E چرخش · F دوربین · I موجودی · F5 ذخیره",
                      "PC controls: wheel = zoom · RMB = pan · Q/E rotate · F follow · I stock · F5 save"),
                Loc.T("کنترل‌های اندروید: دو انگشت = زوم و حرکت · لمس = انتخاب/بررسی · کشیدن پالت = جابه‌جایی",
                      "Android controls: two fingers = pinch/pan · tap = select/inspect · drag pallet = move")
            };

            var buttons = new List<UIButtonSpec>
            {
                new UIButtonSpec("کیفیت: کم", "Low", () => { ApplyQuality(0); ShowSettings(); }, q == 0),
                new UIButtonSpec("کیفیت: متوسط", "Medium", () => { ApplyQuality(1); ShowSettings(); }, q == 1),
                new UIButtonSpec("کیفیت: زیاد", "High", () => { ApplyQuality(2); ShowSettings(); }, q == 2),
                new UIButtonSpec(lang == 1 ? "زبان: English" : "زبان: فارسی",
                                 lang == 1 ? "Switch to EN" : "Switch to FA",
                                 () => { ToggleLanguage(); ShowSettings(); }, false),
                new UIButtonSpec(sound == 1 ? "قطع صدا" : "وصل صدا",
                                 sound == 1 ? "Mute" : "Unmute",
                                 () => { ToggleSound(); ShowSettings(); }, false),
                new UIButtonSpec("بستن", "Close", () => { }, true),
            };
            ShowModal(Loc.T("تنظیمات", "Settings"), "Settings", body, buttons,
                width: 680, height: 480, blocking: false, maxButtonsPerRow: 3);
        }

        void ToggleLanguage()
        {
            Loc.Persian = !Loc.Persian;
            PlayerPrefs.SetInt("wt_lang", Loc.Persian ? 1 : 0);
            PlayerPrefs.Save();
            RefreshLocalizedLabels();
            SimpleToast(Loc.T("زبان به فارسی تغییر کرد.", "Language switched to English."));
        }

        public void RefreshLocalizedLabels()
        {
            if (_saveBtnLabel != null) _saveBtnLabel.text = UIFactory.Wrap(Loc.T("ذخیره", "Save"));
            if (_reportBtnLabel != null) _reportBtnLabel.text = UIFactory.Wrap(Loc.T("گزارش", "Report"));
            if (_settingsBtnLabel != null) _settingsBtnLabel.text = UIFactory.Wrap(Loc.T("تنظیمات", "Settings"));
            if (_ordersHeader != null) _ordersHeader.text = UIFactory.Wrap(Loc.T("سفارش‌های فعال", "Active Orders"));
            if (_stockHeader != null) _stockHeader.text = UIFactory.Wrap(Loc.T("موجودی کالاها (I)", "Stock (I)"));
            if (_toolLeftLabel != null) _toolLeftLabel.text = UIFactory.Wrap(Loc.T("چپ", "Rot L"));
            if (_toolRightLabel != null) _toolRightLabel.text = UIFactory.Wrap(Loc.T("راست", "Rot R"));
            if (_toolFollowLabel != null) _toolFollowLabel.text = UIFactory.Wrap(Loc.T("دوربین", "Follow"));
            if (_toolStockLabel != null) _toolStockLabel.text = UIFactory.Wrap(Loc.T("موجودی", "Stock"));
            SetPauseLabel(GameManager.Instance != null && GameManager.Instance.Paused);

            if (_missionIndex >= 0 && _missionTitle != null)
            {
                _missionTitle.text = UIFactory.Wrap(Loc.T(
                    MissionManager.TitleFaFor(_missionIndex), MissionManager.TitleEnFor(_missionIndex)));
            }
            OnMoney(_lastMoney);
            OnMetric("utilization", _lastUtil);
            OnMetric("accuracy", _lastAcc);
            OnMetric("satisfaction", _lastSat);
            UpdateClockText();
            RebuildObjectives();
            RebuildOrders();
            if (_stockPanelRt != null && _stockPanelRt.gameObject.activeSelf) RebuildStock();
            RebuildActions();
            if (_inspectedLoc != null) ShowLocationInfo(_inspectedLoc);
        }

        void ToggleSound()
        {
            int s = PlayerPrefs.GetInt("wt_sound", 1) == 1 ? 0 : 1;
            PlayerPrefs.SetInt("wt_sound", s);
            PlayerPrefs.Save();
            if (AudioManager.I != null) AudioManager.I.Muted = s == 0;
            SimpleToast(s == 1
                ? Loc.T("صدا روشن شد.", "Sound enabled.")
                : Loc.T("صدا خاموش شد.", "Sound muted."));
        }

        public void SetPauseLabel(bool paused)
        {
            if (_pauseBtnLabel != null)
                _pauseBtnLabel.text = UIFactory.Wrap(paused ? Loc.T("ادامه", "Resume") : Loc.T("توقف", "Pause"));
        }

        public void ShowIntro()
        {
            bool hasSave = SaveSystem.SaveSystem.Instance != null && SaveSystem.SaveSystem.Instance.HasSave();
            var buttons = new List<UIButtonSpec>
            {
                new UIButtonSpec("شروع مدیریت", "Start Managing", () =>
                {
                    GameManager.Instance?.SetPaused(false, playSound: false);
                    GameEvents.RaiseToast(Loc.T("مأموریت 1 آغاز شد — کامیون در حال ورود به بارانداز است.",
                                                "Mission 01 started — truck inbound."));
                }, true)
            };
            if (hasSave)
            {
                buttons.Insert(0, new UIButtonSpec("ادامه ذخیره قبلی", "Continue Saved Game", () =>
                {
                    SaveSystem.SaveSystem.Instance.LoadGame();
                }, true));
            }

            ShowModal("WAREHOUSE TYCOON", "Warehouse Tycoon",
                new List<string>
                {
                    Loc.T("به مرکز توزیع خود خوش آمدید!", "Welcome to your distribution center!"),
                    "",
                    Loc.T("شما مدیر انبار هستید: کالا دریافت و بازرسی کنید، چیدمان ABC انجام دهید، موجودی را مدیریت کنید و سفارش‌ها را با FIFO/FEFO ارسال کنید.",
                          "You are the warehouse manager: receive and inspect cargo, manage ABC layout and inventory, and ship orders with FIFO/FEFO."),
                    "",
                    Loc.T("پنج مأموریت آموزشی با بازخورد علمی دوزبانه در انتظار شماست.",
                          "Five guided educational missions with bilingual feedback await you.")
                },
                buttons, width: 680, height: 420, blocking: true, maxButtonsPerRow: 2);
        }

        // ==================================================================
        // Quality
        // ==================================================================
        public void ApplyQuality(int level, bool silent = false)
        {
            level = Mathf.Clamp(level, 0, 2);
            PlayerPrefs.SetInt("wt_quality", level);
            PlayerPrefs.Save();

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                switch (level)
                {
                    case 0:
                        urp.renderScale = 0.70f;
                        urp.shadowDistance = 22f;
                        urp.msaaSampleCount = 1;
                        break;
                    case 1:
                        urp.renderScale = 0.85f;
                        urp.shadowDistance = 50f;
                        urp.msaaSampleCount = 2;
                        break;
                    default:
                        urp.renderScale = 1.0f;
                        urp.shadowDistance = 85f;
                        urp.msaaSampleCount = 4;
                        break;
                }
            }
            QualitySettings.shadowDistance = level == 0 ? 22f : level == 1 ? 50f : 85f;
            QualitySettings.antiAliasing = level == 0 ? 0 : level == 1 ? 2 : 4;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = level == 0 ? 30 : 60;

            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.gameObject.name == "InteriorLight")
                    l.enabled = level > 0;

            if (!silent)
            {
                string[] lvFa = { "کم", "متوسط", "زیاد" };
                string[] lvEn = { "Low", "Medium", "High" };
                SimpleToast(Loc.T($"کیفیت روی {lvFa[level]} تنظیم شد.", $"Quality set to {lvEn[level]}."));
            }
        }

        void LoadPrefs()
        {
            Loc.Persian = PlayerPrefs.GetInt("wt_lang", 1) == 1;
            if (AudioManager.I != null) AudioManager.I.Muted = PlayerPrefs.GetInt("wt_sound", 1) == 0;
        }

        // ==================================================================
        void UpdateClockText()
        {
            var gm = GameManager.Instance;
            if (gm == null || _clockText == null) return;
            float mins = gm.DayProgress01 * 24f * 60f;
            int hh = (int)(mins / 60f) % 24;
            int mm = (int)mins % 60;
            string time = $"{hh:00}:{mm:00}";
            _clockText.text = UIFactory.Wrap(Loc.T($"روز {gm.Day} · {time}", $"Day {gm.Day} · {time}"));
        }

        void Update()
        {
            ApplySafeArea();

            var gm = GameManager.Instance;
            if (gm != null && _clockText != null)
            {
                _clockTimer += Time.deltaTime;
                if (_clockTimer > 0.25f)
                {
                    _clockTimer = 0f;
                    UpdateClockText();
                }
                if (_progressRt != null)
                    _progressRt.anchorMax = new Vector2(gm.DayProgress01, 1f);
            }
        }

        void OnDestroy()
        {
            GameEvents.MoneyChanged -= OnMoney;
            GameEvents.DayChanged -= OnDay;
            GameEvents.MetricChanged -= OnMetric;
            GameEvents.OrdersChanged -= OnOrders;
            GameEvents.MissionStateChanged -= OnMission;
            GameEvents.ObjectiveProgressed -= OnObjective;
            GameEvents.FeedbackShown -= OnFeedback;
            GameEvents.ToastRaised -= OnToast;
            GameEvents.ActionsChanged -= OnActions;
            GameEvents.StockChanged -= OnStock;
            GameEvents.SpeedChanged -= OnSpeedChanged;
            GameEvents.SaveCompleted -= OnSaveCompleted;

            var input = PlatformInputManager.Instance;
            if (input != null) input.KeyPressed -= OnKey;
            if (Instance == this) Instance = null;
        }
    }
}
