namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// Single source of truth for the warehouse floor plan.
    /// Used by both the procedural builder (geometry) and the corridor router (path finding),
    /// so visuals and navigation can never drift apart.
    /// </summary>
    public static class Layout
    {
        // ---- Shell ----
        public const float InX0 = -30f, InX1 = 30f, InZ0 = -20f, InZ1 = 20f;
        public const float WallH = 9f;
        public const float YardRadius = 70f;

        // ---- Receiving dock (west wall) ----
        public static readonly float[] RecCols = { -27f, -24f, -21f };
        public static readonly float[] RecRows = { -3f, 1f, 5f, 9f };
        public static readonly float[] RecAisles = { -1f, 3f, 7f };
        public static readonly float[] RecDoors = { -3f, 1f, 5f };
        public const float RecDepthHalf = 1f;      // pallet rows are 2 units deep

        // ---- Quality control ----
        public static readonly float[] QcZ = { -2f, 3f, 8f };
        public const float QcTableX = -16f;
        public const float QcAccessX = -17.5f;

        // ---- Ground storage (floor stacks) ----
        public static readonly float[] StCols = { -10.5f, -8.5f, -6.5f };
        public static readonly float[] StRows = { -6f, 0f, 6f };
        public static readonly float[] StAisles = { -3f, 3f };

        // ---- High rack storage ----
        public static readonly float[] RackRows = { -10f, -5f, 0f, 5f, 10f };
        public static readonly float[] RackBays = { 0.5f, 3f, 5.5f, 8f, 10.5f, 13f };
        public static readonly float[] RackAisles = { -7.5f, -2.5f, 2.5f, 7.5f };
        public const int RackLevels = 3;
        public static readonly float[] RackLevelY = { 0.35f, 2.1f, 3.85f };
        public const float RackDepth = 1.2f;
        public const float BayWidth = 2.4f;
        public const float RackHeight = 5.6f;

        // ---- Cold storage (north-east room) ----
        public const float ColdX0 = 18f, ColdX1 = 28f, ColdZ0 = 8f, ColdZ1 = 18f;
        public static readonly float[] ColdCols = { 21f, 25f };
        public static readonly float[] ColdBays = { 11f, 13.5f, 16f };
        public const float ColdAccessWest = 19.2f;   // vertical aisle west of column 21
        public const float ColdAisleX = 23f;         // vertical aisle between columns
        public const float ColdEntryZ = 9f;          // entry strip through west door
        public const int ColdLevels = 2;
        public static readonly float[] ColdLevelY = { 0.35f, 2.0f };
        public const float ColdDepth = 1.2f;

        // ---- Picking area (south-east) ----
        public static readonly float[] PickRows = { -13f, -10.5f };
        public static readonly float[] PickSections = { 20f, 23f, 26f };
        public static readonly float[] PickAisles = { -14.5f, -9.2f };
        public const int PickLevels = 2;
        public static readonly float[] PickLevelY = { 0.55f, 2.2f };
        public const float PickSectionWidth = 3f;

        // ---- Packing station (north-center) ----
        public static readonly float[] PackTablesX = { 4.5f, 8f, 11.5f };
        public const float PackTableZ = 16.5f;
        public static readonly float[] PackOutX = { 4.5f, 7.5f, 10.5f, 13.5f };
        public const float PackOutZ = 14f;

        // ---- Shipping dock (east wall) ----
        public static readonly float[] ShipDoors = { -8f, 0f, 8f };
        public static readonly float[] ShipCols = { 24f, 26.5f };
        public static readonly float[] ShipRowSouth = { -7.5f };   // pallets south staging
        public static readonly float[] ShipRowNorth = { 7f };      // pallets north staging
        public static readonly float[] ShipAisles = { -5.5f, 5f };

        // ---- Office (north-west) / Maintenance (south-west) ----
        public const float OffX0 = -29f, OffX1 = -19f, OffZ0 = 14f, OffZ1 = 19f;
        public const float MntX0 = -29f, MntX1 = -19f, MntZ0 = -14f, MntZ1 = -8f;

        // ---- Corridor network (vertical = x fixed, horizontal = z fixed) ----
        public const float CorrV0X = -18f;    // receiving / QC / office-maintenance strip
        public const float CorrV1X = -12.5f;  // west of floor storage
        public const float CorrV2X = -3.5f;   // between floor storage and racks
        public const float CorrV3X = 16f;     // between racks and east rooms
        public const float CorrH0Z = -16f;    // main south artery
        public const float CorrH2Z = 12f;     // strip between racks and packing
        public const float CorrH3Z = 18.5f;   // north service lane (packing tables)

        public const float V0Min = -16f, V0Max = 14f;
        public const float V1Min = -16f, V1Max = 12f;
        public const float V2Min = -16f, V2Max = 18.5f;
        public const float V3Min = -16f, V3Max = 18.5f;

        public const float ForkliftHomeX = -10f, ForkliftHomeZ = -16f;
    }
}
