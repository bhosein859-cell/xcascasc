using System;
using UnityEngine;

namespace WarehouseTycoon.Core
{
    /// <summary>
    /// Lightweight static event bus decoupling simulation systems from presentation (UI / audio / world).
    /// </summary>
    public static class GameEvents
    {
        // ---- Economy ----
        public static event Action<double> MoneyChanged;
        public static event Action<string, double> MetricChanged;   // metricKey, value
        public static event Action<int> DayChanged;                 // newDay

        // ---- Inventory / orders ----
        public static event Action StockChanged;
        public static event Action OrdersChanged;

        // ---- Missions / education ----
        public static event Action<MissionStateChanged> MissionStateChanged;
        public static event Action<ObjectiveProgress> ObjectiveProgressed;
        public static event Action<Education.Feedback> FeedbackShown;
        public static event Action<string> ToastRaised;             // simple localized toast (FA text)
        public static event Action<System.Collections.Generic.List<UIActionSpec>> ActionsChanged;

        // ---- Save ----
        public static event Action SaveCompleted;
        public static event Action LoadCompleted;

        // ---- World ----
        public static event Action<int> SpeedChanged;               // 1..4

        // ---- Raisers (always safe, never throw into callers) ----
        public static void RaiseMoney(double v) => Safe(MoneyChanged, v);
        public static void RaiseMetric(string key, double v) => Safe(MetricChanged, key, v);
        public static void RaiseDay(int d) => Safe(DayChanged, d);
        public static void RaiseStock() => Safe(StockChanged);
        public static void RaiseOrders() => Safe(OrdersChanged);
        public static void RaiseMission(MissionStateChanged s) => Safe(MissionStateChanged, s);
        public static void RaiseObjective(ObjectiveProgress p) => Safe(ObjectiveProgressed, p);
        public static void RaiseFeedback(Education.Feedback f) => Safe(FeedbackShown, f);
        public static void RaiseToast(string t) => Safe(ToastRaised, t);
        public static void RaiseActions(System.Collections.Generic.List<UIActionSpec> a) => Safe(ActionsChanged, a);
        public static void RaiseSaveCompleted() => Safe(SaveCompleted);
        public static void RaiseLoadCompleted() => Safe(LoadCompleted);
        public static void RaiseSpeed(int s) => Safe(SpeedChanged, s);

        static void Safe<T>(Action<T> h, T arg) { try { h?.Invoke(arg); } catch (Exception e) { Debug.LogException(e); } }
        static void Safe<T1, T2>(Action<T1, T2> h, T1 a, T2 b) { try { h?.Invoke(a, b); } catch (Exception e) { Debug.LogException(e); } }
        static void Safe(Action h) { try { h?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }
    }

    /// <summary>Mission level state change pushed to the UI.</summary>
    [Serializable]
    public class MissionStateChanged
    {
        public int missionIndex;
        public string code;
        public string titleFa;
        public string titleEn;
        public bool completed;
    }

    /// <summary>Single objective progress push.</summary>
    [Serializable]
    public class ObjectiveProgress
    {
        public int missionIndex;
        public int objectiveIndex;
        public int current;
        public int target;
        public string descFa;
        public string descEn;
        public bool done;
    }

    /// <summary>Declarative action button shown in the contextual bottom bar.</summary>
    [Serializable]
    public class UIActionSpec
    {
        public string id;
        public string labelFa;
        public string labelEn;
        public bool enabled = true;

        public UIActionSpec(string id, string fa, string en, bool enabled = true)
        {
            this.id = id; labelFa = fa; labelEn = en; this.enabled = enabled;
        }
    }
}
