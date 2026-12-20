using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Laundry Grup. Üç parçayı ayrı okur, aynı grup kodunda birleştirir.
    /// Seçenekler okunmuş satırı yeniden okumaz. Rapor kutusu yeniden okur.
    /// </summary>

    public static partial class LaundryGroupEngine
    {
        static void Add(List<Line> lines, string project, string group, string groupName, string cost, string costName, string account, string accountName, int month, decimal amount, bool actual)
        {
            if (month < 1 || month > 12)
                return;
            string key = string.Join("|", project ?? string.Empty, group ?? string.Empty, cost ?? string.Empty, account ?? string.Empty);
            Line line = lines.FirstOrDefault(item => string.Equals(string.Join("|", item.ProjectCode, item.GroupCode, item.CostCode, item.AccountCode), key, StringComparison.OrdinalIgnoreCase));
            if (line == null)
            {
                line = new Line
                {
                    ProjectCode = project ?? string.Empty,
                    GroupCode = group ?? string.Empty,
                    GroupName = groupName ?? string.Empty,
                    CostCode = cost ?? string.Empty,
                    CostName = costName ?? string.Empty,
                    AccountCode = account ?? string.Empty,
                    AccountName = accountName ?? string.Empty
                };
                lines.Add(line);
            }
            else
            {
                if (line.GroupName.Length == 0)
                    line.GroupName = groupName ?? string.Empty;
                if (line.CostName.Length == 0)
                    line.CostName = costName ?? string.Empty;
                if (line.AccountName.Length == 0)
                    line.AccountName = accountName ?? string.Empty;
            }
            if (actual)
                line.Actual[month] += amount;
            else
                line.Budget[month] += amount;
        }

        static void AlignToPlace(DataSet data)
        {
            Dictionary<string, Line> byCost = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
            foreach (Line place in data.Places)
            {
                if (place.CostCode.Length == 0 || place.GroupCode.Length == 0)
                    continue;
                if (!byCost.ContainsKey(place.CostCode))
                    byCost[place.CostCode] = place;
            }
            foreach (Line line in data.Lines)
            {
                if (IsFinance(line.GroupCode))
                    continue;
                if (line.CostCode.Length == 0 || !byCost.TryGetValue(line.CostCode, out Line place))
                    continue;
                line.GroupCode = place.GroupCode;
                if (place.GroupName.Length > 0)
                    line.GroupName = place.GroupName;
            }
        }

        static List<Line> Scope(List<Line> lines, string[] projects)
        {
            if (projects == null)
                return lines;
            return lines.Where(line => line.ProjectCode.Length > 0 && projects.Contains(line.ProjectCode, StringComparer.OrdinalIgnoreCase)).ToList();
        }

        static DataRowCollection ActualRows(int companyId, int year, IReadOnlyList<string> projects, string accountFrom, string accountTo)
        {
            Dictionary<string, object> args = BudgetDb.Args(
                "CompanyId", companyId,
                "AccountFrom", accountFrom,
                "AccountTo", accountTo,
                "YearStart", new DateTime(year, 1, 1),
                "YearEnd", new DateTime(year + 1, 1, 1));
            string sql = ActualSql(args, projects);
            return BudgetDb.Query("LaundryActual", sql, args).Rows;
        }

        static string ActualSql(IDictionary<string, object> args, IReadOnlyList<string> projects)
        {
            string list = BudgetSql.Codes(args, projects, "Pc");
            return @"
SELECT ISNULL(p.ProjectCode, N'') AS ProjectCode,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       ISNULL(c.CostCenterCode, N'') AS CostCode,
       ISNULL(c.CostCenterName, N'') AS CostName,
       ISNULL(a.AccountCode, N'') AS AccountCode,
       ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(r.BudgetGroupCode, N'') AS ReportCode,
       ISNULL(r.BudgetGroupName, N'') AS ReportName,
       MONTH(gli.ReceiptDate) AS Mon,
       SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) AS Amount
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN dbo.Erp_Project AS p WITH (NOLOCK)
    ON p.RecId = NULLIF(gli.ProjectId, 0) AND ISNULL(p.IsDeleted, 0) = 0
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = NULLIF(gli.CostCenterId, 0)
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND g.CompanyId = gl.CompanyId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN dbo.Erp_BudgetMainGroup AS r WITH (NOLOCK)
    ON r.RecId = c.BudgetReportId AND r.CompanyId = gl.CompanyId
   AND r.BudgetType = 101 AND ISNULL(r.IsDeleted, 0) = 0 AND ISNULL(r.InUse, 1) = 1
WHERE gl.CompanyId = @CompanyId
  AND (p.ProjectCode IN (" + list + @") OR NULLIF(gli.ProjectId, 0) IS NULL)
  AND a.AccountCode >= @AccountFrom AND a.AccountCode < @AccountTo
  AND " + ReflectionExclude() + @"
  AND gli.ReceiptDate >= @YearStart AND gli.ReceiptDate < @YearEnd
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
GROUP BY p.ProjectCode, g.BudgetGroupCode, g.BudgetGroupName,
         c.CostCenterCode, c.CostCenterName, a.AccountCode, a.AccountName,
         r.BudgetGroupCode, r.BudgetGroupName, MONTH(gli.ReceiptDate)";
        }

        static void ReadLedgerGroups(int companyId, int year, List<Line> income, List<Line> expense, bool actual)
        {
            string amount = actual
                ? "SUM(ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0))"
                : "SUM(ISNULL(i.Amount, 0))";
            string month = actual ? "MONTH(gli.ReceiptDate)" : "MONTH(i.StartDate)";
            Dictionary<string, object> args = BudgetDb.Args(
                "CompanyId", companyId,
                "YearStart", new DateTime(year, 1, 1),
                "YearEnd", new DateTime(year + 1, 1, 1));
            string sql = actual ? LedgerActualSql(args, amount, month) : LedgerBudgetSql(args, amount, month);
            foreach (DataRow row in BudgetDb.Query(actual ? "LaundryLedgerActual" : "LaundryLedgerBudget", sql, args).Rows)
            {
                string group = BudgetDb.Str(row["GroupCode"]).Trim();
                bool gd = group.StartsWith("GD", StringComparison.OrdinalIgnoreCase);
                decimal value = BudgetDb.Dec(row["Amount"]);
                if (actual && gd)
                    value = -value;
                Add(gd ? expense : income, BudgetDb.Str(row["ProjectCode"]).Trim(), group, BudgetDb.Str(row["GroupName"]).Trim(),
                    string.Empty, string.Empty, string.Empty, string.Empty, BudgetDb.Int(row["Mon"]), value, actual);
            }
        }

        static string LedgerBudgetSql(IDictionary<string, object> args, string amount, string month)
        {
            string list = BudgetSql.Codes(args, ProjectOrder, "Pc");
            return @"
SELECT ISNULL(p.ProjectCode, N'') AS ProjectCode,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       " + month + @" AS Mon,
       " + amount + @" AS Amount
FROM dbo.Erp_Budget AS b WITH (NOLOCK)
INNER JOIN dbo.Erp_BudgetItem AS i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK)
    ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN dbo.Erp_Project AS p WITH (NOLOCK)
    ON p.RecId = NULLIF(i.ProjectId, 0) AND ISNULL(p.IsDeleted, 0) = 0
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = NULLIF(i.CostCenterId, 0)
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND g.CompanyId = b.CompanyId AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId AND b.BudgetType = 2
  AND (p.ProjectCode IN (" + list + @") OR NULLIF(i.ProjectId, 0) IS NULL)
  AND i.StartDate >= @YearStart AND i.StartDate < @YearEnd
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND " + ReflectionExclude() + @"
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND (
        (ISNULL(g.BudgetType, 0) = 2 AND ISNULL(g.CDType, 1) = 0)
        OR (ISNULL(g.BudgetGroupCode, N'') = N'' AND (
            (a.AccountCode >= N'60' AND a.AccountCode < N'61')
            OR (a.AccountCode >= N'64' AND a.AccountCode < N'65')
            OR (a.AccountCode >= N'67' AND a.AccountCode < N'68')
            OR ISNULL(a.CDType, 0) = 2))
      )
