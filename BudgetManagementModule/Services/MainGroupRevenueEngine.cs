using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>008 Ana grup geliri. Görünüm ve dönem fişi yeniden okumaz.</summary>

    public static partial class MainGroupRevenueEngine
    {
        public const string Menu = "Gelir Bütçe Raporu";
        public const string Band = Menu;
        public const string ValueActual = "Fiili";
        public const string ValueBudget = "Bütçe";
        public const string ValueCompare = "Bütçe Fiili Karşılaştırma";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static readonly object CacheGate = new object();
        static readonly Dictionary<string, Source> Cache = new Dictionary<string, Source>(StringComparer.Ordinal);

        public static void Forget(int companyId, int year)
        {
            lock (CacheGate)
                Cache.Remove(companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture));
        }

        public static Source Load(int companyId, int year)
        {
            Source source = new Source { Year = year };
            if (companyId <= 0)
            {
                source.Note = "Şirket seçili değil.";
                return source;
            }
            ActualStamp.Refresh(companyId, year);
            string key = companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture);
            lock (CacheGate)
            {
                Source hit;
                if (Cache.TryGetValue(key, out hit))
                    return hit;
            }
            source.Facts = ReadFacts(companyId, year);
            MergeFacts(source.Facts, ReadActualFacts(companyId, year));
            source.Groups = ReadGroups(companyId);
            source.Services = ReadServices(companyId, year);
            MergeServices(source.Services, ReadActualServices(companyId, year));
            source.Kur = ReadEur(companyId, year);
            source.ActualKur = ReadActualEur(companyId, year);
            lock (CacheGate)
            {
                Source hit;
                if (Cache.TryGetValue(key, out hit))
                    return hit;
                Cache[key] = source;
            }
            return source;
        }
    }
}
