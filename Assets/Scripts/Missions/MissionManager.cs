using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Core;
using WarehouseTycoon.Economy;
using WarehouseTycoon.Education;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Logistics;
using WarehouseTycoon.UI;
using WarehouseTycoon.Warehouse;

namespace WarehouseTycoon.Missions
{
    /// <summary>One trackable objective of the current mission.</summary>
    public class Objective
    {
        public int Index;
        public string DescFa;
        public string DescEn;
        public int Target;
        public int Current;

        public bool Done => Current >= Target;

        public void Step(int n = 1)
        {
            if (Done) return;
            Current = Mathf.Min(Target, Current + n);
            GameEvents.RaiseObjective(new ObjectiveProgress
            {
                missionIndex = MissionManager.Instance != null ? MissionManager.Instance.CurrentIndex : 0,
                objectiveIndex = Index,
                current = Current,
                target = Target,
                descFa = DescFa,
                descEn = DescEn,
                done = Done
            });
        }
    }

    /// <summary>
    /// Runs the five educational missions: objectives, world-click routing,
    /// contextual action bar, quizzes, scoring and the end-game report.
    /// </summary>
    public class MissionManager : MonoBehaviour
    {
        public static MissionManager Instance { get; private set; }

        public int CurrentIndex { get; private set; } = -1;
        public int Step { get; private set; }
        public bool ExpectsWorldClick { get; private set; }
        public bool BlockGenericMove { get; private set; } = true;

        readonly List<Objective> _objectives = new List<Objective>();
        int _correct, _wrong;
        int _pendingNext = -1;

        // mission-local state
        readonly List<IncomingCargo> _cargo = new List<IncomingCargo>();
        readonly List<InspectionItem> _inspect = new List<InspectionItem>();
        readonly HashSet<string> _m2MovedLots = new HashSet<string>();
        CustomerOrder _order;
        StorageLocation _candidatePickLoc;
        string _candidatePickItem;
        int _quizIndex;
        bool _stockoutSeen;

        static readonly string[] Code = { "M01", "M02", "M03", "M04", "M05", "FREE" };
        static readonly string[] TitleFa =
        {
            "دریافت و بازرسی محموله", "چیدمان انبار و تحلیل ABC", "مدیریت موجودی",
            "برداشت سفارش — FIFO / FEFO", "بسته‌بندی و ارسال", "حالت آزاد"
        };
        static readonly string[] TitleEn =
        {
            "Receiving & Inspection", "Warehouse Layout & ABC", "Inventory Management",
            "Picking — FIFO / FEFO", "Packing & Dispatch", "Free Play"
        };

        public static string TitleFaFor(int i) => i >= 0 && i < TitleFa.Length ? TitleFa[i] : "";
        public static string TitleEnFor(int i) => i >= 0 && i < TitleEn.Length ? TitleEn[i] : "";

        public void Initialize() => Instance = this;
        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ==================================================================
        // Mission lifecycle
        // ==================================================================
        public void BeginAt(int index)
        {
            ClearCandidatePick();
            _m2MovedLots.Clear();
            _objectives.Clear();
            _correct = 0;
            _wrong = 0;
            _stockoutSeen = false;
            _order = null;
            Step = 0;
            ExpectsWorldClick = false;
            BlockGenericMove = true;

            if (index != 0) CleanupM1Props();

            if (index > 4)
            {
                CurrentIndex = 5;
                BlockGenericMove = false;
                ExpectsWorldClick = false;
                GameEvents.RaiseMission(new MissionStateChanged
                {
                    missionIndex = 5,
                    code = Code[5],
                    titleFa = TitleFa[5],
                    titleEn = TitleEn[5],
                    completed = false
                });
                GameManager.Instance?.EnterFreePlay();
                SetActions(new UIActionSpec("free_save", "ذخیره بازی", "Save Game"));
                return;
            }

            CurrentIndex = index;
            GameEvents.RaiseMission(new MissionStateChanged
            {
                missionIndex = index,
                code = Code[index],
                titleFa = TitleFa[index],
                titleEn = TitleEn[index],
                completed = false
            });

            switch (index)
            {
                case 0: StartM1(); break;
                case 1: StartM2(); break;
                case 2: StartM3(); break;
                case 3: StartM4(); break;
                case 4: StartM5(); break;
            }
            AudioManager.I?.Play("mission");
        }

        void CleanupM1Props()
        {
            foreach (var c in _cargo) if (c != null) Destroy(c.gameObject);
            _cargo.Clear();
            foreach (var ins in _inspect) if (ins != null) Destroy(ins.gameObject);
            _inspect.Clear();
        }

        Objective AddObjective(string fa, string en, int target)
        {
            int idx = _objectives.Count;
            var o = new Objective { Index = idx, DescFa = fa, DescEn = en, Target = target };
            _objectives.Add(o);
            GameEvents.RaiseObjective(new ObjectiveProgress
            {
                missionIndex = CurrentIndex,
                objectiveIndex = idx,
                current = 0,
                target = target,
                descFa = fa,
                descEn = en,
                done = false
            });
            return o;
        }

        void RaiseObjectiveNow(int index, int current)
        {
            if (index < 0 || index >= _objectives.Count) return;
            var o = _objectives[index];
            o.Current = Mathf.Min(o.Target, current);
            GameEvents.RaiseObjective(new ObjectiveProgress
            {
                missionIndex = CurrentIndex,
                objectiveIndex = index,
                current = o.Current,
                target = o.Target,
                descFa = o.DescFa,
                descEn = o.DescEn,
                done = o.Done
            });
        }

