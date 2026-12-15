using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Fiili tutarları Erp_BudgetActual kümesinden okur. Süzgeç kolonları küme satırında durur.
    /// </summary>
    public static class BudgetActualService
    {
        public const string ReceiptFilter = @"
  AND ISNULL(g.IsApproved, 0) = 1 AND ISNULL(g.IsDeleted, 0) = 0 AND ISNULL(g.IsCancelled, 0) = 0
  AND ISNULL(gi.IsApproved, 0) = 1 AND ISNULL(gi.IsDeleted, 0) = 0";

        /// <summary>Canlı Erp_GLReceipt süzgeci. Alias g fiş başlığıdır. Mahsup, tahsil ve tediye kalır; TFRS tipi 6 elenir.</summary>
        public const string GlSourceFilter = @"
  AND g.ReceiptType IN (1, 2, 3)
  AND ISNULL(g.TfrsUfrsType, 0) <> 6";

        /// <summary>Gider hesap süzgeci. Önekler parametreden gelir; boşsa 710–790 sabit listesi kullanılır.</summary>
        public static string ExpenseAccountFilter
        {
            get
            {
                string list = string.Join(", ", BudgetSettings.ExpensePrefixes.Select(p => "N'" + p.ToString(CultureInfo.InvariantCulture) + "'"));
                return @"
  AND a.AccountCode >= N'700' AND a.AccountCode < N'800'
  AND SUBSTRING(a.AccountCode, 1, 3) IN (" + list + ")";
            }
        }

        public static string IncomeAccountFilter => @"
  AND a.AccountCode LIKE " + BudgetSql.Literal(BudgetSettings.IncomeAccountPrefix + "%");

        /// <summary>
        /// Hesap + masraf yeri + proje + ay bazında borç ve alacak toplamları.
        /// Kolonlar: AccountId, CostCenterId, ProjectId, Mon, Debit, Credit.
        /// </summary>
        public static DataTable ReadByDimension(int year, string accountFilter)
        {
            string sql = @"
SELECT gi.AccountId, ISNULL(gi.CostCenterId, 0) AS CostCenterId, ISNULL(gi.ProjectId, 0) AS ProjectId,
       MONTH(gi.ReceiptDate) AS Mon, SUM(ISNULL(gi.Debit, 0)) AS Debit, SUM(ISNULL(gi.Credit, 0)) AS Credit
FROM " + BudgetSql.ApprovedActual + @" gi
INNER JOIN " + BudgetSql.ActualHeader + @" g ON g.RecId = gi.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
WHERE g.CompanyId = @CompanyId
  AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" + ReceiptFilter + accountFilter + @"
GROUP BY gi.AccountId, ISNULL(gi.CostCenterId, 0), ISNULL(gi.ProjectId, 0), MONTH(gi.ReceiptDate)";
            return BudgetDb.Query("Actual", sql, BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Year", year));
        }

        /// <summary>Anahtar: AccountId|CostCenterId|ProjectId; değer 13 elemanlı dizi (1..12 ay). Gider: borç − alacak, gelir: alacak − borç.</summary>
        public static Dictionary<string, decimal[]> ByDimension(int year, string accountFilter, bool expense, bool ignoreDimensions = false)
        {
            Dictionary<string, decimal[]> map = new Dictionary<string, decimal[]>();
            foreach (DataRow row in ReadByDimension(year, accountFilter).Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                string key = ignoreDimensions
                    ? Key(BudgetDb.Int(row["AccountId"]), 0, 0)
                    : Key(BudgetDb.Int(row["AccountId"]), BudgetDb.Int(row["CostCenterId"]), BudgetDb.Int(row["ProjectId"]));
                if (!map.TryGetValue(key, out decimal[] months))
                {
                    months = new decimal[13];
                    map[key] = months;
                }
                decimal debit = BudgetDb.Dec(row["Debit"]);
                decimal credit = BudgetDb.Dec(row["Credit"]);
                months[month] += expense ? debit - credit : credit - debit;
            }
            return map;
        }

        /// <summary>Fiili tutar. Hazır kümenin gelir satırı alacak eksi borç, gider satırı borç eksi alacaktır.</summary>
        public static Dictionary<string, decimal[]> EnteredByDimension(int year, bool expense)
        {
            string accountFilter = expense ? ExpenseAccountFilter : IncomeAccountFilter;
            int itemType = expense ? 3 : 2;
            string amount = expense
                ? "SUM(ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0))"
                : "SUM(ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0))";
            string sql = @"
SELECT i.AccountId, ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(i.ProjectId, 0) AS ProjectId,
       i.FiscalMonth AS Mon, " + amount + @" AS Amount
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual h WITH (NOLOCK) ON h.RecId = i.BudgetActualId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
WHERE h.CompanyId = @CompanyId AND h.FiscalYear = @Year AND i.ItemType = @ItemType
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.FiscalMonth BETWEEN 1 AND 12" + accountFilter + @"
GROUP BY i.AccountId, ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0), i.FiscalMonth";
            Dictionary<string, decimal[]> map = new Dictionary<string, decimal[]>();
            foreach (DataRow row in BudgetDb.Query("EnteredActual", sql, BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId, "Year", year, "ItemType", itemType)).Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                string key = Key(BudgetDb.Int(row["AccountId"]), BudgetDb.Int(row["CostCenterId"]), BudgetDb.Int(row["ProjectId"]));
                if (!map.TryGetValue(key, out decimal[] months))
                {
                    months = new decimal[13];
                    map[key] = months;
                }
                months[month] += BudgetDb.Dec(row["Amount"]);
            }
            return map;
        }

        public static string Key(int accountId, int costCenterId, int projectId)
        {
            return accountId + "|" + costCenterId + "|" + projectId;
        }

        /// <summary>Döviz kartı + ay bazında kümedeki kur ortalaması. Kolonlar: ForexId, Mon, Price.</summary>
        public static Dictionary<int, decimal[]> ForexAverages(int year)
        {
            string sql = @"
SELECT r.ForexId, MONTH(r.RateDate) AS Mon, AVG(CAST(r.Price AS DECIMAL(28, 8))) AS Price
FROM " + BudgetSql.ForexRates + @" r
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId
WHERE ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.BudgetInUse, 0) = 1
  AND r.RateDate >= DATEFROMPARTS(@Year, 1, 1) AND r.RateDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND ISNULL(r.Price, 0) <> 0
GROUP BY r.ForexId, MONTH(r.RateDate)";
            Dictionary<int, decimal[]> map = new Dictionary<int, decimal[]>();
            foreach (DataRow row in BudgetDb.Query("ForexActual", sql, BudgetDb.Args("Year", year)).Rows)
            {
                int forexId = BudgetDb.Int(row["ForexId"]);
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                if (!map.TryGetValue(forexId, out decimal[] months))
                {
                    months = new decimal[13];
                    map[forexId] = months;
                }
                months[month] = decimal.Round(BudgetDb.Dec(row["Price"]), 8, MidpointRounding.AwayFromZero);
            }
            return map;
        }

        public static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            if (months == null)
                return total;
            for (int m = 1; m <= 12 && m < months.Length; m++)
                total += months[m];
            return total;
        }
    }
}
