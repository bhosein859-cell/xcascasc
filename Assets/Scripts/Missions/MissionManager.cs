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
                objectiveIndex = MissionManager.Instance != null ? MissionManager.Instance.CurrentObjectiveIndex : 0,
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
        public int CurrentObjectiveIndex { get; private set; }
        public int Step { get; private set; }
        public bool ExpectsWorldClick { get; private set; }
        public bool BlockGenericMove { get; private set; } = true;

        readonly List<Objective> _objectives = new List<Objective>();
        int _correct, _wrong;
        int _pendingNext = -1;

        // mission-local state
        readonly List<IncomingCargo> _cargo = new List<IncomingCargo>();
        readonly List<InspectionItem> _inspect = new List<InspectionItem>();
        CustomerOrder _order;
        int _quizIndex;
        bool _stockoutSeen;

        static readonly string[] Code = { "M01", "M02", "M03", "M04", "M05" };
        static readonly string[] TitleFa =
        {
            "دریافت و بازرسی محموله", "چیدمان انبار و تحلیل ABC", "مدیریت موجودی",
            "برداشت سفارش — FIFO / FEFO", "بسته‌بندی و ارسال"
        };
        static readonly string[] TitleEn =
        {
            "Receiving & Inspection", "Warehouse Layout & ABC", "Inventory Management",
            "Picking — FIFO / FEFO", "Packing & Dispatch"
        };

        public static string TitleFaFor(int i) => i >= 0 && i < TitleFa.Length ? TitleFa[i] : "";
        public static string TitleEnFor(int i) => i >= 0 && i < TitleEn.Length ? TitleEn[i] : "";

        public void Initialize() => Instance = this;
        void Awake() => Instance = this;

        // ==================================================================
        // Mission lifecycle
        // ==================================================================
        public void BeginAt(int index)
        {
            if (index > 4)
            {
                GameManager.Instance?.EnterFreePlay();
                SetActions(new UIActionSpec("free_save", "ذخیره بازی", "Save"));
                return;
            }

            CurrentIndex = index;
            Step = 0;
            _correct = 0;
            _wrong = 0;
            _objectives.Clear();
            _stockoutSeen = false;
            BlockGenericMove = true;
            ExpectsWorldClick = false;
            _order = null;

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

        Objective AddObjective(string fa, string en, int target)
        {
            var o = new Objective { DescFa = fa, DescEn = en, Target = target };
            _objectives.Add(o);
            CurrentObjectiveIndex = _objectives.Count - 1;
            GameEvents.RaiseObjective(new ObjectiveProgress
            {
                missionIndex = CurrentIndex,
                objectiveIndex = _objectives.Count - 1,
                current = 0,
                target = target,
                descFa = fa,
                descEn = en,
                done = false
            });
            return o;
        }

        void SetActions(params UIActionSpec[] specs)
            => GameEvents.RaiseActions(new List<UIActionSpec>(specs));

        // ==================================================================
        // Mission 01 — Receiving & Inspection
        // ==================================================================
        void StartM1()
        {
            var wh = WarehouseManager.Instance;
            AddObjective("۳ پالت را از کامیون تخلیه کنید", "Unload 3 pallets from the truck", 3);
            AddObjective("۶ کالا را بازرسی کیفی کنید", "Inspect 6 items at QC", 6);
            AddObjective("محموله را در سیستم ثبت کنید", "Register the receipt in the system", 1);

            // resumed game: cargo/inspection may already exist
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
                        SetActions(new UIActionSpec("register", "ثبت محموله در سیستم", "Register Receipt"));
                    }
                    else Step = 2;
                }
                else Step = 1;
                if (wh.ReceivingTruck.AtDock) return;
            }

            GameEvents.RaiseToast("کامیون در حال ورود به بارانداز است…");
            var truck = wh.ReceivingTruck;
            truck.LockYaw = true;
            truck.DriveTo(new[]
            {
                new Vector3(-46f, 0f, -3f),
                new Vector3(-40f, 0f, -3f),
                new Vector3(-37.5f, 0f, -3f)
            }, OnTruckDocked);
        }

        void RaiseObjectiveNow(int index, int current)
        {
            if (index >= _objectives.Count) return;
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

        void OnTruckDocked()
        {
            WarehouseManager.Instance.ReceivingTruck.SetDocked(true);
            if (_cargo.Count > 0) { if (Step == 0) Step = 1; return; }
            GameEvents.RaiseToast("کامیون رسید — روی پالت‌ها کلیک کنید تا تخلیه شوند.");
            string[] items = { "rice", "milk", "tea" };
            float[] doors = { -3f, 1f, 5f };
            string[] slots = { "rec_c0_r0", "rec_c0_r1", "rec_c0_r2" };
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject($"cargo{i}");
                go.transform.SetParent(WarehouseManager.Instance.transform, false);
                go.transform.position = new Vector3(-31.4f, 0f, doors[i]);
                var c = go.AddComponent<IncomingCargo>();
                c.Setup(items[i], 14);
                c.TargetSlotId = slots[i];
                _cargo.Add(c);
            }
            Step = 1;
        }

        // ==================================================================
        // Mission 02 — Layout & ABC
        // ==================================================================
        void StartM2()
        {
            BlockGenericMove = false;
            AddObjective("۳ پالت را از انبار کفی به قفسه بلند منتقل کنید", "Move 3 pallets from floor storage to high racks", 3);
            AddObjective("به ۳ پرسش تحلیل ABC پاسخ دهید", "Answer 3 ABC analysis questions", 3);
            AddObjective("جانمایی و مسیر برداشت را ارزیابی کنید", "Evaluate layout and pick path", 1);
            GameEvents.RaiseToast("با Drag & Drop (یا کلیک-کلیک) کالاها را به قفسه بلند منتقل کنید.");
            SetActions();
            Step = 0;
        }

        readonly string[] _quizQ =
        {
            "کدام کالا کلاس A است (پرفروش‌ترین با ارزش مصرفی بالا)؟",
            "کالاهای کلاس C باید کجا چیده شوند؟",
            "قانون پارتو (۸۰/۲۰) در تحلیل ABC یعنی چه؟"
        };
        readonly string[][] _quizOpts =
        {
            new[] { "حوله نخی", "چای بسته‌بندی‌شده", "لامپ LED" },
            new[] { "نزدیک‌ترین مسیر برداشت", "دورترین قفسه‌ها و کم‌ترین مسیر", "روی بارانداز دریافت" },
            new[] { "۸۰٪ ارزش مصرف از ۲۰٪ کالاها به دست می‌آید", "همه کالاها ارزش یکسانی دارند", "۲۰٪ ارزش از ۸۰٪ کالاها" }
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
                GameEvents.RaiseToast("جانمایی انجام شد — حالا مسیر برداشت را ارزیابی کنید.");
                return;
            }
            int i = _quizIndex;
            UIManager.Instance.ShowQuiz("تحلیل ABC", TitleEn[1],
                new List<string> { _quizQ[i] },
                _quizOpts[i], _quizAns[i], correct =>
            {
                if (correct) { _correct++; EducationService.Show(Feedback.Good("ABC Analysis", "تحلیل ABC",
                    EducationService.AbcExplanation("کالای انتخاب‌شده", i == 0 ? "A" : i == 1 ? "C" : "A"),
                    "سرمایه‌گذاری مدیریتی را متناسب با ارزش مصرف هر SKU متمرکز کنید.")); }
                else { _wrong++; EducationService.Show(Feedback.Bad("ABC Analysis", "تحلیل ABC",
                    "پاسخ نادرست — توضیح: " + (i == 1 ? "کالاهای C ارزش مصرفی پایینی دارند؛ دورترین جانمایی هزینه را حداقل می‌کند."
                        : "کالاهای A سهم ۸۰٪ ارزش مصرف را دارند و باید بهترین مسیر برداشت را بگیرند."),
                    "قانون ۸۰/۲۰ پایه تخصیص فضای انبار است.")); }
                _quizIndex++;
                _objectives[1].Step();
                if (_quizIndex < 3) ShowNextQuiz();
                else
                {
                    Step = 2;
                    SetActions(new UIActionSpec("eval_layout", "ارزیابی جانمایی", "Evaluate Layout"));
                    GameEvents.RaiseToast("جانمایی انجام شد — حالا مسیر برداشت را ارزیابی کنید.");
                }
            });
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
                inv.Pick("rice", onHand - dropTo, "FIFO", day, out _, out _);
                inv.RegisterDemand("rice", onHand - dropTo);
            }
            GameEvents.RaiseToast("سفارش عمده برنج ثبت شد — موجودی از نقطه سفارش پایین‌تر رفت!");
            EducationService.Show(Feedback.Info("Reorder Point (ROP)", "نقطه سفارش مجدد",
                "موجودی فعلی از ROP عبور کرده است. ROP = (میانگین تقاضای روزانه × زمان تأمین) + موجودی اطمینان.",
                "زیر ROP سفارش بدهید تا از کمبود جلوگیری شود؛ بالای ROP سفارش دادن باعث انباشت می‌شود."));

            AddObjective("نقطه سفارش (ROP) را محاسبه کنید", "Calculate the Reorder Point", 1);
            AddObjective("سفارش خرید را ثبت کنید", "Place the purchase order", 1);
            AddObjective("بدون کمبود، موجودی بهبود یابد", "Recover stock without a stockout", 1);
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
            int optB = correct + Mathf.Max(10, correct / 3);
            int optC = Mathf.Max(0, correct - Mathf.Max(10, correct / 3));
            var options = new[] { $"{correct}", $"{optB}", $"{optC}" };
            int ans = 0; // correct is index 0

            UIManager.Instance.ShowQuiz("مدیریت موجودی", TitleEn[2],
                new List<string>
                {
                    $"میانگین تقاضای روزانه برنج: {d:0.#} واحد",
                    $"زمان تأمین (Lead Time): {L} روز",
                    $"موجودی اطمینان (Safety Stock): {ss:0.#} واحد",
                    "فرمول: ROP = d̄ × L + SS"
                },
                options, ans, ok =>
            {
                if (ok) { _correct++; }
                else { _wrong++; }
                EducationService.Show(ok
                    ? Feedback.Good("Reorder Point (ROP)", "نقطه سفارش مجدد",
                        $"پاسخ صحیح: {correct} = ({d:0.#} × {L}) + {ss:0.#}. در این نقطه سفارش خرید باید ثبت شود.",
                        "ROP با تقاضا و زمان تأمین سنجیده می‌شود، نه با احساس.")
                    : Feedback.Bad("Reorder Point (ROP)", "نقطه سفارش مجدد",
                        $"پاسخ صحیح {correct} بود: ROP = d̄ × L + SS. سفارش در نقطه اشتباه یا کمبود می‌دهد یا انباشت.",
                        "فرمول را با اعداد بالا دوباره حساب کنید."));
                var o = _objectives[0];
                o.Step();
                Step = 1;
                SetActions(new UIActionSpec("place_po", "ثبت سفارش خرید", "Place Purchase Order"));
            });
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

            // derive resume state from order lines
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
                GameEvents.RaiseToast("برنج را با روش FIFO بردارید.");
            }
            else
            {
                Step = 1;
                ExpectsWorldClick = true;
                GameEvents.RaiseToast("روی پالت شیر بزنید تا بر اساس FEFO برداشته شود.");
            }
        }

        // ==================================================================
        // Mission 05 — Packing & Dispatch
        // ==================================================================
        void StartM5()
        {
            BlockGenericMove = true;
            AddObjective("کنترل نهایی سفارش را انجام دهید", "Run the final QC checklist", 3);
            AddObjective("جعبه مناسب را انتخاب کنید", "Choose the right box size", 1);
            AddObjective("کامیون را بارگیری و ارسال کنید", "Load the truck and dispatch", 1);
            Step = 0;
            SetActions();

            // shipping truck docks at door -8 (skip if already docked on resume)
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
                    GameEvents.RaiseToast("کامیون ارسال در بارانداز است — کنترل نهایی را شروع کنید.");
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
                    new List<string> { qs[idx] },
                    new[] { "بله، تأیید می‌شود", "خیر، مشکل دارد" }, 0, ok =>
                {
                    if (ok) { _correct++; _objectives[0].Step(); }
                    else
                    {
                        _wrong++;
                        EducationService.Show(Feedback.Bad("Final Quality Check", "کنترل نهایی",
                            "پاسخ «خیر» یعنی سفارش نباید ارسال شود؛ ایراد باید ثبت و اصلاح شود.",
                            "پیش از بسته‌بندی، سه تأیید تعداد/بچ/سلامت الزامی است."));
                    }
                    i++;
                    Ask();
                });
            }
            Ask();
        }

        void ShowBoxQuiz()
        {
            UIManager.Instance.ShowQuiz("بسته‌بندی — Packing", TitleEn[4],
                new List<string>
                {
                    "محتوای سفارش: ۵ واحد شیر + ۶ واحد برنج (حجم تقریبی متوسط)",
                    "کدام جعبه مناسب است؟ انتخاب بزرگ‌تر از نیاز، هزینه و زباله می‌سازد."
                },
                new[] { "جعبه کوچک (۲۰×۲۰×۱۵)", "جعبه متوسط (۴۰×۳۰×۲۵)", "جعبه بزرگ (۶۰×۵۰×۴۰)" },
                1, ok =>
            {
                if (ok) _correct++; else _wrong++;
                EducationService.Show(ok
                    ? Feedback.Good("Right-Sizing", "اندازه‌گیری بسته",
                        "جعبه متوسط متناسب با حجم کالاست: کاهش هزینه بسته‌بندی و ضایعات.",
                        "همیشه کوچک‌ترین جعبه‌ای را انتخاب کنید که کالا را محافظت می‌کند.")
                    : Feedback.Bad("Right-Sizing", "اندازه‌گیری بسته",
                        "جعبه بزرگ‌تر از نیاز = هزینه اضافی و پرکردن فضای کامیون؛ جعبه کوچک‌تر = آسیب کالا.",
                        "Right-sizing یعنی بسته‌بندی متناسب با حجم واقعی کالا."));
                _objectives[1].Step();
                Step = 2;
                SetActions(new UIActionSpec("load_truck", "بارگیری کامیون", "Load Truck"));
            });
        }

        // ==================================================================
        // World click routing (called by WorldInteractionSystem)
        // ==================================================================
        public bool TryHandleWorldClick(RaycastHit hit)
        {
            if (CurrentIndex < 0) return false;

            // --- M01 ---
            if (CurrentIndex == 0)
            {
                if (Step == 1)
                {
                    var cargo = hit.collider.GetComponentInParent<IncomingCargo>();
                    if (cargo != null)
                    {
                        if (cargo.Unloaded) { GameEvents.RaiseToast("این پالت قبلاً تخلیه شده."); return true; }
                        StartCoroutine(UnloadCargo(cargo));
                        return true;
                    }
                }
                if (Step == 2)
                {
                    var item = hit.collider.GetComponentInParent<InspectionItem>();
                    if (item != null)
                    {
                        if (item.Inspected) { GameEvents.RaiseToast("این کالا قبلاً بازرسی شده."); return true; }
                        AskInspection(item);
                        return true;
                    }
                }
                return false;
            }

            // --- M04 picking clicks ---
            if (CurrentIndex == 3 && ExpectsWorldClick)
            {
                var loc = hit.collider.GetComponentInParent<StorageLocation>();
                if (loc == null)
                {
                    GameEvents.RaiseToast("روی پالت کالای سفارش بزنید.");
                    return true;
                }
                if (Step == 1)
                {
                    if (loc.PrimaryItem != "milk")
                    {
                        GameEvents.RaiseToast("این پالت شیر نیست — شیر در سردخانه است.");
                        return true;
                    }
                    HandleBatchPick(loc, "milk");
                    return true;
                }
                if (Step == 2)
                {
                    if (loc.PrimaryItem != "rice")
                    {
                        GameEvents.RaiseToast("این پالت برنج نیست — برنج در قفسه بلند است.");
                        return true;
                    }
                    HandleBatchPick(loc, "rice");
                    return true;
                }
                return false;
            }

            return false;
        }

        void HandleBatchPick(StorageLocation loc, string itemId)
        {
            if (_order == null) return;
            var day = GameManager.Instance.Day;
            bool ok = OrderManager.Instance.TryPickLine(_order, itemId, loc.Id, day);
            if (!ok)
            {
                AudioManager.I?.Play("error");
                // educational hint after a wrong pick: reveal how to compare the batches
                var cands = InventoryManager.Instance.Lots
                    .Where(l => l.ItemId == itemId && l.Qty > 0)
                    .OrderBy(l => itemId == "milk" ? l.ExpiryDay : l.ReceivedDay)
                    .ToList();
                if (cands.Count > 0)
                {
                    var b = cands[0];
                    string key = itemId == "milk" ? $"انقضا: روز {b.ExpiryDay}" : $"ورود: روز {b.ReceivedDay}";
                    GameEvents.RaiseToast($"راهنما — زودترین {key} (لوت {b.LotId}) پاسخ صحیح است.");
                }
                return;   // penalty already shown
            }
            AudioManager.I?.Play("success");

            var dst = WarehouseManager.Instance.ByZone(Zone.Packing).FirstOrDefault(l => !l.Occupied);
            if (dst == null) { GameEvents.RaiseToast("ظرفیت میز بسته‌بندی پر است."); return; }

            ForkliftController.Instance.Transfer(loc, dst, moved =>
            {
                if (!moved) return;
                if (itemId == "milk")
                {
                    _objectives[1].Step();
                    Step = 2;
                    GameEvents.RaiseToast("FEFO انجام شد — حالا برنج را با FIFO بردارید.");
                }
                else
                {
                    _objectives[2].Step();
                    Step = 3;
                    ExpectsWorldClick = false;
                    SetActions(new UIActionSpec("handover", "تحویل به بسته‌بندی", "Hand-over"));
                    GameEvents.RaiseToast("هر دو ردیف برداشت شد — تحویل را تأیید کنید.");
                }
            });
        }

        IEnumerator UnloadCargo(IncomingCargo cargo)
        {
            var slot = WarehouseManager.Instance.Find(cargo.TargetSlotId);
            if (slot == null) yield break;
            var start = cargo.transform.position;
            var end = new Vector3(slot.Access.x, 0f, slot.Access.z);
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / 1.1f;
                float e = Mathf.SmoothStep(0f, 1f, t);
                cargo.transform.position = Vector3.Lerp(start, end, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.6f;
                yield return null;
            }
            cargo.transform.position = end;
            cargo.MarkUnloaded();
            AudioManager.I?.Play("place");
            _objectives[0].Step();
            if (_cargo.All(c => c.Unloaded))
            {
                Step = 2;
                SpawnInspectionItems();
                GameEvents.RaiseToast("۶ کالا روی میز کنترل کیفیت — روی هر کدام بزنید و سلامت/مغایرت را ثبت کنید.");
            }
        }

        void SpawnInspectionItems()
        {
            string[] items = { "rice", "milk", "oil", "tea", "sugar", "yogurt" };
            bool[] defective = { false, true, false, false, true, false };   // milk + sugar damaged
            float[] z = { -2f, 3f, 8f };
            for (int i = 0; i < 6; i++)
            {
                int table = i / 2;
                int slot = i % 2;
                var go = new GameObject($"qc{i}");
                go.transform.SetParent(WarehouseManager.Instance.transform, false);
                go.transform.position = new Vector3(Layout.QcTableX + (slot == 0 ? -0.6f : 0.6f), 0.98f, z[table] + (slot == 0 ? -0.3f : 0.3f));
                var comp = go.AddComponent<InspectionItem>();
                comp.Setup(items[i], defective[i], table);
                _inspect.Add(comp);
            }
        }

        void AskInspection(InspectionItem item)
        {
            var def = ItemCatalog.Get(item.ItemId);
            string name = def != null ? def.NameFa : item.ItemId;
            UIManager.Instance.ShowQuiz("بازرسی کیفیت — QC", TitleEn[0],
                new List<string> { $"کالای روی میز: {name}", "وضعیت ظاهری و اسناد را بررسی کنید:" },
                new[] { "سالم است (تأیید)", "مغایرت دارد (ثبت خرابی)" }, 0, saidHealthy =>
            {
                bool correct = saidHealthy == !item.Defective;
                item.MarkInspected(correct);
                if (correct)
                {
                    _correct++;
                    _objectives[1].Step();
                    AudioManager.I?.Play("success");
                    EducationService.Show(Feedback.Good("Incoming Quality Inspection", "بازرسی ورودی",
                        $"کالای «{name}» به‌درستی تشخیص داده شد. بازرسی ورودی از ورود کالای معیوب به چرخه موجودی جلوگیری می‌کند.",
                        "نمونه‌گیری بر اساس AQL و ثبت مغایرت، دقت موجودی را بالا نگه می‌دارد."));
                }
                else
                {
                    _wrong++;
                    EconomyManager.Instance?.WrongInspection();
                    _objectives[1].Step();
                    AudioManager.I?.Play("error");
                    EducationService.Show(Feedback.Bad("Incoming Quality Inspection", "بازرسی ورودی",
                        item.Defective
                            ? $"این کالا مغایرت داشت و رد شد. ثبت مغایرت (Discrepancy) قبل از قفسه‌گذاری الزامی است."
                            : $"این کالا سالم بود؛ اعلام خرابی اشتباه بود و دقت موجودی افت کرد.",
                        "دقت موجودی (Inventory Accuracy) با خطای بازرسی مستقیماً کاهش می‌یابد."));
                }
                if (_objectives[1].Done)
                {
                    Step = 3;
                    ExpectsWorldClick = false;
                    SetActions(new UIActionSpec("register", "ثبت محموله در سیستم", "Register Receipt"));
                    GameEvents.RaiseToast("بازرسی کامل — محموله را در سیستم ثبت کنید.");
                }
            });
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
            foreach (var c in _cargo.Where(c => c.Unloaded))
            {
                inv.AddLot(c.ItemId, c.TargetSlotId, c.Qty, day);
                registered++;
                Destroy(c.gameObject);
            }
            _cargo.Clear();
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
            _objectives[2]?.Step();
            _correct++;
            UIManager.Instance.ShowModal("ارزیابی جانمایی — Layout Review", "Layout Review",
                new List<string>
                {
                    $"تعداد انتقال‌های انجام‌شده: {moves}",
                    $"میانگین مسیر انتقال: {st.AvgMoveDistance:0.0} متر",
                    $"نسبت به مبنا ({StorageManager.BaselineAvgDistance:0} متر): {(imp >= 0 ? "+" : "")}{imp:0.0}٪",
                    "",
                    "اصطلاح: Golden Zone — ناحیه بین کمر تا شانه که سریع‌ترین دسترسی برداشت را دارد.",
                    "کالاهای کلاس A باید نزدیک‌ترین مسیر را بگیرند تا مسیر برداشت و هزینه جابه‌جایی کم شود."
                },
                new List<UIButtonSpec>
                {
                    new UIButtonSpec("ادامه", "Continue", () => CompleteMission(), true)
                });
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
            int qty = Mathf.Clamp(inv.EOQ("rice"), 12, 40);
            inv.PlacePurchaseOrder("rice", qty, day);
            _correct++;
            _objectives[1].Step();
            AudioManager.I?.Play("success");
            EducationService.Show(Feedback.Good("EOQ — Economic Order Quantity", "تعداد اقتصادی سفارش",
                $"سفارش {qty} واحدی برنج ثبت شد. EOQ = √(2DS/H) تعدادی است که مجموع هزینه سفارش و نگهداری را کمینه می‌کند.",
                "سفارش با تأخیر تأمین (Lead Time) همراه است — تا رسیدن کالا، تقاضا را پوشش دهید."));
            Step = 2;
            SetActions();
            GameEvents.RaiseToast("سرعت بازی را ×۴ کنید تا سفارش برسد…");
        }

        void OnHandover()
        {
            _objectives[3].Step();
            var inv = InventoryManager.Instance;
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
            var packed = wh.ByZone(Zone.Packing).Where(l => l.Occupied).ToList();
            var staging = wh.ByZone(Zone.ShippingDock).Where(l => !l.Occupied).ToList();
            var fl = ForkliftController.Instance;

            for (int i = 0; i < packed.Count && i < staging.Count; i++)
            {
                bool done = false;
                fl.Transfer(packed[i], staging[i], ok => done = true);
                while (!done) yield return null;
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
            if (_order != null) OrderManager.Instance.Ship(_order, GameManager.Instance.Day);

            EducationService.Show(Feedback.Good("Order Fulfillment", "تأمین سفارش",
                "سفارش کامل ارسال شد: رسید، بارگیری و تأیید انجام شد. درآمد به حساب انبار اضافه شد.",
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

            _objectives[0].Step();
            AudioManager.I?.Play("objective");

            if (_objectives[0].Done && Step == 0)
            {
                Step = 1;
                GameEvents.RaiseToast("۳ انتقال انجام شد — حالا تحلیل ABC را پاسخ دهید.");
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
                if (onHand >= rop && inv.PendingPOs.Count == 0)
                {
                    _objectives[2].Step();
                    CompleteMission();
                }
            }
        }

        // ==================================================================
        // Completion + scoring
        // ==================================================================
        void CompleteMission()
        {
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
            foreach (var g in gloss) lines.Add($"• {g.termFa} ({g.termEn})");

            if (idx == 4)
            {
                // final report instead of next-mission card
                UIManager.Instance.ShowFinalReport(
                    EconomyManager.Instance.ReportSnapshot(),
                    EconomyManager.Instance.Grade(),
                    EducationService.Glossary,
                    () => { _pendingNext = -1; GameManager.Instance.EnterFreePlay(); SetActions(new UIActionSpec("free_save", "ذخیره بازی", "Save")); },
                    () => GameManager.Instance.RestartGame());
                return;
            }

            _pendingNext = idx + 1;
            UIManager.Instance.ShowMissionReport(Code[idx], TitleFa[idx], score, lines,
                () => { int n = _pendingNext; _pendingNext = -1; BeginAt(n); });
        }
    }
}
