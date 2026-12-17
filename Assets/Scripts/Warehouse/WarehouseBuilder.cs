using UnityEngine;
using WarehouseTycoon.Core;
using WarehouseTycoon.Inventory;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// Procedurally constructs the entire distribution centre: shell, docks, racks,
    /// cold room, picking/packing/office/maintenance areas, lighting, yard, actors
    /// and every interactive StorageLocation — all from primitives + URP materials.
    /// </summary>
    public static class WarehouseBuilder
    {
        static Material M(Color c, float s = 0.35f, float m = 0f) => WorldMaterials.Get(c, s, m);
        static readonly Color Steel = new Color(0.33f, 0.40f, 0.52f);
        static readonly Color BeamOrange = new Color(0.92f, 0.45f, 0.08f);
        static readonly Color WallPanels = new Color(0.78f, 0.81f, 0.84f);
        static readonly Color DarkTrim = new Color(0.25f, 0.28f, 0.32f);
        static readonly Color SafetyYellow = new Color(0.95f, 0.80f, 0.10f);

        public static void Build(Transform root, WarehouseManager wh)
        {
            // corridors first — locations bind to the nearest lane
            wh.BuildLaneGraph();

            var env = new GameObject("Environment").transform;
            env.SetParent(root, false);
            var zones = new GameObject("Zones").transform;
            zones.SetParent(root, false);

            BuildLighting(root);
            BuildGround(env);
            BuildShell(env);
            BuildMarkings(env);
            BuildReceiving(zones, wh);
            BuildQC(zones, wh);
            BuildFloorStorage(zones, wh);
            BuildRacks(zones, wh);
            BuildColdStorage(zones, wh);
            BuildPicking(zones, wh);
            BuildPacking(zones, wh);
            BuildShipping(zones, wh);
            BuildOffice(zones);
            BuildMaintenance(zones);
            BuildConveyor(zones);
            BuildYard(env);

            BuildActors(root, wh);

            StorageManager.Instance?.SetTotal(wh.Locations.Count);
        }

        // ==================================================================
        // Lighting
        // ==================================================================
        static void BuildLighting(Transform root)
        {
            var sun = new GameObject("Sun").transform;
            sun.SetParent(root, false);
            sun.rotation = Quaternion.Euler(54f, -38f, 0f);
            var l = sun.gameObject.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = new Color(1f, 0.96f, 0.90f);
            l.intensity = 1.15f;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.82f;
            l.shadowResolution = UnityEngine.Rendering.LightShadowResolution.Medium;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.50f, 0.55f, 0.62f);

            // ceiling fixtures + a few real point lights
            var fixMat = WorldMaterials.Emissive(Color.white, new Color(1f, 0.95f, 0.85f), 2.2f);
            for (float x = -24f; x <= 24f; x += 8f)
                for (float z = -12f; z <= 12f; z += 8f)
                {
                    Prim.Box(root, "light-fix", new Vector3(x, 7.6f, z), new Vector3(2.4f, 0.12f, 0.5f), fixMat);
                    if ((Mathf.Abs(x) < 1f || Mathf.Abs(Mathf.Abs(x) - 16f) < 1f) &&
                        (Mathf.Abs(z - 4f) < 1f || Mathf.Abs(z + 4f) < 1f))
                    {
                        var lg = new GameObject("InteriorLight");
                        lg.transform.SetParent(root, false);
                        lg.transform.position = new Vector3(x, 7.2f, z);
                        var pl = lg.AddComponent<Light>();
                        pl.type = LightType.Point;
                        pl.color = new Color(1f, 0.93f, 0.82f);
                        pl.intensity = 0.75f;
                        pl.range = 17f;
                        pl.shadows = LightShadows.None;
                        // NOTE: identified by object name (no custom tag → no TagManager dependency)
                    }
                }
        }

        // ==================================================================
        // Ground / shell
        // ==================================================================
        static void BuildGround(Transform env)
        {
            // interior floor
            var floor = Prim.Box(env, "floor", new Vector3(0f, -0.11f, 0f), new Vector3(61.2f, 0.22f, 41.2f),
                WorldMaterials.Textured(Color.white, WorldMaterials.Concrete(), 8f, 0.22f), collider: true);
            floor.GetComponent<Collider>().enabled = true;
        }

        static void BuildShell(Transform env)
        {
            float h = Layout.WallH;
            var wallMat = M(WallPanels, 0.3f);
            var trim = M(DarkTrim, 0.4f, 0.2f);
            var glass = WorldMaterials.Transparent(new Color(0.55f, 0.75f, 0.9f, 0.35f), 0.95f);

            // ---- west wall with 3 receiving doors ----
            BuildWallWithDoors(env, new Vector3(-30f, 0, 0), Vector3.forward, 40f, h, wallMat, trim,
                new[] { -3f, 1f, 5f }, 2.6f, 4.6f, doorFacing: +1);
            // ---- east wall with 3 shipping doors ----
            BuildWallWithDoors(env, new Vector3(30f, 0, 0), Vector3.forward, 40f, h, wallMat, trim,
                new[] { -8f, 0f, 8f }, 4f, 4.8f, doorFacing: -1);
            // ---- north wall (with window strip) ----
            BuildWallSolid(env, new Vector3(0, 0, 20f), Vector3.right, 61.2f, h, wallMat, trim, glass, windows: true);
            // ---- south wall (low isometric cutaway so the front view stays unobstructed) ----
            BuildWallSolid(env, new Vector3(0, 0, -20f), Vector3.right, 61.2f, 1.5f, wallMat, trim, glass, windows: false);

            // roof trusses (open roof for isometric camera)
            var truss = M(new Color(0.30f, 0.33f, 0.38f), 0.5f, 0.6f);
            for (float x = -28f; x <= 28f; x += 7f)
            {
                Prim.Box(env, "truss", new Vector3(x, 8.5f, 0f), new Vector3(0.35f, 0.6f, 40.4f), truss);
                Prim.Box(env, "truss-chord", new Vector3(x, 7.9f, 0f), new Vector3(0.25f, 0.25f, 40.4f), truss);
            }
            Prim.Box(env, "purlin", new Vector3(0, 8.9f, -10f), new Vector3(61f, 0.3f, 0.3f), truss);
            Prim.Box(env, "purlin", new Vector3(0, 8.9f, 0f), new Vector3(61f, 0.3f, 0.3f), truss);
            Prim.Box(env, "purlin", new Vector3(0, 8.9f, 10f), new Vector3(61f, 0.3f, 0.3f), truss);
        }

        static void BuildWallSolid(Transform env, Vector3 center, Vector3 along, float length, float height,
            Material wallMat, Material trim, Material glass, bool windows)
        {
            var w = Prim.Box(env, "wall", center + Vector3.up * (height / 2f),
                ScaleAlong(along, length, 0.6f, height), wallMat);
            // base trim
            Prim.Box(env, "wall-base", center + Vector3.up * 0.35f,
                ScaleAlong(along, length, 0.7f, 0.7f), trim);
            if (windows)
            {
                Prim.Box(env, "window", center + Vector3.up * 6.4f,
                    ScaleAlong(along, length - 2f, 0.65f, 1.6f), glass);
            }
        }

        static void BuildWallWithDoors(Transform env, Vector3 center, Vector3 along, float length, float height,
            Material wallMat, Material trim, float[] doorCenters, float doorWidth, float doorHeight, float doorFacing)
        {
            float half = length / 2f;
            // build wall as segments between door openings
            var openings = new System.Collections.Generic.List<(float a, float b)>();
            foreach (var c in doorCenters) openings.Add((c - doorWidth / 2f, c + doorWidth / 2f));
            openings.Sort((x, y) => x.a.CompareTo(y.a));

            float cursor = -half;
            foreach (var (a, b) in openings)
            {
                if (a > cursor)
                {
                    float segLen = a - cursor;
                    float segMid = (cursor + a) / 2f;
                    PlaceWallSegment(env, center, along, segMid, segLen, height, wallMat, trim);
                }
                // header above the door
                float headerH = height - doorHeight;
                if (headerH > 0.05f)
                    PlaceWallSegment(env, center, along, (a + b) / 2f, b - a, height, wallMat, trim,
                        yOffset: doorHeight + headerH / 2f, segHeight: headerH);
                cursor = b;
            }
            if (cursor < half)
            {
                float segLen = half - cursor;
                float segMid = (cursor + half) / 2f;
                PlaceWallSegment(env, center, along, segMid, segLen, height, wallMat, trim);
            }

            // per-door dressing: frame, rolled shutter, bumpers, leveler, stripes
            var frameMat = M(new Color(0.35f, 0.38f, 0.42f), 0.5f, 0.4f);
            var shutter = M(new Color(0.62f, 0.65f, 0.68f), 0.45f, 0.5f);
            foreach (var dc in doorCenters)
            {
                // door plane sits on the wall line; offset outward by doorFacing * 0.35
                Vector3 alongDir = along.normalized;
                Vector3 outDir = Vector3.Cross(alongDir, Vector3.up).normalized * doorFacing;
                if (outDir.sqrMagnitude < 0.1f) outDir = new Vector3(doorFacing, 0, 0);
                Vector3 doorBase = center + alongDir * dc + outDir * 0.1f;

                // jambs
                Prim.Box(env, "jamb", doorBase + alongDir * (-doorWidth / 2f - 0.15f) + Vector3.up * (doorHeight / 2f),
                    ScaleAlong(along, 0.3f, 0.9f, doorHeight + 0.4f), frameMat);
                Prim.Box(env, "jamb", doorBase + alongDir * (doorWidth / 2f + 0.15f) + Vector3.up * (doorHeight / 2f),
                    ScaleAlong(along, 0.3f, 0.9f, doorHeight + 0.4f), frameMat);
                // rolled shutter above opening
                Prim.Box(env, "shutter", doorBase + Vector3.up * (doorHeight + 0.55f),
                    ScaleAlong(along, doorWidth, 0.5f, 1.0f), shutter);
                for (int r = 0; r < 3; r++)
                    Prim.Box(env, "shutter-rib", doorBase + Vector3.up * (doorHeight + 0.25f + r * 0.35f) + outDir * 0.27f,
                        ScaleAlong(along, doorWidth - 0.1f, 0.06f, 0.09f), frameMat);
                // bumpers
                Prim.Box(env, "bumper", doorBase + alongDir * (-doorWidth / 2f + 0.3f) + Vector3.up * 0.55f + outDir * 0.25f,
                    ScaleAlong(along, 0.5f, 0.35f, 1.1f), M(DarkTrim, 0.6f));
                Prim.Box(env, "bumper", doorBase + alongDir * (doorWidth / 2f - 0.3f) + Vector3.up * 0.55f + outDir * 0.25f,
                    ScaleAlong(along, 0.5f, 0.35f, 1.1f), M(DarkTrim, 0.6f));
                // dock leveler platform outside
                Prim.Box(env, "leveler", doorBase + outDir * 1.4f + Vector3.up * -0.03f,
                    ScaleAlong(along, doorWidth + 0.6f, 2.6f, 0.16f), M(new Color(0.42f, 0.45f, 0.5f), 0.5f, 0.5f));
                // safety stripes
                for (int s = -1; s <= 1; s += 2)
                    Prim.Box(env, "stripe", doorBase + alongDir * (s * (doorWidth / 2f + 0.7f)) + Vector3.up * 0.02f + outDir * 1.2f,
                        ScaleAlong(along, 0.35f, 2.4f, 0.03f), M(SafetyYellow, 0.4f));
            }
        }

        static void PlaceWallSegment(Transform env, Vector3 center, Vector3 along, float midOffset, float segLen,
            float height, Material wallMat, Material trim, float? yOffset = null, float? segHeight = null)
        {
            Vector3 alongDir = along.normalized;
            Vector3 pos = center + alongDir * midOffset;
            float hh = segHeight ?? height;
            float y = yOffset ?? hh / 2f;
            Prim.Box(env, "wall-seg", pos + Vector3.up * y,
                ScaleAlong(along, segLen, 0.6f, hh), wallMat);
            if (!yOffset.HasValue)
                Prim.Box(env, "wall-base", pos + Vector3.up * 0.35f,
                    ScaleAlong(along, segLen, 0.7f, 0.7f), trim);
        }

        static Vector3 ScaleAlong(Vector3 along, float alongLen, float depth, float height)
        {
            var a = along.normalized;
            if (Mathf.Abs(a.x) > 0.5f) return new Vector3(alongLen, height, depth);
            if (Mathf.Abs(a.z) > 0.5f) return new Vector3(depth, height, alongLen);
            return new Vector3(alongLen, height, depth);
        }

        // ==================================================================
        // Floor markings
        // ==================================================================
        static void BuildMarkings(Transform env)
        {
            var yellow = WorldMaterials.Transparent(new Color(0.95f, 0.8f, 0.1f, 0.85f), 0.4f);
            var white = WorldMaterials.Transparent(new Color(0.95f, 0.95f, 0.95f, 0.8f), 0.4f);

            void Line(string n, Vector3 pos, Vector3 size, Material m)
            {
                var go = Prim.Box(env, n, pos, size, m);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // main artery lane (H0) double lines
            Line("lane", new Vector3(0, 0.02f, -16f - 1.3f), new Vector3(58f, 0.02f, 0.18f), yellow);
            Line("lane", new Vector3(0, 0.02f, -16f + 1.3f), new Vector3(58f, 0.02f, 0.18f), yellow);
            // V3 corridor lines
            Line("lane", new Vector3(16f - 1.3f, 0.02f, -1f), new Vector3(0.18f, 0.02f, 30f), yellow);
            Line("lane", new Vector3(16f + 1.3f, 0.02f, -1f), new Vector3(0.18f, 0.02f, 30f), yellow);
            // zebra at receiving approach
            for (int i = 0; i < 6; i++)
                Line("zebra", new Vector3(-19.5f - i * 1.1f, 0.02f, 1f), new Vector3(0.5f, 0.02f, 5f), white);

            // zone tint patches
            void Patch(string n, Vector3 pos, Vector3 size, Color c)
            {
                var m = WorldMaterials.Transparent(new Color(c.r, c.g, c.b, 0.10f), 0.3f);
                var go = Prim.Box(env, n, new Vector3(pos.x, 0.012f, pos.z), new Vector3(size.x, 0.015f, size.z), m);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Patch("z-receiving", new Vector3(-24, 0, 3), new Vector3(13, 1, 20), new Color(0.2f, 0.5f, 1f));
            Patch("z-storage", new Vector3(-8.5f, 0, 0), new Vector3(7, 1, 15), new Color(0.1f, 0.8f, 0.7f));
            Patch("z-racks", new Vector3(6.5f, 0, 0), new Vector3(16, 1, 23), new Color(1f, 0.6f, 0.1f));
            Patch("z-cold", new Vector3(23, 0, 13), new Vector3(10, 1, 10), new Color(0.3f, 0.8f, 1f));
            Patch("z-picking", new Vector3(23, 0, -11.8f), new Vector3(10, 1, 6.5f), new Color(0.3f, 0.9f, 0.4f));
            Patch("z-packing", new Vector3(9, 0, 15.5f), new Vector3(13, 1, 6), new Color(0.7f, 0.4f, 1f));
            Patch("z-shipping", new Vector3(25, 0, 0), new Vector3(9, 1, 17), new Color(1f, 0.45f, 0.15f));
            Patch("z-office", new Vector3(-24, 0, 16.5f), new Vector3(10, 1, 5), new Color(0.6f, 0.65f, 0.75f));
            Patch("z-maintenance", new Vector3(-24, 0, -11), new Vector3(10, 1, 6), new Color(0.9f, 0.3f, 0.3f));
        }

        // ==================================================================
        // Zones
        // ==================================================================
        static StorageLocation MakeLocation(Transform parent, WarehouseManager wh, string id, Zone zone,
            Vector3 pos, Vector3 access, float levelY, int level)
        {
            var go = new GameObject(id);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var loc = go.AddComponent<StorageLocation>();
            loc.Id = id;
            loc.Zone = zone;
            loc.Access = access;
            loc.LevelY = levelY;
            loc.Level = level;
            loc.LaneId = wh.NearestLane(access);
            Prim.AddCollider(go, new Vector3(0f, 0.7f, 0f), new Vector3(1.9f, 1.3f, 1.9f));
            wh.Register(loc);
            return loc;
        }

        static void FloorPad(Transform parent, float x, float z, float w = 2.2f, float d = 2.2f)
        {
            var m = WorldMaterials.Transparent(new Color(0.1f, 0.1f, 0.12f, 0.35f), 0.3f);
            var go = Prim.Box(parent, "pad", new Vector3(x, 0.017f, z), new Vector3(w, 0.016f, d), m);
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void BuildReceiving(Transform zones, WarehouseManager wh)
        {
            var g = new GameObject("ReceivingDock").transform;
            g.SetParent(zones, false);
            for (int ci = 0; ci < Layout.RecCols.Length; ci++)
                for (int ri = 0; ri < Layout.RecRows.Length; ri++)
                {
                    float x = Layout.RecCols[ci], z = Layout.RecRows[ri];
                    float aisle = RecAisleFor(Layout.RecRows[ri]);
                    FloorPad(g, x, z);
                    MakeLocation(g, wh, $"rec_c{ci}_r{ri}", Zone.ReceivingDock,
                        new Vector3(x, 0.05f, z), new Vector3(x, 0f, aisle), 0.05f, 0);
                }
            // dock number plaques (coloured panels above doors)
            var plaque = M(new Color(0.15f, 0.45f, 0.85f), 0.4f);
            foreach (var d in Layout.RecDoors)
                Prim.Box(g, "dock-plaque", new Vector3(-29.6f, 5.4f, d), new Vector3(0.1f, 0.6f, 1.4f), plaque);
        }

        static float RecAisleFor(float row) => row <= 1.5f ? -1f : (row <= 5.5f ? 3f : 7f);

        static void BuildQC(Transform zones, WarehouseManager wh)
        {
            var g = new GameObject("QualityControl").transform;
            g.SetParent(zones, false);
            var top = M(new Color(0.85f, 0.87f, 0.9f), 0.6f, 0.3f);
            var leg = M(new Color(0.5f, 0.53f, 0.58f), 0.4f, 0.7f);
            for (int i = 0; i < Layout.QcZ.Length; i++)
            {
                float z = Layout.QcZ[i];
                Prim.Box(g, "qc-table", new Vector3(Layout.QcTableX, 0.92f, z), new Vector3(2.4f, 0.12f, 1.5f), top);
                for (int lx = -1; lx <= 1; lx += 2)
                    for (int lz = -1; lz <= 1; lz += 2)
                        Prim.Box(g, "qc-leg", new Vector3(Layout.QcTableX + lx * 1.05f, 0.45f, z + lz * 0.6f),
                            new Vector3(0.1f, 0.9f, 0.1f), leg);
                // inspection lamp arm
                Prim.Box(g, "qc-lamp-arm", new Vector3(Layout.QcTableX + 1.25f, 1.6f, z), new Vector3(0.08f, 1.4f, 0.08f), leg);
                Prim.Box(g, "qc-lamp", new Vector3(Layout.QcTableX + 0.9f, 2.25f, z), new Vector3(0.7f, 0.1f, 0.3f),
                    WorldMaterials.Emissive(Color.white, new Color(1f, 0.97f, 0.9f), 1.6f));
            }
        }

        static void BuildFloorStorage(Transform zones, WarehouseManager wh)
        {
            var g = new GameObject("StorageArea").transform;
            g.SetParent(zones, false);
            for (int ci = 0; ci < Layout.StCols.Length; ci++)
                for (int ri = 0; ri < Layout.StRows.Length; ri++)
                {
                    float x = Layout.StCols[ci], z = Layout.StRows[ri];
                    float aisle = z < 3f ? -3f : 3f;
                    FloorPad(g, x, z);
                    MakeLocation(g, wh, $"st_c{ci}_r{ri}", Zone.Storage,
                        new Vector3(x, 0.05f, z), new Vector3(x, 0f, aisle), 0.05f, 0);
                }
        }

        static float RackAisleFor(float row) => row <= -3f ? -7.5f : (row <= 2f ? -2.5f : (row <= 7f ? 2.5f : 7.5f));

        static void BuildRacks(Transform zones, WarehouseManager wh)
        {
            var g = new GameObject("HighRackStorage").transform;
            g.SetParent(zones, false);
            var upright = M(Steel, 0.45f, 0.65f);
            var beam = M(BeamOrange, 0.4f, 0.3f);

            for (int r = 0; r < Layout.RackRows.Length; r++)
            {
                float rowZ = Layout.RackRows[r];
                float aisle = RackAisleFor(rowZ);
                for (int b = 0; b < Layout.RackBays.Length; b++)
                {
                    float bx = Layout.RackBays[b];
                    // 4 uprights
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                            Prim.Box(g, "upright",
                                new Vector3(bx + sx * Layout.BayWidth / 2f, Layout.RackHeight / 2f, rowZ + sz * Layout.RackDepth / 2f),
                                new Vector3(0.14f, Layout.RackHeight, 0.14f), upright);
                    // beams per level (front & back)
                    for (int l = 0; l < Layout.RackLevels; l++)
                    {
                        float y = Layout.RackLevelY[l] - 0.12f;
                        Prim.Box(g, "beam", new Vector3(bx, y, rowZ - Layout.RackDepth / 2f),
                            new Vector3(Layout.BayWidth, 0.18f, 0.1f), beam);
                        Prim.Box(g, "beam", new Vector3(bx, y, rowZ + Layout.RackDepth / 2f),
                            new Vector3(Layout.BayWidth, 0.18f, 0.1f), beam);
                        // deck
                        Prim.Box(g, "deck", new Vector3(bx, y + 0.14f, rowZ),
                            new Vector3(Layout.BayWidth - 0.1f, 0.06f, Layout.RackDepth - 0.08f),
                            M(new Color(0.55f, 0.58f, 0.62f), 0.5f, 0.5f));

                        MakeLocation(g, wh, $"rack_r{r}_b{b}_l{l}", Zone.HighRack,
                            new Vector3(bx, Layout.RackLevelY[l], rowZ),
                            new Vector3(bx, 0f, aisle), Layout.RackLevelY[l], l);
                    }
                    // cross brace
                    Prim.Box(g, "brace", new Vector3(bx, Layout.RackHeight - 0.4f, rowZ),
                        new Vector3(Layout.BayWidth, 0.08f, 0.08f), upright);
                }
            }
        }

        static void BuildColdStorage(Transform zones, WarehouseManager wh)
        {
            var g = new GameObject("ColdStorage").transform;
            g.SetParent(zones, false);

            var glass = WorldMaterials.Transparent(new Color(0.65f, 0.88f, 1f, 0.30f), 0.95f);
            var frame = M(new Color(0.75f, 0.8f, 0.85f), 0.5f, 0.6f);

            void PanelWall(float x0, float z0, float x1, float z1, float doorA = 999, float doorB = 999)
            {
                // panels of 2.5m along the wall; optional door gap
                float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
                Vector3 dir = new Vector3(x1 - x0, 0, z1 - z0).normalized;
                float t = 0f;
                while (t < len - 0.01f)
                {
                    float seg = Mathf.Min(2.5f, len - t);
                    float mid = t + seg / 2f;
                    Vector3 p = new Vector3(x0, 0, z0) + dir * mid;
                    float alongCoord = Vector3.Dot(p - new Vector3(x0, 0, z0), dir) + 0f;
                    bool inDoor = false;
                    if (doorA < 900)
                    {
                        // project door range onto this wall's axis from (x0,z0)
                        float da = doorA, db = doorB;
                        float c0 = Mathf.Abs(dir.x) > 0.5f ? x0 : z0;
                        float cc = Mathf.Abs(dir.x) > 0.5f ? p.x : p.z;
                        inDoor = cc > c0 + da && cc < c0 + db;
                    }
                    if (!inDoor)
                    {
                        Prim.Box(g, "cold-glass", new Vector3(p.x, 2f, p.z),
                            Mathf.Abs(dir.x) > 0.5f ? new Vector3(seg, 4f, 0.1f) : new Vector3(0.1f, 4f, seg), glass);
                        Prim.Box(g, "cold-rail", new Vector3(p.x, 4.05f, p.z),
                            Mathf.Abs(dir.x) > 0.5f ? new Vector3(seg, 0.14f, 0.16f) : new Vector3(0.16f, 0.14f, seg), frame);
                        Prim.Box(g, "cold-rail", new Vector3(p.x, 0.1f, p.z),
                            Mathf.Abs(dir.x) > 0.5f ? new Vector3(seg, 0.2f, 0.18f) : new Vector3(0.18f, 0.2f, seg), frame);
                        // mullion at segment start
                        Prim.Box(g, "cold-mullion", new Vector3(p.x - dir.x * seg / 2f, 2f, p.z - dir.z * seg / 2f),
                            new Vector3(0.12f, 4f, 0.12f), frame);
                    }
                    t += seg;
                }
            }

            // south wall (z=ColdZ0) with corner opening handled by west wall gap
            PanelWall(Layout.ColdX0, Layout.ColdZ0, Layout.ColdX1, Layout.ColdZ0);
            // west wall from z=10 (door gap z 8..10)
            PanelWall(Layout.ColdX0, 10f, Layout.ColdX0, Layout.ColdZ1);
            // north + east
            PanelWall(Layout.ColdX0, Layout.ColdZ1, Layout.ColdX1, Layout.ColdZ1);
            PanelWall(Layout.ColdX1, Layout.ColdZ0, Layout.ColdX1, Layout.ColdZ1);

            // ceiling (cold room is lower)
            Prim.Box(g, "cold-ceiling", new Vector3(23f, 4.4f, 13f), new Vector3(10.4f, 0.2f, 10.4f),
                WorldMaterials.Transparent(new Color(0.85f, 0.93f, 0.98f, 0.55f), 0.7f));
            // freezer units on north wall
            for (float x = 20.5f; x <= 25.5f; x += 5f)
            {
                Prim.Box(g, "freezer", new Vector3(x, 3.2f, 17.5f), new Vector3(1.8f, 1.1f, 0.7f),
                    M(new Color(0.8f, 0.84f, 0.88f), 0.5f, 0.4f));
                var fan = Prim.Cylinder(g, "fan", new Vector3(x, 3.2f, 17.1f), new Vector3(0.7f, 0.06f, 0.7f),
                    M(new Color(0.2f, 0.22f, 0.25f), 0.4f, 0.6f));
                fan.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            // frost light
            var coldLight = new GameObject("ColdLight");
            coldLight.transform.SetParent(g, false);
            coldLight.transform.position = new Vector3(23f, 3.6f, 13f);
            var cl = coldLight.AddComponent<Light>();
            cl.type = LightType.Point;
            cl.color = new Color(0.6f, 0.85f, 1f);
            cl.intensity = 0.9f;
            cl.range = 14f;

            // racks + locations
            var upright = M(new Color(0.75f, 0.8f, 0.85f), 0.4f, 0.7f);
            var beam = M(new Color(0.25f, 0.55f, 0.9f), 0.4f, 0.4f);
            for (int c = 0; c < Layout.ColdCols.Length; c++)
            {
                float cx = Layout.ColdCols[c];
                float laneX = c == 0 ? Layout.ColdAccessWest : Layout.ColdAisleX;
                for (int b = 0; b < Layout.ColdBays.Length; b++)
                {
                    float bz = Layout.ColdBays[b];
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                            Prim.Box(g, "c-upright", new Vector3(cx + sx * 0.65f, 2.4f, bz + sz * 1.15f),
                                new Vector3(0.12f, 4.6f, 0.12f), upright);
                    for (int l = 0; l < Layout.ColdLevels; l++)
                    {
                        float y = Layout.ColdLevelY[l] - 0.1f;
                        Prim.Box(g, "c-beam", new Vector3(cx - 0.65f, y, bz), new Vector3(0.1f, 0.16f, 2.3f), beam);
                        Prim.Box(g, "c-beam", new Vector3(cx + 0.65f, y, bz), new Vector3(0.1f, 0.16f, 2.3f), beam);
                        Prim.Box(g, "c-deck", new Vector3(cx, y + 0.12f, bz), new Vector3(1.3f, 0.06f, 2.2f),
                            M(new Color(0.7f, 0.75f, 0.8f), 0.5f, 0.6f));
                        MakeLocation(g, wh, $"cold_c{c}_b{b}_l{l}", Zone.ColdStorage,
                            new Vector3(cx, Layout.ColdLevelY[l], bz),
                            new Vector3(laneX, 0f, bz), Layout.ColdLevelY[l], l);
                    }
                }
            }
        }

        static void BuildPicking(Transform zones, WarehouseManager wh)
        {
            var g = new GameObject("PickingArea").transform;
            g.SetParent(zones, false);
            var upright = M(new Color(0.45f, 0.5f, 0.6f), 0.45f, 0.6f);
            var shelf = M(new Color(0.7f, 0.73f, 0.78f), 0.5f, 0.4f);

            for (int r = 0; r < Layout.PickRows.Length; r++)
            {
                float rowZ = Layout.PickRows[r];
                float aisle = r == 0 ? Layout.PickAisles[0] : Layout.PickAisles[1];
                for (int s = 0; s < Layout.PickSections.Length; s++)
                {
                    float sx = Layout.PickSections[s];
                    for (int dx = -1; dx <= 1; dx += 2)
                        for (int dz = -1; dz <= 1; dz += 2)
                            Prim.Box(g, "p-upright", new Vector3(sx + dx * (Layout.PickSectionWidth / 2f - 0.1f), 1.75f, rowZ + dz * 0.5f),
                                new Vector3(0.12f, 3.5f, 0.12f), upright);
                    for (int l = 0; l < Layout.PickLevels; l++)
                    {
                        float y = Layout.PickLevelY[l] - 0.08f;
                        Prim.Box(g, "p-shelf", new Vector3(sx, y, rowZ), new Vector3(Layout.PickSectionWidth, 0.1f, 1.0f), shelf);
                        MakeLocation(g, wh, $"pick_r{r}_s{s}_l{l}", Zone.Picking,
                            new Vector3(sx, Layout.PickLevelY[l], rowZ),
                            new Vector3(sx, 0f, aisle), Layout.PickLevelY[l], l);
                    }
                }
            }
            // pack-ready tables
            var top = M(new Color(0.85f, 0.87f, 0.9f), 0.6f, 0.3f);
            foreach (var tx in new[] { 21f, 25f })
            {
                Prim.Box(g, "pick-table", new Vector3(tx, 0.9f, -7.6f), new Vector3(1.8f, 0.1f, 1.1f), top);
                Prim.Box(g, "pick-table-leg", new Vector3(tx, 0.45f, -7.6f), new Vector3(1.4f, 0.85f, 0.7f),
                    M(new Color(0.4f, 0.43f, 0.48f), 0.4f, 0.5f));
            }
        }

        static void BuildPacking(Transform zones, WarehouseManager wh)
        {
            var g = new GameObject("PackingStation").transform;
            g.SetParent(zones, false);
            var top = M(new Color(0.88f, 0.86f, 0.8f), 0.55f, 0.2f);
            var frame = M(new Color(0.4f, 0.44f, 0.5f), 0.4f, 0.6f);
            var flat = M(new Color(0.72f, 0.58f, 0.38f), 0.2f);

            foreach (var tx in Layout.PackTablesX)
            {
                Prim.Box(g, "pack-table", new Vector3(tx, 0.93f, Layout.PackTableZ), new Vector3(2.6f, 0.12f, 1.4f), top);
                Prim.Box(g, "pack-frame", new Vector3(tx, 0.45f, Layout.PackTableZ), new Vector3(2.2f, 0.86f, 1.1f), frame);
                // flat carton stack + tape dispenser
                for (int i = 0; i < 4; i++)
                    Prim.Box(g, "flat-carton", new Vector3(tx - 0.7f, 1.04f + i * 0.07f, Layout.PackTableZ),
                        new Vector3(1.1f, 0.06f, 0.9f), flat);
                Prim.Box(g, "tape", new Vector3(tx + 0.8f, 1.12f, Layout.PackTableZ), new Vector3(0.5f, 0.3f, 0.3f),
                    M(new Color(0.9f, 0.7f, 0.2f), 0.5f, 0.3f));
            }

            for (int i = 0; i < Layout.PackOutX.Length; i++)
            {
                float x = Layout.PackOutX[i];
                FloorPad(g, x, Layout.PackOutZ);
                MakeLocation(g, wh, $"pack_o{i}", Zone.Packing,
                    new Vector3(x, 0.05f, Layout.PackOutZ),
                    new Vector3(x, 0f, Layout.CorrH2Z), 0.05f, 0);
            }
        }

        static void BuildShipping(Transform zones, WarehouseManager wh)
        {
            var g = new GameObject("ShippingDock").transform;
            g.SetParent(zones, false);
            var plaque = M(new Color(0.95f, 0.45f, 0.1f), 0.4f);
            foreach (var d in Layout.ShipDoors)
                Prim.Box(g, "dock-plaque", new Vector3(29.6f, 5.6f, d), new Vector3(0.1f, 0.6f, 1.6f), plaque);

            // south staging row
            for (int c = 0; c < Layout.ShipCols.Length; c++)
            {
                float x = Layout.ShipCols[c];
                FloorPad(g, x, Layout.ShipRowSouth[0]);
                MakeLocation(g, wh, $"ship_s{c}", Zone.ShippingDock,
                    new Vector3(x, 0.05f, Layout.ShipRowSouth[0]),
                    new Vector3(x, 0f, Layout.ShipAisles[0]), 0.05f, 0);
                FloorPad(g, x, Layout.ShipRowNorth[0]);
                MakeLocation(g, wh, $"ship_n{c}", Zone.ShippingDock,
                    new Vector3(x, 0.05f, Layout.ShipRowNorth[0]),
                    new Vector3(x, 0f, Layout.ShipAisles[1]), 0.05f, 0);
            }
        }

        static void BuildOffice(Transform zones)
        {
            var g = new GameObject("InventoryOffice").transform;
            g.SetParent(zones, false);
            var glass = WorldMaterials.Transparent(new Color(0.6f, 0.8f, 0.95f, 0.28f), 0.95f);
            var frame = M(new Color(0.3f, 0.34f, 0.4f), 0.5f, 0.6f);

            // glass walls (height 3.4), door gap on south wall x -24..-22
            void Wall(float x0, float z0, float x1, float z1, float doorA = 999, float doorB = 999)
            {
                float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
                Vector3 dir = new Vector3(x1 - x0, 0, z1 - z0).normalized;
                for (float t = 0; t < len - 0.01f; t += 2.4f)
                {
                    float seg = Mathf.Min(2.4f, len - t);
                    Vector3 p = new Vector3(x0, 0, z0) + dir * (t + seg / 2f);
                    bool skip = false;
                    if (doorA < 900)
                    {
                        float c0 = Mathf.Abs(dir.x) > 0.5f ? x0 : z0;
                        float cc = Mathf.Abs(dir.x) > 0.5f ? p.x : p.z;
                        skip = cc > c0 + doorA && cc < c0 + doorB;
                    }
                    if (skip) continue;
                    bool horiz = Mathf.Abs(dir.x) > 0.5f;
                    Prim.Box(g, "off-glass", new Vector3(p.x, 1.8f, p.z),
                        horiz ? new Vector3(seg, 3.4f, 0.1f) : new Vector3(0.1f, 3.4f, seg), glass);
                    Prim.Box(g, "off-top", new Vector3(p.x, 3.55f, p.z),
                        horiz ? new Vector3(seg, 0.15f, 0.16f) : new Vector3(0.16f, 0.15f, seg), frame);
                }
            }
            Wall(Layout.OffX0, Layout.OffZ0, Layout.OffX1, Layout.OffZ0, 5f, 7f);          // south w/ door
            Wall(Layout.OffX0, Layout.OffZ1, Layout.OffX1, Layout.OffZ1);                   // north
            Wall(Layout.OffX0, Layout.OffZ0, Layout.OffX0, Layout.OffZ1);                   // west
            Wall(Layout.OffX1, Layout.OffZ0, Layout.OffX1, Layout.OffZ1);                   // east

            // desks + monitors + chairs
            var desk = M(new Color(0.55f, 0.45f, 0.35f), 0.5f);
            var dark = M(new Color(0.08f, 0.09f, 0.11f), 0.6f);
            var screen = WorldMaterials.Emissive(new Color(0.1f, 0.2f, 0.3f), new Color(0.3f, 0.7f, 1f), 1.4f);
            foreach (var dx in new[] { -26.5f, -22f })
            {
                Prim.Box(g, "desk", new Vector3(dx, 0.75f, 17.4f), new Vector3(2.2f, 0.08f, 1.1f), desk);
                Prim.Box(g, "desk-leg", new Vector3(dx, 0.37f, 17.4f), new Vector3(1.9f, 0.7f, 0.9f),
                    M(new Color(0.35f, 0.35f, 0.4f), 0.4f));
                Prim.Box(g, "monitor", new Vector3(dx, 1.3f, 17.7f), new Vector3(1.0f, 0.6f, 0.08f), dark);
                Prim.Box(g, "monitor-scr", new Vector3(dx, 1.3f, 17.64f), new Vector3(0.9f, 0.5f, 0.02f), screen);
                Prim.Cylinder(g, "chair", new Vector3(dx, 0.5f, 16.4f), new Vector3(0.5f, 0.5f, 0.5f),
                    M(new Color(0.15f, 0.16f, 0.2f), 0.4f));
                Prim.Box(g, "chair-back", new Vector3(dx, 1.0f, 16.15f), new Vector3(0.55f, 0.6f, 0.1f),
                    M(new Color(0.15f, 0.16f, 0.2f), 0.4f));
            }
            // filing cabinet
            Prim.Box(g, "cabinet", new Vector3(-28.2f, 0.7f, 15.4f), new Vector3(0.7f, 1.4f, 1.0f),
                M(new Color(0.6f, 0.62f, 0.66f), 0.4f, 0.6f));
        }

        static void BuildMaintenance(Transform zones)
        {
            var g = new GameObject("EquipmentMaintenance").transform;
            g.SetParent(zones, false);
            var wall = M(new Color(0.7f, 0.72f, 0.75f), 0.35f);
            var hazard = M(new Color(0.95f, 0.8f, 0.1f), 0.4f);

            // half walls (2.2m) around the yard corner, opening on north x -25..-23
            void HalfWall(float x0, float z0, float x1, float z1, float doorA = 999, float doorB = 999)
            {
                float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
                Vector3 dir = new Vector3(x1 - x0, 0, z1 - z0).normalized;
                for (float t = 0; t < len - 0.01f; t += 2.5f)
                {
                    float seg = Mathf.Min(2.5f, len - t);
                    Vector3 p = new Vector3(x0, 0, z0) + dir * (t + seg / 2f);
                    if (doorA < 900)
                    {
                        float c0 = Mathf.Abs(dir.x) > 0.5f ? x0 : z0;
                        float cc = Mathf.Abs(dir.x) > 0.5f ? p.x : p.z;
                        if (cc > c0 + doorA && cc < c0 + doorB) continue;
                    }
                    bool horiz = Mathf.Abs(dir.x) > 0.5f;
                    Prim.Box(g, "mnt-wall", new Vector3(p.x, 1.1f, p.z),
                        horiz ? new Vector3(seg, 2.2f, 0.5f) : new Vector3(0.5f, 2.2f, seg), wall);
                }
            }
            HalfWall(Layout.MntX0, Layout.MntZ0, Layout.MntX1, Layout.MntZ0);                 // south
            HalfWall(Layout.MntX0, Layout.MntZ1, Layout.MntX1, Layout.MntZ1, 4f, 6f);         // north w/ door
            HalfWall(Layout.MntX0, Layout.MntZ0, Layout.MntX0, Layout.MntZ1);                 // west
            HalfWall(Layout.MntX1, Layout.MntZ0, Layout.MntX1, Layout.MntZ1);                 // east

            // hazard stripes along the opening
            for (int i = 0; i < 6; i++)
                Prim.Box(g, "hz", new Vector3(-26.5f + i * 0.7f, 0.02f, Layout.MntZ1 - 0.4f),
                    new Vector3(0.35f, 0.02f, 0.7f), i % 2 == 0 ? hazard : M(Color.black, 0.4f));

            // tool cabinets
            foreach (var cx in new[] { -27.5f, -20.5f })
            {
                Prim.Box(g, "tool-cab", new Vector3(cx, 1.0f, Layout.MntZ0 + 1.2f), new Vector3(1.6f, 2.0f, 0.7f),
                    M(new Color(0.85f, 0.15f, 0.12f), 0.5f, 0.3f));
                for (int d = 0; d < 4; d++)
                    Prim.Box(g, "drawer", new Vector3(cx, 0.4f + d * 0.45f, Layout.MntZ0 + 0.83f),
                        new Vector3(1.5f, 0.05f, 0.04f), M(Color.black, 0.5f));
            }
            // workbench
            Prim.Box(g, "bench", new Vector3(-24f, 0.9f, Layout.MntZ0 + 4.5f), new Vector3(3.4f, 0.14f, 1.2f),
                M(new Color(0.5f, 0.42f, 0.32f), 0.5f));
            Prim.Box(g, "bench-leg", new Vector3(-24f, 0.42f, Layout.MntZ0 + 4.5f), new Vector3(3.0f, 0.85f, 0.9f),
                M(new Color(0.3f, 0.32f, 0.36f), 0.4f, 0.6f));
            // tyre stacks (flat horizontal stack along Y)
            var tyre = M(new Color(0.12f, 0.12f, 0.13f), 0.6f);
            for (int i = 0; i < 3; i++)
                Prim.Cylinder(g, "tyre", new Vector3(-27.8f, 0.16f + i * 0.3f, Layout.MntZ1 - 1.6f),
                    new Vector3(0.75f, 0.15f, 0.75f), tyre);
            // oil drums
            Prim.Cylinder(g, "drum", new Vector3(-21.5f, 0.55f, Layout.MntZ1 - 1.8f), new Vector3(0.6f, 0.55f, 0.6f),
                M(new Color(0.15f, 0.35f, 0.7f), 0.5f, 0.4f));
            Prim.Cylinder(g, "drum", new Vector3(-22.4f, 0.55f, Layout.MntZ1 - 1.5f), new Vector3(0.6f, 0.55f, 0.6f),
                M(new Color(0.85f, 0.75f, 0.15f), 0.5f, 0.4f));
            // charging station
            Prim.Box(g, "charger", new Vector3(-24.5f, 0.6f, Layout.MntZ0 + 1.0f), new Vector3(1.0f, 1.2f, 0.6f),
                M(new Color(0.2f, 0.55f, 0.35f), 0.5f, 0.3f));
        }

        static void BuildConveyor(Transform zones)
        {
            var g = new GameObject("Conveyor").transform;
            g.SetParent(zones, false);
            var conv = g.gameObject.AddComponent<ConveyorActor>();
            g.position = new Vector3(-15.5f, 0f, -6f);
            conv.Build(4f, new[]
            {
                new Color(0.72f, 0.58f, 0.38f),
                new Color(0.85f, 0.78f, 0.55f),
                new Color(0.72f, 0.58f, 0.38f)
            });
        }

        // ==================================================================
        // Yard
        // ==================================================================
        static void BuildYard(Transform env)
        {
            // asphalt apron
            Prim.Box(env, "yard", new Vector3(0f, -0.17f, 0f), new Vector3(140f, 0.2f, 100f),
                WorldMaterials.Textured(Color.white, WorldMaterials.Asphalt(), 14f, 0.2f));

            // concrete dock aprons
            var apron = M(new Color(0.55f, 0.56f, 0.58f), 0.4f);
            Prim.Box(env, "apron-w", new Vector3(-32.5f, -0.05f, 1f), new Vector3(6f, 0.14f, 22f), apron);
            Prim.Box(env, "apron-e", new Vector3(32.5f, -0.05f, 0f), new Vector3(6f, 0.14f, 24f), apron);

            // parking stall lines
            var white = WorldMaterials.Transparent(new Color(0.95f, 0.95f, 0.95f, 0.7f), 0.4f);
            for (int i = -3; i <= 3; i++)
                Prim.Box(env, "stall", new Vector3(-44f, -0.04f, i * 5f), new Vector3(7f, 0.03f, 0.2f), white);

            // parked trailers
            BuildTrailer(env.transform, new Vector3(-44f, 0f, -12f), 90f, new Color(0.85f, 0.87f, 0.9f));
            BuildTrailer(env.transform, new Vector3(-44f, 0f, 12f), 90f, new Color(0.55f, 0.6f, 0.7f));
            BuildTrailer(env.transform, new Vector3(44f, 0f, -14f), 90f, new Color(0.8f, 0.6f, 0.3f));

            // shipping containers (north)
            BuildContainer(env.transform, new Vector3(-8f, 0f, 27f), new Color(0.75f, 0.25f, 0.2f));
            BuildContainer(env.transform, new Vector3(1f, 0f, 27f), new Color(0.2f, 0.45f, 0.75f));
            BuildContainer(env.transform, new Vector3(10f, 0f, 27f), new Color(0.3f, 0.6f, 0.35f));

            // fence
            var fenceMat = M(new Color(0.5f, 0.53f, 0.57f), 0.5f, 0.7f);
            for (float x = -56f; x <= 56f; x += 8f)
            {
                Prim.Box(env, "fence-post", new Vector3(x, 1.1f, -36f), new Vector3(0.14f, 2.2f, 0.14f), fenceMat);
                Prim.Box(env, "fence-post", new Vector3(x, 1.1f, 36f), new Vector3(0.14f, 2.2f, 0.14f), fenceMat);
            }
            for (float z = -36f; z <= 36f; z += 8f)
            {
                Prim.Box(env, "fence-post", new Vector3(-56f, 1.1f, z), new Vector3(0.14f, 2.2f, 0.14f), fenceMat);
                Prim.Box(env, "fence-post", new Vector3(56f, 1.1f, z), new Vector3(0.14f, 2.2f, 0.14f), fenceMat);
            }
            foreach (var y in new[] { 0.8f, 1.7f })
            {
                Prim.Box(env, "fence-rail", new Vector3(0, y, -36f), new Vector3(112f, 0.08f, 0.08f), fenceMat);
                Prim.Box(env, "fence-rail", new Vector3(0, y, 36f), new Vector3(112f, 0.08f, 0.08f), fenceMat);
                Prim.Box(env, "fence-rail", new Vector3(-56f, y, 0), new Vector3(0.08f, 0.08f, 72f), fenceMat);
                Prim.Box(env, "fence-rail", new Vector3(56f, y, 0), new Vector3(0.08f, 0.08f, 72f), fenceMat);
            }

            // yard light poles
            foreach (var p in new[] { new Vector3(-48f, 0, -28f), new Vector3(48f, 0, -28f), new Vector3(-48f, 0, 28f), new Vector3(48f, 0, 28f) })
            {
                Prim.Cylinder(env, "pole", p + Vector3.up * 4f, new Vector3(0.22f, 4f, 0.22f),
                    M(new Color(0.35f, 0.38f, 0.42f), 0.5f, 0.7f));
                Prim.Box(env, "pole-head", p + Vector3.up * 8.2f, new Vector3(1.2f, 0.3f, 0.6f),
                    WorldMaterials.Emissive(Color.white, new Color(1f, 0.95f, 0.8f), 1.6f));
            }
        }

        static void BuildTrailer(Transform parent, Vector3 pos, float yaw, Color body)
        {
            var t = new GameObject("trailer").transform;
            t.SetParent(parent, false);
            t.position = pos;
            t.rotation = Quaternion.Euler(0, yaw, 0);
            Prim.Box(t, "box", new Vector3(0, 2.1f, 0), new Vector3(9f, 3.2f, 2.6f), M(body, 0.4f));
            Prim.Box(t, "frame", new Vector3(0, 0.55f, 0), new Vector3(8.6f, 0.3f, 2.2f), M(DarkTrim, 0.5f, 0.6f));
            var wheel = M(new Color(0.12f, 0.12f, 0.13f), 0.6f);
            for (int i = -1; i <= 1; i += 2)
                for (float x = -3f; x <= 3f; x += 3f)
                {
                    var w = Prim.Cylinder(t, "wheel", new Vector3(x, 0.45f, i * 1.25f), new Vector3(0.85f, 0.3f, 0.85f), wheel);
                    w.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }
            // landing gear
            Prim.Box(t, "gear", new Vector3(3.6f, 0.45f, 0), new Vector3(0.2f, 0.9f, 0.2f), M(DarkTrim, 0.5f));
        }

        static void BuildContainer(Transform parent, Vector3 pos, Color body)
        {
            var c = new GameObject("container").transform;
            c.SetParent(parent, false);
            c.position = pos;
            var m = M(body, 0.5f, 0.4f);
            Prim.Box(c, "body", new Vector3(0, 1.4f, 0), new Vector3(6f, 2.7f, 2.4f), m);
            for (float x = -2.6f; x <= 2.6f; x += 0.65f)
                Prim.Box(c, "corrug", new Vector3(x, 1.4f, 1.22f), new Vector3(0.2f, 2.5f, 0.06f), m);
            Prim.Box(c, "doors", new Vector3(3.02f, 1.4f, 0), new Vector3(0.08f, 2.5f, 2.2f),
                M(new Color(body.r * 0.85f, body.g * 0.85f, body.b * 0.85f), 0.5f, 0.5f));
        }

        // ==================================================================
        // Actors
        // ==================================================================
        static void BuildActors(Transform root, WarehouseManager wh)
        {
            // ---- Forklift ----
            var flGo = new GameObject("Forklift");
            flGo.transform.SetParent(root, false);
            flGo.transform.position = new Vector3(Layout.ForkliftHomeX, 0f, Layout.ForkliftHomeZ);
            var fl = flGo.AddComponent<ForkliftController>();

            var body = new GameObject("body").transform;
            body.SetParent(flGo.transform, false);
            var yellow = M(new Color(0.95f, 0.72f, 0.05f), 0.45f, 0.15f);
            var black = M(new Color(0.12f, 0.12f, 0.14f), 0.5f);
            // chassis (faces +Z)
            Prim.Box(body, "chassis", new Vector3(0, 0.75f, -0.3f), new Vector3(1.3f, 0.75f, 2.2f), yellow);
            Prim.Box(body, "counterweight", new Vector3(0, 0.95f, -1.35f), new Vector3(1.35f, 1.0f, 0.7f),
                M(new Color(0.85f, 0.62f, 0.05f), 0.5f, 0.2f));
            Prim.Box(body, "hood", new Vector3(0, 1.35f, -0.5f), new Vector3(1.15f, 0.5f, 1.3f), yellow);
            // overhead guard
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    Prim.Box(body, "guard-post", new Vector3(sx * 0.55f, 1.9f, -0.55f + sz * 0.65f),
                        new Vector3(0.09f, 1.6f, 0.09f), black);
            Prim.Box(body, "roof", new Vector3(0, 2.75f, -0.55f), new Vector3(1.35f, 0.1f, 1.7f), yellow);
            // beacon
            Prim.Sphere(body, "beacon", new Vector3(0, 2.9f, -0.55f), new Vector3(0.2f, 0.16f, 0.2f),
                WorldMaterials.Emissive(new Color(1f, 0.5f, 0f), new Color(1f, 0.45f, 0f), 2.5f));
            // seat
            Prim.Box(body, "seat", new Vector3(0, 1.7f, -0.75f), new Vector3(0.5f, 0.5f, 0.5f), black);
            // mast
            for (int sx = -1; sx <= 1; sx += 2)
                Prim.Box(body, "mast", new Vector3(sx * 0.42f, 2.1f, 0.95f), new Vector3(0.12f, 4.2f, 0.16f),
                    M(new Color(0.35f, 0.37f, 0.4f), 0.5f, 0.7f));
            Prim.Box(body, "mast-top", new Vector3(0, 4.15f, 0.95f), new Vector3(1.0f, 0.12f, 0.16f),
                M(new Color(0.35f, 0.37f, 0.4f), 0.5f, 0.7f));
            // fork carriage (rises)
            var forkRise = new GameObject("forkRise").transform;
            forkRise.SetParent(body, false);
            forkRise.localPosition = new Vector3(0, 0.55f, 1.0f);
            Prim.Box(forkRise, "carriage", new Vector3(0, 0.25f, 0), new Vector3(1.0f, 0.6f, 0.12f),
                M(new Color(0.3f, 0.32f, 0.35f), 0.5f, 0.7f));
            for (int sx = -1; sx <= 1; sx += 2)
                Prim.Box(forkRise, "fork", new Vector3(sx * 0.33f, -0.05f, 0.55f), new Vector3(0.14f, 0.09f, 1.1f),
                    M(new Color(0.55f, 0.57f, 0.6f), 0.5f, 0.8f));
            // wheels
            var wheelM = M(new Color(0.12f, 0.12f, 0.13f), 0.6f);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                var wf = Prim.Cylinder(body, "wheel", new Vector3(sx * 0.62f, 0.42f, 0.45f), new Vector3(0.8f, 0.26f, 0.8f), wheelM);
                wf.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                var wr = Prim.Cylinder(body, "wheel", new Vector3(sx * 0.62f, 0.35f, -1.1f), new Vector3(0.62f, 0.24f, 0.62f), wheelM);
                wr.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            fl.Bind(body, forkRise);
            wh.Forklift = fl;

            // ---- Trucks ----
            // both docks are entered nose-out (reversing in): west nose = -X (yaw -90), east nose = +X (yaw +90)
            wh.ReceivingTruck = BuildTruck(root, "ReceivingTruck", new Vector3(-52f, 0f, -3f), -90f,
                new Color(0.25f, 0.45f, 0.85f));
            wh.ShippingTruck = BuildTruck(root, "ShippingTruck", new Vector3(52f, 0f, -8f), 90f,
                new Color(0.85f, 0.35f, 0.15f));

            // ---- Workers ----
            CreateWorker(root, "Worker1", new[] { new Vector3(-26f, 0, -16f), new Vector3(10f, 0, -16f) },
                new Color(0.25f, 0.35f, 0.6f));
            CreateWorker(root, "Worker2", new[] { new Vector3(-18f, 0, -10f), new Vector3(-18f, 0, 10f) },
                new Color(0.3f, 0.5f, 0.35f));
            CreateWorker(root, "Worker3", new[] { new Vector3(-2f, 0, 12f), new Vector3(14f, 0, 12f) },
                new Color(0.55f, 0.35f, 0.5f));
        }

        static TruckActor BuildTruck(Transform root, string name, Vector3 pos, float initialYaw, Color cabColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = pos;
            var actor = go.AddComponent<TruckActor>();

            var body = new GameObject("body").transform;
            body.SetParent(go.transform, false);
            body.rotation = Quaternion.Euler(0f, initialYaw, 0f);
            // model nose (cab) is built along +X; rotate the model so the nose maps to body +Z
            var model = new GameObject("model").transform;
            model.SetParent(body, false);
            model.localRotation = Quaternion.Euler(0f, -90f, 0f);

            var trailerCol = M(new Color(0.9f, 0.91f, 0.93f), 0.45f);
            var cab = M(cabColor, 0.5f, 0.25f);
            var dark = M(DarkTrim, 0.5f, 0.4f);
            var glass = WorldMaterials.Transparent(new Color(0.2f, 0.3f, 0.4f, 0.85f), 0.95f);
            var wheelM = M(new Color(0.1f, 0.1f, 0.11f), 0.6f);

            // trailer (behind cab, cab nose = +X in model space)
            Prim.Box(model, "trailer", new Vector3(-2.6f, 2.3f, 0), new Vector3(8.4f, 3.1f, 2.6f), trailerCol);
            Prim.Box(model, "trailer-rib", new Vector3(-2.6f, 2.3f, 1.31f), new Vector3(8.2f, 2.9f, 0.05f),
                M(new Color(0.8f, 0.82f, 0.85f), 0.5f));
            Prim.Box(model, "trailer-floor", new Vector3(-2.6f, 0.7f, 0), new Vector3(8.4f, 0.25f, 2.4f), dark);
            // cab
            Prim.Box(model, "cab-base", new Vector3(2.6f, 1.1f, 0), new Vector3(2.2f, 1.3f, 2.4f), cab);
            Prim.Box(model, "cab-top", new Vector3(2.4f, 2.4f, 0), new Vector3(1.9f, 1.5f, 2.3f), cab);
            Prim.Box(model, "windshield", new Vector3(3.36f, 2.5f, 0), new Vector3(0.1f, 1.1f, 2.0f), glass);
            Prim.Box(model, "grille", new Vector3(3.75f, 1.0f, 0), new Vector3(0.2f, 0.9f, 2.1f), dark);
            Prim.Box(model, "bumper", new Vector3(3.85f, 0.5f, 0), new Vector3(0.3f, 0.4f, 2.5f), dark);
            for (int s = -1; s <= 1; s += 2)
                Prim.Box(model, "headlight", new Vector3(3.9f, 1.15f, s * 0.9f), new Vector3(0.1f, 0.25f, 0.4f),
                    WorldMaterials.Emissive(Color.white, new Color(1f, 0.95f, 0.8f), 2f));
            // wheels
            foreach (float x in new float[] { 3.0f, -1.2f, -2.6f, -3.9f })
                for (int s = -1; s <= 1; s += 2)
                {
                    var w = Prim.Cylinder(model, "wheel", new Vector3(x, 0.55f, s * 1.25f), new Vector3(1.0f, 0.32f, 1.0f), wheelM);
                    w.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }
            // marker lights
            foreach (float x in new float[] { -6f, -4.2f, -2.4f, -0.6f, 1.2f })
                Prim.Box(model, "marker", new Vector3(x, 3.9f, 1.2f), new Vector3(0.25f, 0.1f, 0.1f),
                    WorldMaterials.Emissive(new Color(1f, 0.6f, 0.1f), new Color(1f, 0.55f, 0.1f), 1.6f));

            actor.Bind(body);
            actor.LockYaw = true;
            // Collider sits on model space so it matches the trailer/cab without covering dock-threshold pallets.
            Prim.AddCollider(model.gameObject, new Vector3(-1.4f, 2.2f, 0f), new Vector3(10.6f, 4.4f, 2.7f));
            return actor;
        }

        static void CreateWorker(Transform root, string name, Vector3[] path, Color uniform)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = path[0];
            var w = go.AddComponent<WorkerActor>();
            w.Build(path, uniform, new Color(0.85f, 0.68f, 0.55f));
        }
    }
}
