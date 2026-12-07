using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Reports;

namespace BudgetManagementModule.Services
{
    /// <summary>IE-BMM-2026-020 kabulü. Veritabanı açmadan bellek tanımıyla çalışır.</summary>
    public static class BudgetReportScreenAcceptance
    {
        public static string Verify()
        {
            if (!BudgetReportAcceptance.CoverUntouched())
                return "Bütçe Kapak raporu durmuyor.";

            string contract = VerifyContract();
            if (contract != null)
                return contract;

            string h740 = VerifyH740StaysOneRow();
            if (h740 != null)
                return h740;

            string hidden = VerifyInternalAndCostCenter();
            if (hidden != null)
                return hidden;

            string services = VerifyServices();
            if (services != null)
                return services;

            string icmal = VerifyIcmalReadsGider();
            if (icmal != null)
                return icmal;

            string missing = VerifyInactiveGider();
            if (missing != null)
                return missing;

            string unknown = VerifyUnknownCode();
            if (unknown != null)
                return unknown;

            return null;
        }

        static string VerifyContract()
        {
            IReadOnlyList<BudgetReportSeed.GenelLineContract> lines = BudgetReportSeed.FixedGenelContract();
            BudgetReportSeed.GenelLineContract gider = lines.FirstOrDefault(l => l.Code == "GIDER");
            if (gider == null || gider.Kind != BudgetReportLineKinds.Internal || gider.Expand != BudgetReportExpandModes.ByCostCenter)
                return "GIDER türü Internal ve açılımı ByCostCenter olmalı.";
            foreach (string code in new[] { "H740", "H760", "H770", "H780" })
            {
                BudgetReportSeed.GenelLineContract line = lines.FirstOrDefault(l => l.Code == code);
                if (line == null || line.Expand != BudgetReportExpandModes.None || line.Kind != BudgetReportLineKinds.Detail)
                    return code + " tek satır ve açılımı None olmalı.";
            }
            BudgetReportSeed.GenelLineContract diger = lines.FirstOrDefault(l => l.Code == "DIGER");
            if (diger == null || diger.IncludeInTotal)
                return "DIGER gelire eklenmemeli.";
            if (lines.All(l => l.Code != "GELIR_BORC"))
                return "GELIR_BORC satırı yok.";
            return null;
        }

        static string VerifyH740StaysOneRow()
        {
            BudgetReportMemoryReport report = Genel(new[]
            {
                FactLine("H740", "740", BudgetReportExpandModes.None, "740")
            });
            BudgetReportMemoryFact[] facts =
            {
                Expense("740.01", "740 hesap", "101", "GC01", 1, 40m),
                Expense("740.02", "740 hesap 2", "102", "GC01", 1, 60m)
            };
            BudgetReportRunResult open = BudgetReportEngine.RunMemory(new[] { report }, facts, "GENEL", true, true, false);
            BudgetReportRunResult closed = BudgetReportEngine.RunMemory(new[] { report }, facts, "GENEL", false, false, true);
            if (open.Error != null)
                return open.Error;
            if (closed.Error != null)
                return closed.Error;
            if (open.Rows.Count != 1 || closed.Rows.Count != 1)
                return "H740 anahtar değişince tek satır kalmalı.";
            if (!string.IsNullOrEmpty(open.Rows[0].Account) || !string.IsNullOrEmpty(closed.Rows[0].Account))
                return "H740 hesap kolonu boş olmalı.";
            if (open.Rows[0].Months[1] != 100m || closed.Rows[0].Months[1] != 100m)
                return "Hesap kapalıyken H740 ay tutarı açık tutarla aynı olmalı.";
            return null;
        }

