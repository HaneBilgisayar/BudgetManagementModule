using System;
using System.Globalization;
using System.Text;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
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
        const string StartMonthOption = "OptionsGroup2";
        const string EndMonthOption = "OptionsGroup3";

        public DistributionRpr(IContainerExtension container) : base(container, ReportName, "Dağıtım Tablosu")
        {
        }

        int StartMonth => Math.Min(12, Math.Max(1, ReadInt(StartMonthOption, 1)));

        int EndMonth => Math.Max(StartMonth, Math.Min(12, ReadInt(EndMonthOption, 12)));

        protected override string OrderBy => "AccountCode, ReceiptDate, ReceiptNo, ItemOrderNo";

        protected override void LoadExtraOptions()
        {
            RepOps start = AddOptionGroup(StartMonthOption, Caption("Başlangıç Ayı"), false, EditorType.ComboBox);
            RepOps end = AddOptionGroup(EndMonthOption, Caption("Bitiş Ayı"), false, EditorType.ComboBox);
            for (int m = 1; m <= 12; m++)
            {
                start.AddItem(m, BudgetManagementConsts.MonthName(m));
                end.AddItem(m, BudgetManagementConsts.MonthName(m));
            }
            start.SelItem(1);
            end.SelItem(DateTime.Today.Month);
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AddReportSubInformation(Caption("Dönem") + " :", Caption(BudgetManagementConsts.MonthName(StartMonth)) + " - " + Caption(BudgetManagementConsts.MonthName(EndMonth)));
        }

        protected override string BuildSql()
        {
            string year = Year.ToString(CultureInfo.InvariantCulture);
            string from = "DATEFROMPARTS(" + year + ", " + StartMonth + ", 1)";
            string to = EndMonth >= 12 ? YearEnd : "DATEFROMPARTS(" + year + ", " + (EndMonth + 1) + ", 1)";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("CREATE TABLE " + ResultTable + " (ProjectCode NVARCHAR(25), ProjectName NVARCHAR(100), Mon INT, MonthName NVARCHAR(20), CostCenterCode NVARCHAR(25), CostCenterName NVARCHAR(100),");
            sb.AppendLine("  MainAccount NVARCHAR(10), AccountCode NVARCHAR(50), AccountName NVARCHAR(100), ReceiptNo NVARCHAR(50), DocumentNo NVARCHAR(50), ReceiptTypeName NVARCHAR(30),");
            sb.AppendLine("  ReceiptDate DATETIME, ItemOrderNo INT, Explanation NVARCHAR(200), Debit DECIMAL(28,2), Credit DECIMAL(28,2), Net DECIMAL(28,2));");
            sb.AppendLine("INSERT INTO " + ResultTable + " (ProjectCode, ProjectName, Mon, MonthName, CostCenterCode, CostCenterName, MainAccount, AccountCode, AccountName, ReceiptNo, DocumentNo,");
            sb.AppendLine("  ReceiptTypeName, ReceiptDate, ItemOrderNo, Explanation, Debit, Credit, Net)");
            sb.AppendLine("SELECT ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''), MONTH(gi.ReceiptDate), CASE MONTH(gi.ReceiptDate) " + CustomerTonajRpr.MonthNameCase() + " END,");
            sb.AppendLine("  ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), SUBSTRING(ISNULL(a.AccountCode, N''), 1, 3), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),");
            sb.AppendLine("  ISNULL(g.ReceiptNo, N''), ISNULL(g.DocumentNo, N''),");
            sb.AppendLine("  CASE ISNULL(gi.ReceiptType, g.ReceiptType) WHEN 1 THEN " + Text(Caption("Mahsup")) + " WHEN 2 THEN " + Text(Caption("Tahsil")) + " WHEN 3 THEN " + Text(Caption("Tediye")) +
                          " WHEN 4 THEN " + Text(Caption("Açılış")) + " WHEN 5 THEN " + Text(Caption("Kapanış")) + " ELSE CONVERT(NVARCHAR(20), ISNULL(gi.ReceiptType, g.ReceiptType)) END,");
            sb.AppendLine("  gi.ReceiptDate, ISNULL(gi.ItemOrderNo, 0), LEFT(ISNULL(gi.Explanation, N''), 200),");
            sb.AppendLine("  ISNULL(gi.Debit, 0), ISNULL(gi.Credit, 0), ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0)");
            sb.AppendLine("FROM Erp_GLReceiptItem gi WITH (NOLOCK)");
            sb.AppendLine("INNER JOIN Erp_GLReceipt g WITH (NOLOCK) ON g.RecId = gi.GLReceiptId");
            sb.AppendLine("INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId");
            sb.AppendLine("LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gi.ProjectId");
            sb.AppendLine("LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = gi.CostCenterId");
            sb.AppendLine("WHERE g.CompanyId = " + CompanySql);
            sb.AppendLine("  AND gi.ReceiptDate >= " + from + " AND gi.ReceiptDate < " + to + BudgetActualService.ReceiptFilter + BudgetActualService.ExpenseAccountFilter + ";");
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "ProjectCode", "Gider Yeri Kodu");
            AddText(statement, "ProjectName", "Gider Yeri Adı");
            AddText(statement, "MonthName", "Ay");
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
