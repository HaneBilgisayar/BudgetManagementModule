using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;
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
        public string GroupCodes;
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

    /// <summary>Kapak satır kovası: hesap önekine göre gelir, indirim (61x) veya gider.</summary>
    internal enum CoverBucket
    {
        None = 0,
        Income = 1,
        Discount = 2,
        Expense = 3
    }

    internal sealed class CoverGroup
    {
        public int RecId;
        public string Code;
        public string Name;
        public int IncomeOrder;
        public int ExpenseOrderRaw;
        public CoverBucket Bucket;
        public decimal[] Months = new decimal[13];
    }

    /// <summary>
    /// Bütçe kapak formu: yılın gelir, gider, tonaj, kur ve kg başı özeti.
    /// Satır yeri hesap önekiyle (IncomePage.StatementSign) belirlenir; grup kodunun GL/GÇ olmasına bakılmaz.
    /// 60/64/67 gelir, 61x gelir altında indirim, 62/63/65–69 ve 7xx gider (ekranda artı). Yıkama geliri bütçesi satış bütçesinden, fiilisi Erp_BudgetActualItem kayıtlarından gelir.
    /// </summary>
    public static class BudgetCoverService
    {
        static readonly object CoverGate = new object();
        static readonly Dictionary<string, CoverData> CoverCache = new Dictionary<string, CoverData>(StringComparer.Ordinal);

        public static void Forget(int companyId, int year)
        {
            string prefix = companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture) + "|";
            lock (CoverGate)
            {
                List<string> drop = new List<string>();
                foreach (string key in CoverCache.Keys)
                {
                    if (key.StartsWith(prefix, StringComparison.Ordinal))
                        drop.Add(key);
                }
                foreach (string key in drop)
                    CoverCache.Remove(key);
            }
        }

        public static bool[] AllMonths()
        {
            bool[] months = new bool[13];
            for (int m = 1; m <= 12; m++)
                months[m] = true;
            return months;
        }

        public static List<CoverLine> Budget(int companyId, int year, bool[] months = null, bool seasonal = false)
        {
            return BuildFromTemplate(CoverReportCodes.Kapak, companyId, year, months ?? AllMonths(), seasonal, false);
        }

        public static List<CoverLine> Actual(int companyId, int year, bool[] months = null, bool seasonal = false)
        {
            return BuildFromTemplate(CoverReportCodes.Kapak, companyId, year, months ?? AllMonths(), seasonal, true);
        }

        public static List<CoverLine> IcmalBudget(int companyId, int year, bool[] months = null, bool seasonal = false)
        {
            return BuildFromTemplate(CoverReportCodes.Icmal, companyId, year, months ?? AllMonths(), seasonal, false);
        }

        public static List<CoverLine> IcmalActual(int companyId, int year, bool[] months = null, bool seasonal = false)
        {
            return BuildFromTemplate(CoverReportCodes.Icmal, companyId, year, months ?? AllMonths(), seasonal, true);
        }

        public static CoverBuildResult BuildReport(string reportCode, int companyId, int year, bool[] months = null, bool seasonal = false, bool actual = false)
        {
            return CoverTemplateEngine.Build(reportCode, companyId, year, months ?? AllMonths(), seasonal, actual);
        }

        static List<CoverLine> BuildFromTemplate(string reportCode, int companyId, int year, bool[] months, bool seasonal, bool actual)
        {
            CoverBuildResult built = CoverTemplateEngine.Build(reportCode, companyId, year, months, seasonal, actual);
            if (!string.IsNullOrEmpty(built.Error))
            {
                return new List<CoverLine>
                {
                    new CoverLine { Code = "ERR", Label = built.Error, Kind = CoverKinds.Header }
                };
            }
            return built.Lines;
        }

        /// <summary>
        /// Detay kodu G{RecId}B{bucket} (1 gelir, 2 indirim/61x, 3 gider).
        /// Yalnız-fiili satırlar: gelir → GELİRLER TOPLAMI öncesi; indirim → Net Kg öncesi; gider → GİDERLER TOPLAMI öncesi.
        /// </summary>
        public static void MergeActualOnlyDetails(List<CoverLine> budget, IDictionary<string, CoverLine> actual)
        {
            if (budget == null || actual == null || actual.Count == 0)
                return;
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoverLine line in budget)
                existing.Add(line.Code);
            int gelirTop = IndexOfCode(budget, "GELIR_TOP");
            int netKg = IndexOfCode(budget, "NET_KG");
            int giderTop = IndexOfCode(budget, "GIDER_TOP");
            if (gelirTop < 0)
                gelirTop = budget.Count;
            if (netKg < 0)
                netKg = gelirTop;
            if (giderTop < 0)
                giderTop = budget.Count;

            List<CoverLine> incomeExtra = new List<CoverLine>();
            List<CoverLine> discountExtra = new List<CoverLine>();
            List<CoverLine> expenseExtra = new List<CoverLine>();
            foreach (CoverLine reel in actual.Values.Where(l => l.Kind == CoverKinds.Detail).OrderBy(l => l.Label, StringComparer.OrdinalIgnoreCase))
            {
                if (existing.Contains(reel.Code))
                    continue;
                CoverLine placeholder = new CoverLine
                {
                    Code = reel.Code,
                    Label = reel.Label,
                    Kind = CoverKinds.Detail,
                    Months = new decimal[13],
                    Total = 0m
                };
                int bucket = DetailBucket(reel.Code);
                if (bucket == 1)
                    incomeExtra.Add(placeholder);
                else if (bucket == 2)
                    discountExtra.Add(placeholder);
                else if (bucket == 3)
                    expenseExtra.Add(placeholder);
            }

            if (incomeExtra.Count > 0)
            {
                budget.InsertRange(gelirTop, incomeExtra);
                netKg += incomeExtra.Count;
                giderTop += incomeExtra.Count;
            }
            if (discountExtra.Count > 0)
            {
                budget.InsertRange(netKg, discountExtra);
                giderTop += discountExtra.Count;
            }
            if (expenseExtra.Count > 0)
                budget.InsertRange(giderTop, expenseExtra);
        }

        static int IndexOfCode(List<CoverLine> rows, string code)
        {
            return rows.FindIndex(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));
        }

        static int DetailBucket(string code)
        {
            if (string.IsNullOrEmpty(code))
                return 0;
            int at = code.LastIndexOf('B');
            if (at < 0 || at >= code.Length - 1)
                return 0;
            return int.TryParse(code.Substring(at + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int bucket) ? bucket : 0;
        }

        public static CoverData ReadBudget(int companyId, int year)
        {
            return Cached(companyId, year, "B", () =>
            {
                CoverData data = new CoverData { Groups = ReadBudgetGroups(companyId, year) };
                data.Tonaj = ToArray(ReadSalesBudget(companyId, year, "Quantity"));
                data.Kur = BudgetRates(year);
                return data;
            });
        }

        public static CoverData ReadActual(int companyId, int year)
        {
            return Cached(companyId, year, "A", () =>
            {
                CoverData data = new CoverData { Groups = ReadActualGroups(companyId, year) };
                data.Tonaj = ToArray(ReadInvoiceKg(companyId, year));
                data.Kur = ActualRates(year);
                return data;
            });
        }

        static CoverData Cached(int companyId, int year, string side, Func<CoverData> read)
        {
            ActualStamp.Refresh(companyId, year);
            string key = companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture) + "|" + side;
            lock (CoverGate)
            {
                CoverData hit;
                if (CoverCache.TryGetValue(key, out hit))
                    return Clone(hit);
            }
            CoverData data = read();
            lock (CoverGate)
            {
                CoverData hit;
                if (CoverCache.TryGetValue(key, out hit))
                    return Clone(hit);
                CoverCache[key] = data;
            }
            return Clone(data);
        }

        static CoverData Clone(CoverData source)
        {
            if (source == null)
                return null;
            CoverData copy = new CoverData
            {
                Tonaj = source.Tonaj == null ? new decimal[13] : (decimal[])source.Tonaj.Clone(),
                Kur = source.Kur == null ? new decimal[13] : (decimal[])source.Kur.Clone(),
                Groups = new List<CoverGroup>(source.Groups == null ? 0 : source.Groups.Count)
            };
            if (source.Groups == null)
                return copy;
            foreach (CoverGroup group in source.Groups)
            {
                copy.Groups.Add(new CoverGroup
                {
                    RecId = group.RecId,
                    Code = group.Code,
                    Name = group.Name,
                    IncomeOrder = group.IncomeOrder,
                    ExpenseOrderRaw = group.ExpenseOrderRaw,
                    Bucket = group.Bucket,
                    Months = (decimal[])group.Months.Clone()
                });
            }
            return copy;
        }

        static string Caption(string text)
        {
            return SLanguage.GetString(text);
        }

        #region Okuma

        static List<CoverGroup> ReadGroupTemplates(int companyId)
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
                IncomeOrder = BudgetDb.Int(r["IncomeOrderNo"]),
                ExpenseOrderRaw = BudgetDb.Int(r["ExpenseOrderNo"])
            }).ToList();
        }

        static bool IsGl(string code)
        {
            return (code ?? string.Empty).Trim().StartsWith("GL", StringComparison.OrdinalIgnoreCase);
        }

        static bool KeepsSign(string code)
        {
            string text = (code ?? string.Empty).Trim().ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")).Replace("Ç", "C");
            return text.StartsWith("GL", StringComparison.Ordinal) || text.StartsWith("GD", StringComparison.Ordinal) || text.StartsWith("GC", StringComparison.Ordinal);
        }

        /// <summary>61x indirim; 60/64/67 gelir; 62/63/65–69 ve 7xx gider. StatementSign ile aynı önek tablosu.</summary>
        internal static CoverBucket BucketOf(string accountCode)
        {
            string digits = new string((accountCode ?? string.Empty).Where(char.IsDigit).ToArray());
            if (digits.Length >= 2 && digits.StartsWith("61", StringComparison.Ordinal))
                return CoverBucket.Discount;
            if (digits.Length > 0 && digits[0] == '7')
                return CoverBucket.Expense;
            int sign = IncomePage.StatementSign(accountCode);
            if (sign > 0)
                return CoverBucket.Income;
            if (sign < 0)
                return CoverBucket.Expense;
            return CoverBucket.None;
        }

        static Dictionary<int, CoverGroup> IndexTemplates(List<CoverGroup> templates)
        {
            Dictionary<int, CoverGroup> map = new Dictionary<int, CoverGroup>(templates == null ? 0 : templates.Count);
            if (templates == null)
                return map;
            foreach (CoverGroup template in templates)
            {
                if (!map.ContainsKey(template.RecId))
                    map[template.RecId] = template;
            }
            return map;
        }

        static CoverGroup Ensure(Dictionary<(int, CoverBucket), CoverGroup> map, Dictionary<int, CoverGroup> templates, int groupId, CoverBucket bucket)
        {
            var key = (groupId, bucket);
            if (map.TryGetValue(key, out CoverGroup existing))
                return existing;
            CoverGroup template;
            if (!templates.TryGetValue(groupId, out template) || template == null)
                return null;
            CoverGroup created = new CoverGroup
            {
                RecId = template.RecId,
                Code = template.Code,
                Name = template.Name,
                IncomeOrder = template.IncomeOrder,
                ExpenseOrderRaw = template.ExpenseOrderRaw,
                Bucket = bucket,
                Months = new decimal[13]
            };
            map[key] = created;
            return created;
        }

        static void Fill(Dictionary<int, CoverGroup> templates, Dictionary<(int, CoverBucket), CoverGroup> map, DataTable amounts)
        {
            foreach (DataRow row in amounts.Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                CoverBucket bucket = BucketOf(BudgetDb.Str(row["AccountCode"]));
                if (bucket == CoverBucket.None)
                    continue;
                CoverGroup group = Ensure(map, templates, BudgetDb.Int(row["GroupId"]), bucket);
                if (group == null)
                    continue;
                decimal amount = BudgetDb.Dec(row["Amount"]);
                if (!KeepsSign(group.Code))
                    amount = Math.Abs(amount);
                group.Months[month] += amount;
            }
        }

        const string CoverAmountSelect = @"