GROUP BY p.ProjectCode, g.BudgetGroupCode, g.BudgetGroupName, " + month;
        }

        static string LedgerActualSql(IDictionary<string, object> args, string amount, string month)
        {
            string list = BudgetSql.Codes(args, ProjectOrder, "Pc");
            return @"
SELECT ISNULL(p.ProjectCode, N'') AS ProjectCode,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       " + month + @" AS Mon,
       " + amount + @" AS Amount
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN dbo.Erp_Project AS p WITH (NOLOCK)
    ON p.RecId = NULLIF(gli.ProjectId, 0) AND ISNULL(p.IsDeleted, 0) = 0
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = NULLIF(gli.CostCenterId, 0)
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND g.CompanyId = gl.CompanyId AND ISNULL(g.IsDeleted, 0) = 0
WHERE gl.CompanyId = @CompanyId
  AND (p.ProjectCode IN (" + list + @") OR NULLIF(gli.ProjectId, 0) IS NULL)
  AND gli.ReceiptDate >= @YearStart AND gli.ReceiptDate < @YearEnd
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
  AND " + ReflectionExclude() + @"
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND (
        (ISNULL(g.BudgetType, 0) = 2 AND ISNULL(g.CDType, 1) = 0)
        OR (ISNULL(g.BudgetGroupCode, N'') = N'' AND (
            (a.AccountCode >= N'60' AND a.AccountCode < N'61')
            OR (a.AccountCode >= N'64' AND a.AccountCode < N'65')
            OR (a.AccountCode >= N'67' AND a.AccountCode < N'68')
            OR ISNULL(a.CDType, 0) = 2))
      )
GROUP BY p.ProjectCode, g.BudgetGroupCode, g.BudgetGroupName, " + month;
        }

        static List<Slot> GroupSlots(int companyId, bool income)
        {
            string sql = @"
SELECT ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, IncomeOrderNo AS Ord
FROM dbo.Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
  AND ISNULL(BudgetType, 0) = 2 AND ISNULL(CDType, 1) = 0
ORDER BY IncomeOrderNo, BudgetGroupCode";
            return ReadSlots(sql, companyId);
        }

        static List<Slot> MainGroups(int companyId)
        {
            string sql = @"
SELECT ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, ExpenseOrderNo AS Ord
FROM dbo.Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND BudgetType = 101
  AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(InUse, 1) = 1
ORDER BY ExpenseOrderNo, BudgetGroupCode";
            return ReadSlots(sql, companyId);
        }

        static List<Slot> ReadSlots(string sql, int companyId)
        {
            List<Slot> list = new List<Slot>();
            foreach (DataRow row in BudgetDb.Query("LaundrySlots", sql, BudgetDb.Args("CompanyId", companyId)).Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (code.Length == 0)
                    continue;
                list.Add(new Slot
                {
                    Code = code,
                    Name = BudgetDb.Str(row["Name"]).Trim(),
                    Order = row["Ord"] == DBNull.Value ? int.MaxValue : Convert.ToInt32(row["Ord"])
                });
            }
            return list;
        }

        static List<Line> Places(int companyId)
        {
            string sql = @"
SELECT ISNULL(c.CostCenterCode, N'') AS CostCode,
       ISNULL(c.CostCenterName, N'') AS CostName,
       ISNULL(r.BudgetGroupCode, ISNULL(g.BudgetGroupCode, N'')) AS GroupCode,
       ISNULL(r.BudgetGroupName, ISNULL(g.BudgetGroupName, N'')) AS GroupName
FROM dbo.Erp_CostCenter AS c WITH (NOLOCK)
LEFT JOIN dbo.Erp_BudgetMainGroup AS r WITH (NOLOCK)
    ON r.RecId = c.BudgetReportId AND r.CompanyId = c.CompanyId
   AND r.BudgetType = 101 AND ISNULL(r.IsDeleted, 0) = 0 AND ISNULL(r.InUse, 1) = 1
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = c.BudgetGroupId AND g.CompanyId = c.CompanyId AND ISNULL(g.IsDeleted, 0) = 0
WHERE c.CompanyId = @CompanyId AND ISNULL(c.IsDeleted, 0) = 0
ORDER BY c.CostCenterCode";
            List<Line> list = new List<Line>();
            foreach (DataRow row in BudgetDb.Query("LaundryPlaces", sql, BudgetDb.Args("CompanyId", companyId)).Rows)
            {
                string code = BudgetDb.Str(row["CostCode"]).Trim();
                if (code.Length == 0)
                    continue;
                string group = BudgetDb.Str(row["GroupCode"]).Trim();
                string name = BudgetDb.Str(row["GroupName"]).Trim();
                list.Add(new Line
                {
                    CostCode = code,
                    CostName = BudgetDb.Str(row["CostName"]).Trim(),
                    GroupCode = group,
                    GroupName = name.Length == 0 ? group : name
                });
            }
            return list;
        }

        static string ReflectionExclude()
        {
            string[] accounts = { "711", "721", "731", "741", "751", "761", "771", "781", "791" };
            return "NOT (" + string.Join(" OR ", accounts.Select(code => "LTRIM(a.AccountCode) LIKE N'" + code + "%'")) + ")";
        }
    }
}
