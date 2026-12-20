using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Gider hesapları masraf yeri, proje, yansıtma ve bütçe grubu ile kontrol edilir.
    /// Gelir hesaplarında yalnız bütçe ana grup, masraf yerlerinde bütçe grubu ve bütçe rapor kartı kontrol edilir.
    /// </summary>
    public static class ExpenseAccountControlEngine
    {
        public const string Menu = "Bütçe Hesap Alan Kontrol Tablosu";

        public sealed class ScreenLoad
        {
            public DataTable Accounts;
            public DataTable CostCenterLinks;
            public DataTable ProjectLinks;
            public DataTable Reflections;
            public DataTable Income;
            public DataTable CostCenters;
            public DataTable ProjectLookup;
            public DataTable BudgetGroups;
            public DataTable ReportCards;
        }

        public static ScreenLoad LoadScreen(int companyId, bool lookups)
        {
            List<string> expensePrefixes = ExpensePrefixList();
            string incomePrefix = IncomePrefix();
            List<string> accountPrefixes = new List<string>(expensePrefixes);
            if (!accountPrefixes.Contains(incomePrefix))
                accountPrefixes.Add(incomePrefix);
            List<AccountRow> expenseAccounts = new List<AccountRow>();
            List<AccountRow> incomeAccounts = new List<AccountRow>();
            foreach (AccountRow account in ReadAccounts(companyId, accountPrefixes))
            {
                if (HasAnyPrefix(account.Code, expensePrefixes))
                    expenseAccounts.Add(account);
                else if (HasPrefix(account.Code, incomePrefix))
                    incomeAccounts.Add(account);
            }
            Dictionary<int, AccountRow> byId = expenseAccounts.ToDictionary(a => a.Id);
            List<DimLink> centers = new List<DimLink>();
            List<DimLink> projects = new List<DimLink>();
            ReadDimensionLinks(companyId, expensePrefixes, centers, projects);
            HashSet<int> reflected = new HashSet<int>();
            DataTable reflections = BuildReflections(companyId, byId, reflected);
            DataTable groups = lookups ? ReadGroups(companyId) : null;
            return new ScreenLoad
            {
                Accounts = BuildExpenseAccounts(expenseAccounts, centers, projects, reflected),
                CostCenterLinks = BuildDimensionTable(byId, centers),
                ProjectLinks = BuildDimensionTable(byId, projects),
                Reflections = reflections,
                Income = BuildIncome(incomeAccounts),
                CostCenters = BuildCostCenters(companyId),
                ProjectLookup = lookups ? ReadProjectLookup(companyId) : null,
                BudgetGroups = FilterGroups(groups, BudgetManagementConsts.GLAccountBudgetType),
                ReportCards = FilterGroups(groups, BudgetManagementConsts.CoverBudgetType)
            };
        }

        public static string Save(int companyId, int userId, DataTable expense, DataTable income, DataTable costCenters, out bool wrote)
        {
            wrote = false;
            string check = CheckExpense(expense);
            if (check != null)
                return check;
            StringBuilder sql = new StringBuilder();
            AppendExpense(sql, expense);
            AppendAccountGroups(sql, income);
            AppendCostCenters(sql, costCenters);
            if (sql.Length == 0)
                return null;
            string error = BudgetDb.Execute(sql.ToString(), BudgetDb.Args("CompanyId", companyId, "UserId", userId));
            wrote = error == null;
            return error;
        }

        public static bool HasSaveableChanges(DataTable expense, DataTable income, DataTable costCenters)
        {
            return HasExpenseChanges(expense) || HasAccountGroupChanges(income) || HasCostChanges(costCenters);
        }

        public static void RefreshStatus(DataRow row)
        {
            if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached)
                return;
            if (row.Table.Columns.Contains("CostCenterCount"))
            {
                int costCount = EffectiveCount(row, "CostCenterCount", "CostCenterId");
                int projectCount = EffectiveCount(row, "ProjectCount", "ProjectId");
                bool reflected = row.Table.Columns.Contains("Reflected") && BudgetDb.Int(row["Reflected"]) == 1;
                SetStatus(row, ExpenseExplanation(costCount, projectCount, reflected, BudgetDb.Int(row["BudgetGroupId"])));
                return;
            }
            if (row.Table.Columns.Contains("BudgetReportId"))
            {
                SetStatus(row, CostExplanation(BudgetDb.Int(row["BudgetGroupId"]), BudgetDb.Int(row["BudgetReportId"])));
                return;
            }
            if (row.Table.Columns.Contains("AccountId"))
                SetStatus(row, BudgetDb.Int(row["BudgetGroupId"]) > 0 ? string.Empty : "Bütçe grubu yok");
        }

        static DataTable BuildExpenseAccounts(List<AccountRow> accounts, List<DimLink> centers, List<DimLink> projects, HashSet<int> reflected)
        {
            Dictionary<int, List<DimLink>> centerMap = GroupLinks(centers);
            Dictionary<int, List<DimLink>> projectMap = GroupLinks(projects);
            DataTable table = new DataTable();
            AddAccountColumns(table);
            table.Columns.Add("CostCenterId", typeof(int));
            table.Columns.Add("ProjectId", typeof(int));
            table.Columns.Add("CostCenterCount", typeof(int));
            table.Columns.Add("ProjectCount", typeof(int));
            table.Columns.Add("CostDimensionId", typeof(int));
            table.Columns.Add("ProjectDimensionId", typeof(int));
            table.Columns.Add("Reflected", typeof(int));
            table.Columns.Add("Explanation", typeof(string));
            table.Columns.Add("Missing", typeof(int));
            foreach (AccountRow account in accounts)
            {
                List<DimLink> accountCenters = LinksOf(centerMap, account.Id);
                List<DimLink> accountProjects = LinksOf(projectMap, account.Id);
                DataRow row = table.NewRow();
                FillAccount(row, account);
                row["CostCenterId"] = accountCenters.Count == 0 ? 0 : accountCenters[0].TargetId;
                row["ProjectId"] = accountProjects.Count == 0 ? 0 : accountProjects[0].TargetId;
                row["CostCenterCount"] = accountCenters.Count;
                row["ProjectCount"] = accountProjects.Count;
                row["CostDimensionId"] = accountCenters.Count == 1 ? accountCenters[0].DimensionId : 0;
                row["ProjectDimensionId"] = accountProjects.Count == 1 ? accountProjects[0].DimensionId : 0;
                row["Reflected"] = reflected.Contains(account.Id) ? 1 : 0;
                SetStatus(row, ExpenseExplanation(accountCenters.Count, accountProjects.Count, reflected.Contains(account.Id), account.BudgetGroupId));
                table.Rows.Add(row);
            }
            return table;
        }

        static DataTable BuildDimensionTable(Dictionary<int, AccountRow> accounts, List<DimLink> links)
        {
            DataTable table = new DataTable();
            table.Columns.Add("AccountId", typeof(int));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            foreach (DimLink link in links)
            {
                AccountRow account;
                if (!accounts.TryGetValue(link.AccountId, out account))
                    continue;
                DataRow row = table.NewRow();
                row["AccountId"] = account.Id;
                row["AccountCode"] = account.Code;
                row["Code"] = link.Code;
                row["Name"] = link.Name;
                table.Rows.Add(row);
            }
            return table;
        }

        static DataTable BuildReflections(int companyId, Dictionary<int, AccountRow> accounts, HashSet<int> reflected)
        {
            DataTable table = new DataTable();
            table.Columns.Add("AccountId", typeof(int));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("ProjectCode", typeof(string));
            table.Columns.Add("ProjectName", typeof(string));
            table.Columns.Add("BalanceAccountCode", typeof(string));
            table.Columns.Add("BalanceAccountName", typeof(string));
            table.Columns.Add("ReflectAccountCode", typeof(string));
            table.Columns.Add("ReflectAccountName", typeof(string));
            table.Columns.Add("BalanceKind", typeof(string));
            table.Columns.Add("ReflectExplanation", typeof(string));
            const string sql = @"
SELECT r.GLAccountId, ISNULL(p.ProjectCode, N'') ProjectCode, ISNULL(p.ProjectName, N'') ProjectName,
       ISNULL(b.AccountCode, N'') BalanceCode, ISNULL(b.AccountName, N'') BalanceName,
       ISNULL(y.AccountCode, N'') ReflectCode, ISNULL(y.AccountName, N'') ReflectName,
       ISNULL(r.DebitCreditType, 0) DebitCreditType,
       ISNULL(r.Explanation, N'') Explanation
FROM Erp_OzgorkeyGLAccountReflect r WITH (NOLOCK)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = r.ProjectId AND ISNULL(p.IsDeleted, 0) = 0
LEFT JOIN Erp_GLAccount b WITH (NOLOCK) ON b.RecId = r.BalanceAccountId
LEFT JOIN Erp_GLAccount y WITH (NOLOCK) ON y.RecId = r.ReflectAccountId
WHERE r.CompanyId = @CompanyId
  AND ISNULL(r.IsDeleted, 0) = 0
ORDER BY r.GLAccountId, p.ProjectCode, r.RecId";
            foreach (DataRow source in BudgetDb.Query("ExpenseAccountControlReflectList", sql, BudgetDb.Args("CompanyId", companyId)).Rows)
            {
                AccountRow account;
                if (!accounts.TryGetValue(BudgetDb.Int(source["GLAccountId"]), out account))
                    continue;
                reflected.Add(account.Id);
                DataRow row = table.NewRow();
                row["AccountId"] = account.Id;
                row["AccountCode"] = account.Code;
                row["ProjectCode"] = BudgetDb.Str(source["ProjectCode"]);
                row["ProjectName"] = BudgetDb.Str(source["ProjectName"]);
                row["BalanceAccountCode"] = BudgetDb.Str(source["BalanceCode"]);
                row["BalanceAccountName"] = BudgetDb.Str(source["BalanceName"]);
                row["ReflectAccountCode"] = BudgetDb.Str(source["ReflectCode"]);
                row["ReflectAccountName"] = BudgetDb.Str(source["ReflectName"]);
                row["BalanceKind"] = KindText((short)BudgetDb.Int(source["DebitCreditType"]));
                row["ReflectExplanation"] = BudgetDb.Str(source["Explanation"]);
                table.Rows.Add(row);
            }
            return table;
        }

        static List<string> ExpensePrefixList()
        {
            int[] prefixes = BudgetSettings.ExpensePrefixes;
            if (prefixes == null || prefixes.Length == 0)
                prefixes = BudgetManagementConsts.ExpensePrefixes;
            return prefixes.Select(p => p.ToString(CultureInfo.InvariantCulture)).ToList();
        }

        static string IncomePrefix()
        {
            string prefix = BudgetSettings.IncomePrefixDigits;
            if (string.IsNullOrWhiteSpace(prefix))
                prefix = BudgetManagementConsts.IncomeAccountPrefix;
            return prefix.Trim();
        }

        static bool HasPrefix(string code, string prefix)
        {
            return !string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(prefix) && code.StartsWith(prefix, StringComparison.Ordinal);
        }

        static bool HasAnyPrefix(string code, List<string> prefixes)
        {
            if (prefixes == null)
                return false;
            foreach (string prefix in prefixes)
            {
                if (HasPrefix(code, prefix))
                    return true;
            }
            return false;
        }

        static DataTable BuildIncome(List<AccountRow> accounts)
        {
            DataTable table = new DataTable();
            AddAccountColumns(table);
            table.Columns.Add("Explanation", typeof(string));
            table.Columns.Add("Missing", typeof(int));
            foreach (AccountRow account in accounts)
            {
                DataRow row = table.NewRow();
                FillAccount(row, account);
                SetStatus(row, account.BudgetGroupId > 0 ? string.Empty : "Bütçe grubu yok");
                table.Rows.Add(row);
            }
            return table;
        }

        static DataTable BuildCostCenters(int companyId)
        {
            DataTable table = new DataTable();
            table.Columns.Add("CostCenterId", typeof(int));
            table.Columns.Add("CostCenterCode", typeof(string));
            table.Columns.Add("CostCenterName", typeof(string));
            table.Columns.Add("BudgetGroupId", typeof(int));
            table.Columns.Add("BudgetGroupCode", typeof(string));
            table.Columns.Add("BudgetGroupName", typeof(string));
            table.Columns.Add("BudgetReportId", typeof(int));
            table.Columns.Add("ReportCardCode", typeof(string));
            table.Columns.Add("ReportCardName", typeof(string));
            table.Columns.Add("Explanation", typeof(string));
            table.Columns.Add("Missing", typeof(int));
            foreach (CostCenterRow center in ReadCostCenters(companyId))
            {
                DataRow row = table.NewRow();
                row["CostCenterId"] = center.Id;
                row["CostCenterCode"] = center.Code;
                row["CostCenterName"] = center.Name;
                row["BudgetGroupId"] = center.BudgetGroupId;
                row["BudgetGroupCode"] = center.BudgetGroupCode;
                row["BudgetGroupName"] = center.BudgetGroupName;
                row["BudgetReportId"] = center.BudgetReportId;
                row["ReportCardCode"] = center.ReportCardCode;
                row["ReportCardName"] = center.ReportCardName;
                SetStatus(row, CostExplanation(center.BudgetGroupId, center.BudgetReportId));
                table.Rows.Add(row);
            }
            return table;
        }

        static DataTable ReadProjectLookup(int companyId)
        {
            DataTable table = EmptyLookup();
            const string sql = @"
SELECT RecId, ProjectCode, ProjectName
FROM Erp_Project WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
ORDER BY ProjectCode";
            foreach (DataRow row in BudgetDb.Query("ExpenseControlProjectLookup", sql, BudgetDb.Args("CompanyId", companyId)).Rows)
                table.Rows.Add(BudgetDb.Int(row["RecId"]), BudgetDb.Str(row["ProjectCode"]) + " - " + BudgetDb.Str(row["ProjectName"]));
            return table;
        }

        static DataTable ReadGroups(int companyId)
        {
            string sql = @"
SELECT RecId, BudgetType, BudgetGroupCode, BudgetGroupName
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND BudgetType IN (" + BudgetManagementConsts.GLAccountBudgetType.ToString(CultureInfo.InvariantCulture) + ", " + BudgetManagementConsts.CoverBudgetType.ToString(CultureInfo.InvariantCulture) + @")
ORDER BY BudgetType, BudgetGroupCode";
            return BudgetDb.Query("ExpenseControlGroupLookup", sql, BudgetDb.Args("CompanyId", companyId));
        }

        static DataTable FilterGroups(DataTable groups, short budgetType)
        {
            DataTable table = new DataTable("Lookup");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("BudgetGroupCode", typeof(string));
            table.Columns.Add("BudgetGroupName", typeof(string));
            if (groups == null)
                return table;
            foreach (DataRow row in groups.Rows)
            {
                if (BudgetDb.Int(row["BudgetType"]) != budgetType)
                    continue;
                table.Rows.Add(BudgetDb.Int(row["RecId"]), BudgetDb.Str(row["BudgetGroupCode"]), BudgetDb.Str(row["BudgetGroupName"]));
            }
            return table;
        }

        static string KindText(short value)
        {
            if (value == 1)
                return "Borç";
            if (value == 2)
                return "Alacak";
            return string.Empty;
        }

        static string PrefixWhere(string alias, List<string> prefixes)
        {
            StringBuilder sql = new StringBuilder();
            sql.Append(" AND (");
            for (int i = 0; i < prefixes.Count; i++)
            {
                if (i > 0)
                    sql.Append(" OR ");
                sql.Append(alias).Append(".AccountCode LIKE @P").Append(i).Append(" + '%'");
            }
            sql.Append(")");
            return sql.ToString();
        }

        static Dictionary<string, object> PrefixArgs(int companyId, List<string> prefixes)
        {
            Dictionary<string, object> args = BudgetDb.Args("CompanyId", companyId);
            for (int i = 0; i < prefixes.Count; i++)
                args["P" + i.ToString(CultureInfo.InvariantCulture)] = prefixes[i];
            return args;
        }

        static List<AccountRow> ReadAccounts(int companyId, List<string> prefixes)
        {
            List<AccountRow> list = new List<AccountRow>();
            if (prefixes == null || prefixes.Count == 0)
                return list;
            string sql = @"
SELECT a.RecId, a.AccountCode, a.AccountName,
       ISNULL(a.BudgetGroupId, 0) BudgetGroupId,
       ISNULL(g.BudgetGroupCode, N'') BudgetGroupCode,
       ISNULL(g.BudgetGroupName, N'') BudgetGroupName
FROM Erp_GLAccount a WITH (NOLOCK)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
WHERE a.CompanyId = @CompanyId
  AND ISNULL(a.IsDeleted, 0) = 0" + PrefixWhere("a", prefixes) + @"
ORDER BY a.AccountCode";
            foreach (DataRow row in BudgetDb.Query("ExpenseAccountControlAccounts", sql, PrefixArgs(companyId, prefixes)).Rows)
            {
                list.Add(new AccountRow
                {
                    Id = BudgetDb.Int(row["RecId"]),
                    Code = BudgetDb.Str(row["AccountCode"]),
                    Name = BudgetDb.Str(row["AccountName"]),
                    BudgetGroupId = BudgetDb.Int(row["BudgetGroupId"]),
                    BudgetGroupCode = BudgetDb.Str(row["BudgetGroupCode"]),
                    BudgetGroupName = BudgetDb.Str(row["BudgetGroupName"])
                });
            }
            return list;
        }

        static List<CostCenterRow> ReadCostCenters(int companyId)
        {
            List<CostCenterRow> list = new List<CostCenterRow>();
            const string sql = @"
SELECT c.RecId, c.CostCenterCode, c.CostCenterName,
       ISNULL(c.BudgetGroupId, 0) BudgetGroupId,
       ISNULL(c.BudgetReportId, 0) BudgetReportId,
       ISNULL(g.BudgetGroupCode, N'') BudgetGroupCode,
       ISNULL(g.BudgetGroupName, N'') BudgetGroupName,
       ISNULL(r.BudgetGroupCode, N'') ReportCardCode,
       ISNULL(r.BudgetGroupName, N'') ReportCardName
FROM Erp_CostCenter c WITH (NOLOCK)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = c.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup r WITH (NOLOCK) ON r.RecId = c.BudgetReportId AND ISNULL(r.IsDeleted, 0) = 0
WHERE c.CompanyId = @CompanyId
  AND ISNULL(c.IsDeleted, 0) = 0
ORDER BY c.CostCenterCode";
            foreach (DataRow row in BudgetDb.Query("ExpenseAccountControlCenters", sql, BudgetDb.Args("CompanyId", companyId)).Rows)
            {
                list.Add(new CostCenterRow
                {
                    Id = BudgetDb.Int(row["RecId"]),
                    Code = BudgetDb.Str(row["CostCenterCode"]),
                    Name = BudgetDb.Str(row["CostCenterName"]),
                    BudgetGroupId = BudgetDb.Int(row["BudgetGroupId"]),
                    BudgetReportId = BudgetDb.Int(row["BudgetReportId"]),
                    BudgetGroupCode = BudgetDb.Str(row["BudgetGroupCode"]),
                    BudgetGroupName = BudgetDb.Str(row["BudgetGroupName"]),
                    ReportCardCode = BudgetDb.Str(row["ReportCardCode"]),
                    ReportCardName = BudgetDb.Str(row["ReportCardName"])
                });
            }
            return list;
        }

        static void ReadDimensionLinks(int companyId, List<string> prefixes, List<DimLink> centers, List<DimLink> projects)
        {
            if (prefixes == null || prefixes.Count == 0)
                return;
            string sql = @"
SELECT d.RecId, d.GLAccountId, d.Type,
       CASE WHEN d.Type = 1 THEN c.RecId ELSE p.RecId END TargetId,
       CASE WHEN d.Type = 1 THEN c.CostCenterCode ELSE p.ProjectCode END Code,
       CASE WHEN d.Type = 1 THEN c.CostCenterName ELSE p.ProjectName END Name
FROM Erp_GLAccountDimension d WITH (NOLOCK)
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = d.GLAccountId AND a.CompanyId = @CompanyId AND ISNULL(a.IsDeleted, 0) = 0
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON d.Type = 1 AND c.RecId = d.CostCenterId AND ISNULL(c.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON d.Type = 2 AND p.RecId = d.ProjectId AND ISNULL(p.IsDeleted, 0) = 0
WHERE ISNULL(d.IsDeleted, 0) = 0 AND d.Type IN (1, 2)
  AND ((d.Type = 1 AND c.RecId IS NOT NULL) OR (d.Type = 2 AND p.RecId IS NOT NULL))" + PrefixWhere("a", prefixes) + @"
ORDER BY a.AccountCode, d.Type, Code";
            foreach (DataRow row in BudgetDb.Query("ExpenseAccountControlLinks", sql, PrefixArgs(companyId, prefixes)).Rows)
            {
                DimLink link = new DimLink
                {
                    DimensionId = BudgetDb.Int(row["RecId"]),
                    AccountId = BudgetDb.Int(row["GLAccountId"]),
                    TargetId = BudgetDb.Int(row["TargetId"]),
                    Code = BudgetDb.Str(row["Code"]),
                    Name = BudgetDb.Str(row["Name"])
                };
                if (BudgetDb.Int(row["Type"]) == 1)
                    centers.Add(link);
                else
                    projects.Add(link);
            }
        }

        static string ExpenseExplanation(int costCount, int projectCount, bool reflected, int budgetGroupId)
        {
            List<string> missing = new List<string>();
            if (costCount == 0)
                missing.Add("Masraf yeri yok");
            if (projectCount == 0)
                missing.Add("Proje yok");
            if (!reflected)
                missing.Add("Yansıtma yok");
            if (budgetGroupId <= 0)
                missing.Add("Bütçe grubu yok");
            return string.Join(", ", missing);
        }

        static void AddAccountColumns(DataTable table)
        {
            table.Columns.Add("AccountId", typeof(int));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("AccountName", typeof(string));
            table.Columns.Add("BudgetGroupId", typeof(int));
            table.Columns.Add("BudgetGroupCode", typeof(string));
            table.Columns.Add("BudgetGroupName", typeof(string));
        }

        static void FillAccount(DataRow row, AccountRow account)
        {
            row["AccountId"] = account.Id;
            row["AccountCode"] = account.Code;
            row["AccountName"] = account.Name;
            row["BudgetGroupId"] = account.BudgetGroupId;
            row["BudgetGroupCode"] = account.BudgetGroupCode;
            row["BudgetGroupName"] = account.BudgetGroupName;
        }

        static void SetStatus(DataRow row, string explanation)
        {
            row["Explanation"] = explanation ?? string.Empty;
            row["Missing"] = string.IsNullOrEmpty(explanation) ? 0 : 1;
        }

        static int EffectiveCount(DataRow row, string countColumn, string idColumn)
        {
            int count = BudgetDb.Int(row[countColumn]);
            if (count > 1)
                return count;
            return BudgetDb.Int(row[idColumn]) > 0 ? 1 : 0;
        }

        static DataTable EmptyLookup()
        {
            DataTable table = new DataTable("Lookup");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("Display", typeof(string));
            table.Rows.Add(0, "");
            return table;
        }

        static bool HasExpenseChanges(DataTable rows)
        {
            if (rows == null || !rows.Columns.Contains("AccountId"))
                return false;
            foreach (DataRow row in rows.Rows)
            {
                if (row.RowState != DataRowState.Modified)
                    continue;
                if (Changed(row, "BudgetGroupId") || Changed(row, "CostCenterId") || Changed(row, "ProjectId"))
                    return true;
            }
            return false;
        }

        static bool HasAccountGroupChanges(DataTable rows)
        {
            if (rows == null || !rows.Columns.Contains("AccountId"))
                return false;
            foreach (DataRow row in rows.Rows)
            {
                if (row.RowState == DataRowState.Modified && Changed(row, "BudgetGroupId"))
                    return true;
            }
            return false;
        }

        static bool HasCostChanges(DataTable rows)
        {
            if (rows == null || !rows.Columns.Contains("CostCenterId"))
                return false;
            foreach (DataRow row in rows.Rows)
            {
                if (row.RowState != DataRowState.Modified)
                    continue;
                if (Changed(row, "BudgetGroupId") || Changed(row, "BudgetReportId"))
                    return true;
            }
            return false;
        }

        static string CostExplanation(int budgetGroupId, int reportId)
        {
            List<string> missing = new List<string>();
            if (budgetGroupId <= 0)
                missing.Add("Bütçe grubu yok");
            if (reportId <= 0)
                missing.Add("Bütçe rapor kartı yok");
            return string.Join(", ", missing);
        }

        static Dictionary<int, List<DimLink>> GroupLinks(List<DimLink> links)
        {
            Dictionary<int, List<DimLink>> map = new Dictionary<int, List<DimLink>>();
            foreach (DimLink link in links)
            {
                List<DimLink> list;
                if (!map.TryGetValue(link.AccountId, out list))
                {
                    list = new List<DimLink>();
                    map[link.AccountId] = list;
                }
                list.Add(link);
            }
            return map;
        }

        static List<DimLink> LinksOf(Dictionary<int, List<DimLink>> map, int accountId)
        {
            List<DimLink> list;
            return map.TryGetValue(accountId, out list) ? list : new List<DimLink>();
        }

        static string CheckExpense(DataTable rows)
        {
            if (rows == null || !rows.Columns.Contains("AccountId"))
                return null;
            foreach (DataRow row in rows.Rows)
            {
                if (row.RowState != DataRowState.Modified)
                    continue;
                if (Changed(row, "CostCenterId") && BudgetDb.Int(row["CostCenterCount"]) > 1)
                    return "Birden çok masraf yeri olan hesapta seçim hesap kartından yapılır.";
                if (Changed(row, "ProjectId") && BudgetDb.Int(row["ProjectCount"]) > 1)
                    return "Birden çok proje olan hesapta seçim hesap kartından yapılır.";
            }
            return null;
        }

        static void AppendExpense(StringBuilder sql, DataTable rows)
        {
            if (rows == null || !rows.Columns.Contains("AccountId"))
                return;
            foreach (DataRow row in rows.Rows)
            {
                if (row.RowState != DataRowState.Modified)
                    continue;
                int accountId = BudgetDb.Int(row["AccountId"]);
                if (accountId <= 0)
                    continue;
                if (Changed(row, "BudgetGroupId"))
                    AppendAccountGroup(sql, accountId, BudgetDb.Int(row["BudgetGroupId"]));
                AppendDimension(sql, accountId, 1, row, "CostCenterId", "CostCenterCount", "CostDimensionId");
                AppendDimension(sql, accountId, 2, row, "ProjectId", "ProjectCount", "ProjectDimensionId");
            }
        }

        static void AppendAccountGroups(StringBuilder sql, DataTable rows)
        {
            if (rows == null || !rows.Columns.Contains("AccountId"))
                return;
            foreach (DataRow row in rows.Rows)
            {
                if (row.RowState != DataRowState.Modified || !Changed(row, "BudgetGroupId"))
                    continue;
                int accountId = BudgetDb.Int(row["AccountId"]);
                if (accountId > 0)
                    AppendAccountGroup(sql, accountId, BudgetDb.Int(row["BudgetGroupId"]));
            }
        }

        static void AppendCostCenters(StringBuilder sql, DataTable rows)
        {
            if (rows == null || !rows.Columns.Contains("CostCenterId"))
                return;
            foreach (DataRow row in rows.Rows)
            {
                if (row.RowState != DataRowState.Modified)
                    continue;
                int centerId = BudgetDb.Int(row["CostCenterId"]);
                if (centerId <= 0)
                    continue;
                if (!Changed(row, "BudgetGroupId") && !Changed(row, "BudgetReportId"))
                    continue;
                int groupId = BudgetDb.Int(row["BudgetGroupId"]);
                int reportId = BudgetDb.Int(row["BudgetReportId"]);
                sql.Append("UPDATE Erp_CostCenter SET BudgetGroupId = ").Append(SqlId(groupId));
                sql.Append(", BudgetReportId = ").Append(SqlId(reportId));
                sql.Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = ").Append(centerId.ToString(CultureInfo.InvariantCulture));
                sql.Append(" AND CompanyId = @CompanyId;");
            }
        }

        static void AppendAccountGroup(StringBuilder sql, int accountId, int groupId)
        {
            sql.Append("UPDATE Erp_GLAccount SET BudgetGroupId = ").Append(SqlId(groupId));
            sql.Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = ").Append(accountId.ToString(CultureInfo.InvariantCulture));
            sql.Append(" AND CompanyId = @CompanyId;");
        }

        static void AppendDimension(StringBuilder sql, int accountId, short type, DataRow row, string targetColumn, string countColumn, string dimensionColumn)
        {
            if (!Changed(row, targetColumn))
                return;
            int targetId = BudgetDb.Int(row[targetColumn]);
            int count = BudgetDb.Int(row[countColumn]);
            int dimensionId = BudgetDb.Int(row[dimensionColumn]);
            string column = type == 1 ? "CostCenterId" : "ProjectId";
            if (count == 0 && targetId > 0)
            {
                sql.Append("INSERT INTO Erp_GLAccountDimension (GLAccountId, Type, ").Append(column).Append(", InUse, InsertedAt, InsertedBy, IsDeleted) VALUES (");
                sql.Append(accountId.ToString(CultureInfo.InvariantCulture)).Append(", ").Append(type.ToString(CultureInfo.InvariantCulture)).Append(", ");
                sql.Append(targetId.ToString(CultureInfo.InvariantCulture)).Append(", 1, GETDATE(), @UserId, 0);");
                return;
            }
            if (dimensionId <= 0)
                return;
            if (targetId <= 0)
            {
                sql.Append("UPDATE Erp_GLAccountDimension SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId WHERE RecId = ");
                sql.Append(dimensionId.ToString(CultureInfo.InvariantCulture)).Append(" AND GLAccountId = ").Append(accountId.ToString(CultureInfo.InvariantCulture)).Append(";");
                return;
            }
            sql.Append("UPDATE Erp_GLAccountDimension SET ").Append(column).Append(" = ").Append(targetId.ToString(CultureInfo.InvariantCulture));
            sql.Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = ").Append(dimensionId.ToString(CultureInfo.InvariantCulture));
            sql.Append(" AND GLAccountId = ").Append(accountId.ToString(CultureInfo.InvariantCulture)).Append(";");
        }

        static bool Changed(DataRow row, string column)
        {
            return !Equals(Convert.ToString(row[column, DataRowVersion.Current]), Convert.ToString(row[column, DataRowVersion.Original]));
        }

        static string SqlId(int id)
        {
            return id <= 0 ? "NULL" : id.ToString(CultureInfo.InvariantCulture);
        }

        sealed class DimLink
        {
            public int DimensionId;
            public int AccountId;
            public int TargetId;
            public string Code;
            public string Name;
        }

        sealed class AccountRow
        {
            public int Id;
            public string Code;
            public string Name;
            public int BudgetGroupId;
            public string BudgetGroupCode;
            public string BudgetGroupName;
        }

        sealed class CostCenterRow
        {
            public int Id;
            public string Code;
            public string Name;
            public int BudgetGroupId;
            public int BudgetReportId;
            public string BudgetGroupCode;
            public string BudgetGroupName;
            public string ReportCardCode;
            public string ReportCardName;
        }
    }
}
