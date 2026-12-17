using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Core;
using WarehouseTycoon.Education;
using WarehouseTycoon.Inputs;
using WarehouseTycoon.Logistics;
using WarehouseTycoon.Missions;

namespace WarehouseTycoon.UI
{
    /// <summary>
    /// Builds the whole HUD/modals from code: top bar, mission panel (RTL right side),
    /// orders + stock panels, contextual action bar, education toasts, settings,
    /// mission reports and the final analytical report.
    /// </summary>
    public class UIManager : MonoBehaviour
    {
        public static UIManager Instance { get; private set; }

        Canvas _canvas;
        Text _moneyText, _clockText, _utilText, _accText, _satText, _speedLabel;
        Text _missionCode, _missionTitle;
        RectTransform _objectivesBox, _actionsBox, _ordersBox, _stockBox, _toastBox;
        readonly Dictionary<int, ObjectiveProgress> _objectiveCache = new Dictionary<int, ObjectiveProgress>();
        int _missionIndex = -1;
        bool _missionDone;
        GameObject _modal;
        Text _pauseLabel;
        float _clockTimer;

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

            BuildTopBar();
            BuildMissionPanel();
            BuildOrdersPanel();
            BuildStockPanel();
            BuildActionBar();
            BuildToastArea();

            Subscribe();
            LoadQualityPreference();
        }

        // ==================================================================
        // HUD construction
        // ==================================================================
        void BuildTopBar()
        {
            var bar = UIFactory.Panel(_canvas.transform, "TopBar",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -64), Vector2.zero, Theme.Navy);
            bar.GetComponent<Image>().sprite = null;
            bar.GetComponent<Image>().color = Theme.Navy;
            bar.gameObject.AddComponent<UIBlocker>();

            // day progress line
            var progBg = UIFactory.Panel(bar, "progress-bg", new Vector2(0, 0), new Vector2(1, 0),
                new Vector2(0, -3), new Vector2(0, 0), new Color(0, 0, 0, 0.4f), blocker: false);
            var progFill = UIFactory.Panel(progBg, "fill", new Vector2(0, 0), new Vector2(0, 1),
                Vector2.zero, Vector2.zero, Theme.Teal, blocker: false);
            _progressRt = (RectTransform)progFill;

            // right side (RTL): brand
            var brand = UIFactory.Panel(bar, "brand", new Vector2(1, 0), new Vector2(1, 1),
                new Vector2(-430, 0), new Vector2(-8, 0), new Color(0, 0, 0, 0), blocker: false);
            UIFactory.Label(brand, Loc.T("انبار توزیع مدرن — BUILD IT. ORGANIZE IT. MASTER IT.", "Modern Distribution Center"),
                15, Theme.TextDim, TextAnchor.MiddleRight).text =
                UIFactory.Wrap(Loc.T("WAREHOUSE TYCOON", "WAREHOUSE TYCOON")) + "  <color=#19B5A5>BUILD IT. ORGANIZE IT. MASTER IT.</color>";

            // metrics chips (center-right)
            var chips = UIFactory.Panel(bar, "chips", new Vector2(0.5f, 0), new Vector2(0.5f, 1),
                new Vector2(-330, 6), new Vector2(330, -6), new Color(0, 0, 0, 0), blocker: false);
            var hlg = chips.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            hlg.childAlignment = TextAnchor.MiddleCenter;

            _moneyText = MakeChip(chips, "chip-money", Theme.Amber);
            _clockText = MakeChip(chips, "chip-clock", Theme.Glass);
            _utilText = MakeChip(chips, "chip-util", Theme.Glass);
            _accText = MakeChip(chips, "chip-acc", Theme.Glass);
            _satText = MakeChip(chips, "chip-sat", Theme.Glass);
            _speedLabel = MakeChip(chips, "chip-speed", Theme.Glass);
            _speedLabel.text = "×1";

            // left side: controls
            var controls = UIFactory.Panel(bar, "controls", new Vector2(0, 0), new Vector2(0, 1),
                new Vector2(8, 6), new Vector2(560, -6), new Color(0, 0, 0, 0), blocker: false);
            var cl = controls.gameObject.AddComponent<HorizontalLayoutGroup>();
            cl.spacing = 6;
            cl.childControlWidth = true;
            cl.childControlHeight = true;
            cl.childForceExpandWidth = false;
            cl.childForceExpandHeight = true;
            cl.childAlignment = TextAnchor.MiddleCenter;

