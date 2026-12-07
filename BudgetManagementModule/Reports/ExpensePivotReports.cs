using System.Collections.Generic;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using Prism.Ioc;
using Reeb.SqlOM;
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
            RepOps value = AddOptionGroup(ValueOption, Caption("Veri Değerleri"), false, EditorType.ComboBox);
            value.AddItem(1, Caption("Fiili Değerler"));
            value.AddItem(0, Caption("Bütçe Değerler"));
            value.AddItem(2, Caption("Fiili - Bütçe"));
            value.SelItem(0);
            LoadWorkbookOptions(WorkbookFeatures.Layout | WorkbookFeatures.RowFilters);
        }

        protected abstract string SortExpression { get; }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            int kind = ReadInt(ValueOption, 0);
            AddReportSubInformation(Caption("Veri Değerleri") + " :", Caption(kind == 1 ? "Fiili Değerler" : kind == 2 ? "Fiili - Bütçe" : "Bütçe Değerler"));
            AppendWorkbookSubInformation(true);
        }

        protected override string BuildSql()
        {
            string create =
                "CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(200), ProjectCode NVARCHAR(25), ProjectName NVARCHAR(100), GroupCode NVARCHAR(25), GroupName NVARCHAR(100)," +
                "  CostCenterCode NVARCHAR(25), CostCenterName NVARCHAR(100), AccountCode NVARCHAR(50), AccountName NVARCHAR(100), " + MonthDdl("M") + ", Total DECIMAL(28,2));";
            if (ReportNoMonthSelected)
                return EmptyResultSql(create);

            int kind = ReadInt(ValueOption, 0);
            string valueExpr = kind == 1 ? "s.Act" : kind == 2 ? "(s.Act - s.Bud)" : "s.Bud";
            string accountFilter = BudgetActualService.ExpenseAccountFilter;
            List<int> columns = ReportColumnMonths.ToList();
            string totalExpr = ReportSpan == WorkbookSpan.Seasonal && columns.Count > 0
                ? string.Join(" + ", columns.Select(m => "ISNULL(" + Col("M", m) + ", 0)"))
                : MonthSum("M");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(create);
            sb.AppendLine(";WITH Src (AccountId, CostCenterId, ProjectId, Mon, Bud, Act) AS (");
            sb.AppendLine("  SELECT " + BudgetManagementConsts.BudgetAccountExpr + ", ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0), MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))");
            sb.AppendLine("  FROM Erp_BudgetItem i WITH (NOLOCK)");
            sb.AppendLine("  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId");
            sb.AppendLine("  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + BudgetManagementConsts.BudgetAccountExpr);
            sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.GLAccountBudgetType);
            sb.AppendLine("    AND i.StartDate >= " + YearStart + " AND i.StartDate < " + YearEnd + " AND i.Pax IS NULL");
            sb.AppendLine("    AND ISNULL(i.CDType, 1) = 1" + BudgetWriter.ActiveBudgetFilter + accountFilter + BudgetSettings.PersonnelLikeSql("a", false));
            sb.AppendLine("  UNION ALL");
            sb.AppendLine("  SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), 0, ISNULL(i.ProjectId, 0), MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))");
            sb.AppendLine("  FROM Erp_BudgetItem i WITH (NOLOCK)");
            sb.AppendLine("  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId");
            sb.AppendLine("  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)");
            sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.PersonnelBudgetType);
            sb.AppendLine("    AND ISNULL(i.AccountId, 0) > 0 AND i.StartDate >= " + YearStart + " AND i.StartDate < " + YearEnd + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSql("a", true));
            if (kind != 0)
            {
                sb.AppendLine("  UNION ALL");
                sb.Append(ActualEntryService.ReportSelect(CompanySql, YearStart, YearEnd, accountFilter, "ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)", BudgetManagementConsts.CDTypeExpense));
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
            sb.AppendLine("WHERE " + ReportMonthSql("s.Mon"));
            sb.AppendLine("GROUP BY ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''), ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''),");
            sb.AppendLine("  ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N'');");
            sb.AppendLine("UPDATE " + ResultTable + " SET Total = " + totalExpr + ";");
            if (ReportHideIdle)
                sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(Total, 0) = 0;");
            else
                sb.AppendLine("DELETE FROM " + ResultTable + " WHERE " + Months(m => "ISNULL(" + Col("M", m) + ", 0) = 0", " AND ") + ";");
            if (kind == 0 && ReportHideZeroBudget)
                sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(Total, 0) = 0;");
            if (kind == 1 && ReportHideZeroActual)
                sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(Total, 0) = 0;");
            return sb.ToString();
        }

        protected void AddMonthColumns(Statement statement)
        {
            for (int m = 1; m <= 12; m++)
            {
                string caption = Caption(BudgetManagementConsts.MonthName(m));
                statement.AddCol(Col("M", m), Alias, caption, 0, SqlAggregationFunction.None, ReportMonthVisible(m), false, FieldUsage.Amount);
            }
            AddNumber(statement, "Total", "Toplam");
        }
    }

    /// <summary>Gider yerleri bazında genel giderler: proje × grup × hesap × masraf yeri.</summary>
    public class ExpensePlaceRpr : ExpensePivotReportBase
    {
        public const string ReportName = "ExpensePlaceRpr";

        public ExpensePlaceRpr(IContainerExtension container) : base(container, ReportName, "Gider Yeri")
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
