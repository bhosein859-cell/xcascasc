using UnityEngine;

namespace WarehouseTycoon.Core
{
    /// <summary>
    /// Central tuning constants for the whole game.
    /// All economy / simulation numbers live here so designers can tweak them in one place.
    /// </summary>
    public static class GameConfig
    {
        public const string GameTitle = "WAREHOUSE TYCOON";
        public const string Tagline = "BUILD IT. ORGANIZE IT. MASTER IT.";
        public const string Version = "0.1.0";

        // ---- Time ----
        public const float DayLengthSeconds = 40f;      // real seconds per in-game day at speed x1
        public const float MaxGameSpeed = 4f;

        // ---- Economy (currency: $) ----
        public const double StartMoney = 50000.0;
        public const double StorageCostPerUnitPerDay = 12.0;   // carrying cost per pallet-equivalent / day
        public const double LaborCostPerDay = 850.0;
        public const double EquipmentCostPerDay = 220.0;       // forklift / maintenance
        public const double TransportCostPerShipment = 450.0;
        public const double OrderBaseRevenue = 900.0;
        public const double OrderLineRevenuePerUnit = 60.0;
        public const double StockoutPenalty = 750.0;           // lost sales per stockout event
        public const double WrongPickPenalty = 120.0;          // rework / customer compensation
        public const double OverstockPenaltyPerUnit = 3.0;     // excess inventory surcharge
        public const double WriteOffPenaltyPerUnit = 0.6;      // expired goods write-off (x unit value)

        // ---- Capacity ----
        public const int TotalCapacityUnits = 320;             // pallet-equivalent slots in the whole DC

        // ---- Service levels ----
        public const double DefaultFillRateTarget = 0.95;      // 95 % order fill rate target
        public const double DefaultAccuracyTarget = 0.98;      // 98 % inventory accuracy target

        // ---- Simulation defaults ----
        public const int DefaultLeadTimeDays = 3;              // supplier lead time
        public const int PurchaseOrderLeadTimeDays = 2;
        public const int DemandHistoryWindow = 7;              // rolling window for average daily demand
        public const float Z_SAFETY_95 = 1.65f;                // z-value for 95% service level

        // ---- Scoring / grades ----
        public const int MissionMaxScore = 100;

        // ---- Controls ----
        public const float DragThresholdPixels = 12f;
        public const float CameraPanSpeed = 0.14f;
        public const float CameraZoomSpeed = 6f;
        public const float CameraMinDistance = 16f;
        public const float CameraMaxDistance = 95f;

        // ---- Warehouse world bounds (isometric playfield) ----
        public const float WorldMinX = -46f;
        public const float WorldMaxX = 46f;
        public const float WorldMinZ = -30f;
        public const float WorldMaxZ = 30f;
    }
}
