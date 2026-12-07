using System;
using System.Globalization;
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
    /// <summary>Dağıtım özeti: onaylı gider fişinin ay, gider yeri ve masraf yeri bazında neti. Fiş satırı listesinin yanındadır.</summary>
    public class DistributionSummaryRpr : BudgetReportBase
    {
        public const string ReportName = "DistributionSummaryRpr";

        public DistributionSummaryRpr(IContainerExtension container) : base(container, ReportName, "Dağıtım Özeti")
        {
        }

        protected override string OrderBy => "ProjectCode, Mon, CostCenterCode, MainAccount";

        protected override void LoadExtraOptions()
        {
            LoadWorkbookOptions(WorkbookFeatures.None);
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AppendWorkbookSubInformation(false);
        }

        protected override bool UsesActual => true;

        protected override string BuildSql()
        {
            string create =
                "CREATE TABLE " + ResultTable + " (ProjectCode NVARCHAR(25), ProjectName NVARCHAR(100), Mon INT, MonthName NVARCHAR(20), CostCenterCode NVARCHAR(25), CostCenterName NVARCHAR(100), MainAccount NVARCHAR(10), Debit DECIMAL(28,2), Credit DECIMAL(28,2), Net DECIMAL(28,2));";
            if (ReportNoMonthSelected)
                return EmptyResultSql(create);

            ReportMonthRange(out int startMonth, out int endMonth);
            if (startMonth <= 0 || endMonth <= 0 || ActualBlocked)
                return EmptyResultSql(create);

            string year = Year.ToString(CultureInfo.InvariantCulture);
            string from = "DATEFROMPARTS(" + year + ", " + startMonth + ", 1)";
            string to = endMonth >= 12 ? YearEnd : "DATEFROMPARTS(" + year + ", " + (endMonth + 1) + ", 1)";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(create);
            sb.AppendLine("INSERT INTO " + ResultTable + " (ProjectCode, ProjectName, Mon, MonthName, CostCenterCode, CostCenterName, MainAccount, Debit, Credit, Net)");
            sb.AppendLine("SELECT ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''), MONTH(gi.ReceiptDate), CASE MONTH(gi.ReceiptDate) " + CustomerTonnageRpr.MonthNameCase() + " END,");
            sb.AppendLine("  ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), SUBSTRING(ISNULL(a.AccountCode, N''), 1, 3),");
            sb.AppendLine("  SUM(ISNULL(gi.Debit, 0)), SUM(ISNULL(gi.Credit, 0)), SUM(ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0))");
            sb.AppendLine("FROM " + BudgetSql.ApprovedActual + " gi");
            sb.AppendLine("INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) g ON g.RecId = gi.GLReceiptId");
            sb.AppendLine("INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId");
            sb.AppendLine("LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gi.ProjectId");
            sb.AppendLine("LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = gi.CostCenterId");
            sb.AppendLine("WHERE g.CompanyId = " + CompanySql);
            sb.AppendLine("  AND gi.ReceiptDate >= " + from + " AND gi.ReceiptDate < " + to + BudgetActualService.ReceiptFilter + BudgetActualService.ExpenseAccountFilter);
            if (ReportSpan == WorkbookSpan.Seasonal)
                sb.AppendLine("  AND " + ReportMonthSql("MONTH(gi.ReceiptDate)"));
            sb.AppendLine("GROUP BY p.ProjectCode, p.ProjectName, MONTH(gi.ReceiptDate), cc.CostCenterCode, cc.CostCenterName, SUBSTRING(ISNULL(a.AccountCode, N''), 1, 3);");
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "ProjectCode", "Gider Yeri Kodu");
            AddText(statement, "ProjectName", "Gider Yeri Adı");
            AddText(statement, "MonthName", "Ay", ReportSpan != WorkbookSpan.Yearly);
            AddText(statement, "CostCenterCode", "Masraf Yeri Kodu");
            AddText(statement, "CostCenterName", "Masraf Yeri Adı");
            AddText(statement, "MainAccount", "Ana Hesap");
            AddNumber(statement, "Debit", "Borç");
            AddNumber(statement, "Credit", "Alacak");
            AddNumber(statement, "Net", "Net");
        }
    }
}
