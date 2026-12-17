using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WarehouseTycoon.Core;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>A navigation corridor: horizontal (z fixed) or vertical (x fixed) open lane.</summary>
    public class Lane
    {
        public int Id;
        public bool Vertical;
        public float Fixed;     // x for vertical lanes, z for horizontal lanes
        public float Min, Max;  // range along the travel axis
        public List<int> Neighbors = new List<int>();

        public float DistanceTo(Vector3 p)
        {
            float along = Vertical ? p.z : p.x;
            float clamped = Mathf.Clamp(along, Min, Max);
            float dx = Vertical ? p.x - Fixed : 0f;
            float dz = Vertical ? 0f : p.z - Fixed;
            float da = along - clamped;
            return Mathf.Sqrt(dx * dx + dz * dz + da * da);
        }

        public Vector3 ClosestPoint(Vector3 p)
        {
            float along = Mathf.Clamp(Vertical ? p.z : p.x, Min, Max);
            return Vertical ? new Vector3(Fixed, 0f, along) : new Vector3(along, 0f, Fixed);
        }
    }

    /// <summary>
    /// Warehouse runtime registry: storage locations, corridor graph, forklift/truck handles
    /// and the BFS corridor router used by every agent.
    /// </summary>
    public class WarehouseManager : MonoBehaviour
    {
        public static WarehouseManager Instance { get; private set; }

        public List<StorageLocation> Locations = new List<StorageLocation>();
        public List<Lane> Lanes = new List<Lane>();

        public ForkliftController Forklift;
        public TruckActor ReceivingTruck;
        public TruckActor ShippingTruck;

        public Vector3 ShippingStaging = new Vector3(24f, 0f, -5.5f);

        public void Initialize() => Instance = this;

        public void Register(StorageLocation loc)
        {
            loc.transform.SetParent(transform, false);
            Locations.Add(loc);
        }

        public StorageLocation Find(string id) => Locations.FirstOrDefault(l => l.Id == id);

        public IEnumerable<StorageLocation> ByZone(Zone z) => Locations.Where(l => l.Zone == z);

        // ------------------------------------------------------------------
        // Corridor graph
        // ------------------------------------------------------------------
        public void BuildLaneGraph()
        {
            Lanes.Clear();

            void H(float z, float min, float max) => Lanes.Add(new Lane { Id = Lanes.Count, Vertical = false, Fixed = z, Min = min, Max = max });
            void V(float x, float min, float max) => Lanes.Add(new Lane { Id = Lanes.Count, Vertical = true, Fixed = x, Min = min, Max = max });

            // main artery
            H(Layout.CorrH0Z, -29f, 28f);

            // receiving + QC lanes
            H(-1f, -28f, -18f);
            H(3f, -28f, -17f);
            H(7f, -28f, -18f);
            H(-2f, -18f, -17f);
            H(8f, -18f, -17f);

            // floor storage lanes
            H(-3f, Layout.CorrV1X, Layout.CorrV2X);
            H(3f, Layout.CorrV1X, Layout.CorrV2X);

            // rack aisles
            foreach (var z in Layout.RackAisles) H(z, Layout.CorrV2X, Layout.CorrV3X);

            // north strip / packing lanes
            H(Layout.CorrH2Z, Layout.CorrV2X, Layout.CorrV3X);
            H(Layout.CorrH3Z, Layout.CorrV2X, Layout.CorrV3X);

            // picking aisles
            H(-14.5f, Layout.CorrV3X, 27.5f);
            H(-9.2f, Layout.CorrV3X, 27.5f);

            // shipping staging lanes
            H(-5.5f, Layout.CorrV3X, 27f);
            H(5f, Layout.CorrV3X, 27f);

            // cold entry strip + vertical cold aisles
            H(Layout.ColdEntryZ, Layout.CorrV3X, Layout.ColdAisleX);
            V(Layout.ColdAccessWest, Layout.ColdEntryZ, 17f);
            V(Layout.ColdAisleX, Layout.ColdEntryZ, 17f);

            // vertical corridors
            V(Layout.CorrV0X, Layout.V0Min, Layout.V0Max);
            V(Layout.CorrV1X, Layout.V1Min, Layout.V1Max);
            V(Layout.CorrV2X, Layout.V2Min, Layout.V2Max);
            V(Layout.CorrV3X, Layout.V3Min, Layout.V3Max);

            // adjacency
            for (int i = 0; i < Lanes.Count; i++)
                for (int j = i + 1; j < Lanes.Count; j++)
                {
                    var a = Lanes[i]; var b = Lanes[j];
                    if (a.Vertical == b.Vertical)
                    {
                        if (Mathf.Abs(a.Fixed - b.Fixed) < 0.01f &&
                            Mathf.Max(a.Min, b.Min) <= Mathf.Min(a.Max, b.Max))
                        {
                            a.Neighbors.Add(b.Id); b.Neighbors.Add(a.Id);
                        }
                    }
                    else
                    {
                        var v = a.Vertical ? a : b;
                        var h = a.Vertical ? b : a;
                        if (v.Fixed >= h.Min - 0.01f && v.Fixed <= h.Max + 0.01f &&
                            h.Fixed >= v.Min - 0.01f && h.Fixed <= v.Max + 0.01f)
                        {
                            a.Neighbors.Add(b.Id); b.Neighbors.Add(a.Id);
                        }
                    }
                }
        }

        static Vector3 Junction(Lane a, Lane b)
        {
            if (a.Vertical && !b.Vertical) return new Vector3(a.Fixed, 0f, b.Fixed);
            if (b.Vertical && !a.Vertical) return new Vector3(b.Fixed, 0f, a.Fixed);
            // collinear overlap → midpoint of overlap
            float lo = Mathf.Max(a.Min, b.Min), hi = Mathf.Min(a.Max, b.Max);
            float mid = Mathf.Clamp((lo + hi) * 0.5f, lo, hi);
            return a.Vertical ? new Vector3(a.Fixed, 0f, mid) : new Vector3(mid, 0f, a.Fixed);
        }

        public int NearestLane(Vector3 p)
        {
            int best = -1; float bd = float.MaxValue;
            foreach (var l in Lanes)
            {
                float d = l.DistanceTo(p);
                if (d < bd) { bd = d; best = l.Id; }
            }
            return best;
        }

        /// <summary>Shortest corridor path between two points that sit on known lanes.</summary>
        public Vector3[] Route(Vector3 from, int fromLane, Vector3 to, int toLane)
        {
            if (fromLane < 0) fromLane = NearestLane(from);
            if (toLane < 0) toLane = NearestLane(to);
            if (fromLane < 0 || toLane < 0) return new[] { from, to };
            if (fromLane == toLane) return new[] { from, to };

            // BFS over lanes
            var prev = new Dictionary<int, int>();
            var q = new Queue<int>();
            q.Enqueue(fromLane);
            prev[fromLane] = -1;
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                if (cur == toLane) break;
                foreach (var n in Lanes[cur].Neighbors)
                    if (!prev.ContainsKey(n)) { prev[n] = cur; q.Enqueue(n); }
            }
            if (!prev.ContainsKey(toLane)) return new[] { from, to };

            var lanePath = new List<int>();
            int walk = toLane;
            while (walk != -1) { lanePath.Add(walk); walk = prev[walk]; }
            lanePath.Reverse();

            var pts = new List<Vector3> { from };
            for (int i = 0; i < lanePath.Count - 1; i++)
                pts.Add(Junction(Lanes[lanePath[i]], Lanes[lanePath[i + 1]]));
            pts.Add(to);
            return pts.ToArray();
        }

        /// <summary>Route forklift from its current position to a storage location's access point.</summary>
        public Vector3[] RouteFrom(Vector3 from, StorageLocation target)
        {
            int fl = NearestLane(from);
            return Route(from, fl, target.Access, target.LaneId);
        }

        public Vector3[] RouteLocations(StorageLocation a, StorageLocation b)
            => Route(a.Access, a.LaneId, b.Access, b.LaneId);

        public void RefreshAllVisuals()
        {
            foreach (var l in Locations) l.RefreshVisual();
        }

        void Awake() => Initialize();

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
