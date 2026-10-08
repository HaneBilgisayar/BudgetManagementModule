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

    /// <summary>Kapak formunun veritabanından okunan ham verisi: ana grup ay tutarları, aylık tonaj ve kur.</summary>
    public sealed class CoverData
    {
        internal List<CoverGroup> Groups = new List<CoverGroup>();
        internal decimal[] Tonaj = new decimal[13];
        internal decimal[] Kur = new decimal[13];
    }

    internal sealed class CoverGroup
    {
        public int RecId;
        public string Code;
        public string Name;
        public int IncomeOrder;
        public int ExpenseOrder;
        public decimal[] Months = new decimal[13];
    }

    /// <summary>
    /// Bütçe kapak formu: yılın gelir, gider, tonaj, kur ve kg başı özeti.
    /// Gelir grubu: kodu "GL" ile başlayan ana grup; diğerleri gider. "YIKAMA GELİRİ" grubunun bütçesi satış bütçesinden (tip 1) gelir.
    /// Seçilmeyen aylar 0 yazılır. Dönemsel görünümde kur, kg oranları ve döviz gelir toplamı seçili aylardaki sıfır olmayan hücrelerin ortalamasıdır.
    /// </summary>
    public static class BudgetCoverService
    {
        public static bool[] AllMonths()
        {
            bool[] months = new bool[13];
            for (int m = 1; m <= 12; m++)
                months[m] = true;
            return months;
        }

        public static List<CoverLine> Budget(int companyId, int year, bool[] months = null, bool seasonal = false)
        {
            return BuildForm(ReadBudget(companyId, year), months ?? AllMonths(), seasonal);
        }

        public static List<CoverLine> Actual(int companyId, int year, bool[] months = null, bool seasonal = false)
        {
            return BuildForm(ReadActual(companyId, year), months ?? AllMonths(), seasonal);
        }

        public static CoverData ReadBudget(int companyId, int year)
        {
            CoverData data = new CoverData { Groups = ReadBudgetGroups(companyId, year) };
            data.Tonaj = ToArray(ReadSalesBudget(companyId, year, "Quantity"));
            data.Kur = BudgetRates(year);
            return data;
        }

        public static CoverData ReadActual(int companyId, int year)
        {
            CoverData data = new CoverData { Groups = ReadActualGroups(companyId, year) };
            data.Tonaj = ToArray(ReadInvoiceKg(companyId, year));
            data.Kur = ActualRates(year);
            return data;
        }

        static string Caption(string text)
        {
            return SLanguage.GetString(text);
        }

        #region Okuma

        static List<CoverGroup> ReadGroups(int companyId)
        {
            DataTable table = BudgetDb.Query("CoverGroups", @"
SELECT RecId, ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, IncomeOrderNo, ExpenseOrderNo
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
ORDER BY BudgetGroupCode, RecId", BudgetDb.Args("CompanyId", companyId));
            return table.Rows.Cast<DataRow>().Select(r => new CoverGroup
            {
                RecId = BudgetDb.Int(r["RecId"]),
                Code = BudgetDb.Str(r["Code"]).Trim(),
                Name = BudgetDb.Str(r["Name"]).Trim(),
                IncomeOrder = BudgetGroupOrder.Key(r["IncomeOrderNo"]),
                ExpenseOrder = BudgetGroupOrder.Key(r["ExpenseOrderNo"])
            }).ToList();
        }

        static void Fill(List<CoverGroup> groups, DataTable amounts)
        {
            Dictionary<int, CoverGroup> byId = groups.ToDictionary(g => g.RecId);
            foreach (DataRow row in amounts.Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12 || !byId.TryGetValue(BudgetDb.Int(row["GroupId"]), out CoverGroup group))
                    continue;
                group.Months[month] += BudgetDb.Dec(row["Amount"]);
            }
        }

        static List<CoverGroup> ReadBudgetGroups(int companyId, int year)
        {
            List<CoverGroup> groups = ReadGroups(companyId);
            Fill(groups, BudgetDb.Query("CoverBudget", @"
SELECT mg.RecId AS GroupId, MONTH(i.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
INNER JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL AND ISNULL(i.IsApproved, 0) = 1
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
GROUP BY mg.RecId, MONTH(i.StartDate)", BudgetDb.Args("CompanyId", companyId, "Year", year, "BudgetType", BudgetManagementConsts.GLAccountBudgetType)));

            decimal[] sales = ToArray(ReadSalesBudget(companyId, year, "Amount"));
            foreach (CoverGroup group in groups.Where(g => IsWashIncome(g.Name)))
                Array.Copy(sales, group.Months, 13);
            return groups;
        }

        static List<CoverGroup> ReadActualGroups(int companyId, int year)
        {
            List<CoverGroup> groups = ReadGroups(companyId);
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
            try
            {
                return ToMonthMap(BudgetDb.Query("CoverInvoiceKg", sql, BudgetDb.Args("CompanyId", companyId, "Year", year, "ReceiptType", (int)BudgetSettings.InvoiceTonajReceiptType)));
            }
            catch
            {
                return new Dictionary<int, decimal>();
            }
        }

        /// <summary>Bütçe kuru için kullanılan döviz kartları (BudgetInUse), kod sırasıyla.</summary>
        static List<KeyValuePair<int, string>> BudgetForexList()
        {
            return BudgetDb.Query("CoverForex", @"
SELECT RecId, ISNULL(ForexCode, N'') AS ForexCode FROM Meta_Forex WITH (NOLOCK)
WHERE ISNULL(IsDeleted, 0) = 0 AND ISNULL(BudgetInUse, 0) = 1
ORDER BY ForexCode, RecId").Rows.Cast<DataRow>()
                .Select(r => new KeyValuePair<int, string>(BudgetDb.Int(r["RecId"]), BudgetDb.Str(r["ForexCode"])))
                .ToList();
        }

        static bool CodeHas(KeyValuePair<int, string> forex, string part)
        {
            return forex.Value.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Bütçe kuru: kodunda EUR geçen döviz, yoksa USD, yoksa kod sırasıyla ilk döviz.</summary>
        static decimal[] BudgetRates(int year)
        {
            Dictionary<int, decimal[]> rates = ForexBudgetService.Read(year);
            List<KeyValuePair<int, string>> list = BudgetForexList().Where(f => rates.ContainsKey(f.Key)).ToList();
            if (list.Count == 0)
                return new decimal[13];
            KeyValuePair<int, string> chosen = list.FirstOrDefault(f => CodeHas(f, "EUR"));
            if (chosen.Key == 0)
                chosen = list.FirstOrDefault(f => CodeHas(f, "USD"));
            if (chosen.Key == 0)
                chosen = list[0];
            return Copy(rates[chosen.Key]);
        }

        /// <summary>Fiili kuru: bütçe döviz listesinde kodunda EUR geçen ilk döviz, yoksa listenin ilki (USD yedek değildir).</summary>
        static decimal[] ActualRates(int year)
        {
            List<KeyValuePair<int, string>> list = BudgetForexList();
            if (list.Count == 0)
                return new decimal[13];
            KeyValuePair<int, string> chosen = list.FirstOrDefault(f => CodeHas(f, "EUR"));
            if (chosen.Key == 0)
                chosen = list[0];
            Dictionary<int, decimal[]> rates = BudgetActualService.ForexAverages(year);
            return rates.TryGetValue(chosen.Key, out decimal[] months) ? Copy(months) : new decimal[13];
        }

        static decimal[] Copy(decimal[] months)
        {
            decimal[] result = new decimal[13];
            for (int m = 1; m <= 12 && months != null && m < months.Length; m++)
                result[m] = months[m];
            return result;
        }

        static decimal[] ToArray(Dictionary<int, decimal> map)
        {
            decimal[] result = new decimal[13];
            foreach (KeyValuePair<int, decimal> item in map)
                if (item.Key >= 1 && item.Key <= 12)
                    result[item.Key] = item.Value;
            return result;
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

        static bool IsIncome(CoverGroup group)
        {
            return group.Code.StartsWith("GL", StringComparison.OrdinalIgnoreCase);
        }

        static int ExpenseRank(CoverGroup group)
        {
            if (group.Code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                return 0;
            if (group.Code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase) || group.Code.StartsWith("GC", StringComparison.OrdinalIgnoreCase))
                return 1;
            return 2;
        }

        static decimal[] Mask(decimal[] months, bool[] use)
        {
            decimal[] result = new decimal[13];
            for (int m = 1; m <= 12; m++)
                result[m] = use[m] ? months[m] : 0m;
            return result;
        }

        /// <summary>Formu kurar. Seçilmeyen aylar 0 yazılır; seasonal true ise oran ve kur toplamları sıfır olmayan ayların ortalamasıdır.</summary>
        public static List<CoverLine> BuildForm(CoverData data, bool[] use, bool seasonal)
        {
            List<CoverGroup> groups = data.Groups.Select(g => new CoverGroup
            {
                RecId = g.RecId,
                Code = g.Code,
                Name = g.Name,
                IncomeOrder = g.IncomeOrder,
                ExpenseOrder = g.ExpenseOrder,
                Months = Mask(g.Months, use)
            }).ToList();

            List<CoverLine> rows = new List<CoverLine>();
            CoverLine tonajRow = Meta("TONAJ", Caption("AYLIK TONAJ"), Mask(data.Tonaj, use), true);
            CoverLine kurRow = Meta("KUR", Caption("KUR"), Mask(data.Kur, use), false);
            rows.Add(tonajRow);
            rows.Add(kurRow);
            rows.Add(Header("GELIR_HDR", Caption("GELİRLER")));

            List<CoverGroup> income = groups.Where(IsIncome).OrderBy(g => g.IncomeOrder).ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.RecId).ToList();
            List<CoverGroup> expense = groups.Where(g => !IsIncome(g)).OrderBy(g => g.ExpenseOrder).ThenBy(ExpenseRank).ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.RecId).ToList();

            foreach (CoverGroup group in income)
                rows.Add(Detail(group));
            decimal[] gelir = SumRows(income);
            rows.Add(MoneyTotal("GELIR_TOP", Caption("GELİRLER TOPLAMI"), gelir));

            decimal[] diger = SumNamed(groups, "GL13");
            decimal[] iade = SumNamed(groups, "GD01");
            decimal[] iskonto = SumNamed(groups, "GD02");
            decimal[] amortisman = SumNamed(groups, BudgetManagementConsts.AmortizationGroupCode);
            decimal[] finansman = SumNamed(groups, string.Empty, "FİNANSMAN", "FINANSMAN", "KUR FARK");
            decimal[] gider = SumRows(expense);
            decimal[] kg = tonajRow.Months;
            decimal[] fx = kurRow.Months;
            decimal kgTotal = tonajRow.Total;

            rows.Add(Ratio("BRUT_KG", Caption("Brüt Gelir Kg"), m => gelir[m], kg, kgTotal, seasonal));
            rows.Add(Ratio("SATIS_KG", Caption("Satış Fiyat Kg"), m => gelir[m] - diger[m], kg, kgTotal, seasonal));
            CoverLine net = Ratio("NET_KG", Caption("Net Gelir Kg"), m => gelir[m] - diger[m] - Math.Abs(iade[m]) - Math.Abs(iskonto[m]), kg, kgTotal, seasonal);
            rows.Add(net);
            CoverLine fxRow = new CoverLine { Code = "FX_GELIR", Label = Caption("Döviz Gelir"), Kind = CoverKinds.Ratio };
            for (int m = 1; m <= 12; m++)
                fxRow.Months[m] = Divide(net.Months[m], fx[m]);
            fxRow.Total = seasonal ? AverageNonZero(fxRow.Months) : Divide(net.Total, kurRow.Total);
            rows.Add(fxRow);

            rows.Add(Header("GIDER_HDR", Caption("GİDERLER")));
            foreach (CoverGroup group in expense)
                rows.Add(Detail(group));
            rows.Add(MoneyTotal("GIDER_TOP", Caption("GİDERLER TOPLAMI"), gider));

            decimal[] kar = new decimal[13];
            decimal[] amortHaric = new decimal[13];
            decimal[] ebitda = new decimal[13];
            for (int m = 1; m <= 12; m++)
            {
                kar[m] = gelir[m] - gider[m];
                amortHaric[m] = kar[m] + amortisman[m];
                ebitda[m] = amortHaric[m] + finansman[m];
            }

            rows.Add(Ratio("GIDER_KG", Caption("Kg Başına Genel Maliyet"), m => gider[m], kg, kgTotal, seasonal));
            rows.Add(Ratio("AMORT_HARIC_KG", Caption("Amortisman Hariç Kg Mal."), m => gider[m] - amortisman[m], kg, kgTotal, seasonal));
            rows.Add(Ratio("EBITDA_KG", Caption("E Bitda Kg Maliyet"), m => gider[m] - amortisman[m] - finansman[m], kg, kgTotal, seasonal));
            rows.Add(MoneyTotal("KAR", Caption("KAR/ZARAR"), kar));
            rows.Add(MoneyTotal("KAR_AMORT", Caption("Amor. Hariç Kar-Zarar"), amortHaric));
            rows.Add(MoneyTotal("EBITDA", Caption("E Bitda"), ebitda));
            return rows;
        }

        static CoverLine Header(string code, string label)
        {
            return new CoverLine { Code = code, Label = label, Kind = CoverKinds.Header };
        }

        static CoverLine Detail(CoverGroup group)
        {
            CoverLine row = new CoverLine { Code = "G" + group.RecId.ToString(CultureInfo.InvariantCulture), Label = string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name, Kind = CoverKinds.Detail };
            Array.Copy(group.Months, row.Months, 13);
            row.Total = Sum(row.Months);
            return row;
        }

        static CoverLine Meta(string code, string label, decimal[] months, bool sum)
        {
            CoverLine row = new CoverLine { Code = code, Label = label, Kind = CoverKinds.Meta };
            Array.Copy(months, row.Months, 13);
            row.Total = sum ? Sum(row.Months) : AverageNonZero(row.Months);
            return row;
        }

        static CoverLine MoneyTotal(string code, string label, decimal[] months)
        {
            CoverLine row = new CoverLine { Code = code, Label = label, Kind = CoverKinds.Total };
            Array.Copy(months, row.Months, 13);
            row.Total = Sum(months);
            return row;
        }

        /// <summary>Kg oranı: ay hücresi pay / ayın kg'si. Yıl hücresi pay toplamı / kg toplamı; dönemselde sıfır olmayan ay hücrelerinin ortalaması.</summary>
        static CoverLine Ratio(string code, string label, Func<int, decimal> numerator, decimal[] kg, decimal kgTotal, bool seasonal)
        {
            CoverLine row = new CoverLine { Code = code, Label = label, Kind = CoverKinds.Ratio };
            decimal numeratorTotal = 0m;
            for (int m = 1; m <= 12; m++)
            {
                decimal value = numerator(m);
                numeratorTotal += value;
                row.Months[m] = Divide(value, kg[m]);
            }
            row.Total = seasonal ? AverageNonZero(row.Months) : Divide(numeratorTotal, kgTotal);
            return row;
        }

        static decimal[] SumRows(IEnumerable<CoverGroup> groups)
        {
            decimal[] total = new decimal[13];
            foreach (CoverGroup group in groups)
                for (int m = 1; m <= 12; m++)
                    total[m] += group.Months[m];
            return total;
        }

        /// <summary>Kod doluysa yalnız grup kodu tam eşleşir; kod boşsa ad verilen parçalardan birini içerir.</summary>
        static decimal[] SumNamed(IEnumerable<CoverGroup> groups, string code, params string[] nameParts)
        {
            decimal[] total = new decimal[13];
            foreach (CoverGroup group in groups)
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

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                total += months[m];
            return total;
        }

        static decimal AverageNonZero(decimal[] months)
        {
            decimal total = 0m;
            int count = 0;
            for (int m = 1; m <= 12; m++)
            {
                if (months[m] == 0m)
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
