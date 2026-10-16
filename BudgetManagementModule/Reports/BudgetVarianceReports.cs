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
    public enum BudgetVarianceDimension
    {
        Group = 0,
        CostCenter = 1,
        Project = 2,
        Account = 3
    }

    /// <summary>
    /// Tip 2 bütçe ile onaylı muhasebe fişi fiilisini ay ay karşılaştırır. Fark = fiili − bütçe.
    /// Gider fiili borç − alacak, gelir fiili alacak − borç. Kişi sayısı satırları (Pax) tutara katılmaz.
    /// </summary>
    public abstract class BudgetVarianceReportBase : BudgetReportBase
    {
        protected const string ViewOption = "OptionsGroup2";

        protected BudgetVarianceReportBase(IContainerExtension container, string name, string title)
            : base(container, name, title)
        {
        }

        protected abstract BudgetVarianceDimension Dimension { get; }

        protected virtual bool Income => false;

        protected virtual bool AccountOnly => false;

        bool MonthlyVisible => ReadInt(ViewOption, 0) == 0;

        protected override void LoadExtraOptions()
        {
            RepOps view = AddOptionGroup(ViewOption, Caption("Görünüm"), false, EditorType.ComboBox);
            view.AddItem(0, "Aylık bütçe, fiili ve fark");
            view.AddItem(1, "Yalnız yıl toplamları");
            view.SelItem(0);
            WorkbookFeatures features = WorkbookFeatures.Layout | WorkbookFeatures.RowFilters;
            if (Dimension == BudgetVarianceDimension.Account && !Income)
                features |= WorkbookFeatures.BalanceFilter | WorkbookFeatures.AccountToggles;
            LoadWorkbookOptions(features);
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AppendWorkbookSubInformation(true);
        }

        string DimensionColumns
        {
            get
            {
                switch (Dimension)
                {
                    case BudgetVarianceDimension.Group:
                        return "ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N'')";
                    case BudgetVarianceDimension.CostCenter:
                        return "ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N'')";
                    case BudgetVarianceDimension.Project:
                        return "ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N'')";
                    default:
                        return AccountOnly
                            ? "ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N'')"
                            : "ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''), ISNULL(p.ProjectCode, N''), ISNULL(cc.CostCenterCode, N''), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N'')";
                }
            }
        }

        string InsertColumns
        {
            get
            {
                switch (Dimension)
                {
                    case BudgetVarianceDimension.Group:
                        return "GroupCode, GroupName";
                    case BudgetVarianceDimension.CostCenter:
                        return "CostCenterCode, CostCenterName";
                    case BudgetVarianceDimension.Project:
                        return "ProjectCode, ProjectName";
                    default:
                        return AccountOnly
                            ? "GroupCode, GroupName, AccountCode, AccountName"
                            : "GroupCode, GroupName, ProjectCode, CostCenterCode, AccountCode, AccountName";
                }
            }
        }

        string SortExpression
        {
            get
            {
                string groupOrder = "MIN(" + BudgetGroupOrder.Sql("mg", Income) + ") + N'|' + ISNULL(mg.BudgetGroupCode, N'')";
                switch (Dimension)
                {
                    case BudgetVarianceDimension.Group:
                        return groupOrder;
                    case BudgetVarianceDimension.CostCenter:
                        return "ISNULL(cc.CostCenterCode, N'')";
                    case BudgetVarianceDimension.Project:
                        return "ISNULL(p.ProjectCode, N'')";
                    default:
                        return AccountOnly
                            ? groupOrder + " + N'|' + ISNULL(a.AccountCode, N'')"
                            : groupOrder + " + N'|' + ISNULL(a.AccountCode, N'') + N'|' + ISNULL(p.ProjectCode, N'') + N'|' + ISNULL(cc.CostCenterCode, N'')";
                }
            }
        }

        protected override string BuildSql()
        {
            string create =
                "CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(200), GroupCode NVARCHAR(25), GroupName NVARCHAR(100), ProjectCode NVARCHAR(25), ProjectName NVARCHAR(100)," +
                "  CostCenterCode NVARCHAR(25), CostCenterName NVARCHAR(100), AccountCode NVARCHAR(50), AccountName NVARCHAR(100)," +
                "  " + MonthDdl("B") + ", " + MonthDdl("A") + ", " + MonthDdl("D") + "," +
                "  BudgetTotal DECIMAL(28,2), ActualTotal DECIMAL(28,2), DiffTotal DECIMAL(28,2), DiffRate DECIMAL(28,2));";
            if (ReportNoMonthSelected)
                return EmptyResultSql(create);

            string accountFilter = Income ? BudgetActualService.IncomeAccountFilter : BudgetActualService.ExpenseAccountFilter;
            byte cdType = Income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            string dims = AccountOnly ? "0, 0" : "ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)";
            string actualDims = AccountOnly ? "0, 0" : "ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)";
            List<int> columns = ReportColumnMonths.ToList();
            string budgetTotal = ReportSpan == WorkbookSpan.Seasonal && columns.Count > 0
                ? string.Join(" + ", columns.Select(m => "ISNULL(" + Col("B", m) + ", 0)"))
                : MonthSum("B");
            string actualTotal = ReportSpan == WorkbookSpan.Seasonal && columns.Count > 0
                ? string.Join(" + ", columns.Select(m => "ISNULL(" + Col("A", m) + ", 0)"))
                : MonthSum("A");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(create);
            sb.AppendLine(";WITH Src (AccountId, CostCenterId, ProjectId, Mon, Bud, Act) AS (");
            sb.AppendLine("  SELECT " + BudgetManagementConsts.BudgetAccountExpr + ", " + dims + ", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))");
            sb.AppendLine("  FROM Erp_BudgetItem i WITH (NOLOCK)");
            sb.AppendLine("  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId");
            sb.AppendLine("  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + BudgetManagementConsts.BudgetAccountExpr);
            sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.GLAccountBudgetType);
            sb.AppendLine("    AND i.StartDate >= " + YearStart + " AND i.StartDate < " + YearEnd + " AND i.Pax IS NULL");
            sb.AppendLine("    AND ISNULL(i.CDType, " + cdType + ") = " + cdType + BudgetWriter.ActiveBudgetFilter + accountFilter + (Income ? string.Empty : BudgetSettings.PersonnelLikeSql("a", false)));
            if (!Income)
            {
                sb.AppendLine("  UNION ALL");
                sb.AppendLine("  SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), " + dims + ", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))");
                sb.AppendLine("  FROM Erp_BudgetItem i WITH (NOLOCK)");
                sb.AppendLine("  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId");
                sb.AppendLine("  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)");
                sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.PersonnelBudgetType);
                sb.AppendLine("    AND ISNULL(i.AccountId, 0) > 0 AND i.StartDate >= " + YearStart + " AND i.StartDate < " + YearEnd + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSql("a", true));
            }
            sb.AppendLine("  UNION ALL");
            sb.Append(ActualEntryService.ReportSelect(CompanySql, YearStart, YearEnd, accountFilter, actualDims, cdType));
            sb.AppendLine(")");
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, " + InsertColumns + ", " + MonthList("B") + ", " + MonthList("A") + ")");
            sb.AppendLine("SELECT " + SortExpression + ", " + DimensionColumns + ",");
            sb.AppendLine("  " + MonthPivot("s.Bud", "s.Mon") + ",");
            sb.AppendLine("  " + MonthPivot("s.Act", "s.Mon"));
            sb.AppendLine("FROM Src s");
            sb.AppendLine("LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = s.AccountId");
            sb.AppendLine("LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(s.CostCenterId, 0)");
            sb.AppendLine("LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(s.ProjectId, 0)");
            sb.AppendLine("LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0");
            sb.AppendLine("WHERE " + ReportMonthSql("s.Mon"));
            sb.AppendLine("GROUP BY " + DimensionColumns + ";");
            sb.AppendLine("UPDATE " + ResultTable + " SET " + Months(m => Col("D", m) + " = ISNULL(" + Col("A", m) + ", 0) - ISNULL(" + Col("B", m) + ", 0)") + ",");
            sb.AppendLine("  BudgetTotal = " + budgetTotal + ", ActualTotal = " + actualTotal + ";");
            sb.AppendLine("UPDATE " + ResultTable + " SET DiffTotal = ActualTotal - BudgetTotal,");
            sb.AppendLine("  DiffRate = CASE WHEN BudgetTotal <> 0 THEN (ActualTotal - BudgetTotal) * 100 / ABS(BudgetTotal) ELSE NULL END;");
            string keep = ReportKeepDeleteSql();
            if (string.IsNullOrEmpty(keep))
                sb.AppendLine("DELETE FROM " + ResultTable + " WHERE BudgetTotal = 0 AND ActualTotal = 0;");
            else
                sb.Append(keep);
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            bool accountExpense = Dimension == BudgetVarianceDimension.Account && !Income;
            switch (Dimension)
            {
                case BudgetVarianceDimension.Group:
                    AddText(statement, "GroupCode", "Grup Kodu");
                    AddText(statement, "GroupName", "Grup Adı");
                    break;
                case BudgetVarianceDimension.CostCenter:
                    AddText(statement, "CostCenterCode", "Masraf Yeri Kodu");
                    AddText(statement, "CostCenterName", "Masraf Yeri Adı");
                    break;
                case BudgetVarianceDimension.Project:
                    AddText(statement, "ProjectCode", "Proje Kodu");
                    AddText(statement, "ProjectName", "Proje Adı");
                    break;
                default:
                    AddText(statement, "GroupCode", "Grup Kodu", false);
                    AddText(statement, "GroupName", "Grup Adı", !accountExpense || ReportShowMainGroup);
                    if (!AccountOnly)
                    {
                        AddText(statement, "ProjectCode", "Proje Kodu");
                        AddText(statement, "CostCenterCode", "Masraf Yeri Kodu", !accountExpense || ReportShowCostCenter);
                    }
                    AddText(statement, "AccountCode", "Hesap Kodu");
                    AddText(statement, "AccountName", "Hesap Adı");
                    break;
            }
            for (int m = 1; m <= 12; m++)
            {
                bool visible = ReportMonthVisible(m, MonthlyVisible);
                string month = Caption(BudgetManagementConsts.MonthName(m));
                statement.AddCol(Col("B", m), Alias, month + " " + Caption("Bütçe"), 0, SqlAggregationFunction.None, visible, false, FieldUsage.Amount);
                statement.AddCol(Col("A", m), Alias, month + " " + Caption("Fiili"), 0, SqlAggregationFunction.None, visible, false, FieldUsage.Amount);
                statement.AddCol(Col("D", m), Alias, month + " " + Caption("Fark"), 0, SqlAggregationFunction.None, visible, false, FieldUsage.Amount);
            }
            AddNumber(statement, "BudgetTotal", "Toplam Bütçe");
            AddNumber(statement, "ActualTotal", "Toplam Fiili");
            AddNumber(statement, "DiffTotal", "Toplam Fark");
            AddNumber(statement, "DiffRate", "Fark %", true, FieldUsage.Percentage);
        }
    }

    public class BudgetGroupRpr : BudgetVarianceReportBase
    {
        public const string ReportName = "BudgetGroupRpr";

        public BudgetGroupRpr(IContainerExtension container) : base(container, ReportName, "Bütçe Raporu - Grup")
        {
        }

        protected override BudgetVarianceDimension Dimension => BudgetVarianceDimension.Group;
    }

    public class BudgetCostCenterRpr : BudgetVarianceReportBase
    {
        public const string ReportName = "BudgetCostCenterRpr";

        public BudgetCostCenterRpr(IContainerExtension container) : base(container, ReportName, "Bütçe Raporu - Masraf Yeri")
        {
        }

        protected override BudgetVarianceDimension Dimension => BudgetVarianceDimension.CostCenter;
    }

    public class BudgetProjectRpr : BudgetVarianceReportBase
    {
        public const string ReportName = "BudgetProjectRpr";

        public BudgetProjectRpr(IContainerExtension container) : base(container, ReportName, "Bütçe Raporu - Proje")
        {
        }

        protected override BudgetVarianceDimension Dimension => BudgetVarianceDimension.Project;
    }

    public class BudgetAccountRpr : BudgetVarianceReportBase
    {
        public const string ReportName = "BudgetAccountRpr";

        public BudgetAccountRpr(IContainerExtension container) : base(container, ReportName, "Bütçe Raporu - Gider Hesap")
        {
        }

        protected override BudgetVarianceDimension Dimension => BudgetVarianceDimension.Account;
    }

    /// <summary>Gelir (6xx) hesapları; gelir bütçesi proje ve masraf yeri olmadan yazıldığı için hesap bazında karşılaştırılır.</summary>
    public class IncomeBudgetRpr : BudgetVarianceReportBase
    {
        public const string ReportName = "IncomeBudgetRpr";

        public IncomeBudgetRpr(IContainerExtension container) : base(container, ReportName, "Muhasebe Gelir Bütçesi Raporu")
        {
        }

        protected override BudgetVarianceDimension Dimension => BudgetVarianceDimension.Account;

        protected override bool Income => true;

        protected override bool AccountOnly => true;
    }
}