        void SetActions(params UIActionSpec[] specs)
            => GameEvents.RaiseActions(new List<UIActionSpec>(specs));

        void ClearCandidatePick()
        {
            if (_candidatePickLoc != null)
            {
                _candidatePickLoc.SetHighlight(false);
                _candidatePickLoc = null;
            }
            _candidatePickItem = null;
        }

        // ==================================================================
        // Mission 01 — Receiving & Inspection
        // ==================================================================
        void StartM1()
        {
            var wh = WarehouseManager.Instance;
            AddObjective("3 پالت را از بارانداز تخلیه کنید", "Unload 3 pallets from the dock", 3);
            AddObjective("6 کالا را بازرسی کیفی کنید", "Inspect 6 items at QC", 6);
            AddObjective("محموله را در سیستم ثبت کنید", "Register the receipt in the system", 1);
            SetActions();

            // Resumed game: remove any destroyed refs and rebuild live step
            _cargo.RemoveAll(c => c == null);
            _inspect.RemoveAll(i => i == null);

            if (_cargo.Count > 0)
            {
                RaiseObjectiveNow(0, _cargo.Count(c => c.Unloaded));
                if (_objectives[0].Done)
                {
                    if (_inspect.Count == 0) SpawnInspectionItems();
                    RaiseObjectiveNow(1, _inspect.Count(i => i.Inspected));
                    if (_objectives[1].Done)
                    {
                        Step = 3;
                        ExpectsWorldClick = false;
                        SetActions(new UIActionSpec("register", "ثبت محموله در سیستم", "Register Receipt"));
                    }
                    else
                    {
                        Step = 2;
                        ExpectsWorldClick = true;
                    }
                }
                else
                {
                    Step = 1;
                    ExpectsWorldClick = true;
                }
                if (wh.ReceivingTruck.AtDock) return;
            }

            if (wh.ReceivingTruck.AtDock)
            {
                OnTruckDocked();
                return;
            }

            var truck = wh.ReceivingTruck;
            truck.LockYaw = true;
            truck.DriveTo(new[]
            {
                new Vector3(-46f, 0f, -3f),
                new Vector3(-40f, 0f, -3f),
                new Vector3(-37.5f, 0f, -3f)
            }, OnTruckDocked);
        }

        void OnTruckDocked()
        {
            if (CurrentIndex != 0) return;
            WarehouseManager.Instance.ReceivingTruck.SetDocked(true);
            _cargo.RemoveAll(c => c == null);
            if (_cargo.Count > 0)
            {
                if (Step == 0) Step = 1;
                if (Step == 1 || Step == 2) ExpectsWorldClick = true;
                return;
            }

            GameEvents.RaiseToast("کامیون رسید — روی 3 پالت درخشان کنار درهای دریافت بزنید تا تخلیه شوند.");
            string[] items = { "rice", "milk", "tea" };
            float[] doors = { -3f, 1f, 5f };
            string[] slots = { "rec_c0_r0", "rec_c0_r1", "rec_c0_r2" };
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject($"cargo{i}");
                go.transform.SetParent(WarehouseManager.Instance.transform, false);
                // Placed just inside the dock door threshold so pallets are clearly visible and outside the truck collider.
                go.transform.position = new Vector3(-28.9f, 0f, doors[i]);
                var c = go.AddComponent<IncomingCargo>();
                c.Setup(items[i], 14);
                c.TargetSlotId = slots[i];
                _cargo.Add(c);
            }
            Step = 1;
            ExpectsWorldClick = true;
        }

        // ==================================================================
        // Mission 02 — Layout & ABC
        // ==================================================================
        void StartM2()
        {
            BlockGenericMove = false;
            InventoryManager.Instance?.EnsureFloorStorageMinimum(4, GameManager.Instance.Day);

            AddObjective("3 پالت را از انبار کفی به قفسه بلند منتقل کنید", "Move 3 pallets from floor storage to high racks", 3);
            AddObjective("به 3 پرسش تحلیل ABC پاسخ دهید", "Answer 3 ABC analysis questions", 3);
            AddObjective("جانمایی و مسیر برداشت را ارزیابی کنید", "Evaluate layout and pick path", 1);
            GameEvents.RaiseToast("با Drag & Drop یا کلیک-کلیک، 3 پالت را از انبار کفی به قفسه بلند ببرید.");
            SetActions();
            Step = 0;
        }

        readonly string[] _quizQ =
        {
            "کدام کالا کلاس A است (پرفروش‌ترین با ارزش مصرفی بالا)؟",
            "کالاهای کلاس C باید کجا چیده شوند؟",
            "قانون پارتو (80/20) در تحلیل ABC یعنی چه؟"
        };
        readonly string[][] _quizOpts =
        {
            new[] { "حوله نخی", "چای بسته‌بندی‌شده", "لامپ LED" },
            new[] { "نزدیک‌ترین مسیر برداشت", "دورترین قفسه‌ها و کم‌ترین مسیر", "روی بارانداز دریافت" },
            new[] { "80% ارزش مصرف از 20% کالاها به دست می‌آید", "همه کالاها ارزش یکسانی دارند", "20% ارزش از 80% کالاها" }
        };
        readonly int[] _quizAns = { 1, 1, 0 };

        void StartAbcQuiz()
        {
            _quizIndex = 0;
            ShowNextQuiz();
        }

