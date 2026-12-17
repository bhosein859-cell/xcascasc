using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WarehouseTycoon.Core;
using WarehouseTycoon.Economy;
using WarehouseTycoon.Education;
using WarehouseTycoon.Warehouse;

namespace WarehouseTycoon.Inventory
{
    /// <summary>One physical batch of a SKU inside a storage location.</summary>
    [Serializable]
    public class StockLot
    {
        public string LotId;
        public string ItemId;
        public int Qty;
        public string LocationId;
        public int ReceivedDay;
        public int ExpiryDay;      // int.MaxValue for non-perishables
        public double UnitCost;
        public bool Reserved;      // picked for an outbound order (staged in packing/shipping)

        public bool Expired(int day) => ExpiryDay != int.MaxValue && day >= ExpiryDay;
        public int DaysLeft(int day) => ExpiryDay == int.MaxValue ? 9999 : Mathf.Max(0, ExpiryDay - day);
    }

    /// <summary>Purchase order in transit.</summary>
    [Serializable]
    public class PurchaseOrder
    {
        public string PoId;
        public string ItemId;
        public int Qty;
        public int OrderDay;
        public int ArriveDay;
    }

    /// <summary>
    /// Single source of truth for stock: lots, purchase orders, demand history,
    /// ABC-aware picking (FIFO / FEFO) and the educational inventory formulas.
    /// </summary>
    public class InventoryManager : MonoBehaviour
    {
        public static InventoryManager Instance { get; private set; }

        public List<StockLot> Lots = new List<StockLot>();
        public List<PurchaseOrder> PendingPOs = new List<PurchaseOrder>();

        readonly Dictionary<string, List<int>> _demandHistory = new Dictionary<string, List<int>>();
        readonly HashSet<string> _demandRecordedToday = new HashSet<string>();
        long _recordsChecked, _recordsWrong;

        int _lotSeq = 1;
        int _poSeq = 1;

