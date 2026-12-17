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
        long _recordsChecked, _recordsWrong;

        int _lotSeq = 1;
        int _poSeq = 1;

        public void Initialize()
        {
            Instance = this;
            foreach (var it in ItemCatalog.Items)
                _demandHistory[it.Id] = new List<int>();
        }

        // ------------------------------------------------------------------
        // Queries
        // ------------------------------------------------------------------
        public int OnHand(string itemId)
        {
            int t = 0;
            foreach (var l in Lots) if (l.ItemId == itemId) t += l.Qty;
            return t;
        }

        public List<StockLot> LotsAt(string locationId)
            => Lots.Where(l => l.LocationId == locationId).ToList();

        public int TotalUnits => Lots.Sum(l => l.Qty);

        public double InventoryValue => Lots.Sum(l => l.Qty * ItemCatalog.Get(l.ItemId)?.UnitValue ?? 0);

        public int OccupiedLocations => Lots.Select(l => l.LocationId).Distinct().Count();

        public double Accuracy => EducationService.InventoryAccuracy(
            Math.Max(0, _recordsChecked - _recordsWrong), Math.Max(1, _recordsChecked));

        public int AccuracyChecked
        {
            get => _recordsChecked;
            set => _recordsChecked = value;
        }

        public int AccuracyWrong
        {
            get => _recordsWrong;
            set => _recordsWrong = value;
        }

        public void RecordAudit(bool correct)
        {
            _recordsChecked++;
            if (!correct) _recordsWrong++;
        }

        // ------------------------------------------------------------------
        // Demand / formulas
        // ------------------------------------------------------------------
        public void RegisterDemand(string itemId, int qty)
        {
            if (!_demandHistory.ContainsKey(itemId)) _demandHistory[itemId] = new List<int>();
            var h = _demandHistory[itemId];
            h.Add(qty);
            while (h.Count > GameConfig.DemandHistoryWindow) h.RemoveAt(0);
        }

        public double AvgDailyDemand(string itemId)
        {
            if (!_demandHistory.TryGetValue(itemId, out var h) || h.Count == 0)
                return 4; // prior for first evaluation
            return h.Average();
        }

        public double DemandSigma(string itemId)
        {
            if (!_demandHistory.TryGetValue(itemId, out var h) || h.Count < 2) return 2;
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
            double annual = AvgDailyDemand(itemId) * 365;
            return EducationService.EconomicOrderQuantity(annual, 320.0, ItemCatalog.Get(itemId)?.UnitCost * 0.25 ?? 8.0);
        }

        public bool IsBelowReorderPoint(string itemId) => OnHand(itemId) < ReorderPoint(itemId);

        // ------------------------------------------------------------------
        // Mutations
        // ------------------------------------------------------------------
        public StockLot AddLot(string itemId, string locationId, int qty, int day)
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
                UnitCost = def?.UnitCost ?? 10
            };
            Lots.Add(lot);
            GameEvents.RaiseStock();
            return lot;
        }

        /// <summary>Move every lot of a location to another location (drag & drop / forklift).</summary>
        public bool MoveLocation(string srcId, string dstId)
        {
            var moved = Lots.Where(l => l.LocationId == srcId).ToList();
            if (moved.Count == 0) return false;

            var dstLots = LotsAt(dstId);
            if (dstLots.Count > 0 && dstLots[0].ItemId != moved[0].ItemId) return false; // one SKU per pallet position

            foreach (var l in moved) l.LocationId = dstId;
            GameEvents.RaiseStock();
            return true;
        }

        /// <summary>Pick for an order. strategy: "FIFO" (earliest receipt) or "FEFO" (earliest expiry).</summary>
        public List<StockLot> Pick(string itemId, int qty, string strategy, int day, out int picked, out bool partial)
        {
            var candidates = Lots.Where(l => l.ItemId == itemId && l.Qty > 0).ToList();
            candidates = strategy == "FEFO"
                ? candidates.OrderBy(l => l.ExpiryDay).ThenBy(l => l.ReceivedDay).ToList()
                : candidates.OrderBy(l => l.ReceivedDay).ThenBy(l => l.ExpiryDay).ToList();

            var result = new List<StockLot>();
            picked = 0;
            foreach (var lot in candidates)
            {
                if (picked >= qty) break;
                int take = Math.Min(lot.Qty, qty - picked);
                lot.Qty -= take;
                picked += take;
                result.Add(lot);
                RegisterDemand(itemId, take);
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
            GameEvents.RaiseStock();
            return true;
        }

        // ------------------------------------------------------------------
        // Daily simulation
        // ------------------------------------------------------------------
        public void DailyTick(int day)
        {
            // Expire perishables
            var expired = Lots.Where(l => l.Expired(day) && l.Qty > 0).ToList();
            if (expired.Count > 0)
            {
                int units = expired.Sum(e => e.Qty);
                double value = expired.Sum(e => e.Qty * (ItemCatalog.Get(e.ItemId)?.UnitValue ?? 0));
                Lots.RemoveAll(l => l.Qty <= 0);
                foreach (var e in expired) e.Qty = 0;
                Lots.RemoveAll(l => l.Qty <= 0);

                EconomyManager.Instance?.ApplyCost("انقضای کالا (Write-off)", value * GameConfig.WriteOffPenaltyPerUnit);
                EducationService.Show(Feedback.Bad(
                    "FEFO Violation / Expired Stock", "انقضای کالا",
                    $"{units} واحد کالا تاریخ انقضای آن گذشت و از موجودی حذف شد. رعایت FEFO (First-Expired-First-Out) چنین زیانی را حذف می‌کند.",
                    "برداشت را بر اساس نزدیک‌ترین تاریخ انقضا تنظیم کنید."));
                GameEvents.RaiseToast($"{units} واحد کالا منقضی شد!");
            }

            // Purchase order arrivals → free slot in Storage or Receiving
            var arriving = PendingPOs.Where(p => p.ArriveDay <= day).ToList();
            foreach (var po in arriving)
            {
                PendingPOs.Remove(po);
                string slot = StorageManager.Instance?.FindFreeSlot(ItemCatalog.Get(po.ItemId))?.Id;
                if (slot != null)
                {
                    AddLot(po.ItemId, slot, po.Qty, day);
                    GameEvents.RaiseToast($"سفارش {po.PoId} رسید: {po.Qty} × {ItemCatalog.Get(po.ItemId).NameFa}");
                    EducationService.Show(Feedback.Good(
                        "Purchase Order Receipt", "رسید سفارش خرید",
                        $"سفارش خرید با {po.Qty} واحد به انبار رسید و در اسلات آزاد ثبت شد.",
                        "زمان‌بندی سفارش مجدد بر اساس ROP از کمبود و انباشت هم‌زمان جلوگیری می‌کند."));
                }
                else
                {
                    GameEvents.RaiseToast("ظرفیت انبار برای سفارش جدید کافی نیست!");
                }
            }

            // demand history ticks (zero-demand days keep the average honest)
            foreach (var it in ItemCatalog.Items)
            {
                if (!_demandHistory.ContainsKey(it.Id)) _demandHistory[it.Id] = new List<int>();
                var h = _demandHistory[it.Id];
                h.Add(0);
                while (h.Count > GameConfig.DemandHistoryWindow) h.RemoveAt(0);
            }

            GameEvents.RaiseStock();
        }

        // ------------------------------------------------------------------
        // Starter stock + Mission 1 cargo
        // ------------------------------------------------------------------
        public void SeedStarterStock()
        {
            int day = GameManager.Instance != null ? GameManager.Instance.Day : 1;
            void Seed(string item, int locIdxFraction, int qty)
            {
                var free = StorageManager.Instance?.FindFreeSlot(ItemCatalog.Get(item), locIdxFraction);
                if (free != null) AddLot(item, free.Id, qty, day);
            }
            // floor storage + racks + cold room, spread by ABC logic
            Seed("rice", 0, 40); Seed("oil", 0, 30); Seed("sugar", 0, 24);
            Seed("tea", 1, 18); Seed("beverage", 1, 26); Seed("detergent", 1, 22);
            Seed("milk", 2, 20); Seed("yogurt", 2, 16); Seed("cheese", 2, 12);
            Seed("towel", 3, 14); Seed("lamp", 3, 12); Seed("battery", 3, 16);
            Seed("batterycold", 2, 8);

            // Mission 02 needs ≥3 floor → high-rack moves: keep three stacks in Storage zone
            void SeedFloor(string item, int qty)
            {
                var loc = WarehouseManager.Instance?.Locations
                    .FirstOrDefault(l => l.Zone == Zone.Storage && !l.Occupied);
                if (loc == null) return;
                AddLot(item, loc.Id, qty, day);
                loc.RefreshVisual();
            }
            SeedFloor("towel", 14);

            GameEvents.RaiseStock();
        }
    }
}
