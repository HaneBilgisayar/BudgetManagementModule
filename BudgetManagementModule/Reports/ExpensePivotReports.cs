using System.Text;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Gider (7xx) bütçesinin proje, grup, masraf yeri ve hesap kırılımında ay ay dökümü.
    /// Değer seçeneği: bütçe, fiili veya fark (fiili − bütçe). 6 ile başlayan hesaplar girmez.
    /// </summary>
    public abstract class ExpensePivotReportBase : BudgetReportBase
    {
        protected const string ValueOption = "OptionsGroup2";

        protected ExpensePivotReportBase(IContainerExtension container, string name, string title)
            : base(container, name, title)
        {
        }

        protected override string OrderBy => "ProjectCode, SortKey";

        protected override void LoadExtraOptions()
        {
            RepOps value = AddOptionGroup(ValueOption, Caption("Değer"), false, EditorType.ComboBox);
            value.AddItem(0, "Bütçe");
            value.AddItem(1, "Fiili");
            value.AddItem(2, "Fark (Fiili - Bütçe)");
            value.SelItem(0);
        }

        protected abstract string SortExpression { get; }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            int kind = ReadInt(ValueOption, 0);
            AddReportSubInformation(Caption("Değer") + " :", Caption(kind == 1 ? "Fiili" : kind == 2 ? "Fark (Fiili - Bütçe)" : "Bütçe"));
        }

        protected override string BuildSql()
        {
            int kind = ReadInt(ValueOption, 0);
            string valueExpr = kind == 1 ? "s.Act" : kind == 2 ? "(s.Act - s.Bud)" : "s.Bud";
            string accountFilter = BudgetActualService.ExpenseAccountFilter;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(200), ProjectCode NVARCHAR(25), ProjectName NVARCHAR(100), GroupCode NVARCHAR(25), GroupName NVARCHAR(100),");
            sb.AppendLine("  CostCenterCode NVARCHAR(25), CostCenterName NVARCHAR(100), AccountCode NVARCHAR(50), AccountName NVARCHAR(100), " + MonthDdl("M") + ", Total DECIMAL(28,2));");
            sb.AppendLine(";WITH Src (AccountId, CostCenterId, ProjectId, Mon, Bud, Act) AS (");
            sb.AppendLine("  SELECT i.AccountId, ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0), MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))");
            sb.AppendLine("  FROM Erp_BudgetItem i WITH (NOLOCK)");
            sb.AppendLine("  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId");
            sb.AppendLine("  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId");
            sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.GLAccountBudgetType);
            sb.AppendLine("    AND i.StartDate >= " + YearStart + " AND i.StartDate < " + YearEnd + " AND i.Pax IS NULL");
            sb.AppendLine("    AND ISNULL(i.CDType, 1) = 1" + BudgetWriter.ActiveBudgetFilter + accountFilter);
            if (kind != 0)
            {
                sb.AppendLine("  UNION ALL");
                sb.AppendLine("  SELECT gi.AccountId, ISNULL(gi.CostCenterId, 0), ISNULL(gi.ProjectId, 0), MONTH(gi.ReceiptDate), 0, ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0)");
                sb.AppendLine("  FROM Erp_GLReceiptItem gi WITH (NOLOCK)");
                sb.AppendLine("  INNER JOIN Erp_GLReceipt g WITH (NOLOCK) ON g.RecId = gi.GLReceiptId");
                sb.AppendLine("  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId");
                sb.AppendLine("  WHERE g.CompanyId = " + CompanySql);
                sb.AppendLine("    AND gi.ReceiptDate >= " + YearStart + " AND gi.ReceiptDate < " + YearEnd + BudgetActualService.ReceiptFilter + accountFilter);
            }
            sb.AppendLine(")");
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, ProjectCode, ProjectName, GroupCode, GroupName, CostCenterCode, CostCenterName, AccountCode, AccountName, " + MonthList("M") + ")");
            sb.AppendLine("SELECT " + SortExpression + ", ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''), ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''),");
            sb.AppendLine("  ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),");
            sb.AppendLine("  " + MonthPivot(valueExpr, "s.Mon"));
            sb.AppendLine("FROM Src s");
            sb.AppendLine("LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = s.AccountId");
            sb.AppendLine("LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(s.CostCenterId, 0)");
            sb.AppendLine("LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(s.ProjectId, 0)");
            sb.AppendLine("LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0");
            sb.AppendLine("WHERE s.Mon BETWEEN 1 AND 12");
            sb.AppendLine("GROUP BY ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''), ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''),");
            sb.AppendLine("  ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N'');");
            sb.AppendLine("UPDATE " + ResultTable + " SET Total = " + MonthSum("M") + ";");
            sb.AppendLine("DELETE FROM " + ResultTable + " WHERE " + Months(m => "ISNULL(" + Col("M", m) + ", 0) = 0", " AND ") + ";");
            return sb.ToString();
        }

        protected void AddMonthColumns(Statement statement)
        {
            AddMonths(statement, "M", null);
            AddNumber(statement, "Total", "Toplam");
        }
    }

    /// <summary>Gider yerleri bazında genel giderler: proje × grup × hesap × masraf yeri.</summary>
    public class ExpensePlaceRpr : ExpensePivotReportBase
    {
        public const string ReportName = "ExpensePlaceRpr";

        public ExpensePlaceRpr(IContainerExtension container) : base(container, ReportName, "Gider Yerleri Bazında Genel Giderler")
        {
        }

        protected override string SortExpression => "MIN(" + BudgetGroupOrder.Sql("mg", false) + ") + N'|' + ISNULL(mg.BudgetGroupCode, N'') + N'|' + ISNULL(a.AccountCode, N'') + N'|' + ISNULL(cc.CostCenterCode, N'')";

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "ProjectCode", "Proje Kodu");
            AddText(statement, "ProjectName", "Proje Adı");
            AddText(statement, "GroupCode", "Grup Kodu");
            AddText(statement, "GroupName", "Grup Adı");
            AddText(statement, "AccountCode", "Hesap Kodu");
            AddText(statement, "AccountName", "Hesap Adı");
            AddText(statement, "CostCenterCode", "Masraf Yeri Kodu");
            AddText(statement, "CostCenterName", "Masraf Yeri Adı");
            AddMonthColumns(statement);
        }
    }

    /// <summary>Ana grup bazında gider çeşidi: proje sayfaları yerine proje kolonu; masraf yeri (gider çeşidi) ve hesap kırılımı.</summary>
    public class MainGroupExpenseRpr : ExpensePivotReportBase
    {
        public const string ReportName = "MainGroupExpenseRpr";

        public MainGroupExpenseRpr(IContainerExtension container) : base(container, ReportName, "Ana Grup Bazında Gider Çeşidi")
        {
        }

        protected override string SortExpression => "ISNULL(cc.CostCenterCode, N'') + N'|' + ISNULL(a.AccountCode, N'')";

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "ProjectCode", "Proje Kodu");
            AddText(statement, "ProjectName", "Proje Adı");
            AddText(statement, "GroupName", "Grup Adı", false);
            AddText(statement, "CostCenterCode", "Masraf Yeri Kodu");
            AddText(statement, "CostCenterName", "Gider Çeşidi");
            AddText(statement, "AccountCode", "Hesap Kodu");
            AddText(statement, "AccountName", "Hesap Adı");
            AddMonthColumns(statement);
        }
    }
}