        public void Initialize()
        {
            Instance = this;
            _demandHistory.Clear();
            _demandRecordedToday.Clear();
            foreach (var it in ItemCatalog.Items)
                _demandHistory[it.Id] = new List<int>();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SyncSequencesFromLoaded()
        {
            foreach (var l in Lots)
            {
                if (!string.IsNullOrEmpty(l.LotId) && l.LotId.StartsWith("L") &&
                    int.TryParse(l.LotId.Substring(1), out int n))
                    _lotSeq = Math.Max(_lotSeq, n + 1);
            }
            foreach (var p in PendingPOs)
            {
                if (!string.IsNullOrEmpty(p.PoId) && p.PoId.StartsWith("PO") &&
                    int.TryParse(p.PoId.Substring(2), out int n))
                    _poSeq = Math.Max(_poSeq, n + 1);
            }
        }

        // ------------------------------------------------------------------
        // Queries
        // ------------------------------------------------------------------
        public int OnHand(string itemId)
        {
            int t = 0;
            foreach (var l in Lots) if (!l.Reserved && l.ItemId == itemId) t += l.Qty;
            return t;
        }

        public List<StockLot> LotsAt(string locationId)
            => Lots.Where(l => l.LocationId == locationId).ToList();

        public int TotalUnits => Lots.Where(l => !l.Reserved).Sum(l => l.Qty);

        public double InventoryValue => Lots.Where(l => !l.Reserved)
            .Sum(l => l.Qty * (ItemCatalog.Get(l.ItemId)?.UnitValue ?? 0.0));

        public int OccupiedLocations => Lots.Select(l => l.LocationId).Distinct().Count();

        public double Accuracy => EducationService.InventoryAccuracy(
            Math.Max(0L, _recordsChecked - _recordsWrong), _recordsChecked);

        public long AccuracyChecked
        {
            get => _recordsChecked;
            set => _recordsChecked = Math.Max(0L, value);
        }

        public long AccuracyWrong
        {
            get => _recordsWrong;
            set => _recordsWrong = Math.Max(0L, value);
        }

        public void RecordAudit(bool correct)
        {
            _recordsChecked++;
            if (!correct) _recordsWrong++;
            GameEvents.RaiseMetric("accuracy", Accuracy * 100.0);
        }

        // ------------------------------------------------------------------
        // Demand / formulas
        // ------------------------------------------------------------------
        public void RegisterDemand(string itemId, int qty)
        {
            if (qty <= 0) return;
            if (!_demandHistory.ContainsKey(itemId)) _demandHistory[itemId] = new List<int>();
            var h = _demandHistory[itemId];
            if (_demandRecordedToday.Add(itemId))
            {
                h.Add(qty);
                while (h.Count > GameConfig.DemandHistoryWindow) h.RemoveAt(0);
            }
            else if (h.Count > 0)
            {
                h[h.Count - 1] += qty;
            }
            else
            {
                h.Add(qty);
            }
        }

        public double AvgDailyDemand(string itemId)
        {
            if (!_demandHistory.TryGetValue(itemId, out var h) || h.Count == 0)
                return 4.0; // prior for first evaluation
            return h.Average();
        }

        public double DemandSigma(string itemId)
        {
            if (!_demandHistory.TryGetValue(itemId, out var h) || h.Count < 2) return 2.0;
            double avg = h.Average();
            double varr = h.Average(v => (v - avg) * (v - avg));
            return Math.Sqrt(varr);
        }

        public int LeadTime(string itemId) => ItemCatalog.Get(itemId)?.LeadTimeDays ?? GameConfig.DefaultLeadTimeDays;

        /// <summary>ROP = d̄ × L + z × σ × √L</summary>
        public int ReorderPoint(string itemId)
        {
            double d = AvgDailyDemand(itemId);
            int L = LeadTime(itemId);
            double ss = EducationService.SafetyStock(GameConfig.Z_SAFETY_95, DemandSigma(itemId), L);
            return EducationService.ReorderPoint(d, L, ss);
        }

        /// <summary>EOQ with annualised demand and a standard ordering cost.</summary>
        public int EOQ(string itemId)
        {
            double annual = AvgDailyDemand(itemId) * 365.0;
            return EducationService.EconomicOrderQuantity(annual, 320.0,
                (ItemCatalog.Get(itemId)?.UnitCost ?? 32.0) * 0.25);
        }

        public bool IsBelowReorderPoint(string itemId) => OnHand(itemId) < ReorderPoint(itemId);

        // ------------------------------------------------------------------
        // Mutations
        // ------------------------------------------------------------------
        public StockLot AddLot(string itemId, string locationId, int qty, int day, bool reserved = false)
        {
            var def = ItemCatalog.Get(itemId);
            int expiry = def != null && def.ShelfLifeDays > 0 ? day + def.ShelfLifeDays : int.MaxValue;
            var lot = new StockLot
            {
                LotId = $"L{_lotSeq++}",
                ItemId = itemId,
                Qty = qty,
                LocationId = locationId,
                ReceivedDay = day,
                ExpiryDay = expiry,
                UnitCost = def?.UnitCost ?? 10.0,
                Reserved = reserved
            };
            Lots.Add(lot);
            GameEvents.RaiseStock();
            return lot;
        }

        public void RemoveReservedAt(string locationId)
        {
            int removed = Lots.RemoveAll(l => l.LocationId == locationId && l.Reserved);
            if (removed > 0) GameEvents.RaiseStock();
        }

        /// <summary>Move every lot of a location to another location (drag & drop / forklift).</summary>
        public bool MoveLocation(string srcId, string dstId)
        {
            if (string.IsNullOrEmpty(srcId) || string.IsNullOrEmpty(dstId) || srcId == dstId) return false;
            var moved = Lots.Where(l => l.LocationId == srcId).ToList();
            if (moved.Count == 0) return false;

            var dstLots = LotsAt(dstId);
            if (dstLots.Count > 0 && dstLots[0].ItemId != moved[0].ItemId) return false; // one SKU per pallet position

            foreach (var l in moved) l.LocationId = dstId;
            GameEvents.RaiseStock();
            return true;
        }

        /// <summary>Pick for an order. strategy: "FIFO" (earliest receipt) or "FEFO" (earliest expiry).</summary>
        public List<StockLot> Pick(string itemId, int qty, string strategy, int day,
            out int picked, out bool partial, bool recordDemand = true, string preferredLocationId = null)
        {
            var candidates = Lots.Where(l => !l.Reserved && l.ItemId == itemId && l.Qty > 0).ToList();
            if (!string.IsNullOrEmpty(preferredLocationId))
            {
                candidates = candidates
                    .OrderByDescending(l => l.LocationId == preferredLocationId)
                    .ThenBy(l => strategy == "FEFO" ? l.ExpiryDay : l.ReceivedDay)
                    .ThenBy(l => strategy == "FEFO" ? l.ReceivedDay : l.ExpiryDay)
                    .ToList();
            }
            else
            {
                candidates = strategy == "FEFO"
                    ? candidates.OrderBy(l => l.ExpiryDay).ThenBy(l => l.ReceivedDay).ToList()
                    : candidates.OrderBy(l => l.ReceivedDay).ThenBy(l => l.ExpiryDay).ToList();
            }

            var result = new List<StockLot>();
            picked = 0;
            foreach (var lot in candidates)
            {
                if (picked >= qty) break;
                int take = Math.Min(lot.Qty, qty - picked);
                lot.Qty -= take;
                picked += take;
                result.Add(lot);
                if (recordDemand) RegisterDemand(itemId, take);
            }
            Lots.RemoveAll(l => l.Qty <= 0);
            partial = picked < qty;
            GameEvents.RaiseStock();
            return result;
        }

        public bool PlacePurchaseOrder(string itemId, int qty, int day)
        {
            var def = ItemCatalog.Get(itemId);
            if (def == null || qty <= 0) return false;
            int baseLead = def.LeadTimeDays > 0 ? def.LeadTimeDays : GameConfig.PurchaseOrderLeadTimeDays;
            int lead = Mathf.Max(1, Mathf.Min(baseLead, 3));   // snappy for gameplay, still SKU-aware
            PendingPOs.Add(new PurchaseOrder
            {
                PoId = $"PO{_poSeq++}",
                ItemId = itemId,
                Qty = qty,
                OrderDay = day,
                ArriveDay = day + lead
            });
            EconomyManager.Instance?.ApplyCost($"خرید {def.NameFa}", def.UnitCost * qty);
            GameEvents.RaiseStock();
            return true;
        }

        // ------------------------------------------------------------------
        // Daily simulation
        // ------------------------------------------------------------------
        public void DailyTick(int day)
        {
            // Expire perishables (skip outbound-reserved items already picked for shipping)
            var expired = Lots.Where(l => !l.Reserved && l.Expired(day) && l.Qty > 0).ToList();
            if (expired.Count > 0)
            {
                int units = expired.Sum(e => e.Qty);
                double value = expired.Sum(e => e.Qty * (ItemCatalog.Get(e.ItemId)?.UnitValue ?? 0.0));
                foreach (var e in expired) e.Qty = 0;
                Lots.RemoveAll(l => l.Qty <= 0);
                WarehouseManager.Instance?.RefreshAllVisuals();

                EconomyManager.Instance?.ApplyCost("انقضای کالا (Write-off)", value * GameConfig.WriteOffPenaltyPerUnit);
                EducationService.Show(Feedback.Bad(
                    "FEFO Violation / Expired Stock", "انقضای کالا",
                    $"{units} واحد کالا تاریخ انقضای آن گذشت و از موجودی حذف شد. رعایت FEFO چنین زیانی را حذف می‌کند.",
                    "برداشت را بر اساس نزدیک‌ترین تاریخ انقضا تنظیم کنید."));
                GameEvents.RaiseToast($"{units} واحد کالا منقضی شد!");
            }

            // Purchase order arrivals → free slot in Storage or HighRack (postpone if full)
            var arriving = PendingPOs.Where(p => p.ArriveDay <= day).ToList();
            foreach (var po in arriving)
            {
                var def = ItemCatalog.Get(po.ItemId);
                var loc = StorageManager.Instance?.FindFreeSlot(def);
                if (loc != null)
                {
                    PendingPOs.Remove(po);
                    AddLot(po.ItemId, loc.Id, po.Qty, day);
                    loc.RefreshVisual();
                    GameEvents.RaiseToast($"سفارش {po.PoId} رسید: {po.Qty} × {def?.NameFa ?? po.ItemId}");
                    EducationService.Show(Feedback.Good(
                        "Purchase Order Receipt", "رسید سفارش خرید",
                        $"سفارش خرید با {po.Qty} واحد به انبار رسید و در اسلات آزاد ثبت شد.",
                        "زمان‌بندی سفارش مجدد بر اساس ROP از کمبود و انباشت هم‌زمان جلوگیری می‌کند."));
                }
                else
                {
                    po.ArriveDay = day + 1;
                    GameEvents.RaiseToast($"ظرفیت انبار پر است — تحویل {po.PoId} به فردا موکول شد.");
                }
            }

            // Record 0 for SKUs that had no demand today, keeping the rolling average honest.
            foreach (var it in ItemCatalog.Items)
            {
                if (_demandRecordedToday.Contains(it.Id)) continue;
                if (!_demandHistory.ContainsKey(it.Id)) _demandHistory[it.Id] = new List<int>();
                var h = _demandHistory[it.Id];
                h.Add(0);
                while (h.Count > GameConfig.DemandHistoryWindow) h.RemoveAt(0);
            }
            _demandRecordedToday.Clear();

            GameEvents.RaiseStock();
        }

        // ------------------------------------------------------------------
        // Starter stock
        // ------------------------------------------------------------------
        public void SeedStarterStock()
        {
            int day = GameManager.Instance != null ? GameManager.Instance.Day : 1;
            void Seed(string item, float pref01, int qty)
            {
                var free = StorageManager.Instance?.FindFreeSlot(ItemCatalog.Get(item), pref01);
                if (free != null) AddLot(item, free.Id, qty, day);
            }

            // Spread across zones by ABC logic using normalized [0..1] preferences.
            Seed("rice", 0.0f, 40); Seed("oil", 0.05f, 30); Seed("sugar", 0.10f, 24); Seed("tea", 0.15f, 18);
            Seed("beverage", 0.20f, 26); Seed("detergent", 0.50f, 22);
            Seed("milk", 0.10f, 20); Seed("yogurt", 0.40f, 16); Seed("cheese", 0.70f, 12);
            Seed("batterycold", 0.90f, 8);
            Seed("towel", 0.85f, 14); Seed("lamp", 0.90f, 12); Seed("battery", 0.95f, 16);

            // Mission 02 requires moving >= 3 pallets from floor Storage to HighRack.
            EnsureFloorStorageMinimum(4, day);

            GameEvents.RaiseStock();
        }

        public void EnsureFloorStorageMinimum(int minPallets, int day)
        {
            var wh = WarehouseManager.Instance;
            if (wh == null) return;
            string[] extras = { "towel", "sugar", "beverage", "detergent" };
            int idx = 0;
            while (wh.Locations.Count(l => l.Zone == Zone.Storage && l.Occupied) < minPallets)
            {
                var loc = wh.Locations.FirstOrDefault(l => l.Zone == Zone.Storage && !l.Occupied);
                if (loc == null) break;
                AddLot(extras[idx % extras.Length], loc.Id, 14, day);
                loc.RefreshVisual();
                idx++;
            }
        }
    }
}