        void ShowNextQuiz()
        {
            if (_quizIndex >= 3)
            {
                Step = 2;
                SetActions(new UIActionSpec("eval_layout", "ارزیابی جانمایی", "Evaluate Layout"));
                GameEvents.RaiseToast("آزمون تمام شد — حالا مسیر برداشت را ارزیابی کنید.");
                return;
            }
            int i = _quizIndex;
            UIManager.Instance.ShowQuiz("تحلیل ABC", TitleEn[1],
                new List<string> { _quizQ[i] },
                _quizOpts[i], _quizAns[i], correct =>
            {
                if (correct)
                {
                    _correct++;
                    EducationService.Show(Feedback.Good("ABC Analysis", "تحلیل ABC",
                        EducationService.AbcExplanation("کالای انتخاب‌شده", i == 1 ? "C" : "A"),
                        "سرمایه‌گذاری مدیریتی را متناسب با ارزش مصرف هر SKU متمرکز کنید."));
                }
                else
                {
                    _wrong++;
                    EducationService.Show(Feedback.Bad("ABC Analysis", "تحلیل ABC",
                        i == 1
                            ? "کالاهای C ارزش مصرفی پایینی دارند؛ دورترین جانمایی هزینه را حداقل می‌کند."
                            : "کالاهای A سهم 80% ارزش مصرف را دارند و باید بهترین مسیر برداشت را بگیرند.",
                        "قانون 80/20 پایه تخصیص فضای انبار است."));
                }
                _quizIndex++;
                _objectives[1].Step();
                ShowNextQuiz();
            }, blocking: true);
        }

        // ==================================================================
        // Mission 03 — Inventory management
        // ==================================================================
        void StartM3()
        {
            var inv = InventoryManager.Instance;
            int day = GameManager.Instance.Day;
            int onHand = inv.OnHand("rice");
            int rop = inv.ReorderPoint("rice");
            int dropTo = Mathf.Max(0, rop - 8);
            if (onHand > dropTo)
            {
                // Drop stock below ROP without distorting the rolling demand history or inflating ROP.
                inv.Pick("rice", onHand - dropTo, "FIFO", day, out _, out _, recordDemand: false);
                WarehouseManager.Instance?.RefreshAllVisuals();
            }

            GameEvents.RaiseToast("سفارش عمده برنج ثبت شد — موجودی از نقطه سفارش پایین‌تر رفت!");
            EducationService.Show(Feedback.Info("Reorder Point (ROP)", "نقطه سفارش مجدد",
                "موجودی فعلی از ROP عبور کرده است. ROP = (میانگین تقاضای روزانه × زمان تأمین) + موجودی اطمینان.",
                "زیر ROP سفارش بدهید تا از کمبود جلوگیری شود؛ بالای ROP سفارش دادن باعث انباشت می‌شود."));

            AddObjective("نقطه سفارش (ROP) را محاسبه کنید", "Calculate the Reorder Point", 1);
            AddObjective("سفارش خرید را ثبت کنید", "Place the purchase order", 1);
            AddObjective("موجودی بدون کمبود بازیابی شود", "Recover stock without a stockout", 1);
            Step = 0;
            SetActions();
            ShowRopQuiz();
        }

        void ShowRopQuiz()
        {
            var inv = InventoryManager.Instance;
            double d = inv.AvgDailyDemand("rice");
            int L = inv.LeadTime("rice");
            double ss = EducationService.SafetyStock(GameConfig.Z_SAFETY_95, inv.DemandSigma("rice"), L);
            int correct = inv.ReorderPoint("rice");
            int optB = correct + Mathf.Max(8, correct / 3);
            int optC = Mathf.Max(1, correct - Mathf.Max(8, correct / 3));
            if (optC == correct) optC = correct + 16;

            var values = new[] { correct, optB, optC };
            var rng = new System.Random(GameManager.Instance.Day * 97 + correct);
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                int tmp = values[i]; values[i] = values[j]; values[j] = tmp;
            }
            int ans = Array.IndexOf(values, correct);
            var options = values.Select(v => v.ToString()).ToArray();

