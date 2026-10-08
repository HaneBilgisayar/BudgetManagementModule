using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>
    /// Ana Grup Bazında Gider Çeşidi. Proje alt sekmeleri; başta salt okunur "Toplam". Satırlar: GİDERLER TOPLAMI, ana grup (daraltılabilir), gider çeşidi detayı.
    /// Bütçe tip 2, onaylı satırlar; anahtar hesap + masraf yeri, aynı aydaki kayıtlar toplanır. 7 ile başlayan, 7x1 olmayan ve projeye boyutla bağlı hesaplar tutarsız da listelenir.
    /// Detayın ay bütçesi düzenlenebilir. "Veri alma (Fiili)" seçili projenin fiilisini boyar; fiili grup ve toplam satırına eklenmez.
    /// </summary>
    public sealed class MainGroupPage : IWorkbookPage, IWorkbookEditor, IWorkbookToggle
    {
        public const string ActualCacheKey = "maingroup.actual";
        const string SheetCacheKey = "maingroup.sheet";
        const string ProjectCacheKey = "maingroup.projects";

        const string GroupField = "GroupLabel";
        const string AccountCodeField = "AccountCode";
        const string AccountNameField = "AccountName";
        const string CostCenterCodeField = "CostCenterCode";
        const string CostCenterNameField = "CostCenterName";

        public string Key => "budgetsheet";

        public string Title => WorkbookMath.T("Ana Grup Bazında Gider Çeşidi");

        public WorkbookSpan DefaultSpan => WorkbookSpan.Yearly;

        public WorkbookFeatures Features => WorkbookFeatures.ActualButton | WorkbookFeatures.Layout | WorkbookFeatures.RowFilters | WorkbookFeatures.Editable;

        public WorkbookTheme Theme => WorkbookTheme.MainGroup;

        sealed class Project
        {
            public int Id;
            public string Code;
            public string Display;
        }

        sealed class SheetRow
        {
            public int ProjectId;
            public int AccountId;
            public string AccountCode = string.Empty;
            public string AccountName = string.Empty;
            public int CostCenterId;
            public string CostCenterCode = string.Empty;
            public string CostCenterName = string.Empty;
            public int GroupId;
            public string GroupCode = string.Empty;
            public string GroupName = string.Empty;
            public readonly decimal[] Budget = new decimal[13];
            public readonly decimal[] Actual = new decimal[13];
        }

        static List<Project> Projects(WorkbookContext context)
        {
            return context.Cached(ProjectCacheKey, () =>
            {
                const string sql = @"
SELECT p.RecId, ISNULL(p.ProjectCode, N'') AS Code, ISNULL(p.ProjectName, N'') AS Name
FROM Erp_Project p WITH (NOLOCK)
WHERE ISNULL(p.IsDeleted, 0) = 0 AND (p.CompanyId = @CompanyId OR ISNULL(p.CompanyId, 0) = 0)";
                return BudgetDb.Query("WorkbookProjects", sql, BudgetDb.Args("CompanyId", context.CompanyId)).Rows.Cast<DataRow>()
                    .Select(r => new Project
                    {
                        Id = BudgetDb.Int(r["RecId"]),
                        Code = BudgetDb.Str(r["Code"]).Trim(),
                        Display = WorkbookMath.Display(BudgetDb.Str(r["Code"]), BudgetDb.Str(r["Name"]))
                    })
                    .OrderBy(p => p.Code, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            });
        }

        static List<SheetRow> Sheet(WorkbookContext context)
        {
            return context.Cached(SheetCacheKey, () =>
            {
                string sql = @"
;WITH Bud AS (
  SELECT ISNULL(i.ProjectId, 0) AS ProjectId, COALESCE(NULLIF(i.ItemId, 0), i.AccountId) AS AccountId, ISNULL(i.CostCenterId, 0) AS CostCenterId,
         MONTH(i.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.ProjectId, 0) <> 0
    AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
  GROUP BY ISNULL(i.ProjectId, 0), COALESCE(NULLIF(i.ItemId, 0), i.AccountId), ISNULL(i.CostCenterId, 0), MONTH(i.StartDate)
), Tpl AS (
  SELECT DISTINCT dp.ProjectId, a.RecId AS AccountId, ISNULL(dc.CostCenterId, 0) AS CostCenterId
  FROM Erp_GLAccount a WITH (NOLOCK)
  INNER JOIN Erp_GLAccountDimension dp WITH (NOLOCK) ON dp.GLAccountId = a.RecId AND dp.Type = 2 AND ISNULL(dp.IsDeleted, 0) = 0 AND ISNULL(dp.ProjectId, 0) <> 0
  LEFT JOIN Erp_GLAccountDimension dc WITH (NOLOCK) ON dc.GLAccountId = a.RecId AND dc.Type = 1 AND ISNULL(dc.IsDeleted, 0) = 0 AND ISNULL(dc.CostCenterId, 0) <> 0
  WHERE ISNULL(a.IsDeleted, 0) = 0 AND (a.CompanyId = @CompanyId OR ISNULL(a.CompanyId, 0) = 0)
    AND a.AccountCode LIKE N'7%' AND SUBSTRING(a.AccountCode, 3, 1) <> N'1'
), Keys AS (
  SELECT ProjectId, AccountId, CostCenterId, Mon, Amount FROM Bud
  UNION ALL
  SELECT ProjectId, AccountId, CostCenterId, 0, 0 FROM Tpl
)
SELECT k.ProjectId, k.AccountId, k.CostCenterId, k.Mon, SUM(k.Amount) AS Amount,
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(cc.CostCenterCode, N'') AS CostCenterCode, ISNULL(cc.CostCenterName, N'') AS CostCenterName,
       ISNULL(mg.RecId, 0) AS GroupId, ISNULL(mg.BudgetGroupCode, N'') AS GroupCode, ISNULL(mg.BudgetGroupName, N'') AS GroupName
FROM Keys k
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = k.AccountId
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(k.CostCenterId, 0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
WHERE a.AccountCode NOT LIKE N'6%'
GROUP BY k.ProjectId, k.AccountId, k.CostCenterId, k.Mon, a.AccountCode, a.AccountName, cc.CostCenterCode, cc.CostCenterName, mg.RecId, mg.BudgetGroupCode, mg.BudgetGroupName";

                DataTable table = BudgetDb.Query("WorkbookSheet", sql, BudgetDb.Args("CompanyId", context.CompanyId, "Year", context.Year, "BudgetType", BudgetManagementConsts.GLAccountBudgetType));
                Dictionary<string, SheetRow> map = new Dictionary<string, SheetRow>(StringComparer.Ordinal);
                foreach (DataRow r in table.Rows)
                {
                    int projectId = BudgetDb.Int(r["ProjectId"]);
                    int accountId = BudgetDb.Int(r["AccountId"]);
                    int costCenterId = BudgetDb.Int(r["CostCenterId"]);
                    string key = RowKey(projectId, accountId, costCenterId);
                    if (!map.TryGetValue(key, out SheetRow row))
                    {
                        row = new SheetRow
                        {
                            ProjectId = projectId,
                            AccountId = accountId,
                            AccountCode = BudgetDb.Str(r["AccountCode"]).Trim(),
                            AccountName = BudgetDb.Str(r["AccountName"]).Trim(),
                            CostCenterId = costCenterId,
                            CostCenterCode = BudgetDb.Str(r["CostCenterCode"]).Trim(),
                            CostCenterName = BudgetDb.Str(r["CostCenterName"]).Trim(),
                            GroupId = BudgetDb.Int(r["GroupId"]),
                            GroupCode = BudgetDb.Str(r["GroupCode"]).Trim(),
                            GroupName = BudgetDb.Str(r["GroupName"]).Trim()
                        };
                        map.Add(key, row);
                    }
                    int month = BudgetDb.Int(r["Mon"]);
                    if (month >= 1 && month <= 12)
                        row.Budget[month] += BudgetDb.Dec(r["Amount"]);
                }
                return map.Values.ToList();
            });
        }

        static string RowKey(int projectId, int accountId, int costCenterId)
        {
            return "detail|" + projectId.ToString(CultureInfo.InvariantCulture) + "|" + accountId.ToString(CultureInfo.InvariantCulture) + "|" + costCenterId.ToString(CultureInfo.InvariantCulture);
        }

        static Dictionary<string, decimal[]> Actuals(WorkbookContext context)
        {
            return context.Cached(ActualCacheKey, () => BudgetActualService.ByDimension(context.Year, string.Empty, true));
        }

        static string GroupKey(SheetRow row)
        {
            return "group|" + row.GroupId.ToString(CultureInfo.InvariantCulture);
        }

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            bool beside = state.Beside;
            int[] months = state.ColumnMonths.ToArray();

            List<Project> projects = Projects(context);
            string selected = !string.IsNullOrEmpty(state.SubTab) && projects.Any(p => p.Id.ToString(CultureInfo.InvariantCulture) == state.SubTab) ? state.SubTab : string.Empty;
            bool total = selected.Length == 0;
            int projectId = total ? 0 : int.Parse(selected, CultureInfo.InvariantCulture);
            HashSet<int> projectIds = new HashSet<int>(projects.Select(p => p.Id));

            WorkbookTable t = new WorkbookTable(this, total ? Title : Title + " - " + projects.First(p => p.Id == projectId).Display);
            t.Result.SubTabs.Add(new WorkbookSubTab(string.Empty, WorkbookMath.T("Toplam")));
            foreach (Project project in projects)
                t.Result.SubTabs.Add(new WorkbookSubTab(project.Id.ToString(CultureInfo.InvariantCulture), project.Display));
            t.Result.SubTab = selected;

            t.Text(GroupField, "Ana Grup", 200);
            t.Text(AccountCodeField, "Hesap Kodu", 110);
            t.Text(AccountNameField, "Hesap Adı", 240);
            t.Text(CostCenterCodeField, "Masraf Yeri Kodu", 100);
            t.Text(CostCenterNameField, "Masraf Yeri Adı", 180);
            foreach (int m in months)
            {
                t.Number("B" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m), WorkbookFormats.Money2).Editable = !total;
                if (beside)
                    t.Number("A" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m) + " " + WorkbookMath.T("Fiili"), WorkbookFormats.Money2).IsActual = true;
            }
            t.Number("BT", WorkbookMath.T("Toplam"), WorkbookFormats.Money2, 120).Bold = true;
            if (beside)
            {
                WorkbookColumn actualTotal = t.Number("AT", WorkbookMath.T("Toplam Fiili"), WorkbookFormats.Money2, 120);
                actualTotal.IsActual = true;
                actualTotal.Bold = true;
            }

            Dictionary<string, decimal[]> actuals = state.ActualLoaded ? Actuals(context) : null;
            List<SheetRow> details = new List<SheetRow>();
            Dictionary<string, SheetRow> merged = new Dictionary<string, SheetRow>(StringComparer.Ordinal);
            foreach (SheetRow source in Sheet(context).Where(r => total ? projectIds.Contains(r.ProjectId) : r.ProjectId == projectId))
            {
                string key = total ? RowKey(0, source.AccountId, source.CostCenterId) : RowKey(source.ProjectId, source.AccountId, source.CostCenterId);
                if (!merged.TryGetValue(key, out SheetRow row))
                {
                    row = new SheetRow
                    {
                        ProjectId = total ? 0 : source.ProjectId,
                        AccountId = source.AccountId,
                        AccountCode = source.AccountCode,
                        AccountName = source.AccountName,
                        CostCenterId = source.CostCenterId,
                        CostCenterCode = source.CostCenterCode,
                        CostCenterName = source.CostCenterName,
                        GroupId = source.GroupId,
                        GroupCode = source.GroupCode,
                        GroupName = source.GroupName
                    };
                    merged.Add(key, row);
                    details.Add(row);
                }
                WorkbookMath.Add(row.Budget, source.Budget);
                if (actuals != null && actuals.TryGetValue(BudgetActualService.Key(source.AccountId, source.CostCenterId, source.ProjectId), out decimal[] actual))
                    WorkbookMath.Add(row.Actual, actual);
            }
            if (actuals != null)
                t.Result.Note = WorkbookMath.T("Fiili grup toplamına eklenmez.");

            List<SheetRow> visible = details.Where(d => state.Keep(WorkbookMath.Sum(d.Budget, use), WorkbookMath.Sum(d.Actual, use))).ToList();

            Action<DataRow, decimal[]> budgetCells = (row, values) =>
            {
                foreach (int m in months)
                    row["B" + WorkbookMath.Mm(m)] = values[m];
                row["BT"] = WorkbookMath.Sum(values, use);
            };
            Func<IEnumerable<SheetRow>, decimal[]> sum = rows =>
            {
                decimal[] result = new decimal[13];
                foreach (SheetRow r in rows)
                    WorkbookMath.Add(result, r.Budget);
                return result;
            };

            DataRow head = t.Add(WorkbookKinds.Total, WorkbookFormats.Money2, null, "total");
            head[GroupField] = WorkbookMath.T("GİDERLER TOPLAMI");
            budgetCells(head, sum(visible));

            var groups = visible.GroupBy(GroupKey)
                .OrderBy(g => g.First().GroupId == 0 ? 1 : 0)
                .ThenBy(g => g.First().GroupCode, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.First().GroupName, StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, SheetRow> group in groups)
            {
                SheetRow first = group.First();
                bool collapsed = state.Collapsed.Contains(group.Key);
                string name = first.GroupId == 0 ? WorkbookMath.T("Ana grup yok") : WorkbookMath.Display(first.GroupCode, first.GroupName);
                DataRow groupRow = t.Add(WorkbookKinds.Group, WorkbookFormats.Money2, null, group.Key);
                groupRow[GroupField] = (collapsed ? "▸ " : "▾ ") + name;
                budgetCells(groupRow, sum(group));
                if (collapsed)
                    continue;

                foreach (SheetRow detail in group.OrderBy(d => d.AccountCode, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.CostCenterCode, StringComparer.OrdinalIgnoreCase))
                {
                    DataRow row = t.Add(WorkbookKinds.Detail, WorkbookFormats.Money2, null, RowKey(detail.ProjectId, detail.AccountId, detail.CostCenterId), detail.AccountId);
                    row[AccountCodeField] = detail.AccountCode;
                    row[AccountNameField] = detail.AccountName;
                    row[CostCenterCodeField] = detail.CostCenterCode;
                    row[CostCenterNameField] = detail.CostCenterName;
                    budgetCells(row, detail.Budget);
                    if (actuals == null)
                        continue;
                    if (beside)
                    {
                        foreach (int m in months)
                            row["A" + WorkbookMath.Mm(m)] = detail.Actual[m];
                        row["AT"] = WorkbookMath.Sum(detail.Actual, use);
                    }
                    else if (WorkbookMath.Sum(detail.Actual, use) != 0m)
                    {
                        DataRow reel = t.Add(WorkbookKinds.Reel, WorkbookFormats.Money2, null, "reel", detail.AccountId);
                        reel[AccountNameField] = WorkbookMath.T("Fiili");
                        budgetCells(reel, detail.Actual);
                    }
                }
            }
            return t.Result;
        }

        static bool TryParse(string rowKey, out int projectId, out int accountId, out int costCenterId)
        {
            projectId = accountId = costCenterId = 0;
            string[] parts = (rowKey ?? string.Empty).Split('|');
            return parts.Length == 4 && parts[0] == "detail"
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out projectId)
                && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out accountId)
                && int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out costCenterId)
                && projectId > 0 && accountId > 0;
        }

        static int MonthOf(string field)
        {
            return field != null && field.Length == 3 && field[0] == 'B' && int.TryParse(field.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int month) && month >= 1 && month <= 12
                ? month
                : 0;
        }

        public bool CanEdit(WorkbookContext context, DataRow row, string field)
        {
            return !string.IsNullOrEmpty(context.State.SubTab)
                && BudgetDb.Str(row[WorkbookTable.KindColumn]) == WorkbookKinds.Detail
                && MonthOf(field) > 0
                && TryParse(BudgetDb.Str(row[WorkbookTable.KeyColumn]), out _, out _, out _);
        }

        public string Save(WorkbookContext context, DataRow row, string field, decimal value)
        {
            int month = MonthOf(field);
            if (month == 0 || !TryParse(BudgetDb.Str(row[WorkbookTable.KeyColumn]), out int projectId, out int accountId, out int costCenterId))
                return WorkbookMath.T("Bu hücre düzenlenemez.");

            string keyFilter = @"
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL
  AND i.StartDate >= DATEFROMPARTS(@Year, @Month, 1) AND i.StartDate < DATEADD(MONTH, 1, DATEFROMPARTS(@Year, @Month, 1))
  AND COALESCE(NULLIF(i.ItemId, 0), i.AccountId) = @AccountId AND ISNULL(i.CostCenterId, 0) = @CostCenterId AND ISNULL(i.ProjectId, 0) = @ProjectId";
            Dictionary<string, object> args = BudgetDb.Args(
                "CompanyId", context.CompanyId, "BudgetType", BudgetManagementConsts.GLAccountBudgetType, "Year", context.Year, "Month", month,
                "AccountId", accountId, "CostCenterId", costCenterId, "ProjectId", projectId);
            decimal other = BudgetDb.Dec(BudgetDb.Scalar(@"
SELECT SUM(ISNULL(i.Amount, 0))
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId" + keyFilter + BudgetWriter.ActiveBudgetFilter + @"
  AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.DepartmentId, 0) <> 0", args));

            string prelude = @"
UPDATE i SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN Erp_Budget b ON b.RecId = i.BudgetId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND i.Pax IS NULL AND ISNULL(i.DepartmentId, 0) = 0
  AND i.StartDate >= DATEFROMPARTS(@Year, " + month.ToString(CultureInfo.InvariantCulture) + @", 1)
  AND i.StartDate < DATEADD(MONTH, 1, DATEFROMPARTS(@Year, " + month.ToString(CultureInfo.InvariantCulture) + @", 1))
  AND COALESCE(NULLIF(i.ItemId, 0), i.AccountId) = " + accountId.ToString(CultureInfo.InvariantCulture) + @"
  AND ISNULL(i.CostCenterId, 0) = " + costCenterId.ToString(CultureInfo.InvariantCulture) + @"
  AND ISNULL(i.ProjectId, 0) = " + projectId.ToString(CultureInfo.InvariantCulture) + ";";

            List<BudgetCell> cells = new List<BudgetCell>
            {
                new BudgetCell { Month = month, AccountId = accountId, CostCenterId = costCenterId, ProjectId = projectId, Amount = value - other }
            };
            string error = BudgetWriter.Save(context.Year, cells, WorkbookMath.T("Ana grup bazında gider çeşidi"), BudgetManagementConsts.GLAccountBudgetType, prelude);
            if (error == null)
                context.Cache.Clear();
            return error;
        }

        public bool Toggle(WorkbookContext context, DataRow row)
        {
            if (BudgetDb.Str(row[WorkbookTable.KindColumn]) != WorkbookKinds.Group)
                return false;
            string key = BudgetDb.Str(row[WorkbookTable.KeyColumn]);
            if (!context.State.Collapsed.Remove(key))
                context.State.Collapsed.Add(key);
            return true;
        }
    }
}
