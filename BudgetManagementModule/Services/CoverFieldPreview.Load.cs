using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kapak alan eşlemesinin önizlemesi. Kayıt yazılmaz.
    /// Seçilen tarafta alan boşsa o satır hesaba girmez. Aynı alandaki masraf yerleri toplanır.
    /// </summary>

    public static partial class CoverFieldPreview
    {
        static List<Posting>[] LoadCostPostings(int companyId, int year, bool actual)
        {
            List<Posting>[] bags = new List<Posting>[13];
            for (int month = 1; month <= 12; month++)
                bags[month] = new List<Posting>();
            string sql = actual
                ? @"
SELECT LTRIM(RTRIM(ISNULL(i.CostCenterCode, N''))) AS Code,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) AS GroupCode,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) AS GroupName,
       LTRIM(RTRIM(ISNULL(NULLIF(i.AccountGroupCode, N''), ISNULL(ag.BudgetGroupCode, N'')))) AS AccountGroup,
       i.FiscalMonth AS Ay,
       SUM(ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
OUTER APPLY (
    SELECT TOP 1 cc.BudgetGroupId
    FROM Erp_CostCenter cc WITH (NOLOCK)
    WHERE cc.CompanyId = h.CompanyId AND ISNULL(cc.IsDeleted, 0) = 0
      AND LTRIM(RTRIM(ISNULL(cc.CostCenterCode, N''))) = LTRIM(RTRIM(ISNULL(i.CostCenterCode, N'')))
) cc
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(i.BudgetGroupId, 0), NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK)
    ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @"
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'7'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'8'
  AND ISNULL(i.ProjectCode, N'') <> @K AND ISNULL(p.ProjectCode, N'') <> @K
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) NOT LIKE @Kp
GROUP BY LTRIM(RTRIM(ISNULL(i.CostCenterCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         LTRIM(RTRIM(ISNULL(NULLIF(i.AccountGroupCode, N''), ISNULL(ag.BudgetGroupCode, N'')))),
         i.FiscalMonth"
                : @"
SELECT LTRIM(RTRIM(ISNULL(c.CostCenterCode, N''))) AS Code,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) AS GroupCode,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) AS GroupName,
       LTRIM(RTRIM(ISNULL(ag.BudgetGroupCode, N''))) AS AccountGroup,
       MONTH(i.StartDate) AS Ay,
       SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK)
    ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @"
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND a.AccountCode >= N'7' AND a.AccountCode < N'8'
  AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(c.CostCenterCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         LTRIM(RTRIM(ISNULL(ag.BudgetGroupCode, N''))),
         MONTH(i.StartDate)";
            DataTable table = BudgetDb.Query(actual ? "CoverFieldActualCost" : "CoverFieldBudgetCost", sql, Args(companyId, year, actual ? 0 : BudgetManagementConsts.GLAccountBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                bags[month].Add(new Posting
                {
                    Cost = BudgetDb.Str(row["Code"]).Trim(),
                    Group = BudgetDb.Str(row["GroupCode"]).Trim(),
                    GroupName = BudgetDb.Str(row["GroupName"]).Trim(),
                    AccountGroup = BudgetDb.Str(row["AccountGroup"]).Trim(),
                    Amount = BudgetDb.Dec(row["Amt"])
                });
            }
            return bags;
        }

        static Dictionary<string, decimal>[] LoadIncome(int companyId, int year, bool actual)
        {
            Dictionary<string, decimal>[] bags = Bags();
            string sql = actual
                ? @"
SELECT LTRIM(RTRIM(ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')))) AS Code,
       i.FiscalMonth AS Ay, SUM(ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @")
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'6'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'7'
  AND ISNULL(i.ProjectCode, N'') <> @K AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')))), i.FiscalMonth"
                : @"
SELECT LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) AS Code, MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND LEFT(LTRIM(a.AccountCode), 3) NOT IN (N'610', N'611')
  AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))), MONTH(i.StartDate)";
            Fill(bags, actual ? "CoverFieldActualIncome" : "CoverFieldBudgetIncome", sql, Args(companyId, year, BudgetManagementConsts.GLAccountBudgetType));
            return bags;
        }

        static void PlaceBudgetDeductions(
            int companyId,
            int year,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered)
        {
            SetCoverMonths(titles, values, slots, ordered, "GD01", "Satıştan İadeler", LoadBudgetPrefix(companyId, year, "610"));
            SetCoverMonths(titles, values, slots, ordered, "GD02", "Satış İskontoları", LoadBudgetPrefix(companyId, year, "611"));
        }

        static void SetCoverMonths(
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered,
            string code,
            string name,
            decimal[] amounts)
        {
            if (!HasAmount(amounts))
                return;
            CoverLine line = EnsureLine(code, name, titles, values, slots, ordered);
            if (line == null)
                return;
            for (int month = 1; month <= 12; month++)
                line.Months[month] = amounts[month];
        }

        static bool HasAmount(decimal[] amounts)
        {
            if (amounts == null)
                return false;
            for (int month = 1; month <= 12; month++)
            {
                if (amounts[month] != 0m)
                    return true;
            }
            return false;
        }

        static decimal[] LoadBudgetPrefix(int companyId, int year, string prefix)
        {
            decimal[] months = new decimal[13];
            Dictionary<string, object> extra = Args(companyId, year, BudgetManagementConsts.GLAccountBudgetType);
            extra["P"] = prefix;
            DataTable table = BudgetDb.Query("CoverFieldBudget" + prefix, @"
SELECT MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND LEFT(LTRIM(a.AccountCode), 3) = @P
  AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY MONTH(i.StartDate)", extra);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    months[month] += BudgetDb.Dec(row["Amt"]);
            }
            return months;
        }

        static decimal[] LoadTonnage(int companyId, int year, bool actual)
        {
            decimal[] months = new decimal[13];
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, SUM(ISNULL(i.Quantity, 0)) AS Amt
FROM " + BudgetSql.TonnageActual + @" i
WHERE i.CompanyId = @C AND i.FiscalYear = @Y
GROUP BY i.FiscalMonth"
                : @"
SELECT l.Ay, SUM(l.Kg) AS Amt
FROM (
    SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.Quantity, 0) AS Kg, i.BudgetId,
           ISNULL(i.ServiceCardId, 0) AS ServiceCardId,
           CASE WHEN ISNULL(i.CurrentAccountId, 0) <> 0 THEN 1 ELSE 0 END AS HasAccount
    FROM Erp_BudgetItem i WITH (NOLOCK)
    INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
    WHERE b.CompanyId = @C AND b.BudgetType = @T
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
      AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
) l
LEFT JOIN (
    SELECT DISTINCT c.BudgetId, ISNULL(c.ServiceCardId, 0) AS ServiceCardId
    FROM Erp_BudgetItem c WITH (NOLOCK)
    INNER JOIN Erp_Budget hb WITH (NOLOCK) ON hb.RecId = c.BudgetId
    WHERE hb.CompanyId = @C AND hb.BudgetType = @T
      AND ISNULL(c.IsDeleted, 0) = 0 AND ISNULL(c.IsCancelled, 0) = 0
      AND ISNULL(c.CurrentAccountId, 0) <> 0
) k ON k.BudgetId = l.BudgetId AND k.ServiceCardId = l.ServiceCardId
WHERE l.HasAccount = 1 OR k.BudgetId IS NULL
GROUP BY l.Ay";
            DataTable table = BudgetDb.Query(actual ? "CoverFieldActualTon" : "CoverFieldBudgetTon", sql,
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.SalesBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    months[month] += BudgetDb.Dec(row["Amt"]);
            }
            return months;
        }

        static decimal[] LoadRate(int companyId, int year, bool actual)
        {
            decimal[] months = new decimal[13];
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, ISNULL(i.ForexRate, 0) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + @"
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'"
                : @"
SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.ForexRate, 0) AS Amt
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'";
            DataTable table = BudgetDb.Query(actual ? "CoverFieldActualRate" : "CoverFieldBudgetRate", sql,
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.ForexBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                decimal value = BudgetDb.Dec(row["Amt"]);
                if (month >= 1 && month <= 12 && value != 0m)
                    months[month] = value;
            }
            return months;
        }

        static void Fill(Dictionary<string, decimal>[] bags, string name, string sql, Dictionary<string, object> args)
        {
            DataTable table = BudgetDb.Query(name, sql, args);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (month < 1 || month > 12 || code.Length == 0)
                    continue;
                decimal current;
                bags[month].TryGetValue(code, out current);
                bags[month][code] = current + BudgetDb.Dec(row["Amt"]);
            }
        }

        static Dictionary<string, object> Args(int companyId, int year, int budgetType)
        {
            Dictionary<string, object> args = BudgetDb.Args(
                "C", companyId,
                "Y", year,
                "K", BudgetManagementConsts.CanteenProjectCode,
                "Kp", BudgetManagementConsts.CanteenProjectCode + "%");
            if (budgetType > 0)
                args["T"] = budgetType;
            return args;
        }

        static Dictionary<string, decimal>[] Bags()
        {
            Dictionary<string, decimal>[] bags = new Dictionary<string, decimal>[13];
            for (int month = 1; month <= 12; month++)
                bags[month] = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            return bags;
        }

        static DataTable Grid()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sira", typeof(int));
            table.Columns.Add("Kod", typeof(string));
            table.Columns.Add("Kalem", typeof(string));
            for (int month = 1; month <= 12; month++)
                table.Columns.Add("M" + month.ToString(CultureInfo.InvariantCulture), typeof(decimal));
            table.Columns.Add("Total", typeof(decimal));
            BudgetGridTone.Ensure(table);
            return table;
        }

        static string ValueKind(CoverRowXml.Row line)
        {
            if (line == null)
                return "";
            if (Same(line.Section, BudgetReportSections.Tonaj))
                return "Qty";
            if (Same(line.Section, BudgetReportSections.Kur))
                return "Rate";
            return "";
        }

        static string NumberFormat(string kind)
        {
            if (kind == "Qty")
                return BudgetGridTone.Qty;
            if (kind == "Rate")
                return BudgetGridTone.Rate;
            return BudgetGridTone.Money;
        }

        static bool Quiet(List<Posting>[] bags)
        {
            if (bags == null)
                return true;
            for (int month = 1; month <= 12; month++)
            {
                if (bags[month] != null && bags[month].Count > 0)
                    return false;
            }
            return true;
        }

        static bool Quiet(Dictionary<string, decimal>[] bags)
        {
            if (bags == null)
                return true;
            for (int month = 1; month <= 12; month++)
            {
                if (bags[month] != null && bags[month].Count > 0)
                    return false;
            }
            return true;
        }

        static bool Quiet(decimal[] values)
        {
            if (values == null)
                return true;
            for (int month = 1; month <= 12; month++)
            {
                if (values[month] != 0m)
                    return false;
            }
            return true;
        }

        static decimal SumMonths(decimal[] months)
        {
            decimal total = 0m;
            for (int month = 1; month <= 12; month++)
                total += months[month];
            return total;
        }

        static decimal Average(decimal[] months)
        {
            decimal total = 0m;
            int count = 0;
            for (int month = 1; month <= 12; month++)
            {
                if (months[month] == 0m)
                    continue;
                total += months[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static bool IsFormula(CoverRowXml.Row line)
        {
            return line != null && Same(line.Kind, BudgetReportLineKinds.Formula);
        }

        static bool Same(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        sealed class Slot
        {
            public CoverRowXml.Row Line;
            public CoverLine Value;
        }
    }
}
