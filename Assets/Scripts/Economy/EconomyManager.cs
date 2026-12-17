using System.Collections.Generic;
using UnityEngine;
using WarehouseTycoon.Core;
using WarehouseTycoon.Education;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Logistics;
using WarehouseTycoon.Warehouse;

namespace WarehouseTycoon.Economy
{
    /// <summary>
    /// Money, daily operating costs, revenue and the ten headline KPIs of the DC.
    /// Wrong decisions are charged here so every mistake has a visible price.
    /// </summary>
    public class EconomyManager : MonoBehaviour
    {
        public static EconomyManager Instance { get; private set; }

        public double Money { get; private set; } = GameConfig.StartMoney;
        public double TotalOperationalCost { get; private set; }
        public double TotalRevenue { get; private set; }

        public double Satisfaction { get; private set; } = 100.0;
        public double FulfillmentRate { get; private set; } = 1.0;
        public double PickingEfficiency { get; private set; } = 12.0;   // units / labor-hour
        public double Productivity { get; private set; } = 1.0;

        long _dueTotal, _completeOnTime;
        long _pickedUnits;
        long _shippedUnits;
        bool _stockoutCharged;

        public long DueTotal => _dueTotal;
        public long CompleteOnTime => _completeOnTime;
        public long PickedUnits => _pickedUnits;
        public long ShippedUnits => _shippedUnits;

        readonly Dictionary<string, double> _cache = new Dictionary<string, double>();

        public void Initialize()
        {
            Instance = this;
            Money = GameConfig.StartMoney;
            TotalOperationalCost = 0;
            TotalRevenue = 0;
            Satisfaction = 100;
            FulfillmentRate = 1.0;
            PickingEfficiency = 12.0;
            Productivity = 1.0;
            _dueTotal = 0;
            _completeOnTime = 0;
            _pickedUnits = 0;
            _shippedUnits = 0;
            _stockoutCharged = false;
            _cache.Clear();
            GameEvents.RaiseMoney(Money);
            Publish();
        }

        public void Restore(double money, double satisfaction, double cost, double revenue,
            long dueTotal = 0, long completeOnTime = 0, long pickedUnits = 0, long shippedUnits = 0)
        {
            Money = money;
            Satisfaction = System.Math.Max(0.0, System.Math.Min(100.0, satisfaction));
            TotalOperationalCost = cost;
            TotalRevenue = revenue;
            _dueTotal = dueTotal;
            _completeOnTime = completeOnTime;
            _pickedUnits = pickedUnits;
            _shippedUnits = shippedUnits;
            FulfillmentRate = EducationService.FillRate(_completeOnTime, _dueTotal);
            var gm = GameManager.Instance;
            double hours = System.Math.Max(1.0, (gm != null ? gm.Day : 1) * 8.0);
            PickingEfficiency = _pickedUnits > 0 ? _pickedUnits / hours : 12.0;
            Productivity = TotalRevenue / System.Math.Max(1.0, TotalOperationalCost);
            GameEvents.RaiseMoney(Money);
            Publish();
        }

        public void RefreshAndPublish() => Publish();

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ApplyCost(string reason, double amount)
        {
            if (amount <= 0) return;
            Money -= amount;
            TotalOperationalCost += amount;
            GameEvents.RaiseMoney(Money);
        }

        public void AddRevenue(double amount)
        {
            if (amount <= 0) return;
            Money += amount;
            TotalRevenue += amount;
            GameEvents.RaiseMoney(Money);
        }

        // ------------------------------------------------------------------
        // Mission / player mistakes
        // ------------------------------------------------------------------
        public void WrongPick()
        {
            ApplyCost("برداشت اشتباه", GameConfig.WrongPickPenalty);
            Satisfaction = System.Math.Max(0.0, Satisfaction - 6.0);
            Publish();
        }

        public void LateOrder(CustomerOrder o)
        {
            _dueTotal++;
            Satisfaction = System.Math.Max(0.0, Satisfaction - 12.0);
            ApplyCost("تأخیر در ارسال", GameConfig.StockoutPenalty * 0.6);
            Publish();
        }

        public void Stockout(string itemFa)
        {
            if (_stockoutCharged) return;
            _stockoutCharged = true;
            ApplyCost("کمبود موجودی (از دست رفتن فروش)", GameConfig.StockoutPenalty);
            Satisfaction = System.Math.Max(0.0, Satisfaction - 15.0);
            GameEvents.RaiseToast($"کمبود موجودی: {itemFa}!");
            Publish();
        }

        public void ResetStockoutFlag() => _stockoutCharged = false;

        public void RegisterPick(int units)
        {
            _pickedUnits += units;
            var gm = GameManager.Instance;
            double hours = System.Math.Max(1.0, (gm != null ? gm.Day : 1) * 8.0);
            PickingEfficiency = _pickedUnits / hours;
            Publish();
        }

        public void WrongInspection()
        {
            ApplyCost("خطای بازرسی", 90);
            Satisfaction = System.Math.Max(0.0, Satisfaction - 3.0);
            Publish();
        }

