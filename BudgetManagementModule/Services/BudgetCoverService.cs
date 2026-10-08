using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public static class CoverKinds
    {
        public const string Meta = "Meta";
        public const string Header = "Header";
        public const string Detail = "Detail";
        public const string Total = "Total";
        public const string Ratio = "Ratio";
    }

    public sealed class CoverLine
    {
        public string Code;
        public string Label;
        public string Kind;
        public decimal[] Months = new decimal[13];
        public decimal Total;
    }

    /// <summary>
    /// Bütçe kapak formu: yılın gelir, gider, tonaj, kur ve kg başı özeti.
    /// Gelir grubu: kodu "GL" ile başlayan ana grup; diğerleri gider. "YIKAMA GELİRİ" grubunun tutarı satış bütçesinden (tip 1) gelir.
    /// Toplam ve oran kolonları yalnız seçili aylardan hesaplanır (months[m] = true).
    /// </summary>
    public static class BudgetCoverService
    {
        sealed class GroupTotal
        {
            public int RecId;
            public string Code;
            public string Name;
            public int IncomeOrder;
            public int ExpenseOrder;
            public decimal[] Months = new decimal[13];
        }

        public static bool[] AllMonths()
        {
            bool[] months = new bool[13];
            for (int m = 1; m <= 12; m++)
                months[m] = true;
            return months;
        }

        public static List<CoverLine> Budget(int companyId, int year, bool[] months = null)
        {
            return BuildForm(ReadBudgetGroups(companyId, year), ReadSalesBudget(companyId, year, "Quantity"), BudgetRates(year), months ?? AllMonths());
        }

        public static List<CoverLine> Actual(int companyId, int year, bool[] months = null)
        {
            return BuildForm(ReadActualGroups(companyId, year), ReadInvoiceKg(companyId, year), ActualRates(year), months ?? AllMonths());
        }

        static string Caption(string text)
        {
            return SLanguage.GetString(text);
        }

        #region Okuma

        static List<GroupTotal> ReadGroups(int companyId)
        {
            DataTable table = BudgetDb.Query("CoverGroups", @"
SELECT RecId, ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, IncomeOrderNo, ExpenseOrderNo
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
ORDER BY BudgetGroupCode, RecId", BudgetDb.Args("CompanyId", companyId));
            return table.Rows.Cast<DataRow>().Select(r => new GroupTotal
            {
                RecId = BudgetDb.Int(r["RecId"]),
                Code = BudgetDb.Str(r["Code"]).Trim(),
                Name = BudgetDb.Str(r["Name"]).Trim(),
                IncomeOrder = BudgetGroupOrder.Key(r["IncomeOrderNo"]),
                ExpenseOrder = BudgetGroupOrder.Key(r["ExpenseOrderNo"])
            }).ToList();
        }

        static void Fill(List<GroupTotal> groups, DataTable amounts)
        {
            Dictionary<int, GroupTotal> byId = groups.ToDictionary(g => g.RecId);
            foreach (DataRow row in amounts.Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12 || !byId.TryGetValue(BudgetDb.Int(row["GroupId"]), out GroupTotal group))
                    continue;
                group.Months[month] += BudgetDb.Dec(row["Amount"]);
            }
        }

        static List<GroupTotal> ReadBudgetGroups(int companyId, int year)
        {
            List<GroupTotal> groups = ReadGroups(companyId);
            Fill(groups, BudgetDb.Query("CoverBudget", @"
SELECT mg.RecId AS GroupId, MONTH(i.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
INNER JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
GROUP BY mg.RecId, MONTH(i.StartDate)", BudgetDb.Args("CompanyId", companyId, "Year", year, "BudgetType", BudgetManagementConsts.GLAccountBudgetType)));

            Dictionary<int, decimal> sales = ReadSalesBudget(companyId, year, "Amount");
            foreach (GroupTotal group in groups.Where(g => IsWashIncome(g.Name)))
            {
                for (int m = 1; m <= 12; m++)
                    group.Months[m] = sales.TryGetValue(m, out decimal value) ? value : 0m;
            }
            return groups;
        }

        static List<GroupTotal> ReadActualGroups(int companyId, int year)
        {
            List<GroupTotal> groups = ReadGroups(companyId);
            Fill(groups, BudgetDb.Query("CoverActual", @"
SELECT mg.RecId AS GroupId, MONTH(gi.ReceiptDate) AS Mon,
       SUM(CASE WHEN mg.BudgetGroupCode LIKE N'GÇ%' OR mg.BudgetGroupCode LIKE N'GC%'
                THEN ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0)
                ELSE ISNULL(gi.Credit, 0) - ISNULL(gi.Debit, 0) END) AS Amount
FROM Erp_GLReceiptItem gi WITH (NOLOCK)
INNER JOIN Erp_GLReceipt g WITH (NOLOCK) ON g.RecId = gi.GLReceiptId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = gi.CostCenterId
INNER JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
WHERE g.CompanyId = @CompanyId
  AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetActualService.ReceiptFilter + @"
GROUP BY mg.RecId, MONTH(gi.ReceiptDate)", BudgetDb.Args("CompanyId", companyId, "Year", year)));
            return groups;
        }

        /// <summary>Satış bütçesi (tip 1) aylık miktar veya tutar. Carisiz satır, aynı hizmetin carili satırı yoksa sayılır.</summary>
        static Dictionary<int, decimal> ReadSalesBudget(int companyId, int year, string column)
        {
            string filter = @"
  b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)";
            string sql = @"
SELECT x.Mon, SUM(x.Value) AS Value
FROM (
  SELECT MONTH(i.StartDate) AS Mon, ISNULL(i." + column + @", 0) AS Value
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  WHERE" + filter + @" AND ISNULL(i.CurrentAccountId, 0) <> 0
  UNION ALL
  SELECT MONTH(i.StartDate), ISNULL(i." + column + @", 0)
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  WHERE" + filter + @" AND ISNULL(i.CurrentAccountId, 0) = 0
    AND NOT EXISTS (SELECT 1 FROM Erp_BudgetItem c WITH (NOLOCK)
                    WHERE c.BudgetId = i.BudgetId AND ISNULL(c.ServiceCardId, 0) = ISNULL(i.ServiceCardId, 0)
                      AND ISNULL(c.IsDeleted, 0) = 0 AND ISNULL(c.IsCancelled, 0) = 0 AND ISNULL(c.CurrentAccountId, 0) <> 0)
) x
GROUP BY x.Mon";
            return ToMonthMap(BudgetDb.Query("CoverSales", sql, BudgetDb.Args("CompanyId", companyId, "Year", year, "BudgetType", BudgetManagementConsts.SalesBudgetType)));
        }

        static Dictionary<int, decimal> ReadInvoiceKg(int companyId, int year)
        {
            string sql = @"
DECLARE @Kg TABLE (Mon INT, Value DECIMAL(28,3));
DECLARE @Sql NVARCHAR(MAX) = N'SELECT MONTH(ReceiptDate), SUM(' + CASE WHEN COL_LENGTH('Erp_Invoice', 'UD_Kilo') IS NULL THEN N'0' ELSE N'ISNULL(UD_Kilo, 0)' END + N')
FROM Erp_Invoice WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ReceiptType = @ReceiptType
  AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(IsApproved, 0) = 1 AND ISNULL(IsCancelled, 0) = 0
  AND ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)
GROUP BY MONTH(ReceiptDate)';
INSERT INTO @Kg (Mon, Value) EXEC sp_executesql @Sql, N'@CompanyId INT, @ReceiptType INT, @Year INT', @CompanyId, @ReceiptType, @Year;
SELECT Mon, Value FROM @Kg;";
            return ToMonthMap(BudgetDb.Query("CoverInvoiceKg", sql, BudgetDb.Args("CompanyId", companyId, "Year", year, "ReceiptType", (int)BudgetSettings.InvoiceTonajReceiptType)));
        }

        static int CoverForexId()
        {
            object id = BudgetDb.Scalar(@"
SELECT TOP 1 RecId FROM Meta_Forex WITH (NOLOCK)
WHERE ISNULL(IsDeleted, 0) = 0 AND ISNULL(BudgetInUse, 0) = 1
ORDER BY CASE WHEN ForexCode LIKE N'%EUR%' THEN 0 ELSE 1 END, ForexCode");
            return BudgetDb.Int(id);
        }

        static Dictionary<int, decimal> BudgetRates(int year)
        {
            int forexId = CoverForexId();
            Dictionary<int, decimal[]> rates = ForexBudgetService.Read(year);
            return FromArray(forexId > 0 && rates.TryGetValue(forexId, out decimal[] months) ? months : null);
        }

        static Dictionary<int, decimal> ActualRates(int year)
        {
            int forexId = CoverForexId();
            Dictionary<int, decimal[]> rates = BudgetActualService.ForexAverages(year);
            return FromArray(forexId > 0 && rates.TryGetValue(forexId, out decimal[] months) ? months : null);
        }

        static Dictionary<int, decimal> FromArray(decimal[] months)
        {
            Dictionary<int, decimal> map = new Dictionary<int, decimal>();
            if (months == null)
                return map;
            for (int m = 1; m <= 12 && m < months.Length; m++)
                map[m] = months[m];
            return map;
        }

        static Dictionary<int, decimal> ToMonthMap(DataTable table)
        {
            Dictionary<int, decimal> map = new Dictionary<int, decimal>();
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row[0]);
                if (month >= 1 && month <= 12)
                    map[month] = (map.TryGetValue(month, out decimal current) ? current : 0m) + BudgetDb.Dec(row[1]);
            }
            return map;
        }

        static bool IsWashIncome(string name)
        {
            string normalized = string.Join(" ", (name ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish)
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return normalized == "YIKAMA GELİRİ";
        }

        #endregion

        #region Form

        static bool IsIncome(GroupTotal group)
        {
            return group.Code.StartsWith("GL", StringComparison.OrdinalIgnoreCase);
        }

        static int ExpenseRank(GroupTotal group)
        {
            if (group.Code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                return 0;
            if (group.Code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase) || group.Code.StartsWith("GC", StringComparison.OrdinalIgnoreCase))
                return 1;
            return 2;
        }

        static List<CoverLine> BuildForm(List<GroupTotal> groups, Dictionary<int, decimal> tonaj, Dictionary<int, decimal> kur, bool[] use)
        {
            List<CoverLine> rows = new List<CoverLine>();
            CoverLine tonajRow = Meta("TONAJ", Caption("Aylık Tonaj"), tonaj, true, use);
            CoverLine kurRow = Meta("KUR", Caption("Kur"), kur, false, use);
            rows.Add(tonajRow);
            rows.Add(kurRow);
            rows.Add(Header("GELIR_HDR", Caption("GELİRLER")));

            List<GroupTotal> income = groups.Where(IsIncome).OrderBy(g => g.IncomeOrder).ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.RecId).ToList();
            List<GroupTotal> expense = groups.Where(g => !IsIncome(g)).OrderBy(g => g.ExpenseOrder).ThenBy(ExpenseRank).ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.RecId).ToList();

            foreach (GroupTotal group in income)
                rows.Add(Detail(group, use));
            decimal[] gelir = SumRows(income);
            rows.Add(MoneyTotal("GELIR_TOP", Caption("GELİRLER TOPLAMI"), gelir, use));

            decimal[] diger = SumNamed(groups, "GL13", "DİĞ.FAAL", "DIG.FAAL");
            decimal[] iade = SumNamed(groups, "GD01", "İADE", "IADE");
            decimal[] iskonto = SumNamed(groups, "GD02", "İSKONTO", "ISKONTO");
            decimal[] amortisman = SumNamed(groups, BudgetManagementConsts.AmortizationGroupCode, "AMORT");
            decimal[] finansman = SumNamed(groups, string.Empty, "FİNANSMAN", "FINANSMAN", "KUR FARK");
            decimal[] gider = SumRows(expense);
            decimal[] kg = tonajRow.Months;
            decimal[] fx = kurRow.Months;

            rows.Add(Ratio("BRUT_KG", Caption("Brüt Gelir Kg"), m => Divide(gelir[m], kg[m]), Divide(Sum(gelir, use), tonajRow.Total)));
            rows.Add(Ratio("SATIS_KG", Caption("Satış Fiyat Kg"), m => Divide(gelir[m] - diger[m], kg[m]), Divide(Sum(gelir, use) - Sum(diger, use), tonajRow.Total)));
            CoverLine net = Ratio("NET_KG", Caption("Net Gelir Kg"),
                m => Divide(gelir[m] - diger[m] - Math.Abs(iade[m]) - Math.Abs(iskonto[m]), kg[m]),
                Divide(Sum(m => gelir[m] - diger[m] - Math.Abs(iade[m]) - Math.Abs(iskonto[m]), use), tonajRow.Total));
            rows.Add(net);
            rows.Add(Ratio("FX_GELIR", Caption("Döviz Gelir"), m => Divide(net.Months[m], fx[m]), Divide(net.Total, kurRow.Total)));

            rows.Add(Header("GIDER_HDR", Caption("GİDERLER")));
            foreach (GroupTotal group in expense)
                rows.Add(Detail(group, use));
            rows.Add(MoneyTotal("GIDER_TOP", Caption("GİDERLER TOPLAMI"), gider, use));

            decimal[] kar = new decimal[13];
            decimal[] amortHaric = new decimal[13];
            decimal[] ebitda = new decimal[13];
            for (int m = 1; m <= 12; m++)
            {
                kar[m] = gelir[m] - gider[m];
                amortHaric[m] = kar[m] + amortisman[m];
                ebitda[m] = amortHaric[m] + finansman[m];
            }

            rows.Add(Ratio("GIDER_KG", Caption("Kg Başına Genel Maliyet"), m => Divide(gider[m], kg[m]), Divide(Sum(gider, use), tonajRow.Total)));
            rows.Add(Ratio("AMORT_HARIC_KG", Caption("Amortisman Hariç Kg Maliyet"), m => Divide(gider[m] - amortisman[m], kg[m]), Divide(Sum(gider, use) - Sum(amortisman, use), tonajRow.Total)));
            rows.Add(Ratio("EBITDA_KG", Caption("E Bitda Kg Maliyet"), m => Divide(gider[m] - amortisman[m] - finansman[m], kg[m]),
                Divide(Sum(gider, use) - Sum(amortisman, use) - Sum(finansman, use), tonajRow.Total)));
            rows.Add(MoneyTotal("KAR", Caption("KÂR / ZARAR"), kar, use));
            rows.Add(MoneyTotal("KAR_AMORT", Caption("Amortisman Hariç Kâr / Zarar"), amortHaric, use));
            rows.Add(MoneyTotal("EBITDA", Caption("E Bitda"), ebitda, use));
            return rows;
        }

        static CoverLine Header(string code, string label)
        {
            return new CoverLine { Code = code, Label = label, Kind = CoverKinds.Header };
        }

        static CoverLine Detail(GroupTotal group, bool[] use)
        {
            CoverLine row = new CoverLine { Code = "G" + group.RecId.ToString(CultureInfo.InvariantCulture), Label = string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name, Kind = CoverKinds.Detail };
            Array.Copy(group.Months, row.Months, 13);
            row.Total = Sum(row.Months, use);
            return row;
        }

        static CoverLine Meta(string code, string label, Dictionary<int, decimal> values, bool sum, bool[] use)
        {
            CoverLine row = new CoverLine { Code = code, Label = label, Kind = CoverKinds.Meta };
            for (int m = 1; m <= 12; m++)
                row.Months[m] = values.TryGetValue(m, out decimal value) ? value : 0m;
            row.Total = sum ? Sum(row.Months, use) : AverageNonZero(row.Months, use);
            return row;
        }

        static CoverLine MoneyTotal(string code, string label, decimal[] months, bool[] use)
        {
            CoverLine row = new CoverLine { Code = code, Label = label, Kind = CoverKinds.Total };
            Array.Copy(months, row.Months, 13);
            row.Total = Sum(months, use);
            return row;
        }

        static CoverLine Ratio(string code, string label, Func<int, decimal> monthly, decimal total)
        {
            CoverLine row = new CoverLine { Code = code, Label = label, Kind = CoverKinds.Ratio };
            for (int m = 1; m <= 12; m++)
                row.Months[m] = monthly(m);
            row.Total = total;
            return row;
        }

        static decimal[] SumRows(IEnumerable<GroupTotal> groups)
        {
            decimal[] total = new decimal[13];
            foreach (GroupTotal group in groups)
                for (int m = 1; m <= 12; m++)
                    total[m] += group.Months[m];
            return total;
        }

        static decimal[] SumNamed(IEnumerable<GroupTotal> groups, string code, params string[] nameParts)
        {
            decimal[] total = new decimal[13];
            foreach (GroupTotal group in groups)
            {
                bool match = code.Length > 0
                    ? group.Code.Equals(code, StringComparison.OrdinalIgnoreCase)
                    : nameParts.Any(part => group.Name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!match)
                    continue;
                for (int m = 1; m <= 12; m++)
                    total[m] += group.Months[m];
            }
            return total;
        }

        static decimal Sum(decimal[] months, bool[] use)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                if (use[m])
                    total += months[m];
            return total;
        }

        static decimal Sum(Func<int, decimal> monthly, bool[] use)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                if (use[m])
                    total += monthly(m);
            return total;
        }

        static decimal AverageNonZero(decimal[] months, bool[] use)
        {
            decimal total = 0m;
            int count = 0;
            for (int m = 1; m <= 12; m++)
            {
                if (!use[m] || months[m] == 0m)
                    continue;
                total += months[m];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static decimal Divide(decimal numerator, decimal denominator)
        {
            return denominator == 0m ? 0m : numerator / denominator;
        }

        #endregion
    }
}
