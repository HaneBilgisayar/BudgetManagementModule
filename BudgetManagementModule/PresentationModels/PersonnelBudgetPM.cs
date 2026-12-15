using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Personel Bütçesi: proje bazında üstte kişi sayısı satırı, altta personel gider hesapları.
    /// Kayıt tip 5 ve yyyyAA numarasıdır. Tutar ile kişi aynı satırda tutulur. Eski gider bütçesi satırları silinmez.
    /// </summary>
    public class PersonnelBudgetPM : BudgetMatrixPMBase
    {
        public const string AccountList = "BudgetPersonnelAccountList";

        public PersonnelBudgetPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Personel Bütçesi");

        protected override string AccountFilter => " AND REPLACE(REPLACE(REPLACE(a.AccountCode, N' ', N''), N'.', N''), N'-', N'') LIKE N'" + BudgetSettings.PersonnelAccountPrefix + "%'";

        protected override string AccountListName => AccountList;

        protected override byte CDType => BudgetManagementConsts.CDTypeExpense;

        protected override bool AddUnbudgetedActualRows => false;

        IEnumerable<DataRow> PersonnelAccounts => AccountMap.Values.Where(a => BudgetCdTypeRules.IsPersonnelAccount(BudgetDb.Str(a["AccountCode"])));

        protected override DataTable ReadBudget()
        {
            string projectFilter = ProjectFilterId.HasValue && ProjectFilterId.Value > 0 ? " AND ISNULL(i.ProjectId, 0) = " + ProjectFilterId.Value : string.Empty;
            string sql = @"
SELECT ISNULL(i.AccountId, 0) AS AccountId, 0 AS CostCenterId, ISNULL(i.ProjectId, 0) AS ProjectId,
       0 AS DepartmentId, 0 AS Kind, MONTH(b.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount, CAST(0 AS INT) AS Pax, CAST(0 AS INT) AS ActualPax
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
  AND ISNULL(i.AccountId, 0) > 0 AND ISNULL(i.ProjectId, 0) > 0" + AccountFilter + projectFilter + @"
GROUP BY ISNULL(i.AccountId, 0), ISNULL(i.ProjectId, 0), MONTH(b.StartDate)
UNION ALL
SELECT 0, 0, ISNULL(i.ProjectId, 0), 0, 1, MONTH(b.StartDate), 0, MAX(ISNULL(i.Pax, 0)), MAX(ISNULL(ap.Pax, 0))
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
LEFT JOIN (
    SELECT ai.ProjectId, ai.FiscalMonth, MAX(ISNULL(ai.Pax, 0)) AS Pax
    FROM Erp_BudgetActualItem ai WITH (NOLOCK)
    INNER JOIN Erp_BudgetActual ah WITH (NOLOCK) ON ah.RecId = ai.BudgetActualId
    WHERE ah.CompanyId = @CompanyId AND ah.FiscalYear = @Year
      AND ISNULL(ah.IsDeleted, 0) = 0 AND ISNULL(ah.IsApproved, 0) = 1
      AND ISNULL(ai.IsDeleted, 0) = 0 AND ai.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @"
    GROUP BY ai.ProjectId, ai.FiscalMonth
) ap ON ap.ProjectId = ISNULL(i.ProjectId, 0) AND ap.FiscalMonth = MONTH(b.StartDate)
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
  AND ISNULL(i.AccountId, 0) > 0 AND ISNULL(i.ProjectId, 0) > 0" + AccountFilter + projectFilter + @"
GROUP BY ISNULL(i.ProjectId, 0), MONTH(b.StartDate)";
            return BudgetDb.Query("Budget", sql, BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "BudgetType", BudgetManagementConsts.PersonnelBudgetType, "Year", Year));
        }

        public override void SaveMatrix()
        {
            if (Matrix == null)
                return;
            FCtrl<LiveGridControl>(GridName)?.View?.CommitEditing();
            List<DataRow> rows = LiveRows(Matrix).Where(r => !(bool)r["IsGroup"]).ToList();
            List<DataRow> dirty = rows.Where(r => r.RowState == DataRowState.Added || r.RowState == DataRowState.Modified).ToList();
            if (dirty.Count == 0)
            {
                Info(Text("Kaydedilecek satır yok"));
                return;
            }

            HashSet<int> projects = new HashSet<int>();
            foreach (DataRow row in dirty)
            {
                string error = ValidateLine(row);
                if (error != null)
                {
                    Warn(error);
                    return;
                }
                projects.Add(ToInt(row["ProjectId"]));
            }

            List<FixtureLine> lines = new List<FixtureLine>();
            foreach (DataRow amount in rows.Where(r => ToInt(r["Kind"]) == (int)BudgetLineKind.Amount && projects.Contains(ToInt(r["ProjectId"]))))
            {
                if (ToInt(amount["AccountId"]) <= 0)
                {
                    Warn(Text("Bu satırda hesap kartı yok."));
                    return;
                }
                DataRow pax = rows.FirstOrDefault(r => ToInt(r["Kind"]) == (int)BudgetLineKind.Pax && ToInt(r["ProjectId"]) == ToInt(amount["ProjectId"]));
                for (int month = 1; month <= 12; month++)
                {
                    int people = pax == null ? 0 : (int)decimal.Round(ToDec(pax[BudgetManagementConsts.MonthColumn(month)]), 0, MidpointRounding.AwayFromZero);
                    int actual = pax == null ? 0 : (int)decimal.Round(ToDec(pax[BudgetManagementConsts.ActualColumn(month)]), 0, MidpointRounding.AwayFromZero);
                    lines.Add(new FixtureLine
                    {
                        Month = month,
                        AccountId = ToInt(amount["AccountId"]),
                        ProjectId = ToInt(amount["ProjectId"]),
                        DepartmentId = ToInt(amount["DepartmentId"]),
                        Amount = ToDec(amount[BudgetManagementConsts.MonthColumn(month)]),
                        Pax = people,
                        ActualPax = actual,
                        CDType = BudgetManagementConsts.CDTypeExpense
                    });
                }
            }
            if (lines.Count == 0)
            {
                Warn(Text("Bu satırda hesap kartı yok."));
                return;
            }

            string saveError = BudgetWriter.SaveFixture(Year, BudgetManagementConsts.PersonnelBudgetType, lines, ScreenTitle);
            if (saveError != null)
            {
                Warn(saveError);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı"), dirty.Count));
            LoadMatrix();
        }

        protected override void AfterBudgetLoaded(DataTable table, Dictionary<string, DataRow> lines)
        {
            if (!ProjectFilterId.HasValue || ProjectFilterId.Value <= 0)
                return;

            int projectId = ProjectFilterId.Value;
            string paxKey = LineKey(0, 0, projectId, 0, (int)BudgetLineKind.Pax);
            if (!lines.ContainsKey(paxKey))
                lines[paxKey] = NewLine(table, 0, 0, projectId, 0, (int)BudgetLineKind.Pax);

            foreach (DataRow account in PersonnelAccounts)
            {
                int accountId = ToInt(account["RecId"]);
                string key = LineKey(accountId, 0, projectId, 0, (int)BudgetLineKind.Amount);
                if (!lines.ContainsKey(key))
                    lines[key] = NewLine(table, accountId, 0, projectId, 0, (int)BudgetLineKind.Amount);
            }
        }

        public override void LoadMatrix()
        {
            if (!PersonnelAccounts.Any())
                Warn(Text("740 03 01 01 personel gider hesabı bulunamadı."));
            base.LoadMatrix();
        }

        protected override void DescribeLine(DataRow row)
        {
            int projectId = ToInt(row["ProjectId"]);
            string projectCode = Code(ProjectMap, projectId, "ProjectCode");
            string projectName = ProjectMap.TryGetValue(projectId, out DataRow project) ? BudgetDb.Str(project["Display"]) : Text("(Projesiz)");
            bool isPax = ToInt(row["Kind"]) == (int)BudgetLineKind.Pax;
            AccountMap.TryGetValue(ToInt(row["AccountId"]), out DataRow account);
            string accountCode = account != null ? BudgetDb.Str(account["AccountCode"]) : string.Empty;

            row["RowKey"] = LineKey(row);
            row["GroupName"] = projectName;
            row["Ancestors"] = "|P" + projectId + "|";
            row["AccountName"] = isPax ? Text("Kişi sayısı") : (account != null ? BudgetDb.Str(account["AccountName"]) : string.Empty);
            row["Label"] = isPax ? Text("Kişi sayısı") : accountCode;
            row["SortKey"] = projectCode + "#P" + projectId + "|" + (isPax ? "0" : "1|" + accountCode);
        }

        protected override string GroupSortKey(string groupKey)
        {
            int projectId = ToInt(groupKey.TrimStart('P'));
            return Code(ProjectMap, projectId, "ProjectCode") + "#" + groupKey;
        }

        protected override string ValidateLine(DataRow row)
        {
            if (ToInt(row["ProjectId"]) <= 0)
                return Text("Bu satırda proje yok.");
            if (ToInt(row["Kind"]) == (int)BudgetLineKind.Amount && ToInt(row["AccountId"]) <= 0)
                return Text("Bu satırda hesap kartı yok.");
            return null;
        }

        protected override Dictionary<string, decimal[]> ReadActualMap()
        {
            Dictionary<string, decimal[]> map = new Dictionary<string, decimal[]>();
            if (!ActualSnapshot.Ensure(BudgetDb.CompanyId, Year))
                return map;
            foreach (DataRow row in BudgetActualService.ReadByDimension(Year, AccountFilter).Rows)
            {
                int month = ToInt(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                string key = BudgetActualService.Key(ToInt(row["AccountId"]), 0, ToInt(row["ProjectId"]));
                if (!map.TryGetValue(key, out decimal[] months))
                {
                    months = new decimal[13];
                    map[key] = months;
                }
                months[month] += ToDec(row["Debit"]) - ToDec(row["Credit"]);
            }
            return map;
        }

        protected override string ActualKeyOf(int accountId, int costCenterId, int projectId)
        {
            return BudgetActualService.Key(accountId, 0, projectId);
        }

        public override void AddRow()
        {
            if (!ProjectFilterId.HasValue || ProjectFilterId.Value <= 0)
            {
                Warn(Text("Önce proje seçin."));
                return;
            }
            base.AddRow();
        }
    }
}