        public void AddShipment(CustomerOrder order, double revenue, int day, bool wasLate = false)
        {
            AddRevenue(revenue);
            if (!wasLate)
            {
                _dueTotal++;
                _completeOnTime++;
            }
            _shippedUnits += order.Units;
            Satisfaction = System.Math.Min(100.0, Satisfaction + 4.0);
            ApplyCost("حمل‌ونقل مرسوله", GameConfig.TransportCostPerShipment);
            FulfillmentRate = EducationService.FillRate(_completeOnTime, _dueTotal);
            var gm = GameManager.Instance;
            double hours = System.Math.Max(1.0, (gm != null ? gm.Day : 1) * 8.0);
            PickingEfficiency = _pickedUnits > 0 ? _pickedUnits / hours : PickingEfficiency;
            Productivity = TotalRevenue / System.Math.Max(1.0, TotalOperationalCost);
            Publish();
        }

        // ------------------------------------------------------------------
        // Daily tick — fixed + variable operating costs
        // ------------------------------------------------------------------
        public void DailyTick(int day)
        {
            var storage = StorageManager.Instance;
            int occupied = storage != null ? storage.OccupiedLocations : 0;

            double storageCost = occupied * GameConfig.StorageCostPerUnitPerDay;
            double utilization = storage != null ? storage.Utilization : 0;

            // overstock surcharge — carrying too much inventory is expensive
            if (utilization > 0.80)
                storageCost += (utilization - 0.80) * GameConfig.TotalCapacityUnits * GameConfig.OverstockPenaltyPerUnit;

            ApplyCost("هزینه نگهداری موجودی", storageCost);
            ApplyCost("دستمزد کارکنان", GameConfig.LaborCostPerDay);
            ApplyCost("نگهداری تجهیزات", GameConfig.EquipmentCostPerDay);

            FulfillmentRate = EducationService.FillRate(_completeOnTime, _dueTotal);
            Productivity = TotalRevenue / System.Math.Max(1.0, TotalOperationalCost);
            Satisfaction = System.Math.Min(100.0, Satisfaction + 0.3);   // slow natural recovery

            Publish();
        }

        // ------------------------------------------------------------------
        public void Set(string key, double value)
        {
            _cache[key] = value;
            GameEvents.RaiseMetric(key, value);
        }

        void Publish()
        {
            var inv = InventoryManager.Instance;
            var storage = StorageManager.Instance;

            Set("money", Money);
            Set("operationalCost", TotalOperationalCost);
            Set("revenue", TotalRevenue);
            Set("satisfaction", Satisfaction);
            Set("fulfillment", FulfillmentRate * 100.0);
            Set("pickingEfficiency", PickingEfficiency);
            Set("productivity", Productivity);
            if (inv != null)
            {
                Set("inventoryValue", inv.InventoryValue);
                Set("accuracy", inv.Accuracy * 100.0);
                Set("totalInventory", inv.TotalUnits);
            }
            if (storage != null)
            {
                Set("utilization", storage.Utilization * 100.0);
                Set("travelImprovement", storage.DistanceImprovementPct);
            }
        }

        /// <summary>Final analytical report data (Mission 05 / end game).</summary>
        public Dictionary<string, double> ReportSnapshot()
        {
            var d = new Dictionary<string, double>
            {
                ["موجودی کل (واحد)"] = InventoryManager.Instance?.TotalUnits ?? 0,
                ["ارزش موجودی ($)"] = System.Math.Round(InventoryManager.Instance?.InventoryValue ?? 0, 0),
                ["بهره‌فضا (%)"] = System.Math.Round((StorageManager.Instance?.Utilization ?? 0) * 100, 1),
                ["دقت موجودی (%)"] = System.Math.Round((InventoryManager.Instance?.Accuracy ?? 1) * 100, 1),
                ["هزینه عملیاتی ($)"] = System.Math.Round(TotalOperationalCost, 0),
                ["درآمد ($)"] = System.Math.Round(TotalRevenue, 0),
                ["نرخ تأمین سفارش (%)"] = System.Math.Round(FulfillmentRate * 100, 1),
                ["بهره‌وری برداشت (واحد/ساعت)"] = System.Math.Round(PickingEfficiency, 1),
                ["رضایت مشتری (%)"] = System.Math.Round(Satisfaction, 1),
                ["بهره‌وری انبار (درآمد/هزینه)"] = System.Math.Round(Productivity, 2),
            };
            return d;
        }

        public string Grade()
        {
            double score =
                FulfillmentRate * 25 +
                (InventoryManager.Instance != null ? InventoryManager.Instance.Accuracy : 1) * 25 +
                Satisfaction / 100.0 * 20 +
                Mathf.Clamp01((float)(Productivity / 3.0)) * 15 +
                Mathf.Clamp01((float)((StorageManager.Instance?.Utilization ?? 0.5) / 0.75)) * 15;
            if (score >= 88) return "A — مدیر عالی";
            if (score >= 75) return "B — مدیر خوب";
            if (score >= 60) return "C — قابل قبول";
            return "D — نیاز به بهبود";
        }
    }
}
