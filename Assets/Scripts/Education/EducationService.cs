using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace WarehouseTycoon.Education
{
    /// <summary>
    /// Educational payload shown after each meaningful decision:
    /// English term + Persian equivalent + scientific reason + short management tip.
    /// </summary>
    [Serializable]
    public struct Feedback
    {
        public string verdict;   // good | bad | info
        public string termEn;
        public string termFa;
        public string reason;
        public string tip;

        public static Feedback Good(string en, string fa, string reason, string tip)
            => new Feedback { verdict = "good", termEn = en, termFa = fa, reason = reason, tip = tip };
        public static Feedback Bad(string en, string fa, string reason, string tip)
            => new Feedback { verdict = "bad", termEn = en, termFa = fa, reason = reason, tip = tip };
        public static Feedback Info(string en, string fa, string reason, string tip)
            => new Feedback { verdict = "info", termEn = en, termFa = fa, reason = reason, tip = tip };
    }

    /// <summary>
    /// Warehouse-management knowledge base: formulas, term glossary and feedback dispatch.
    /// Used by missions and by the end-of-game analytical report.
    /// </summary>
    public static class EducationService
    {
        public static readonly List<Feedback> Glossary = new List<Feedback>();

        public static void Show(Feedback f)
        {
            Glossary.Add(f);
            Core.GameEvents.RaiseFeedback(f);
        }

        // ------------------------------------------------------------------
        // Formulas (all documented in Documentation/GAME_DESIGN.md)
        // ------------------------------------------------------------------

        /// <summary>ROP = (average daily demand × lead time) + safety stock</summary>
        public static int ReorderPoint(double avgDailyDemand, int leadTimeDays, double safetyStock)
            => Mathf.CeilToInt((float)(avgDailyDemand * leadTimeDays + safetyStock));

        /// <summary>Safety stock = z × σ_demand × √leadTime</summary>
        public static double SafetyStock(double z, double dailySigma, int leadTimeDays)
            => z * dailySigma * Math.Sqrt(Math.Max(1, leadTimeDays));

        /// <summary>EOQ = √(2 × D × S / H)  — D annual demand, S order cost, H holding cost/unit/year</summary>
        public static int EconomicOrderQuantity(double annualDemand, double orderCost, double holdingCostPerUnit)
        {
            if (annualDemand <= 0 || holdingCostPerUnit <= 0) return 0;
            return Mathf.Max(1, Mathf.CeilToInt((float)Math.Sqrt(2.0 * annualDemand * orderCost / holdingCostPerUnit)));
        }

        /// <summary>Space utilization = occupied units / total capacity</summary>
        public static double SpaceUtilization(int used, int total) => total <= 0 ? 0 : (double)used / total;

        /// <summary>Inventory accuracy = 1 − (wrong records / total records)</summary>
        public static double InventoryAccuracy(long correct, long total) => total <= 0 ? 1.0 : (double)correct / total;

        /// <summary>Order fill rate = lines shipped complete / lines due</summary>
        public static double FillRate(long complete, long due) => due <= 0 ? 1.0 : (double)complete / due;

        /// <summary>ABC: A ≈ 80% of consumption value on ~20% of SKUs, B ≈ 15% / 30%, C ≈ 5% / 50%.</summary>
        public static string AbcExplanation(string itemFa, string cls)
        {
            switch (cls)
            {
                case "A":
                    return $"{itemFa} کلاس A است: حدود ۸۰٪ ارزش مصرف از ۲۰٪ کالاها می‌آید. باید نزدیک‌ترین مسیر برداشت (Golden Zone) را بگیرد.";
                case "B":
                    return $"{itemFa} کلاس B است: حدود ۱۵٪ ارزش مصرف با ۳۰٪ کالاها. جانمایی میانی و بازبینی دوره‌ای مناسب است.";
                default:
                    return $"{itemFa} کلاس C است: تنها ۵٪ ارزش مصرف از ۵۰٪ کالاها. جانمایی در دورترین قفسه‌ها هزینه را حداقل می‌کند.";
            }
        }

        /// <summary>Short bilingual management tip used across the game.</summary>
        public static string Term(string en, string fa) => $"{fa} ({en})";

        public static string BuildReport(IReadOnlyDictionary<string, double> metrics, double score, string grade)
        {
            var sb = new StringBuilder();
            sb.AppendLine("گزارش تحلیلی عملکرد — Performance Report");
            sb.AppendLine("========================================");
            foreach (var kv in metrics)
                sb.AppendLine($"{kv.Key}: {kv.Value:0.##}");
            sb.AppendLine($"SCORE: {score:0}  GRADE: {grade}");
            return sb.ToString();
        }
    }
}
