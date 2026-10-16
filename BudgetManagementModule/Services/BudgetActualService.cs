using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Muhasebe fişlerinden fiili okur. Onaylı, silinmemiş ve iptal edilmemiş fişler; ControlCode süzgeci yoktur.
    /// </summary>
    public static class BudgetActualService
    {
        public const string ReceiptFilter = @"
  AND ISNULL(g.IsApproved, 0) = 1 AND ISNULL(g.IsDeleted, 0) = 0 AND ISNULL(g.IsCancelled, 0) = 0
  AND ISNULL(gi.IsApproved, 0) = 1 AND ISNULL(gi.IsDeleted, 0) = 0";

        /// <summary>Gider hesap süzgeci; önekler "Bütçe Modülü Parametreleri" ekranından gelir.</summary>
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
  AND a.AccountCode LIKE N'" + BudgetSettings.IncomeAccountPrefix + "%'";

        /// <summary>
        /// Hesap + masraf yeri + proje + ay bazında borç ve alacak toplamları.
        /// Kolonlar: AccountId, CostCenterId, ProjectId, Mon, Debit, Credit.
        /// </summary>
        public static DataTable ReadByDimension(int year, string accountFilter)
        {
            string sql = @"
SELECT gi.AccountId, ISNULL(gi.CostCenterId, 0) AS CostCenterId, ISNULL(gi.ProjectId, 0) AS ProjectId,
       MONTH(gi.ReceiptDate) AS Mon, SUM(ISNULL(gi.Debit, 0)) AS Debit, SUM(ISNULL(gi.Credit, 0)) AS Credit
FROM Erp_GLReceiptItem gi WITH (NOLOCK)
INNER JOIN Erp_GLReceipt g WITH (NOLOCK) ON g.RecId = gi.GLReceiptId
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

        /// <summary>Fiili giriş (tip 20) tutarları. Anahtar ve işaret, fiş okumasıyla aynıdır; tutar kayıttaki Amount değeridir.</summary>
        public static Dictionary<string, decimal[]> EnteredByDimension(int year, bool expense)
        {
            string accountFilter = expense ? ExpenseAccountFilter : IncomeAccountFilter;
            byte cdType = expense ? BudgetManagementConsts.CDTypeExpense : BudgetManagementConsts.CDTypeIncome;
            string sql = @"
SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId) AS AccountId, ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(i.ProjectId, 0) AS ProjectId,
       MONTH(i.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL
  AND ISNULL(i.CDType, @CDType) = @CDType
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + accountFilter + @"
GROUP BY COALESCE(NULLIF(i.ItemId, 0), i.AccountId), ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0), MONTH(i.StartDate)";
            Dictionary<string, decimal[]> map = new Dictionary<string, decimal[]>();
            foreach (DataRow row in BudgetDb.Query("EnteredActual", sql, BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId, "Year", year, "BudgetType", BudgetManagementConsts.ActualBudgetType, "CDType", cdType)).Rows)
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

        /// <summary>Döviz kartı + ay bazında Meta_ForexRate ortalaması. Kolonlar: ForexId, Mon, Price.</summary>
        public static Dictionary<int, decimal[]> ForexAverages(int year)
        {
            string sql = @"
SELECT r.ForexId, MONTH(r.RateDate) AS Mon, AVG(CAST(r.Price AS DECIMAL(28, 8))) AS Price
FROM Meta_ForexRate r WITH (NOLOCK)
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