            AddTopButton(controls, "×1", () => SetSpeed(1));
            AddTopButton(controls, "×2", () => SetSpeed(2));
            AddTopButton(controls, "×4", () => SetSpeed(4));
            AddTopButton(controls, Loc.T("ذخیره", "Save"), () => GameManager.Instance?.Save.SaveGame());
            AddTopButton(controls, Loc.T("گزارش", "Report"), ShowReportModal);
            AddTopButton(controls, Loc.T("تنظیمات", "Settings"), ShowSettings);
            _pauseLabelBtn = AddTopButton(controls, Loc.T("توقف", "Pause"), () => GameManager.Instance?.TogglePause());

            _moneyText.text = "$0";
            _clockText.text = Loc.T("روز ۱", "Day 1");
        }

        Button _pauseLabelBtn;
        RectTransform _progressRt;

        Button AddTopButton(Transform parent, string label, Action onClick)
        {
            var holder = new GameObject("btn-holder", typeof(RectTransform));
            holder.transform.SetParent(parent, false);
            var le = holder.AddComponent<LayoutElement>();
            le.preferredWidth = Mathf.Max(58f, 16f + label.Length * 9f);
            return UIFactory.MakeButton(holder.transform, "btn", label, label, onClick,
                Theme.Navy2, Theme.Text, 14);
        }

        Text MakeChip(Transform parent, string name, Color bg)
        {
            var holder = new GameObject(name, typeof(RectTransform));
            holder.transform.SetParent(parent, false);
            var le = holder.AddComponent<LayoutElement>();
            le.minWidth = 108f;
            le.preferredWidth = 128f;
            var rt = UIFactory.Panel(holder.transform, "bg", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, bg, blocker: false);
            rt.GetComponent<Image>().sprite = Theme.Rounded();
            return UIFactory.Label(rt, "—", 15, Theme.Text, TextAnchor.MiddleCenter, UiFont.Bold);
        }

        void BuildMissionPanel()
        {
            // RTL: mission panel on the RIGHT
            var p = UIFactory.Panel(_canvas.transform, "MissionPanel",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(-336, -596), new Vector2(-10, -74), Theme.Panel);
            var head = UIFactory.Panel(p, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(8, -46), new Vector2(-8, -8), Theme.Navy2, blocker: false);
            _missionCode = UIFactory.Label(head, "M01", 15, Theme.Teal, TextAnchor.MiddleRight, UiFont.Bold);
            _missionTitle = UIFactory.Label(head, Loc.T("مأموریت در انتظار…", "Waiting for mission…"), 17, Theme.Text, TextAnchor.MiddleRight, UiFont.Bold);

            _objectivesBox = UIFactory.VStack(p, "objectives", 8, 10);
            _objectivesBox.anchorMin = new Vector2(0, 0);
            _objectivesBox.anchorMax = new Vector2(1, 1);
            _objectivesBox.offsetMin = new Vector2(0, 8);
            _objectivesBox.offsetMax = new Vector2(0, -54);
        }

        void BuildOrdersPanel()
        {
            // left side: active orders
            var p = UIFactory.Panel(_canvas.transform, "OrdersPanel",
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -470), new Vector2(300, -74), Theme.Panel);
            var head = UIFactory.Panel(p, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(8, -40), new Vector2(-8, -6), Theme.Navy2, blocker: false);
            UIFactory.Label(head, Loc.T("سفارش‌های فعال", "Active Orders"), 16, Theme.Amber, TextAnchor.MiddleCenter, UiFont.Bold);
            _ordersBox = UIFactory.VStack(p, "orders", 6, 8);
            _ordersBox.anchorMin = new Vector2(0, 0);
            _ordersBox.anchorMax = new Vector2(1, 1);
            _ordersBox.offsetMin = new Vector2(0, 6);
            _ordersBox.offsetMax = new Vector2(0, -46);
        }

        void BuildStockPanel()
        {
            // stock quick view (toggle with I)
            var p = UIFactory.Panel(_canvas.transform, "StockPanel",
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -860), new Vector2(300, -482), Theme.Panel);
            p.gameObject.SetActive(false);
            _stockPanelRt = p;
            var head = UIFactory.Panel(p, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(8, -40), new Vector2(-8, -6), Theme.Navy2, blocker: false);
            UIFactory.Label(head, Loc.T("موجودی کالاها (کلید I)", "Stock (key I)"), 16, Theme.TealBright, TextAnchor.MiddleCenter, UiFont.Bold);
            _stockBox = UIFactory.VStack(p, "stock", 4, 8);
            _stockBox.anchorMin = new Vector2(0, 0);
            _stockBox.anchorMax = new Vector2(1, 1);
            _stockBox.offsetMin = new Vector2(0, 6);
            _stockBox.offsetMax = new Vector2(0, -46);
        }
        RectTransform _stockPanelRt;

        void BuildActionBar()
        {
            var p = UIFactory.Panel(_canvas.transform, "ActionBar",
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-460, 8), new Vector2(460, 76), new Color(0, 0, 0, 0),
                blocker: false);
            var lg = p.gameObject.AddComponent<HorizontalLayoutGroup>();
            lg.spacing = 10;
            lg.childControlWidth = true;
            lg.childControlHeight = true;
            lg.childForceExpandWidth = false;
            lg.childForceExpandHeight = true;
            lg.childAlignment = TextAnchor.MiddleCenter;
            _actionsBox = p;
        }

        void BuildToastArea()
        {
            var p = UIFactory.Panel(_canvas.transform, "ToastArea",
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 84), new Vector2(470, 430),
                new Color(0, 0, 0, 0), blocker: false);
            var lg = p.gameObject.AddComponent<VerticalLayoutGroup>();
            lg.spacing = 8;
            lg.childControlWidth = true;
            lg.childControlHeight = true;
            lg.childForceExpandWidth = true;
            lg.childForceExpandHeight = false;
            lg.childAlignment = TextAnchor.LowerLeft;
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
            GameEvents.SpeedChanged += s => { if (_speedLabel != null) _speedLabel.text = "×" + s; };
            GameEvents.SaveCompleted += () => SimpleToast(Loc.T("بازی ذخیره شد.", "Game saved."));

            var input = PlatformInputManager.Instance;
            if (input != null) input.KeyPressed += OnKey;
        }

        void OnKey(string key)
        {
            switch (key)
            {
                case "escape": GameManager.Instance?.TogglePause(); break;
                case "space": GameManager.Instance?.TogglePause(); break;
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
        // Event handlers
        // ==================================================================
        void OnMoney(double v)
        {
            if (_moneyText == null) return;
            string n = v.ToString("N0");
            _moneyText.text = Loc.Persian ? "$" + PersianText.ToPersianDigits(n) : "$" + n;
        }

        void OnDay(int d)
        {
            if (_clockText != null)
                _clockText.text = Loc.T($"روز {d}", $"Day {d}") +
                                  (Loc.Persian ? PersianText.ToPersianDigits("") : "");
            RebuildOrders();
            RebuildStock();
        }

        void OnMetric(string key, double v)
        {
            switch (key)
            {
                case "utilization" when _utilText != null:
                    _utilText.text = Loc.T("فضا: ", "Space: ") + Num(v + "%"); break;
                case "accuracy" when _accText != null:
                    _accText.text = Loc.T("دقت: ", "Acc: ") + Num(v + "%"); break;
                case "satisfaction" when _satText != null:
                    _satText.text = Loc.T("رضایت: ", "CSAT: ") + Num(v + "%"); break;
            }
        }

        string Num(string s) => Loc.Persian ? PersianText.ToPersianDigits(s) : s;
        string Num(double v, string fmt = "0.#") => Loc.Persian ? PersianText.ToPersianDigits(v.ToString(fmt)) : v.ToString(fmt);

        void OnOrders() => RebuildOrders();
        void OnStock()
        {
            if (_stockPanelRt != null && _stockPanelRt.gameObject.activeSelf) RebuildStock();
        }

        void OnMission(MissionStateChanged m)
        {
            _missionIndex = m.missionIndex;
            _missionDone = m.completed;
            _objectiveCache.Clear();
            if (_missionCode != null) _missionCode.text = m.code;
            if (_missionTitle != null) _missionTitle.text = UIFactory.Wrap(m.titleFa);
            RebuildObjectives();
        }

        void OnObjective(ObjectiveProgress p)
        {
            _objectiveCache[p.objectiveIndex] = p;
            if (p.done) AudioManager.I?.Play("objective");
            RebuildObjectives();
        }

        void OnActions(List<UIActionSpec> actions)
        {
            foreach (Transform c in _actionsBox) Destroy(c.gameObject);
            foreach (var a in actions)
            {
                var holder = new GameObject("action", typeof(RectTransform));
                holder.transform.SetParent(_actionsBox, false);
                var le = holder.AddComponent<LayoutElement>();
                le.preferredWidth = Mathf.Max(150f, 30f + a.labelFa.Length * 11f);
                var btn = UIFactory.MakeButton(holder.transform, a.id, a.labelFa, a.labelEn,
                    () => MissionManager.Instance?.OnAction(a.id),
                    a.enabled ? Theme.Teal : Theme.Navy2, a.enabled ? Color.white : Theme.TextDim, 17);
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

            foreach (var kv in _objectiveCache.OrderBy(k => k.Key))
            {
                var o = kv.Value;
                var row = UIFactory.Row(_objectivesBox, "obj", 44);
                var bg = row.gameObject.GetComponent<Image>();
                bg.color = o.done ? new Color(0.10f, 0.30f, 0.24f, 0.65f) : Theme.Glass;
                bg.sprite = Theme.Rounded();

                string mark = o.done ? "<color=#3DDC84>✓</color>" : "<color=#F5A623>○</color>";
                string body = $"{mark}  {UIFactory.Wrap(o.descFa)}";
                var t = UIFactory.Label(row, body, 14, o.done ? Theme.TextDim : Theme.Text, TextAnchor.MiddleRight);
                t.horizontalOverflow = HorizontalWrapMode.Wrap;

                // progress bar
                var pb = UIFactory.Panel(row, "pb", new Vector2(0, 0), new Vector2(1, 0),
                    new Vector2(10, 2), new Vector2(-10, 5), new Color(0, 0, 0, 0.35f), blocker: false);
                float pct = o.target > 0 ? (float)o.current / o.target : 0f;
                var fill = UIFactory.Panel(pb, "fill", new Vector2(0, 0), new Vector2(pct, 1),
                    Vector2.zero, Vector2.zero, o.done ? Theme.Success : Theme.Teal, blocker: false);
            }
        }

        void RebuildOrders()
        {
            if (_ordersBox == null) return;
            foreach (Transform c in _ordersBox) Destroy(c.gameObject);
            var om = OrderManager.Instance;
            if (om == null) return;
            foreach (var o in om.Active.Take(5))
            {
                var row = UIFactory.Row(_ordersBox, "order", 78);
                row.GetComponent<Image>().color = Theme.Glass;
                string state = o.State == OrderState.Late
                    ? "<color=#E4572E>" + UIFactory.Wrap(Loc.T("تأخیر", "LATE")) + "</color>"
                    : $"<color=#19B5A5>#{o.Id}</color>";
                string linesTxt = string.Join("\n", o.Lines.Select(l =>
                    $"{Num(l.Picked)}/{Num(l.Qty)} × {UIFactory.Wrap(Inventory.ItemCatalog.Get(l.ItemId)?.NameFa ?? l.ItemId)}"));
                var t = UIFactory.Label(row, $"{state}  <color=#9FB6C9>{UIFactory.Wrap(o.CustomerFa)}</color>\n" +
                    $"<size=13>{linesTxt}</size>\n<size=12><color=#F5A623>{UIFactory.Wrap(Loc.T("استراتژی", "Strategy"))}: {o.Strategy} · {UIFactory.Wrap(Loc.T("موعد", "Due"))} {Num(o.DueDay)}</color></size>",
                    14, Theme.Text, TextAnchor.MiddleRight);
                t.fontSize = 14;
            }
            if (om.Active.Count() == 0)
                UIFactory.Label(_ordersBox, UIFactory.Wrap(Loc.T("سفارش فعالی نیست", "No active orders")), 14, Theme.TextDim, TextAnchor.MiddleCenter);
        }

        void RebuildStock()
        {
            if (_stockBox == null) return;
            foreach (Transform c in _stockBox) Destroy(c.gameObject);
            var inv = Inventory.InventoryManager.Instance;
            if (inv == null) return;
            foreach (var it in Inventory.ItemCatalog.Items)
            {
                int onHand = inv.OnHand(it.Id);
                int rop = inv.ReorderPoint(it.Id);
                bool low = onHand < rop;
                var row = UIFactory.Row(_stockBox, "item", 30);
                row.GetComponent<Image>().color = low
                    ? new Color(0.45f, 0.14f, 0.10f, 0.7f)
                    : new Color(0.07f, 0.18f, 0.29f, 0.75f);
                string cls = $"<color={(it.Category == "A" ? "#F5A623" : it.Category == "B" ? "#19B5A5" : "#9FB6C9")}>{it.Category}</color>";
                UIFactory.Label(row,
                    $"{cls}  {UIFactory.Wrap(it.NameFa)}  <b>{Num(onHand)}</b>  <color=#9FB6C9>/ ROP {Num(rop)}</color>",
                    13, low ? Theme.Text : Theme.Text, TextAnchor.MiddleRight);
            }
        }

        // ==================================================================
        // Feedback toasts (education cards + simple toasts)
        // ==================================================================
        void OnFeedback(Feedback f)
        {
            if (_toastBox == null) return;
            var color = f.verdict == "good" ? Theme.Success : f.verdict == "bad" ? Theme.Danger : Theme.Amber;
            var card = UIFactory.Panel(_toastBox, "edu", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Theme.Panel, blocker: false);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 132f;
            le.minHeight = 132f;

            UIFactory.Panel(card, "bar", new Vector2(1, 0), new Vector2(1, 1),
                new Vector2(-6, 8), new Vector2(-2, -8), color, blocker: false);

            var body = UIFactory.VStack(card, "body", 2, 12);
            body.offsetMin = new Vector2(10, 6);
            body.offsetMax = new Vector2(-14, -6);

            var term = UIFactory.Label(body, "", 15, color, TextAnchor.MiddleRight, UiFont.Bold);
            term.text = $"<b>{UIFactory.Wrap(f.termFa)}</b>  <color=#9FB6C9>({f.termEn})</color>";
            var reason = UIFactory.Label(body, UIFactory.Wrap(f.reason), 13, Theme.Text, TextAnchor.MiddleRight);
            reason.horizontalOverflow = HorizontalWrapMode.Wrap;
            var tip = UIFactory.Label(body, "💡 " + UIFactory.Wrap(f.tip), 13, Theme.Amber, TextAnchor.MiddleRight);
            tip.horizontalOverflow = HorizontalWrapMode.Wrap;

            // size labels for wrapping
            foreach (Transform t in body)
            {
                var le2 = t.gameObject.AddComponent<LayoutElement>();
                le2.flexibleHeight = 1;
            }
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
            le.preferredHeight = 40f;
            le.minHeight = 40f;
            UIFactory.Label(card, UIFactory.Wrap(msg), 14, Theme.Text, TextAnchor.MiddleCenter, UiFont.Bold);
            Destroy(card.gameObject, 4f);
            TrimToasts();
        }

        void TrimToasts()
        {
            int max = 4;
            var kids = new List<Transform>();
            foreach (Transform c in _toastBox) kids.Add(c);
            for (int i = 0; i < kids.Count - max; i++) Destroy(kids[i].gameObject);
        }

        // ==================================================================
        // Modals
        // ==================================================================
        public void ShowModal(string titleFa, string titleEn, List<string> bodyLines, List<UIButtonSpec> buttons,
            int width = 640, int height = 420)
        {
            CloseModal();
            _modal = new GameObject("Modal");
            _modal.transform.SetParent(_canvas.transform, false);
            var rt = (RectTransform)_modal.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var dim = UIFactory.Panel(rt, "dim", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.01f, 0.04f, 0.08f, 0.78f));
            dim.gameObject.AddComponent<UIBlocker>();

            var panel = UIFactory.Panel(rt, "panel",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-width / 2f, -height / 2f), new Vector2(width / 2f, height / 2f), Theme.Panel);

            var head = UIFactory.Panel(panel, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(14, -58), new Vector2(-14, -14), Theme.Navy2, blocker: false);
            UIFactory.Label(head, UIFactory.Wrap(titleFa) + "  <color=#19B5A5><size=13>(" + titleEn + ")</size></color>",
                19, Theme.Text, TextAnchor.MiddleCenter, UiFont.Bold);

            var scroll = UIFactory.Scroll(panel, "scroll");
            var srt = (RectTransform)scroll.transform;
            srt.anchorMin = new Vector2(0, 0);
            srt.anchorMax = new Vector2(1, 1);
            srt.offsetMin = new Vector2(12, 74);
            srt.offsetMax = new Vector2(-12, -66);

            foreach (var line in bodyLines)
            {
                var row = UIFactory.Row(scroll.content, "line", 26);
                row.GetComponent<Image>().color = new Color(0, 0, 0, 0);
                var t = UIFactory.Label(row, UIFactory.Wrap(line), 15, Theme.Text, TextAnchor.MiddleRight);
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                var fitter = row.gameObject.AddComponent<ContentSizeFitter>();
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                row.GetComponent<LayoutElement>().preferredHeight = -1;
                row.GetComponent<LayoutElement>().minHeight = -1;
            }

            // buttons
            var btnRow = UIFactory.Panel(panel, "buttons", new Vector2(0, 0), new Vector2(1, 0),
                new Vector2(16, 12), new Vector2(-16, 64), new Color(0, 0, 0, 0), blocker: false);
            var bl = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            bl.spacing = 12;
            bl.childControlWidth = true;
            bl.childControlHeight = true;
            bl.childForceExpandWidth = true;
            bl.childForceExpandHeight = true;
            bl.childAlignment = TextAnchor.MiddleCenter;

            foreach (var b in buttons)
            {
                var holder = new GameObject("b", typeof(RectTransform));
                holder.transform.SetParent(btnRow, false);
                var bg = b.Primary ? Theme.Teal : Theme.Navy2;
                UIFactory.MakeButton(holder.transform, "mb", b.Fa, b.En, () =>
                {
                    CloseModal();
                    b.Click?.Invoke();
                }, bg, Color.white, 17);
            }
        }

        public void CloseModal()
        {
            if (_modal != null) { Destroy(_modal); _modal = null; }
        }

        /// <summary>Multiple-choice educational quiz used by missions.</summary>
        public void ShowQuiz(string titleFa, string titleEn, List<string> body, string[] options,
            int correctIndex, Action<bool> onAnswered)
        {
            CloseModal();
            _modal = new GameObject("QuizModal");
            _modal.transform.SetParent(_canvas.transform, false);
            var rt = (RectTransform)_modal.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;

            var dim = UIFactory.Panel(rt, "dim", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.01f, 0.04f, 0.08f, 0.82f));
            dim.gameObject.AddComponent<UIBlocker>();

            int h = 240 + body.Count * 34 + options.Length * 64;
            var panel = UIFactory.Panel(rt, "panel",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-330, -h / 2f), new Vector2(330, h / 2f), Theme.Panel);

            var head = UIFactory.Panel(panel, "head", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(14, -54), new Vector2(-14, -12), Theme.Navy2, blocker: false);
            UIFactory.Label(head, UIFactory.Wrap(titleFa) + "  <color=#19B5A5><size=13>(" + titleEn + ")</size></color>",
                18, Theme.Text, TextAnchor.MiddleCenter, UiFont.Bold);

            var bodyBox = UIFactory.VStack(panel, "body", 6, 18);
            bodyBox.anchorMin = new Vector2(0, 0);
            bodyBox.anchorMax = new Vector2(1, 1);
            bodyBox.offsetMin = new Vector2(8, 84 + options.Length * 58);
            bodyBox.offsetMax = new Vector2(-8, -62);
            foreach (var line in body)
            {
                var row = UIFactory.Row(bodyBox, "line", 30);
                row.GetComponent<Image>().color = new Color(0, 0, 0, 0);
                var t = UIFactory.Label(row, UIFactory.Wrap(line), 16, Theme.Text, TextAnchor.MiddleRight, UiFont.Bold);
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                var f = row.gameObject.AddComponent<ContentSizeFitter>();
                f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                row.GetComponent<LayoutElement>().preferredHeight = -1;
                row.GetComponent<LayoutElement>().minHeight = -1;
            }

            var opts = UIFactory.VStack(panel, "options", 8, 16);
            opts.anchorMin = new Vector2(0, 0);
            opts.anchorMax = new Vector2(1, 0);
            opts.offsetMin = new Vector2(14, 14);
            opts.offsetMax = new Vector2(-14, 78 + options.Length * 58 - 58);

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                var holder = new GameObject("opt", typeof(RectTransform));
                holder.transform.SetParent(opts, false);
                var le = holder.AddComponent<LayoutElement>();
                le.preferredHeight = 52f;
                UIFactory.MakeButton(holder.transform, "opt" + i, options[i], options[i], () =>
                {
                    bool correct = idx == correctIndex;
                    CloseModal();
                    AudioManager.I?.Play(correct ? "success" : "error");
                    onAnswered?.Invoke(correct);
                }, Theme.Navy2, Theme.Text, 16);
            }
        }

        public void ShowMissionReport(string code, string titleFa, int score, List<string> lines, Action onNext)
        {
            var body = new List<string> { $"{code} — {titleFa}", "" };
            body.AddRange(lines);
            body.Add("");
            body.Add(Loc.T("آیا می‌خواهید ادامه دهید؟", "Ready for the next mission?"));
            ShowModal(Loc.T("گزارش مأموریت", "Mission Report"), "Mission Report", body,
                new List<UIButtonSpec>
                {
                    new UIButtonSpec(Loc.T("مأموریت بعدی", "Next Mission"), "Next", onNext, true)
                }, 620, 520);
        }

        public void ShowFinalReport(Dictionary<string, double> metrics, string grade,
            List<Feedback> glossary, Action onFreePlay, Action onRestart)
        {
            var body = new List<string>
            {
                Loc.T("گزارش تحلیلی عملکرد", "Performance Analysis"),
                "================================",
            };
            foreach (var kv in metrics)
                body.Add($"{kv.Key}: {Num(kv.Value, "0.##")}");
            body.Add("");
            body.Add($"{Loc.T("نمره نهایی", "Final grade")}: <b>{UIFactory.Wrap(grade)}</b>");
            body.Add("");
            body.Add(Loc.T("اصطلاحات کلیدی یادگرفته‌شده:", "Key terms learned:"));
            foreach (var g in glossary.AsEnumerable().Reverse().Take(8))
                body.Add($"• {UIFactory.Wrap(g.termFa)} ({g.termEn})");

            ShowModal(Loc.T("گزارش پایانی", "Final Report"), "Final Report", body,
                new List<UIButtonSpec>
                {
                    new UIButtonSpec(Loc.T("ادامه (حالت آزاد)", "Free Play"), "FreePlay", onFreePlay, true),
                    new UIButtonSpec(Loc.T("بازی جدید", "New Game"), "Restart", onRestart, false)
                }, 700, 640);
        }

        public void ShowReportModal()
        {
            var eco = Economy.EconomyManager.Instance;
            if (eco == null) return;
            ShowFinalReport(eco.ReportSnapshot(), eco.Grade(), EducationService.Glossary,
                () => { },                                   // "Free Play" → just return to the game
                () => GameManager.Instance.RestartGame());   // "New Game" → wipe save & restart
        }

        // ==================================================================
        // Settings / pause / intro
        // ==================================================================
        public void ShowSettings()
        {
            int q = PlayerPrefs.GetInt("wt_quality", 2);
            int lang = PlayerPrefs.GetInt("wt_lang", 1);
            int sound = PlayerPrefs.GetInt("wt_sound", 1);
            string[] qFa = { "کم", "متوسط", "زیاد" };
            string[] qEn = { "Low", "Medium", "High" };
            var body = new List<string>
            {
                Loc.T("کیفیت گرافیکی (Low / Medium / High):", "Graphics quality (Low / Medium / High):"),
                Loc.T($"انتخاب فعلی: {qFa[q]}", $"Current: {qEn[q]}"),
                "",
                Loc.T($"زبان رابط: {(lang == 1 ? "فارسی" : "English")}", $"UI language: {(lang == 1 ? "فارسی" : "English")}"),
                "",
                Loc.T($"صدا: {(sound == 1 ? "روشن" : "خاموش")}", $"Sound: {(sound == 1 ? "on" : "off")}"),
                "",
                Loc.T("کنترل‌ها: چرخ ماوس = زوم · راست‌کلیک/دوانگشت = جابه‌جایی · Q/E چرخش · F دنبال‌کردن · I موجودی · F5 ذخیره",
                    "Controls: wheel = zoom · RMB/two-finger = pan · Q/E rotate · F follow · I stock · F5 save")
            };
            var buttons = new List<UIButtonSpec>
            {
                new UIButtonSpec(Loc.T("کیفیت: کم", "Quality: Low"), "QLow", () => ApplyQuality(0), q == 0),
                new UIButtonSpec(Loc.T("کیفیت: متوسط", "Quality: Medium"), "QMed", () => ApplyQuality(1), q == 1),
                new UIButtonSpec(Loc.T("کیفیت: زیاد", "Quality: High"), "QHigh", () => ApplyQuality(2), q == 2),
            };
            buttons.Add(new UIButtonSpec(Loc.T("زبان", "Language"), "Lang", ToggleLanguage, true));
            buttons.Add(new UIButtonSpec(Loc.T("صدا", "Sound"), "Sound", ToggleSound, true));
            buttons.Add(new UIButtonSpec(Loc.T("بستن", "Close"), "Close", () => { }, true));
            ShowModal(Loc.T("تنظیمات", "Settings"), "Settings", body, buttons, 720, 560);
        }

        void ToggleLanguage()
        {
            Loc.Persian = !Loc.Persian;
            PlayerPrefs.SetInt("wt_lang", Loc.Persian ? 1 : 0);
            SimpleToast(Loc.T("زبان تغییر کرد — HUD بازسازی می‌شود پس از ذخیره/بارگذاری.",
                "Language switched — HUD rebuilds after save/load."));
            // live-rebuild simple labels
            if (_missionIndex >= 0)
            {
                _missionTitle.text = UIFactory.Wrap(Loc.T(
                    MissionManager.TitleFaFor(_missionIndex), MissionManager.TitleEnFor(_missionIndex)));
            }
        }

        void ToggleSound()
        {
            int s = PlayerPrefs.GetInt("wt_sound", 1) == 1 ? 0 : 1;
            PlayerPrefs.SetInt("wt_sound", s);
            if (AudioManager.I != null) AudioManager.I.Muted = s == 0;
            SimpleToast(s == 1 ? "صدا روشن شد." : "صدا خاموش شد.");
        }

        public void SetPauseLabel(bool paused)
        {
            if (_pauseLabelBtn != null)
            {
                var t = _pauseLabelBtn.GetComponentInChildren<Text>();
                if (t != null) t.text = UIFactory.Wrap(paused ? Loc.T("ادامه", "Resume") : Loc.T("توقف", "Pause"));
            }
        }

        public void ShowIntro()
        {
            bool hasSave = SaveSystem.SaveSystem.Instance != null && SaveSystem.SaveSystem.Instance.HasSave();
            var buttons = new List<UIButtonSpec>
            {
                new UIButtonSpec(Loc.T("شروع مدیریت", "Start Managing"), "Start",
                        () => GameEvents.RaiseToast(Loc.T("مأموریت ۱ آغاز شد — کامیون در راه است.", "Mission 01 started — truck inbound.")), true)
            };
            if (hasSave)
                buttons.Insert(0, new UIButtonSpec(Loc.T("ادامه ذخیره قبلی", "Continue Saved Game"), "Continue",
                    () => SaveSystem.SaveSystem.Instance.LoadGame(), true));

            ShowModal("WAREHOUSE TYCOON", "Warehouse Tycoon",
                new List<string>
                {
                    Loc.T("به مرکز توزیع خود خوش آمدید!", "Welcome to your distribution center!"),
                    "",
                    Loc.T("شما مدیر انبار هستید: کالا دریافت کنید، انبار را چیدمان کنید، موجودی را مدیریت کنید، سفارش‌ها را بردارید و ارسال کنید.",
                        "You are the warehouse manager: receive goods, layout the floor, manage inventory, pick orders and dispatch them."),
                    "",
                    Loc.T("پنج مأموریت آموزشی با بازخورد علمی دو زبانه (فارسی/English) در انتظار شماست.",
                        "Five educational missions with bilingual scientific feedback await you."),
                    "",
                    Loc.T("شعار: BUILD IT. ORGANIZE IT. MASTER IT.", "Tagline: BUILD IT. ORGANIZE IT. MASTER IT.")
                },
                buttons, 700, 520);
        }

        // ==================================================================
        // Quality
        // ==================================================================
        public void ApplyQuality(int level)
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

            // interior point lights off on low
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.gameObject.name == "InteriorLight")
                    l.enabled = level > 0;

            string[] lvFa = { "کم", "متوسط", "زیاد" };
            string[] lvEn = { "Low", "Medium", "High" };
            SimpleToast(Loc.T($"کیفیت روی {lvFa[level]} تنظیم شد.",
                $"Quality set to {lvEn[level]}."));
        }

        void LoadQualityPreference() => ApplyQuality(PlayerPrefs.GetInt("wt_quality", 2));

        void LoadPrefs()
        {
            Loc.Persian = PlayerPrefs.GetInt("wt_lang", 1) == 1;
            if (AudioManager.I != null) AudioManager.I.Muted = PlayerPrefs.GetInt("wt_sound", 1) == 0;
        }

        // ==================================================================
        void Update()
        {
            // clock + day progress
            var gm = GameManager.Instance;
            if (gm != null && _clockText != null)
            {
                _clockTimer += Time.deltaTime;
                if (_clockTimer > 0.25f)
                {
                    _clockTimer = 0f;
                    float mins = gm.DayProgress01 * 24f * 60f;
                    int hh = (int)(mins / 60f) % 24;
                    int mm = (int)mins % 60;
                    string time = $"{hh:00}:{mm:00}";
                    _clockText.text = Loc.T($"روز {gm.Day} · {time}", $"Day {gm.Day} · {time}");
                    if (Loc.Persian) _clockText.text = PersianText.Fix(_clockText.text);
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
            var input = PlatformInputManager.Instance;
            if (input != null) input.KeyPressed -= OnKey;   // persistent input must not keep this alive
            if (Instance == this) Instance = null;
        }
    }
}
