using System.Collections.Generic;
using UnityEngine;

namespace WarehouseTycoon.Inventory
{
    /// <summary>Static catalogue of warehouse SKUs used across all missions.</summary>
    public class ItemDef
    {
        public string Id;
        public string NameFa;
        public string NameEn;
        public string Category;        // A | B | C  (ABC analysis)
        public double UnitValue;       // $ per box
        public double UnitCost;        // purchase cost per box
        public int VolumeUnits;        // pallet-equivalent units consumed by one stack visual
        public int ShelfLifeDays;      // 0 = non-perishable
        public int LeadTimeDays;       // supplier lead time
        public Color Color;            // box colour in the 3D world
        public bool ColdChain;         // requires cold storage

        public ItemDef(string id, string fa, string en, string cat, double value, double cost,
            int volume, int shelfLife, int leadTime, Color color, bool cold = false)
        {
            Id = id; NameFa = fa; NameEn = en; Category = cat;
            UnitValue = value; UnitCost = cost; VolumeUnits = volume;
            ShelfLifeDays = shelfLife; LeadTimeDays = leadTime; Color = color; ColdChain = cold;
        }
    }

    public static class ItemCatalog
    {
        static List<ItemDef> _items;

        public static IReadOnlyList<ItemDef> Items
        {
            get
            {
                if (_items == null) Build();
                return _items;
            }
        }

        public static ItemDef Get(string id)
        {
            foreach (var it in Items) if (it.Id == id) return it;
            return null;
        }

        static void Build()
        {
            _items = new List<ItemDef>
            {
                // A class — high consumption value
                new ItemDef("rice",      "برنج درجه یک",      "Basmati Rice",     "A", 42, 30, 2, 720, 4, new Color(0.85f,0.78f,0.55f)),
                new ItemDef("oil",       "روغن خوراکی",       "Cooking Oil",      "A", 36, 26, 2, 365, 3, new Color(0.95f,0.80f,0.25f)),
                new ItemDef("sugar",     "شکر سفید",          "White Sugar",      "A", 30, 21, 2, 540, 4, new Color(0.94f,0.94f,0.94f)),
                new ItemDef("tea",       "چای بسته‌بندی‌شده",  "Packaged Tea",     "A", 55, 38, 1, 540, 5, new Color(0.25f,0.45f,0.25f)),

                // B class
                new ItemDef("milk",      "شیر پاستوریزه",     "Fresh Milk",       "B", 24, 16, 2, 7,  1, new Color(0.92f,0.95f,0.98f), cold: true),
                new ItemDef("yogurt",    "ماست پرچرب",        "Yogurt",           "B", 22, 15, 2, 14, 1, new Color(0.85f,0.90f,0.95f), cold: true),
                new ItemDef("cheese",    "پنیر فتا",          "Feta Cheese",      "B", 45, 32, 2, 30, 2, new Color(0.96f,0.93f,0.80f), cold: true),
                new ItemDef("beverage",  "نوشیدنی گازدار",    "Soft Drinks",      "B", 28, 19, 2, 300, 3, new Color(0.80f,0.20f,0.25f)),
                new ItemDef("detergent", "پودر لباس‌شویی",     "Laundry Detergent","B", 33, 23, 2, 720, 6, new Color(0.30f,0.50f,0.85f)),

                // C class — low consumption value, slow movers
                new ItemDef("towel",     "حوله نخی",          "Cotton Towels",    "C", 18, 11, 1, 0,  8, new Color(0.75f,0.60f,0.50f)),
                new ItemDef("lamp",      "لامپ LED",          "LED Bulbs",        "C", 15, 9,  1, 0,  9, new Color(0.90f,0.90f,0.70f)),
                new ItemDef("battery",   "باتری قلمی",        "AA Batteries",     "C", 20, 12, 1, 1080, 10, new Color(0.20f,0.20f,0.22f)),
                new ItemDef("batterycold","یخچالی منجمد",      "Frozen Meat",      "C", 60, 44, 2, 90, 2, new Color(0.85f,0.55f,0.55f), cold: true),
            };
        }

        public static ItemDef ByCategory(string cat)
        {
            foreach (var it in Items) if (it.Category == cat) return it;
            return null;
        }
    }
}
