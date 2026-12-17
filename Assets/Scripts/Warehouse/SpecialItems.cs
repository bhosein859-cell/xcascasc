using UnityEngine;
using WarehouseTycoon.Inventory;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// A pallet waiting at the receiving dock threshold (Mission 01 unloading target).
    /// Not yet registered in inventory — clicking it sends it to the next free receiving slot.
    /// </summary>
    public class IncomingCargo : MonoBehaviour
    {
        public string ItemId;
        public int Qty;
        public string TargetSlotId;
        public bool Unloading;
        public bool Unloaded { get; private set; }

        public void Setup(string itemId, int qty)
        {
            ItemId = itemId;
            Qty = qty;
            var def = ItemCatalog.Get(itemId);
            var mat = WorldMaterials.Get(def != null ? def.Color : new Color(0.7f, 0.55f, 0.35f), 0.15f);

            // pallet + 2 layers of boxes
            var pal = WorldMaterials.Get(new Color(0.45f, 0.32f, 0.18f), 0.2f);
            Prim.Box(transform, "pallet", new Vector3(0, 0.1f, 0), new Vector3(1.7f, 0.2f, 1.7f), pal);
            for (int i = 0; i < 4; i++)
            {
                float gx = (i % 2) * 0.8f - 0.4f;
                float gz = (i / 2) * 0.8f - 0.4f;
                Prim.Box(transform, "box", new Vector3(gx, 0.6f, gz), new Vector3(0.76f, 0.6f, 0.76f), mat);
                Prim.Box(transform, "box2", new Vector3(gx, 1.2f, gz), new Vector3(0.76f, 0.6f, 0.76f), mat);
            }
            // subtle amber beacon ring so the player spots clickable pallets immediately
            var ringMat = WorldMaterials.Emissive(new Color(0.95f, 0.65f, 0.15f), new Color(0.95f, 0.65f, 0.15f), 0.9f);
            Prim.Cylinder(transform, "cue-ring", new Vector3(0, 0.04f, 0), new Vector3(2.2f, 0.02f, 2.2f), ringMat);
            Prim.AddCollider(gameObject, new Vector3(0, 0.9f, 0), new Vector3(2.1f, 2.0f, 2.1f));
        }

        public void MarkUnloaded()
        {
            Unloading = false;
            Unloaded = true;
            var ring = transform.Find("cue-ring");
            if (ring != null) Destroy(ring.gameObject);
        }
    }

    /// <summary>Item under inspection on a QC table (Mission 01 quality control).</summary>
    public class InspectionItem : MonoBehaviour
    {
        public string ItemId;
        public bool Defective;
        public string ClueFa;
        public string ClueEn;
        public bool Inspected { get; private set; }
        public int TableIndex;

        public void Setup(string itemId, bool defective, int tableIndex, string clueFa = null, string clueEn = null)
        {
            ItemId = itemId;
            Defective = defective;
            TableIndex = tableIndex;
            ClueFa = clueFa ?? (defective
                ? "پلمپ کارتن آسیب دیده و برچسب مغایرت دارد."
                : "بسته‌بندی سالم، پلمپ دست‌نخورده و مطابق بارنامه است.");
            ClueEn = clueEn ?? (defective
                ? "Carton seal is damaged and the label shows a discrepancy."
                : "Packaging intact, seal unbroken, matches the packing slip.");

            var def = ItemCatalog.Get(itemId);
            var mat = WorldMaterials.Get(def != null ? def.Color : new Color(0.8f, 0.7f, 0.5f), 0.15f);
            var carton = Prim.Box(transform, "carton", new Vector3(0, 0.4f, 0), new Vector3(1.05f, 0.75f, 0.85f), mat);

            // Visible damage cue on defective cartons so inspection is skill-based, not guessing.
            if (defective)
            {
                carton.transform.localRotation = Quaternion.Euler(0f, 10f, -7f);
                Prim.Box(carton.transform, "defect-stripe", new Vector3(0.32f, 0.0f, 0f),
                    new Vector3(0.10f, 1.04f, 1.04f),
                    WorldMaterials.Get(new Color(0.9f, 0.18f, 0.14f), 0.4f));
            }
            Prim.AddCollider(gameObject, new Vector3(0, 0.4f, 0), new Vector3(1.3f, 1.0f, 1.1f));
        }

        public void MarkInspected(bool correct)
        {
            Inspected = true;
            var color = correct
                ? new Color(0.2f, 0.9f, 0.45f)
                : new Color(0.95f, 0.3f, 0.2f);
            var mat = WorldMaterials.Emissive(color, color, 0.6f);
            var ring = new GameObject("result-ring").transform;
            ring.SetParent(transform, false);
            ring.localPosition = new Vector3(0, 0.03f, 0);
            Prim.Cylinder(ring, "r", Vector3.zero, new Vector3(1.45f, 0.02f, 1.45f), mat);
        }
    }
}
