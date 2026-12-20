using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Cari ve hizmet kartı bazında satış bütçesi (tip 1: miktar = kg, tutar) ile fatura satırı fiilisini birleştirir.
    /// Fiili kg fatura satırındaki kg kolonudur (varsayılan UD_KG); tutar satır tutarıdır. Kolon yoksa fiili kg 0 gelir.
    /// Hizmet kartı, parametredeki özel koda göre süzülür (varsayılan "Bütçe"). Fatura fiş tipi ve cari ticari grup parametreden gelir.
    /// </summary>
    public abstract class TonnageReportBase : BudgetReportBase
    {
        protected const string FactTable = "#BudgetTonajFact";

        protected TonnageReportBase(IContainerExtension container, string name, string title)
            : base(container, name, title)
        {
        }

        protected virtual bool IncludeBudget => true;

        protected virtual bool IncludeWorkbookLayout => true;

        protected override void LoadExtraOptions()
        {
            LoadWorkbookOptions(IncludeWorkbookLayout
                ? WorkbookFeatures.Layout | WorkbookFeatures.RowFilters | WorkbookFeatures.Measures
                : WorkbookFeatures.None);
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AppendWorkbookSubInformation(IncludeWorkbookLayout);
        }

        protected override bool UsesActual => true;

        protected string FactSql(int lastMonth = 12)
        {
            string tradingGroup = BudgetSettings.InvoiceTonnageTradingGroupId.ToString(CultureInfo.InvariantCulture);
            string end = lastMonth >= 12 ? YearEnd : "DATEFROMPARTS(" + Year.ToString(CultureInfo.InvariantCulture) + ", " + (lastMonth + 1) + ", 1)";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("IF OBJECT_ID('tempdb.." + FactTable + "') IS NOT NULL DROP TABLE " + FactTable + ";");
            sb.AppendLine("CREATE TABLE " + FactTable + " (CurrentAccountId INT, ServiceCardId INT, Mon INT, BudKg DECIMAL(28,3), BudAmt DECIMAL(28,2), ActKg DECIMAL(28,3), ActAmt DECIMAL(28,2));");
            if (IncludeBudget)
            {
                sb.AppendLine("INSERT INTO " + FactTable + " (CurrentAccountId, ServiceCardId, Mon, BudKg, BudAmt, ActKg, ActAmt)");
                sb.AppendLine("SELECT i.CurrentAccountId, s.RecId, MONTH(i.StartDate), SUM(ISNULL(i.Quantity, 0)), SUM(ISNULL(i.Amount, 0)), 0, 0");
                sb.AppendLine("FROM Erp_BudgetItem i WITH (NOLOCK)");
                sb.AppendLine("INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId");
                sb.AppendLine("INNER JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ServiceCardId AND ISNULL(s.IsDeleted, 0) = 0 AND s.SpecialCode = " + BudgetSql.Literal(BudgetSettings.SalesServiceSpecialCode));
                sb.AppendLine("WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.SalesBudgetType);
                sb.AppendLine("  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0");
                sb.AppendLine("  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0");
                sb.AppendLine("  AND ISNULL(i.CurrentAccountId, 0) <> 0");
                sb.AppendLine("  AND i.StartDate >= " + YearStart + " AND i.StartDate < " + end);
                sb.AppendLine("GROUP BY i.CurrentAccountId, s.RecId, MONTH(i.StartDate);");
            }
            sb.AppendLine("INSERT INTO " + FactTable + " (CurrentAccountId, ServiceCardId, Mon, BudKg, BudAmt, ActKg, ActAmt)");
            sb.AppendLine("SELECT i.CurrentAccountId, i.ServiceCardId, i.FiscalMonth, 0, 0, SUM(ISNULL(i.Quantity, 0)), SUM(ISNULL(i.Amount, 0))");
            sb.AppendLine("FROM " + BudgetSql.TonnageActual + " i");
            sb.AppendLine("INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId");
            sb.AppendLine("WHERE i.CompanyId = " + CompanySql + " AND i.FiscalYear = " + Year.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("  AND c.TradingGroupId = " + tradingGroup);
            sb.AppendLine("  AND i.FiscalMonth >= 1 AND i.FiscalMonth <= " + (lastMonth >= 12 ? "12" : lastMonth.ToString(CultureInfo.InvariantCulture)));
            sb.AppendLine("GROUP BY i.CurrentAccountId, i.ServiceCardId, i.FiscalMonth;");
            return sb.ToString();
        }
    }

    /// <summary>Fatura tonajı: fiili satış kilosu, cari × ay. Bütçe kolonu yoktur.</summary>
    public class InvoiceTonnageRpr : TonnageReportBase
    {
        public const string ReportName = "InvoiceTonnageRpr";

        public InvoiceTonnageRpr(IContainerExtension container) : base(container, ReportName, "Fatura Tonaj")
        {
        }

        protected override bool IncludeBudget => false;

        protected override bool IncludeWorkbookLayout => false;

        protected override string BuildSql()
        {
            string create =
                "CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(150), CurrentAccountCode NVARCHAR(50), CurrentAccountName NVARCHAR(200), ServiceCode NVARCHAR(50), ServiceName NVARCHAR(200), " +
                MonthDdl("M", "DECIMAL(28,3)") + ", Total DECIMAL(28,3), Amount DECIMAL(28,2));";
            if (ReportNoMonthSelected || ActualBlocked)
                return EmptyResultSql(create);

            var columns = ReportColumnMonths.ToList();
            string totalExpr = ReportSpan == WorkbookSpan.Seasonal && columns.Count > 0
                ? string.Join(" + ", columns.Select(m => "ISNULL(" + Col("M", m) + ", 0)"))
                : MonthSum("M");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(FactSql());
            sb.AppendLine(create);
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, CurrentAccountCode, CurrentAccountName, ServiceCode, ServiceName, " + MonthList("M") + ", Amount)");
            sb.AppendLine("SELECT ISNULL(c.CurrentAccountCode, N'') + N'|' + ISNULL(s.ServiceCode, N''), ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N''), " + MonthPivot("f.ActKg", "f.Mon") + ", SUM(f.ActAmt)");
            sb.AppendLine("FROM " + FactTable + " f");
            sb.AppendLine("LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = f.CurrentAccountId");
            sb.AppendLine("LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = f.ServiceCardId");
            sb.AppendLine("WHERE " + ReportMonthSql("f.Mon"));
            sb.AppendLine("GROUP BY ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N'');");
            sb.AppendLine("UPDATE " + ResultTable + " SET Total = " + totalExpr + ";");
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "CurrentAccountCode", "Cari Kodu");
            AddText(statement, "CurrentAccountName", "Cari Adı");
            AddText(statement, "ServiceCode", "Hizmet Kodu");
            AddText(statement, "ServiceName", "Hizmet Adı");
            for (int m = 1; m <= 12; m++)
            {
                string caption = Caption(BudgetManagementConsts.MonthName(m)) + " " + Caption("Kg");
                statement.AddCol(Col("M", m), Alias, caption, 0, SqlAggregationFunction.None, ReportMonthVisible(m), false, FieldUsage.Quantity);
            }
            AddNumber(statement, "Total", "Toplam Kg", true, FieldUsage.Quantity);
            AddNumber(statement, "Amount", "Satır Tutarı", false);
        }
    }
}