SELECT mg.RecId AS GroupId, MONTH(i.StartDate) AS Mon, ISNULL(a.AccountCode, N'') AS AccountCode, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
INNER JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0";

        static List<CoverGroup> ReadBudgetGroups(int companyId, int year)
        {
            List<CoverGroup> templates = ReadGroupTemplates(companyId);
            Dictionary<int, CoverGroup> templatesById = IndexTemplates(templates);
            var map = new Dictionary<(int, CoverBucket), CoverGroup>();
            Fill(templatesById, map, BudgetDb.Query("CoverBudget", CoverAmountSelect + @"
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL AND ISNULL(i.IsApproved, 0) = 1
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSql("a", false) + @"
GROUP BY mg.RecId, MONTH(i.StartDate), a.AccountCode", BudgetDb.Args("CompanyId", companyId, "Year", year, "BudgetType", BudgetManagementConsts.GLAccountBudgetType)));
            Fill(templatesById, map, BudgetDb.Query("CoverPersonnel", @"
SELECT mg.RecId AS GroupId, MONTH(i.StartDate) AS Mon, ISNULL(a.AccountCode, N'') AS AccountCode, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
INNER JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = a.BudgetGroupId AND ISNULL(mg.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(i.AccountId, 0) > 0
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSql("a", true) + @"
GROUP BY mg.RecId, MONTH(i.StartDate), a.AccountCode", BudgetDb.Args("CompanyId", companyId, "Year", year, "BudgetType", BudgetManagementConsts.PersonnelBudgetType)));

            decimal[] sales = ToArray(ReadSalesBudget(companyId, year, "Amount"));
            foreach (CoverGroup template in templates.Where(g => IsWashIncome(g.Name)))
            {
                CoverGroup wash = Ensure(map, templatesById, template.RecId, CoverBucket.Income);
                if (wash != null)
                    Array.Copy(sales, wash.Months, 13);
            }
            return map.Values.ToList();
        }

        static List<CoverGroup> ReadActualGroups(int companyId, int year)
        {
            List<CoverGroup> templates = ReadGroupTemplates(companyId);
            Dictionary<int, CoverGroup> templatesById = IndexTemplates(templates);
            var map = new Dictionary<(int, CoverBucket), CoverGroup>();
            Fill(templatesById, map, BudgetDb.Query("CoverActual", @"
SELECT ISNULL(i.BudgetGroupId, 0) AS GroupId, i.FiscalMonth AS Mon, ISNULL(i.AccountCode, N'') AS AccountCode,
       SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(mg.BudgetGroupCode, N'')))) LIKE N'GL%'
                THEN ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)
                WHEN REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(mg.BudgetGroupCode, N'')))), N'Ç', N'C'), N'ç', N'c') LIKE N'GD%'
                  OR REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(mg.BudgetGroupCode, N'')))), N'Ç', N'C'), N'ç', N'c') LIKE N'GC%'
                THEN ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)
                ELSE ABS(ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)) END) AS Amount
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = NULLIF(i.BudgetGroupId, 0) AND ISNULL(mg.IsDeleted, 0) = 0
WHERE a.CompanyId = @CompanyId AND a.FiscalYear = @Year AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @")
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
GROUP BY i.BudgetGroupId, i.FiscalMonth, i.AccountCode", BudgetDb.Args("CompanyId", companyId, "Year", year)));
            return map.Values.ToList();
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
            decimal[] months = BudgetDetailEngine.ActualTonnageMonths(companyId, year);
            Dictionary<int, decimal> map = new Dictionary<int, decimal>();
            for (int month = 1; month <= 12; month++)
            {
                if (months[month] != 0m)
                    map[month] = months[month];
            }
            return map;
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

        static decimal[] Mask(decimal[] months, bool[] use)
        {
            decimal[] result = new decimal[13];
            for (int m = 1; m <= 12; m++)
                result[m] = use[m] ? months[m] : 0m;
            return result;
        }

        static IEnumerable<CoverGroup> OrderedIncome(IEnumerable<CoverGroup> groups)
        {
            return groups.Where(g => g.Bucket == CoverBucket.Income)
                .OrderBy(g => g.IncomeOrder > 0 ? 0 : 1)
                .ThenBy(g => g.IncomeOrder > 0 ? g.IncomeOrder : 0)
                .ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.RecId);
        }

        static IEnumerable<CoverGroup> OrderedDiscount(IEnumerable<CoverGroup> groups)
        {
            return groups.Where(g => g.Bucket == CoverBucket.Discount)
                .OrderBy(g => g.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.RecId);
        }

        /// <summary>Dolu ExpenseOrderNo önce; boş sıra grup koduna göre gider bloğu içinde kalır.</summary>
        static IEnumerable<CoverGroup> OrderedExpense(IEnumerable<CoverGroup> groups)
        {
            return groups.Where(g => g.Bucket == CoverBucket.Expense)
                .OrderBy(g => g.ExpenseOrderRaw > 0 ? 0 : 1)
                .ThenBy(g => g.ExpenseOrderRaw > 0 ? g.ExpenseOrderRaw : 0)
                .ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.RecId);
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
                ExpenseOrderRaw = g.ExpenseOrderRaw,
                Bucket = g.Bucket,
                Months = Mask(g.Months, use)
            }).ToList();

            List<CoverLine> rows = new List<CoverLine>(groups.Count + 16);
            CoverLine tonajRow = Meta("TONAJ", Caption("Aylık Yıkama KG"), Mask(data.Tonaj, use), true);
            CoverLine kurRow = Meta("KUR", Caption("KUR"), Mask(data.Kur, use), false);
            rows.Add(tonajRow);
            rows.Add(kurRow);
            rows.Add(Header("GELIR_HDR", Caption("GELİRLER")));

            // Gelir tablosu yapısı (2026 GELİR BÜTÇE): brüt satırlar → GELİRLER TOPLAMI → Brüt/Satış Kg → iade/iskonto → Net Kg.
            // GELİRLER TOPLAMI brüttür; iade/iskonto ayrıca gösterilir ve Net / Kâr hesabından düşülür. Gider toplamına girmez.
            List<CoverGroup> income = OrderedIncome(groups).ToList();
            List<CoverGroup> discounts = OrderedDiscount(groups).ToList();
            List<CoverGroup> expense = OrderedExpense(groups).ToList();

            foreach (CoverGroup group in income)
                rows.Add(Detail(group));

            decimal[] gelirBrut = SumRows(income);
            decimal[] indirim = SumRows(discounts);
            rows.Add(MoneyTotal("GELIR_TOP", Caption("GELİRLER TOPLAMI"), gelirBrut));

            decimal[] diger = SumDigerFaaliyetGelir(income);
            decimal[] amortisman = SumNamed(expense, BudgetManagementConsts.AmortizationGroupCode);
            decimal[] finansman = SumNamed(expense, string.Empty, "FİNANSMAN", "FINANSMAN", "KUR FARK");
            decimal[] gider = SumRows(expense);
            decimal[] kg = tonajRow.Months;
            decimal[] fx = kurRow.Months;
            decimal kgTotal = tonajRow.Total;

            rows.Add(Ratio("BRUT_KG", Caption("Brüt Gelir Kg"), m => gelirBrut[m], kg, kgTotal, seasonal));
            rows.Add(Ratio("SATIS_KG", Caption("Satış Fiyat Kg"), m => gelirBrut[m] - diger[m], kg, kgTotal, seasonal));

            foreach (CoverGroup group in discounts)
                rows.Add(Detail(group));

            CoverLine net = Ratio("NET_KG", Caption("Net Gelir Kg (iade-isk. düşülmüş)"), m => gelirBrut[m] - diger[m] - indirim[m], kg, kgTotal, seasonal);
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
                kar[m] = gelirBrut[m] - indirim[m] - gider[m];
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
            string code = "G" + group.RecId.ToString(CultureInfo.InvariantCulture) + "B" + ((int)group.Bucket).ToString(CultureInfo.InvariantCulture);
            CoverLine row = new CoverLine { Code = code, Label = string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name, Kind = CoverKinds.Detail };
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

        /// <summary>Satış Fiyat Kg paydasından düşülen diğer faaliyet geliri: GL13 veya adında 64+67 / diğ.faal geçen satır.</summary>
        static decimal[] SumDigerFaaliyetGelir(IEnumerable<CoverGroup> income)
        {
            decimal[] byCode = SumNamed(income, "GL13");
            if (Sum(byCode) != 0m)
                return byCode;
            return SumNamed(income, string.Empty, "64+67", "DİĞ.FAAL", "DIG.FAAL", "DİĞER FAALİYET", "DIGER FAALIYET");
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
