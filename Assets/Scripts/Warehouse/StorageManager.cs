using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WarehouseTycoon.Core;
using WarehouseTycoon.Inventory;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>Functional zones of the distribution centre.</summary>
    public enum Zone
    {
        ReceivingDock, QualityControl, Storage, HighRack, ColdStorage,
        Picking, Packing, ShippingDock, InventoryOffice, Maintenance
    }

    /// <summary>
    /// Capacity, slot-search and layout-efficiency computations.
    /// (Spec system #3 — StorageManager — separated from geometry building.)
    /// </summary>
    public class StorageManager : MonoBehaviour
    {
        public static StorageManager Instance { get; private set; }

        public int TotalLocations { get; private set; }
        public int OccupiedLocations { get; private set; }
        public double Utilization { get; private set; }

        // Layout efficiency (Mission 02): travel distance of player placements vs. baseline
        public double TotalTravelDistance { get; private set; }
        public int MoveCount { get; private set; }
        public const double BaselineAvgDistance = 26.0;

        public void Initialize() => Instance = this;

        void Awake()
        {
            Instance = this;
            GameEvents.StockChanged += RefreshMetrics;
        }

        void OnDestroy()
        {
            GameEvents.StockChanged -= RefreshMetrics;
            if (Instance == this) Instance = null;
        }

        public void SetTotal(int total) { TotalLocations = total; RefreshMetrics(); }

        public void RefreshMetrics()
        {
            var wh = WarehouseManager.Instance;
            if (wh != null)
            {
                TotalLocations = wh.Locations.Count;
                OccupiedLocations = wh.Locations.Count(l => l.Occupied);
                Utilization = TotalLocations == 0 ? 0 : (double)OccupiedLocations / TotalLocations;
            }
            GameEvents.RaiseMetric("utilization", Utilization * 100.0);
            GameEvents.RaiseMetric("inventoryValue", InventoryManager.Instance?.InventoryValue ?? 0);
            GameEvents.RaiseMetric("accuracy", (InventoryManager.Instance?.Accuracy ?? 1) * 100.0);
        }

        public void RecordMove(double distance)
        {
            TotalTravelDistance += distance;
            MoveCount++;
        }

        public double AvgMoveDistance => MoveCount == 0 ? BaselineAvgDistance : TotalTravelDistance / MoveCount;

        public void SetTravel(double totalDistance, int moves)
        {
            TotalTravelDistance = totalDistance;
            MoveCount = moves;
        }

        /// <summary>&gt; 0 means the player's layout beats the random baseline.</summary>
        public double DistanceImprovementPct =>
            BaselineAvgDistance <= 0 ? 0 : (BaselineAvgDistance - AvgMoveDistance) / BaselineAvgDistance * 100.0;

        // ------------------------------------------------------------------
        // Slot search
        // ------------------------------------------------------------------
        /// <summary>
        /// Find a free location for an item. Preferred zone by ABC class:
        ///  A → near the shipping/picking golden zone, B → mid, C → far/high rack.
        ///  preferenceIndex (0..1) spreads items within the chosen zone.
        /// </summary>
        public StorageLocation FindFreeSlot(ItemDef item, float preferenceIndex = -1f)
        {
            var wh = WarehouseManager.Instance;
            if (wh == null) return null;

            var zone = ZoneFor(item);
            var free = wh.Locations.Where(l => l.Zone == zone && !l.Occupied).ToList();
            if (free.Count == 0) free = wh.Locations.Where(l => !l.Occupied && IsCompatible(l.Zone, item)).ToList();
            if (free.Count == 0) return null;

            var shipping = wh.ShippingStaging;
            if (item != null && item.Category == "A")
                free = free.OrderBy(l => (l.Access - shipping).sqrMagnitude).ToList();
            else if (item != null && item.Category == "C")
                free = free.OrderByDescending(l => (l.Access - shipping).sqrMagnitude).ToList();
            else
                free = free.OrderBy(l => l.Id).ToList();

            int idx = preferenceIndex >= 0
                ? Mathf.Clamp(Mathf.RoundToInt(preferenceIndex * (free.Count - 1)), 0, free.Count - 1)
                : 0;
            return free[idx];
        }

        public static Zone ZoneFor(ItemDef item)
        {
            if (item == null) return Zone.Storage;
            if (item.ColdChain) return Zone.ColdStorage;
            switch (item.Category)
            {
                case "A": return Zone.HighRack;   // fast movers closest to pick path
                case "B": return Zone.Storage;
                default: return Zone.HighRack;    // C — dense storage, evaluated per mission
            }
        }

        static bool IsCompatible(Zone z, ItemDef item)
            => z == Zone.Storage || z == Zone.HighRack ||
               (z == Zone.ColdStorage && item != null && item.ColdChain);

        /// <summary>Recommended zone label for the ABC quiz (Mission 02).</summary>
        public static string RecommendedZoneLabel(ItemDef item)
        {
            if (item == null) return "—";
            if (item.Category == "A") return "نزدیک بارانداز ارسال (Golden Zone)";
            if (item.Category == "B") return "منطقه میانی انبار";
            return "قفسه‌های بلند و دور از مسیر اصلی";
        }
    }
}
