using System.Collections.Generic;
using System.Data;
using Sentez.Common.Utilities;

namespace BudgetManagementModule.Common
{
    /// <summary>
    /// Ekran ızgaralarında kullanılan "Kod - Ad" görünümlü statik açılır listeler.
    /// </summary>
    public static class BudgetLookupData
    {
        public const string CostCenterList = "BudgetCostCenterCodeList";
        public const string ProjectCodeList = "BudgetProjectCodeList";
        public const string DepartmentList = "BudgetDepartmentCodeList";
        public const string ForexList = "BudgetForexCodeList";

        public static void SetStatic(LookupList lists, string name, DataTable table, string valueColumn = "RecId", string displayColumn = "Display")
        {
            if (lists == null)
                return;

            List<object> displays = new List<object>();
            List<object> values = new List<object>();
            if (table != null)
            {
                foreach (DataRow row in table.Rows)
                {
                    displays.Add(BudgetDb.Str(row[displayColumn]));
                    values.Add(BudgetDb.Int(row[valueColumn]));
                }
            }
            lists.AddLookupList(name, "Display", typeof(string), displays.ToArray(), "Value", typeof(int), values.ToArray());
        }

        public static DataTable Accounts(string accountFilter)
        {
            return BudgetDb.Query("Accounts", @"
SELECT a.RecId, a.AccountCode, a.AccountName, a.AccountCode + N' - ' + ISNULL(a.AccountName, N'') AS Display, ISNULL(a.BudgetGroupId, 0) AS BudgetGroupId
FROM Erp_GLAccount a WITH (NOLOCK)
WHERE a.CompanyId = @CompanyId AND ISNULL(a.IsDeleted, 0) = 0" + accountFilter + @"
ORDER BY a.AccountCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));
        }

        public static DataTable CostCenters()
        {
            return BudgetDb.Query("CostCenters", @"
SELECT c.RecId, c.CostCenterCode, c.CostCenterName, c.CostCenterCode + N' - ' + ISNULL(c.CostCenterName, N'') AS Display, ISNULL(c.BudgetGroupId, 0) AS BudgetGroupId
FROM Erp_CostCenter c WITH (NOLOCK)
WHERE c.CompanyId = @CompanyId AND ISNULL(c.IsDeleted, 0) = 0
ORDER BY c.CostCenterCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));
        }

        public static DataTable Projects()
        {
            return BudgetDb.Query("Projects", @"
SELECT p.RecId, p.ProjectCode, p.ProjectName, p.ProjectCode + N' - ' + ISNULL(p.ProjectName, N'') AS Display
FROM Erp_Project p WITH (NOLOCK)
WHERE p.CompanyId = @CompanyId AND ISNULL(p.IsDeleted, 0) = 0
ORDER BY p.ProjectCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));
        }

        public static DataTable Departments()
        {
            return BudgetDb.Query("Departments", @"
SELECT d.RecId, d.DepartmentCode, d.DepartmentName, d.DepartmentCode + N' - ' + ISNULL(d.DepartmentName, N'') AS Display, ISNULL(d.ProjectId, 0) AS ProjectId
FROM Erp_Department d WITH (NOLOCK)
WHERE d.CompanyId = @CompanyId AND ISNULL(d.IsDeleted, 0) = 0
  AND d.DepartmentType = " + BudgetManagementConsts.BudgetDepartmentType.ToString(System.Globalization.CultureInfo.InvariantCulture) + @"
ORDER BY d.DepartmentCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));
        }

        public static DataTable Forexes(bool onlyBudgetInUse)
        {
            return BudgetDb.Query("Forexes", @"
SELECT f.RecId, f.ForexCode, f.ForexName, f.ForexCode + N' - ' + ISNULL(f.ForexName, N'') AS Display, ISNULL(f.BudgetInUse, 0) AS BudgetInUse
FROM Meta_Forex f WITH (NOLOCK)
WHERE ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.InUse, 0) = 1" + (onlyBudgetInUse ? " AND ISNULL(f.BudgetInUse, 0) = 1" : string.Empty) + @"
ORDER BY ISNULL(f.ItemOrder, 0), f.ForexCode");
        }

        public static DataTable MainGroups()
        {
            return BudgetDb.QueryLive("MainGroups", @"
SELECT g.RecId, g.BudgetGroupCode, g.BudgetGroupName, g.BudgetGroupCode + N' - ' + ISNULL(g.BudgetGroupName, N'') AS Display, ISNULL(g.CDType, 1) AS CDType,
       g.IncomeOrderNo, g.ExpenseOrderNo
FROM Erp_BudgetMainGroup g WITH (NOLOCK)
WHERE g.CompanyId = @CompanyId AND ISNULL(g.IsDeleted, 0) = 0
ORDER BY g.BudgetGroupCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));
        }

        public static Dictionary<int, DataRow> ById(DataTable table)
        {
            Dictionary<int, DataRow> map = new Dictionary<int, DataRow>();
            if (table == null)
                return map;
            foreach (DataRow row in table.Rows)
                map[BudgetDb.Int(row["RecId"])] = row;
            return map;
        }
    }
}
