using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetReportEngine
    {
        sealed class PreparedFacts
        {
            public int CompanyId;
            public int Year;
            public Dictionary<string, ReportDef> Reports;
            public FactBundle Budget;
            public FactBundle Actual;
        }

        static readonly object LiveGate = new object();
        static readonly Dictionary<string, PreparedFacts> PreparedCache = new Dictionary<string, PreparedFacts>(StringComparer.Ordinal);
        static readonly Dictionary<string, FactBundle> LiveActualCache = new Dictionary<string, FactBundle>(StringComparer.Ordinal);
        static readonly Dictionary<int, Dictionary<string, string>> CostGroupsByCompany = new Dictionary<int, Dictionary<string, string>>();
        static int LiveEpoch;

        static string LiveKey(int companyId, int year)
        {
            return companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Bu şirket ve yılın tanım ve fiili kümesini düşürür.</summary>
        public static void Forget(int companyId, int year)
        {
            lock (LiveGate)
            {
                LiveEpoch++;
                PreparedCache.Remove(LiveKey(companyId, year));
                LiveActualCache.Remove(LiveKey(companyId, year));
                CostGroupsByCompany.Remove(companyId);
            }
        }

        static FactBundle CachedLiveActual(int companyId, int year)
        {
            ActualStamp.Refresh(companyId, year);
            string key = LiveKey(companyId, year);
            int epoch;
            lock (LiveGate)
            {
                if (LiveActualCache.TryGetValue(key, out FactBundle cached))
                    return cached;
                epoch = LiveEpoch;
            }
            FactBundle loaded = LoadLiveActual(companyId, year);
            lock (LiveGate)
            {
                if (epoch != LiveEpoch)
                    return loaded;
                if (LiveActualCache.TryGetValue(key, out FactBundle raced))
                    return raced;
                LiveActualCache[key] = loaded;
                return loaded;
            }
        }
    }
}
