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
    /// <summary>
    /// Dağıtım tablosu: gider yeri (proje) ve masraf yeri bazında onaylı 7x0 fiş satırları. Net = borç − alacak.
    /// Özet görünüm için ızgarada ana hesap / proje / ay gruplaması kullanılır.
    /// </summary>
    public class DistributionRpr : BudgetReportBase
    {
        public const string ReportName = "DistributionRpr";

        public DistributionRpr(IContainerExtension container) : base(container, ReportName, "Dağıtım Tablosu")
        {
        }

        protected override string OrderBy => "AccountCode, ReceiptDate, ReceiptNo, ItemOrderNo";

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
                "CREATE TABLE " + ResultTable + " (ProjectCode NVARCHAR(25), ProjectName NVARCHAR(100), Mon INT, MonthName NVARCHAR(20), CostCenterCode NVARCHAR(25), CostCenterName NVARCHAR(100)," +
                "  MainAccount NVARCHAR(10), AccountCode NVARCHAR(50), AccountName NVARCHAR(100), ReceiptNo NVARCHAR(50), DocumentNo NVARCHAR(50), ReceiptTypeName NVARCHAR(30)," +
                "  ReceiptDate DATETIME, ItemOrderNo INT, Explanation NVARCHAR(200), Debit DECIMAL(28,2), Credit DECIMAL(28,2), Net DECIMAL(28,2));";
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
            sb.AppendLine("INSERT INTO " + ResultTable + " (ProjectCode, ProjectName, Mon, MonthName, CostCenterCode, CostCenterName, MainAccount, AccountCode, AccountName, ReceiptNo, DocumentNo,");
            sb.AppendLine("  ReceiptTypeName, ReceiptDate, ItemOrderNo, Explanation, Debit, Credit, Net)");
            sb.AppendLine("SELECT ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''), MONTH(gi.ReceiptDate), CASE MONTH(gi.ReceiptDate) " + CustomerTonnageRpr.MonthNameCase() + " END,");
            sb.AppendLine("  ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), SUBSTRING(ISNULL(a.AccountCode, N''), 1, 3), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),");
            sb.AppendLine("  ISNULL(g.ReceiptNo, N''), ISNULL(g.DocumentNo, N''),");
            sb.AppendLine("  CASE ISNULL(gi.ReceiptType, g.ReceiptType) WHEN 1 THEN " + Text(Caption("Mahsup")) + " WHEN 2 THEN " + Text(Caption("Tahsil")) + " WHEN 3 THEN " + Text(Caption("Tediye")) +
                          " WHEN 4 THEN " + Text(Caption("Açılış")) + " WHEN 5 THEN " + Text(Caption("Kapanış")) + " ELSE CONVERT(NVARCHAR(20), ISNULL(gi.ReceiptType, g.ReceiptType)) END,");
            sb.AppendLine("  gi.ReceiptDate, ISNULL(gi.ItemOrderNo, 0), LEFT(ISNULL(gi.Explanation, N''), 200),");
            sb.AppendLine("  ISNULL(gi.Debit, 0), ISNULL(gi.Credit, 0), ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0)");
            sb.AppendLine("FROM " + BudgetSql.ApprovedActual + " gi");
            sb.AppendLine("INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) g ON g.RecId = gi.GLReceiptId");
            sb.AppendLine("INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId");
            sb.AppendLine("LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gi.ProjectId");
            sb.AppendLine("LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = gi.CostCenterId");
            sb.AppendLine("WHERE g.CompanyId = " + CompanySql);
            sb.AppendLine("  AND gi.ReceiptDate >= " + from + " AND gi.ReceiptDate < " + to + BudgetActualService.ReceiptFilter + BudgetActualService.ExpenseAccountFilter);
            if (ReportSpan == WorkbookSpan.Seasonal)
                sb.AppendLine("  AND " + ReportMonthSql("MONTH(gi.ReceiptDate)"));
            sb.AppendLine(";");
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
            AddText(statement, "AccountCode", "Hesap Kodu");
            AddText(statement, "AccountName", "Hesap Adı");
            AddText(statement, "ReceiptNo", "Fiş No");
            AddText(statement, "DocumentNo", "Belge No");
            AddText(statement, "ReceiptTypeName", "Fiş Türü");
            statement.AddCol("ReceiptDate", Alias, Caption("Tarih"), null, SqlAggregationFunction.None, true, false, FieldUsage.Date);
            AddNumber(statement, "ItemOrderNo", "Satır No", false, FieldUsage.Integer);
            AddText(statement, "Explanation", "Açıklama");
            AddNumber(statement, "Debit", "Borç");
            AddNumber(statement, "Credit", "Alacak");
            AddNumber(statement, "Net", "Net");
        }
    }
}