        static string VerifyInternalAndCostCenter()
        {
            BudgetReportMemoryReport report = Genel(new[]
            {
                FactLine("G_GC01", "Bakım", BudgetReportExpandModes.None, "7", "GC01"),
                FactLine("C_GC01", "Bakım yerleri", BudgetReportExpandModes.ByCostCenter, "7", "GC01"),
                InternalGider()
            });
            BudgetReportMemoryFact[] facts =
            {
                Expense("770.01", "Bakım", "601", "GC01", 3, 15m),
                Expense("770.02", "Bakım", "602", "GC01", 3, 25m)
            };
            BudgetReportRunResult run = BudgetReportEngine.RunMemory(new[] { report }, facts, "GENEL", true, false, false);
            if (run.Error != null)
                return run.Error;
            BudgetReportResultRow gider = run.Rows.FirstOrDefault(r => r.LineCode == "GIDER");
            if (gider == null || gider.Months[3] != 40m)
                return "Internal GIDER ay tutarını taşımalı.";
            DataTable grid = BudgetReportEngine.ToGridTable(run);
            if (grid.Rows.Cast<DataRow>().Any(r => string.Equals(BudgetDb.Str(r["LineCode"]), "GIDER", StringComparison.OrdinalIgnoreCase)))
                return "GIDER ızgarada ve Excel tablosunda olmamalı.";
            if (grid.Rows.Cast<DataRow>().Any(r => string.Equals(BudgetDb.Str(r["LineCode"]), "C_GC01", StringComparison.OrdinalIgnoreCase)))
                return "Masraf yeri kapalıyken ByCostCenter satırı ızgarada olmamalı.";
            DataRow group = grid.Rows.Cast<DataRow>().FirstOrDefault(r => BudgetDb.Str(r["LineCode"]) == "G_GC01");
            if (group == null || BudgetDb.Dec(group["M3"]) != 40m)
                return "Grup tutarı None satırında durmalı.";
            if (grid.Rows.Count != 1)
                return "Izgaradaki satır sayısı Internal ve masraf yeri satırını saymamalı.";
            return null;
        }

        static string VerifyServices()
        {
            BudgetReportMemoryLine line = FactLine("HIZMET", "Tonaj", BudgetReportExpandModes.ByService, null);
            line.Sources[0].BudgetType = BudgetManagementConsts.SalesBudgetType;
            line.Sources[0].CdType = null;
            line.Sources[0].AccountPrefix = null;
            BudgetReportMemoryReport report = Genel(new[] { line });
            BudgetReportMemoryFact[] facts =
            {
                new BudgetReportMemoryFact
                {
                    BudgetType = BudgetManagementConsts.SalesBudgetType, Month = 1, Value = 3m,
                    ServiceCode = "A", ServiceName = "Temiz", ServiceReportCardCode = "T", ServiceReportCardName = "Aylık tonaj"
                },
                new BudgetReportMemoryFact
                {
                    BudgetType = BudgetManagementConsts.SalesBudgetType, Month = 1, Value = 4m,
                    ServiceCode = "B", ServiceName = "Üniforma", ServiceReportCardCode = "T", ServiceReportCardName = "Aylık tonaj"
                }
            };
            BudgetReportRunResult split = BudgetReportEngine.RunMemory(new[] { report }, facts, "GENEL", true, true, false);
            BudgetReportRunResult grouped = BudgetReportEngine.RunMemory(new[] { report }, facts, "GENEL", true, true, true);
            if (split.Error != null)
                return split.Error;
            if (grouped.Error != null)
                return grouped.Error;
            if (split.Rows.Count != 2)
                return "Grupla kapalıyken iki hizmet iki satır olmalı.";
            if (grouped.Rows.Count != 1)
                return "Aynı rapor kartı Grupla açıkken bir satır olmalı.";
            decimal splitSum = split.Rows.Sum(r => r.Months[1]);
            if (splitSum != grouped.Rows[0].Months[1] || splitSum != 7m)
                return "Hizmet ay toplamı gruplamadan sonra aynı kalmalı.";
            return null;
        }

        static string VerifyIcmalReadsGider()
        {
            BudgetReportMemoryReport genel = Genel(new[] { InternalGider() });
            BudgetReportMemoryReport icmal = Icmal();
            BudgetReportMemoryFact[] facts =
            {
                Expense("740.01", "Maaş", "101", "GC01", 2, 10m),
                Expense("740.01", "Yemek", "112", "GC01", 2, 5m)
            };
            BudgetReportRunResult first = BudgetReportEngine.RunMemory(new[] { genel, icmal }, facts, "ICMAL", true, true, false);
            BudgetReportRunResult second = BudgetReportEngine.RunMemory(new[] { genel, icmal }, facts, "ICMAL", false, false, true);
            if (first.Error != null)
                return first.Error;
            if (second.Error != null)
                return second.Error;
            BudgetReportResultRow maas = first.Rows.FirstOrDefault(r => r.LineCode == "MAAS");
            BudgetReportResultRow yemek = first.Rows.FirstOrDefault(r => r.LineCode == "YEMEK");
            if (maas == null || maas.Months[2] != 10m)
                return "İcmal maaşı 101 tutarını almalı.";
            if (yemek == null || yemek.Months[2] != 5m || maas.Months[2] == 15m)
                return "112 maaş satırına girmemeli.";
            if (second.Rows.First(r => r.LineCode == "MAAS").Months[2] != maas.Months[2])
                return "İcmal, genel ekran anahtarı değişince tutar değiştirmemeli.";
            return null;
        }

