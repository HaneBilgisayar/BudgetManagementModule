using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Personel Bütçesi: proje bazında üstte kişi sayısı satırı, altta 740 03 01 01 personel gider hesapları.
    /// Her ay iki tür bütçe satırı yazılır: tutar satırı ve kişi sayısı satırı (fiili kişi aynı satırda tutulur).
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
       0 AS DepartmentId, CASE WHEN i.Pax IS NULL THEN 0 ELSE 1 END AS Kind,
       MONTH(b.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount, SUM(ISNULL(i.Pax, 0)) AS Pax, SUM(ISNULL(i.ActualPax, 0)) AS ActualPax
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
  AND ISNULL(i.ProjectId, 0) > 0
  AND ISNULL(i.CostCenterId, 0) = 0 AND ISNULL(i.DepartmentId, 0) = 0
  AND ((i.Pax IS NOT NULL AND i.AccountId IS NULL) OR (i.Pax IS NULL" + AccountFilter + @"))" + projectFilter + @"
GROUP BY ISNULL(i.AccountId, 0), ISNULL(i.ProjectId, 0), CASE WHEN i.Pax IS NULL THEN 0 ELSE 1 END, MONTH(b.StartDate)";
            return BudgetDb.Query("Budget", sql, BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "BudgetType", BudgetManagementConsts.GLAccountBudgetType, "Year", Year));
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