            UIManager.Instance.ShowQuiz("مدیریت موجودی", TitleEn[2],
                new List<string>
                {
                    $"میانگین تقاضای روزانه برنج: {d:0.#} واحد",
                    $"زمان تأمین (Lead Time): {L} روز",
                    $"موجودی اطمینان (Safety Stock): {ss:0.#} واحد",
                    "فرمول: ROP = (d × L) + SS  (گرد رو به بالا)"
                },
                options, ans, ok =>
            {
                if (ok) _correct++; else _wrong++;
                EducationService.Show(ok
                    ? Feedback.Good("Reorder Point (ROP)", "نقطه سفارش مجدد",
                        $"پاسخ صحیح: {correct} = ({d:0.#} × {L}) + {ss:0.#}. در این نقطه سفارش خرید باید ثبت شود.",
                        "ROP با تقاضا و زمان تأمین سنجیده می‌شود، نه با حدس.")
                    : Feedback.Bad("Reorder Point (ROP)", "نقطه سفارش مجدد",
                        $"پاسخ صحیح {correct} بود. سفارش در نقطه اشتباه یا کمبود می‌دهد یا انباشت.",
                        "فرمول را با اعداد بالا دوباره حساب کنید."));
                _objectives[0].Step();
                Step = 1;
                SetActions(new UIActionSpec("place_po", "ثبت سفارش خرید", "Place Purchase Order"));
            }, blocking: true);
        }

        // ==================================================================
        // Mission 04 — Picking FEFO / FIFO
        // ==================================================================
        void StartM4()
        {
            BlockGenericMove = true;
            AddObjective("سفارش مأموریتی را دریافت کنید", "Receive the mission order", 1);
            AddObjective("شیر را با روش FEFO بردارید", "Pick milk using FEFO", 1);
            AddObjective("برنج را با روش FIFO بردارید", "Pick rice using FIFO", 1);
            AddObjective("تحویل به بسته‌بندی را تأیید کنید", "Confirm hand-over to packing", 1);
            Step = 0;
            SetActions();

            var om = OrderManager.Instance;
            _order = om.Orders.FirstOrDefault(o => o.MissionOrder && o.State != OrderState.Shipped)
                     ?? om.CreateMissionPickingOrder(GameManager.Instance.Day);
            _objectives[0].Step();

            var milk = _order.Lines.FirstOrDefault(l => l.ItemId == "milk");
            var rice = _order.Lines.FirstOrDefault(l => l.ItemId == "rice");
            bool milkDone = milk != null && milk.Picked >= milk.Qty;
            bool riceDone = rice != null && rice.Picked >= rice.Qty;
            if (milkDone) _objectives[1].Step();
            if (riceDone) _objectives[2].Step();

            if (riceDone)
            {
                Step = 3;
                ExpectsWorldClick = false;
                SetActions(new UIActionSpec("handover", "تحویل به بسته‌بندی", "Hand-over"));
            }
            else if (milkDone)
            {
                Step = 2;
                ExpectsWorldClick = true;
                GameEvents.RaiseToast("روی پالت‌های برنج بزنید تا تاریخ ورود را ببینید، سپس با FIFO تأیید کنید.");
            }
            else
            {
                Step = 1;
                ExpectsWorldClick = true;
                GameEvents.RaiseToast("در سردخانه روی پالت‌های شیر بزنید تا تاریخ انقضا را ببینید، سپس با FEFO تأیید کنید.");
            }
        }

        // ==================================================================
        // Mission 05 — Packing & Dispatch
        // ==================================================================
        void StartM5()
        {
            BlockGenericMove = true;
            _order = OrderManager.Instance?.Orders
                .FirstOrDefault(o => o.MissionOrder && o.State != OrderState.Shipped);

            AddObjective("کنترل نهایی سفارش را انجام دهید", "Run the final QC checklist", 3);
            AddObjective("جعبه مناسب را انتخاب کنید", "Choose the right box size", 1);
            AddObjective("کامیون را بارگیری و ارسال کنید", "Load the truck and dispatch", 1);
            Step = 0;
            SetActions();

            var truck = WarehouseManager.Instance.ShippingTruck;
            truck.LockYaw = true;
            if (truck.AtDock)
            {
                GameEvents.RaiseToast("کامیون ارسال در بارانداز است — کنترل نهایی را ادامه دهید.");
            }
            else
            {
                truck.DriveTo(new[]
                {
                    new Vector3(45f, 0f, -8f),
                    new Vector3(40.5f, 0f, -8f),
                    new Vector3(37.5f, 0f, -8f)
                }, () =>
                {
                    truck.SetDocked(true);
                    GameEvents.RaiseToast("کامیون ارسال در بارانداز مستقر شد.");
                });
            }

            ShowQcChecklist();
        }

        void ShowQcChecklist()
        {
            string[] qs =
            {
                "تعداد کالاهای برداشته‌شده با سفارش مطابقت دارد؟",
                "بچ و تاریخ انقضای کالاها صحیح است؟",
                "آسیب فیزیکی روی بسته‌ها وجود ندارد؟"
            };
            int i = 0;
            void Ask()
            {
                if (i >= qs.Length)
                {
                    Step = 1;
                    ShowBoxQuiz();
                    return;
                }
                int idx = i;
                UIManager.Instance.ShowQuiz("کنترل نهایی — Final QC", TitleEn[4],
                    new List<string> { $"مورد {idx + 1} از {qs.Length}:", qs[idx] },
                    new[] { "بله، تأیید می‌شود", "خیر، مشکل دارد" }, 0, ok =>
                {
                    if (ok)
                    {
                        _correct++;
                        _objectives[0].Step();
                        i++;
                    }
                    else
                    {
                        _wrong++;
                        EducationService.Show(Feedback.Bad("Final Quality Check", "کنترل نهایی",
                            "اگر مشکلی وجود داشته باشد سفارش نباید ارسال شود. پس از بررسی و رفع، این مورد را تأیید کنید.",
                            "پیش از بسته‌بندی، هر سه تأیید تعداد/بچ/سلامت الزامی است."));
                    }
                    Ask();
                }, blocking: true);
            }
            Ask();
        }

        void ShowBoxQuiz()
        {
            UIManager.Instance.ShowQuiz("بسته‌بندی — Packing", TitleEn[4],
                new List<string>
                {
                    "محتوای سفارش: 5 واحد شیر + 6 واحد برنج (حجم متوسط)",
                    "کدام جعبه مناسب است؟ انتخاب بزرگ‌تر از نیاز هزینه و ضایعات می‌سازد."
                },
                new[] { "جعبه کوچک (20×20×15)", "جعبه متوسط (40×30×25)", "جعبه بزرگ (60×50×40)" },
                1, ok =>
            {
                if (ok) _correct++; else _wrong++;
                EducationService.Show(ok
                    ? Feedback.Good("Right-Sizing", "اندازه‌گیری بسته",
                        "جعبه متوسط متناسب با حجم کالاست: کاهش هزینه بسته‌بندی و ضایعات.",
                        "همیشه کوچک‌ترین جعبه‌ای را انتخاب کنید که کالا را محافظت می‌کند.")
                    : Feedback.Bad("Right-Sizing", "اندازه‌گیری بسته",
                        "جعبه بزرگ‌تر از نیاز = هزینه اضافی؛ جعبه کوچک‌تر = آسیب کالا.",
                        "Right-sizing یعنی بسته‌بندی متناسب با حجم واقعی کالا."));
                _objectives[1].Step();
                Step = 2;
                SetActions(new UIActionSpec("load_truck", "بارگیری کامیون", "Load Truck"));
            }, blocking: true);
        }

        // ==================================================================
        // World click routing (called by WorldInteractionSystem)
        // ==================================================================
        public bool TryHandleWorldClick(RaycastHit hit)
        {
            if (CurrentIndex < 0) return false;
            if (UIManager.Instance != null && UIManager.Instance.HasOpenModal) return true;

            // --- M01 ---
            if (CurrentIndex == 0)
            {
                if (Step == 1)
                {
                    var cargo = hit.collider.GetComponentInParent<IncomingCargo>();
                    if (cargo != null)
                    {
                        if (cargo.Unloaded || cargo.Unloading)
                        {
                            GameEvents.RaiseToast("این پالت در حال تخلیه یا قبلاً تخلیه شده است.");
                            return true;
                        }
                        StartCoroutine(UnloadCargo(cargo));
                        return true;
                    }
                }
                if (Step == 2)
                {
                    var item = hit.collider.GetComponentInParent<InspectionItem>();
                    if (item != null)
                    {
                        if (item.Inspected)
                        {
                            GameEvents.RaiseToast("این کالا قبلاً بازرسی شده است.");
                            return true;
                        }
                        AskInspection(item);
                        return true;
                    }
                }
                return false;
            }

            // --- M04 picking clicks (tap once to inspect batch dates, tap again or click button to confirm) ---
            if (CurrentIndex == 3 && ExpectsWorldClick)
            {
                if (ForkliftController.Instance != null && ForkliftController.Instance.Busy)
                {
                    GameEvents.RaiseToast("لیفتراک در حال انتقال است…");
                    return true;
                }

                var loc = hit.collider.GetComponentInParent<StorageLocation>();
                if (loc == null)
                {
                    GameEvents.RaiseToast("روی پالت کالای سفارش بزنید.");
                    return true;
                }

                string expectedItem = Step == 1 ? "milk" : Step == 2 ? "rice" : null;
                if (expectedItem == null) return false;

                if (loc.PrimaryItem != expectedItem || loc.Lots.All(l => l.Reserved))
                {
                    GameEvents.RaiseToast(expectedItem == "milk"
                        ? "این پالت شیر نیست — شیر در سردخانه (شمال‌شرق) است."
                        : "این پالت برنج نیست — برنج در قفسه بلند است.");
                    UIManager.Instance?.ShowLocationInfo(loc);
                    return true;
                }

                if (ReferenceEquals(_candidatePickLoc, loc))
                {
                    HandleBatchPick(loc, expectedItem);
                }
                else
                {
                    ClearCandidatePick();
                    _candidatePickLoc = loc;
                    _candidatePickItem = expectedItem;
                    _candidatePickLoc.SetHighlight(true);
                    UIManager.Instance?.ShowLocationInfo(loc);
                    AudioManager.I?.Play("select");
                    SetActions(new UIActionSpec("confirm_pick", "تأیید برداشت از این پالت", "Confirm Pick"));
                    GameEvents.RaiseToast("تاریخ بچ را در کارت اطلاعات سمت راست بررسی کنید، سپس تأیید برداشت را بزنید.");
                }
                return true;
            }

            return false;
        }

        void HandleBatchPick(StorageLocation loc, string itemId)
        {
            if (_order == null || loc == null) return;
            ClearCandidatePick();
            SetActions();

            int day = GameManager.Instance.Day;
            bool ok = OrderManager.Instance.TryPickLine(_order, itemId, loc.Id, day, out int got);
            if (!ok)
            {
                AudioManager.I?.Play("error");
                var cands = InventoryManager.Instance.Lots
                    .Where(l => !l.Reserved && l.ItemId == itemId && l.Qty > 0)
                    .OrderBy(l => itemId == "milk" ? l.ExpiryDay : l.ReceivedDay)
                    .ToList();
                if (cands.Count > 0)
                {
                    var b = cands[0];
                    string key = itemId == "milk" ? $"انقضا: روز {b.ExpiryDay}" : $"ورود: روز {b.ReceivedDay}";
                    GameEvents.RaiseToast($"راهنما — زودترین {key} (لوت {b.LotId}) پاسخ صحیح است.");
                }
                return;
            }

            AudioManager.I?.Play("success");
            loc.RefreshVisual();

            void AdvanceAfterPick()
            {
                if (itemId == "milk")
                {
                    _objectives[1].Step();
                    Step = 2;
                    ExpectsWorldClick = true;
                    GameEvents.RaiseToast("FEFO انجام شد — حالا پالت برنج را با FIFO انتخاب و تأیید کنید.");
                }
                else
                {
                    _objectives[2].Step();
                    Step = 3;
                    ExpectsWorldClick = false;
                    SetActions(new UIActionSpec("handover", "تحویل به بسته‌بندی", "Hand-over"));
                    GameEvents.RaiseToast("هر دو ردیف برداشت شد — تحویل به بسته‌بندی را تأیید کنید.");
                }
            }

            var dst = WarehouseManager.Instance.ByZone(Zone.Packing).FirstOrDefault(l => !l.Occupied);
            if (dst == null)
            {
                AdvanceAfterPick();
                return;
            }

            ExpectsWorldClick = false;
            var def = ItemCatalog.Get(itemId);
            Color crateColor = def != null ? def.Color : new Color(0.75f, 0.6f, 0.4f);
            ForkliftController.Instance.DeliverVisual(loc, dst, crateColor, () =>
            {
                InventoryManager.Instance?.AddLot(itemId, dst.Id, got, day, reserved: true);
                dst.RefreshVisual();
                AdvanceAfterPick();
            });
        }

        IEnumerator UnloadCargo(IncomingCargo cargo)
        {
            var slot = WarehouseManager.Instance.Find(cargo.TargetSlotId);
            if (slot == null) yield break;
            cargo.Unloading = true;

            var start = cargo.transform.position;
            var end = new Vector3(slot.transform.position.x, 0f, slot.transform.position.z);
            float t = 0f;
            while (t < 1f)
            {
                float dt = GameManager.SimDeltaTime;
                if (dt <= 0f) { yield return null; continue; }
                t += dt / 1.1f;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
                cargo.transform.position = Vector3.Lerp(start, end, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.6f;
                yield return null;
            }
            cargo.transform.position = end;
            cargo.MarkUnloaded();
            AudioManager.I?.Play("place");
            _objectives[0].Step();

            if (_cargo.All(c => c == null || c.Unloaded))
            {
                Step = 2;
                ExpectsWorldClick = true;
                SpawnInspectionItems();
                GameEvents.RaiseToast("6 کالا روی میز کنترل کیفیت است — بسته‌های دارای نوار قرمز/کج‌شده معیوب هستند. روی هر کدام بزنید.");
            }
        }

        void SpawnInspectionItems()
        {
            foreach (var old in _inspect) if (old != null) Destroy(old.gameObject);
            _inspect.Clear();

            string[] items = { "rice", "milk", "oil", "tea", "sugar", "yogurt" };
            bool[] defective = { false, true, false, false, true, false };
            string[] cluesFa =
            {
                "گزارش ظاهری: پلمپ سالم، وزن و تعداد مطابق بارنامه.",
                "گزارش ظاهری: نوار قرمز آسیب روی کارتن، بدنه کج و نشتی جزئی!",
                "گزارش ظاهری: کارتن تمیز، تاریخ تولید معتبر و بدون ضربه.",
                "گزارش ظاهری: بسته‌بندی وکیوم سالم و برچسب بچ خواناست.",
                "گزارش ظاهری: پارگی گوشه کارتن، نوار هشدار قرمز و کسر 2 بسته!",
                "گزارش ظاهری: زنجیره سرد حفظ شده، پلمپ و تاریخ انقضا صحیح."
            };
            float[] z = { -2f, 3f, 8f };
            for (int i = 0; i < 6; i++)
            {
                int table = i / 2;
                int slot = i % 2;
                var go = new GameObject($"qc{i}");
                go.transform.SetParent(WarehouseManager.Instance.transform, false);
                go.transform.position = new Vector3(
                    Layout.QcTableX + (slot == 0 ? -0.6f : 0.6f),
                    0.98f,
                    z[table] + (slot == 0 ? -0.25f : 0.25f));
                var comp = go.AddComponent<InspectionItem>();
                comp.Setup(items[i], defective[i], table, cluesFa[i]);
                _inspect.Add(comp);
            }
        }

        void AskInspection(InspectionItem item)
        {
            var def = ItemCatalog.Get(item.ItemId);
            string name = def != null ? def.NameFa : item.ItemId;
            int correctIdx = item.Defective ? 1 : 0;

            UIManager.Instance.ShowQuiz("بازرسی کیفیت — QC", TitleEn[0],
                new List<string>
                {
                    $"کالای روی میز: {name}",
                    item.ClueFa,
                    "نتیجه بازرسی را ثبت کنید:"
                },
                new[] { "سالم است (تأیید)", "مغایرت دارد (ثبت خرابی)" }, correctIdx, correct =>
            {
                item.MarkInspected(correct);
                InventoryManager.Instance?.RecordAudit(correct);
                if (correct)
                {
                    _correct++;
                    EducationService.Show(Feedback.Good("Incoming Quality Inspection", "بازرسی ورودی",
                        $"کالای «{name}» به‌درستی تشخیص داده شد. بازرسی ورودی از ورود کالای معیوب جلوگیری می‌کند.",
                        "نمونه‌گیری بر اساس AQL و ثبت مغایرت، دقت موجودی را بالا نگه می‌دارد."));
                }
                else
                {
                    _wrong++;
                    EconomyManager.Instance?.WrongInspection();
                    EducationService.Show(Feedback.Bad("Incoming Quality Inspection", "بازرسی ورودی",
                        item.Defective
                            ? "این کالا معیوب بود و باید رد می‌شد. ثبت مغایرت (Discrepancy) قبل از قفسه‌گذاری الزامی است."
                            : "این کالا سالم بود؛ اعلام خرابی اشتباه بود و دقت موجودی افت کرد.",
                        "دقت موجودی (Inventory Accuracy) با خطای بازرسی مستقیماً کاهش می‌یابد."));
                }
                _objectives[1].Step();
                if (_objectives[1].Done)
                {
                    Step = 3;
                    ExpectsWorldClick = false;
                    SetActions(new UIActionSpec("register", "ثبت محموله در سیستم", "Register Receipt"));
                    GameEvents.RaiseToast("بازرسی کامل شد — دکمه «ثبت محموله در سیستم» را بزنید.");
                }
            }, blocking: true);
        }

        // ==================================================================
        // Action bar
        // ==================================================================
        public void OnAction(string id)
        {
            switch (id)
            {
                case "register": OnRegister(); break;
                case "eval_layout": OnEvalLayout(); break;
                case "place_po": OnPlacePO(); break;
                case "confirm_pick":
                    if (_candidatePickLoc != null && !string.IsNullOrEmpty(_candidatePickItem))
                        HandleBatchPick(_candidatePickLoc, _candidatePickItem);
                    break;
                case "handover": OnHandover(); break;
                case "load_truck": OnLoadTruck(); break;
                case "free_save": GameManager.Instance?.Save.SaveGame(); break;
            }
        }

        void OnRegister()
        {
            var inv = InventoryManager.Instance;
            var wh = WarehouseManager.Instance;
            int day = GameManager.Instance.Day;
            int registered = 0;
            foreach (var c in _cargo.Where(c => c != null && c.Unloaded))
            {
                inv.AddLot(c.ItemId, c.TargetSlotId, c.Qty, day);
                registered++;
            }
            CleanupM1Props();
            wh.RefreshAllVisuals();
            _objectives[2].Step();
            AudioManager.I?.Play("success");
            EducationService.Show(Feedback.Good("GRN — Goods Received Note", "رسید دریافت کالا",
                $"{registered} پالت با موفقیت در سیستم موجودی ثبت شد (SKU، تعداد، بچ و تاریخ).",
                "ثبت سریع و دقیق رسید، پایه دقت موجودی و ردیابی بچ است."));
            CompleteMission();
        }

        void OnEvalLayout()
        {
            var st = StorageManager.Instance;
            double imp = st.DistanceImprovementPct;
            int moves = st.MoveCount;
            _objectives[2].Step();
            _correct++;
            UIManager.Instance.ShowModal("ارزیابی جانمایی — Layout Review", "Layout Review",
                new List<string>
                {
                    $"تعداد انتقال‌های انجام‌شده: {moves}",
                    $"میانگین مسیر انتقال: {st.AvgMoveDistance:0.0} متر",
                    $"نسبت به مبنا ({StorageManager.BaselineAvgDistance:0} متر): {(imp >= 0 ? "+" : "")}{imp:0.0}%",
                    "",
                    "اصطلاح: Golden Zone — ناحیه بین کمر تا شانه که سریع‌ترین دسترسی برداشت را دارد.",
                    "کالاهای کلاس A باید نزدیک‌ترین مسیر را بگیرند تا مسیر برداشت و هزینه جابه‌جایی کم شود."
                },
                new List<UIButtonSpec>
                {
                    new UIButtonSpec("ادامه", "Continue", CompleteMission, true)
                }, blocking: true);
        }

        void OnPlacePO()
        {
            var inv = InventoryManager.Instance;
            int day = GameManager.Instance.Day;
            if (!inv.IsBelowReorderPoint("rice"))
            {
                _wrong++;
                EconomyManager.Instance?.ApplyCost("سفارش زودهنگام (انباشت)", 180);
                EducationService.Show(Feedback.Bad("Overstock", "انباشت موجودی",
                    "موجودی بالاتر از ROP است؛ سفارش در این حالت فقط هزینه نگهداری می‌افزاید.",
                    "سفارش خرید فقط در نقطه سفارش مجدد (یا پایین‌تر) منطقی است."));
                AudioManager.I?.Play("error");
                return;
            }
            int needed = inv.ReorderPoint("rice") - inv.OnHand("rice") + 6;
            int qty = Mathf.Clamp(Mathf.Max(inv.EOQ("rice"), needed), 12, 60);
            inv.PlacePurchaseOrder("rice", qty, day);
            _correct++;
            if (!_objectives[1].Done) _objectives[1].Step();
            AudioManager.I?.Play("success");
            EducationService.Show(Feedback.Good("EOQ — Economic Order Quantity", "تعداد اقتصادی سفارش",
                $"سفارش {qty} واحدی برنج ثبت شد. EOQ تعدادی است که مجموع هزینه سفارش و نگهداری را کمینه می‌کند.",
                "سفارش با زمان تأمین (Lead Time) همراه است — تا رسیدن کالا، تقاضا را پوشش دهید."));
            Step = 2;
            SetActions();
            GameEvents.RaiseToast("سرعت بازی را ×4 کنید تا سفارش خرید برسد…");
        }

        void OnHandover()
        {
            _objectives[3].Step();
            var st = StorageManager.Instance;
            EducationService.Show(Feedback.Good("Picking Efficiency", "بهره‌وری برداشت",
                $"بهره‌وری برداشت: {EconomyManager.Instance?.PickingEfficiency:0.0} واحد/ساعت — میانگین مسیر: {st?.AvgMoveDistance:0.0} متر.",
                "کوتاه‌کردن مسیر و افزایش چگالی برداشت، مستقیم به بهره‌وری انبار می‌انجامد."));
            CompleteMission();
        }

        void OnLoadTruck()
        {
            SetActions();
            StartCoroutine(LoadTruckRoutine());
        }

        IEnumerator LoadTruckRoutine()
        {
            var wh = WarehouseManager.Instance;
            var inv = InventoryManager.Instance;
            var packed = wh.ByZone(Zone.Packing).Where(l => l.Occupied).ToList();
            var staging = wh.ByZone(Zone.ShippingDock).Where(l => !l.Occupied).ToList();
            var fl = ForkliftController.Instance;
            var usedStaging = new List<StorageLocation>();

            if (packed.Count > 0)
            {
                for (int i = 0; i < packed.Count && i < staging.Count; i++)
                {
                    bool done = false;
                    fl.Transfer(packed[i], staging[i], ok => done = true);
                    while (!done) yield return null;
                    usedStaging.Add(staging[i]);
                }
            }
            else
            {
                var p0 = wh.ByZone(Zone.Packing).FirstOrDefault();
                var s0 = staging.FirstOrDefault();
                if (p0 != null && s0 != null)
                {
                    bool done = false;
                    fl.DeliverVisual(p0, s0, new Color(0.85f, 0.78f, 0.55f), () => done = true);
                    while (!done) yield return null;
                }
            }

            // Remove shipped outbound-reserved stock from staging
            foreach (var stLoc in usedStaging)
            {
                inv?.RemoveReservedAt(stLoc.Id);
                stLoc.RefreshVisual();
            }

            // truck departs
            var truck = wh.ShippingTruck;
            bool departed = false;
            truck.DriveTo(new[]
            {
                new Vector3(45f, 0f, -8f),
                new Vector3(54f, 0f, -8f),
                new Vector3(64f, 0f, -8f)
            }, () => departed = true);
            while (!departed) yield return null;
            truck.SetDocked(false);

            _objectives[2].Step();
            AudioManager.I?.Play("success");

            // ship the mission order → revenue
            if (_order != null) OrderManager.Instance?.Ship(_order, GameManager.Instance.Day);

            EducationService.Show(Feedback.Good("Order Fulfillment", "تأمین سفارش",
                "سفارش کامل ارسال شد: بارگیری و تأیید انجام شد و درآمد به حساب انبار اضافه شد.",
                "نرخ تأمین سفارش (Fill Rate) و رضایت مشتری دو شاخص کلیدی سلامت عملیات انبار هستند."));
            CompleteMission();
        }

        // ==================================================================
        // Generic world moves (Mission 02 progress)
        // ==================================================================
        public void NotifyLocationMove(StorageLocation src, StorageLocation dst)
        {
            if (CurrentIndex != 1 || _objectives.Count == 0) return;
            if (src.Zone != Zone.Storage || dst.Zone != Zone.HighRack) return;

            var lotKey = dst.Lots.FirstOrDefault()?.LotId ?? dst.Id;
            if (!_m2MovedLots.Add(lotKey))
            {
                GameEvents.RaiseToast("این پالت قبلاً شمارش شده — پالت دیگری از انبار کفی منتقل کنید.");
                return;
            }

            _objectives[0].Step();

            if (_objectives[0].Done && Step == 0)
            {
                Step = 1;
                GameEvents.RaiseToast("3 انتقال انجام شد — حالا به پرسش‌های تحلیل ABC پاسخ دهید.");
                StartAbcQuiz();
            }
        }

        // ==================================================================
        // Daily simulation hook
        // ==================================================================
        public void DailyTick(int day)
        {
            if (CurrentIndex == 2 && Step == 2)
            {
                var inv = InventoryManager.Instance;
                int onHand = inv.OnHand("rice");
                int rop = inv.ReorderPoint("rice");
                if (onHand <= 0 && !_stockoutSeen)
                {
                    _stockoutSeen = true;
                    EconomyManager.Instance.Stockout("برنج");
                }
                else if (onHand > 0)
                {
                    EconomyManager.Instance.ResetStockoutFlag();
                }

                bool hasRicePo = inv.PendingPOs.Any(p => p.ItemId == "rice");
                if (onHand >= rop && !hasRicePo)
                {
                    _objectives[2].Step();
                    CompleteMission();
                }
                else if (onHand < rop && !hasRicePo)
                {
                    // Guard against softlock if demand spike left stock below ROP after delivery.
                    SetActions(new UIActionSpec("place_po", "ثبت سفارش خرید مجدد", "Place Purchase Order"));
                    GameEvents.RaiseToast("موجودی هنوز زیر ROP است — یک سفارش خرید دیگر ثبت کنید.");
                }
            }
        }

        // ==================================================================
        // Completion + scoring
        // ==================================================================
        void CompleteMission()
        {
            ClearCandidatePick();
            SetActions();
            ExpectsWorldClick = false;
            BlockGenericMove = true;

            int score = Mathf.Clamp(100 - _wrong * 12 + (_correct > 0 ? 0 : -20), 10, 100);
            int idx = CurrentIndex;

            GameEvents.RaiseMission(new MissionStateChanged
            {
                missionIndex = idx,
                code = Code[idx],
                titleFa = TitleFa[idx],
                titleEn = TitleEn[idx],
                completed = true
            });

            var lines = new List<string>
            {
                $"پاسخ‌های صحیح: {_correct}",
                $"خطاها: {_wrong}",
                $"امتیاز: {score} / 100",
                ""
            };
            var gloss = EducationService.Glossary.Skip(Mathf.Max(0, EducationService.Glossary.Count - 3)).ToList();
            foreach (var g in gloss) lines.Add($"- {g.termFa} ({g.termEn})");

            if (idx == 4)
            {
                UIManager.Instance.ShowFinalReport(
                    EconomyManager.Instance.ReportSnapshot(),
                    EconomyManager.Instance.Grade(),
                    EducationService.Glossary,
                    () => { _pendingNext = -1; BeginAt(5); },
                    () => GameManager.Instance.RestartGame(),
                    blocking: true);
                return;
            }

            _pendingNext = idx + 1;
            UIManager.Instance.ShowMissionReport(Code[idx], TitleFa[idx], score, lines,
                () => { int n = _pendingNext; _pendingNext = -1; BeginAt(n); });
        }
    }
}