        static string VerifyInactiveGider()
        {
            BudgetReportMemoryLine gider = InternalGider();
            gider.InUse = false;
            BudgetReportMemoryReport genel = Genel(new[] { gider });
            BudgetReportRunResult run = BudgetReportEngine.RunMemory(new[] { genel, Icmal() }, new[] { Expense("740", "Maaş", "101", "GC01", 1, 8m) }, "ICMAL", true, true, false);
            if (run.Error == null || run.Error.IndexOf("GIDER", StringComparison.OrdinalIgnoreCase) < 0)
                return "Kullanım dışı GIDER icmalde bulunamamalı.";
            return null;
        }

        static string VerifyUnknownCode()
        {
            BudgetReportMemoryLine line = new BudgetReportMemoryLine
            {
                LineCode = "BOS",
                Label = "Boş",
                SortOrder = 10,
                LineKind = BudgetReportLineKinds.Formula,
                Sources = new List<BudgetReportMemorySource>
                {
                    new BudgetReportMemorySource { SourceKind = BudgetReportSourceKinds.Formula, Formula = "YOK_KOD" }
                }
            };
            BudgetReportRunResult run = BudgetReportEngine.RunMemory(new[] { Genel(new[] { line }) }, new BudgetReportMemoryFact[0], "GENEL", true, true, false);
            if (run.Error == null || run.Error.IndexOf("YOK_KOD", StringComparison.OrdinalIgnoreCase) < 0)
                return "Bilinmeyen satır kodu hesabı durdurmalı.";
            return null;
        }

        static BudgetReportMemoryReport Genel(IList<BudgetReportMemoryLine> lines)
        {
            return new BudgetReportMemoryReport
            {
                ReportCode = BudgetReportCodes.Genel,
                ReportLevel = BudgetReportLevels.Genel,
                Lines = lines.ToList()
            };
        }

        static BudgetReportMemoryReport Icmal()
        {
            return new BudgetReportMemoryReport
            {
                ReportCode = BudgetReportCodes.Icmal,
                ReportLevel = BudgetReportLevels.Icmal,
                SourceReportCode = BudgetReportCodes.Genel,
                Lines = new List<BudgetReportMemoryLine>
                {
                    ReportLine("MAAS", 10, "101", "103", "105"),
                    ReportLine("YEMEK", 20, "112")
                }
            };
        }

        static BudgetReportMemoryLine ReportLine(string code, int sort, params string[] centers)
        {
            BudgetReportMemorySource source = new BudgetReportMemorySource
            {
                SourceKind = BudgetReportSourceKinds.ReportLine,
                RefLineCode = "GIDER"
            };
            foreach (string center in centers)
                source.Members.Add(new KeyValuePair<string, string>(BudgetReportMemberKinds.CostCenter, center));
            return new BudgetReportMemoryLine
            {
                LineCode = code,
                Label = code,
                SortOrder = sort,
                IncludeInTotal = false,
                Sources = new List<BudgetReportMemorySource> { source }
            };
        }

        static BudgetReportMemoryLine InternalGider()
        {
            return FactLine("GIDER", "Gider", BudgetReportExpandModes.ByCostCenter, "7");
        }

        static BudgetReportMemoryLine FactLine(string code, string label, string expand, string prefix, string group = null)
        {
            BudgetReportMemorySource source = new BudgetReportMemorySource
            {
                SourceKind = BudgetReportSourceKinds.Fact,
                BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                CdType = BudgetManagementConsts.CDTypeExpense,
                AccountPrefix = prefix
            };
            if (!string.IsNullOrEmpty(group))
                source.Members.Add(new KeyValuePair<string, string>(BudgetReportMemberKinds.MainGroup, group));
            return new BudgetReportMemoryLine
            {
                LineCode = code,
                Label = label,
                Section = BudgetReportSections.Gider,
                SortOrder = code == "GIDER" ? 950 : 10,
                LineKind = code == "GIDER" ? BudgetReportLineKinds.Internal : BudgetReportLineKinds.Detail,
                ExpandMode = expand,
                IncludeInTotal = code != "GIDER",
                Sources = new List<BudgetReportMemorySource> { source }
            };
        }

        static BudgetReportMemoryFact Expense(string account, string name, string cost, string group, int month, decimal value)
        {
            return new BudgetReportMemoryFact
            {
                BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                CdType = BudgetManagementConsts.CDTypeExpense,
                AccountCode = account,
                AccountName = name,
                CostCenterCode = cost,
                CostCenterName = cost,
                MainGroupCode = group,
                MainGroupName = group,
                Month = month,
                Value = value
            };
        }
    }
}
