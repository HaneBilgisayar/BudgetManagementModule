using System;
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
    public abstract class TonajReportBase : BudgetReportBase
    {
        protected const string FactTable = "#BudgetTonajFact";

        protected TonajReportBase(IContainerExtension container, string name, string title)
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

        protected string FactSql(int lastMonth = 12)
        {
            string receiptType = BudgetSettings.InvoiceTonajReceiptType.ToString(CultureInfo.InvariantCulture);
            string tradingGroup = BudgetSettings.InvoiceTonajTradingGroupId.ToString(CultureInfo.InvariantCulture);
            string special = BudgetSettings.SalesServiceSpecialCode.Replace("'", "''");
            string kg = BudgetSettings.InvoiceLineKgColumn;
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
                sb.AppendLine("INNER JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ServiceCardId AND ISNULL(s.IsDeleted, 0) = 0 AND s.SpecialCode = N'" + special + "'");
                sb.AppendLine("WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.SalesBudgetType);
                sb.AppendLine("  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0");
                sb.AppendLine("  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0");
                sb.AppendLine("  AND ISNULL(i.CurrentAccountId, 0) <> 0");
                sb.AppendLine("  AND i.StartDate >= " + YearStart + " AND i.StartDate < " + end);
                sb.AppendLine("GROUP BY i.CurrentAccountId, s.RecId, MONTH(i.StartDate);");
            }
            sb.AppendLine("DECLARE @TonajSql NVARCHAR(MAX) = N'INSERT INTO " + FactTable + " (CurrentAccountId, ServiceCardId, Mon, BudKg, BudAmt, ActKg, ActAmt)");
            sb.AppendLine("SELECT inv.CurrentAccountId, s.RecId, MONTH(inv.ReceiptDate), 0, 0, SUM(' + CASE WHEN COL_LENGTH(N'Erp_InventoryReceiptItem', N'" + kg + "') IS NULL THEN N'0' ELSE N'ISNULL(ri." + kg + ", 0)' END + N'), SUM(ISNULL(ri.ItemTotal, 0))");
            sb.AppendLine("FROM Erp_Invoice inv WITH (NOLOCK)");
            sb.AppendLine("INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = inv.CurrentAccountId");
            sb.AppendLine("INNER JOIN Erp_InventoryReceipt r WITH (NOLOCK) ON r.InvoiceId = inv.RecId AND ISNULL(r.IsDeleted, 0) = 0");
            sb.AppendLine("INNER JOIN Erp_InventoryReceiptItem ri WITH (NOLOCK) ON ri.InventoryReceiptId = r.RecId AND ISNULL(ri.IsDeleted, 0) = 0");
            sb.AppendLine("INNER JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = ri.ServiceCardId AND ISNULL(s.IsDeleted, 0) = 0 AND s.SpecialCode = N''" + special + "''");
            sb.AppendLine("WHERE inv.CompanyId = " + CompanySql + " AND inv.ReceiptType = " + receiptType + " AND c.TradingGroupId = " + tradingGroup);
            sb.AppendLine("  AND ISNULL(inv.IsDeleted, 0) = 0 AND ISNULL(inv.IsCancelled, 0) = 0");
            sb.AppendLine("  AND inv.ReceiptDate >= " + YearStart + " AND inv.ReceiptDate < " + end);
            sb.AppendLine("GROUP BY inv.CurrentAccountId, s.RecId, MONTH(inv.ReceiptDate)';");
            sb.AppendLine("EXEC sp_executesql @TonajSql;");
            return sb.ToString();
        }
    }

    /// <summary>Cari hesap tonaj: cari × ay bütçe / fiili tutar, kg ve kg fiyatı.</summary>
    public class CustomerTonajRpr : TonajReportBase
    {
        public const string ReportName = "CustomerTonajRpr";

        public CustomerTonajRpr(IContainerExtension container) : base(container, ReportName, "Cari Hesap Tonaj Raporu")
        {
        }

        protected override string BuildSql()
        {
            string create =
                "CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(150), CurrentAccountCode NVARCHAR(50), CurrentAccountName NVARCHAR(200), ServiceCode NVARCHAR(50), ServiceName NVARCHAR(200), Mon INT, MonthName NVARCHAR(20)," +
                "  BudgetAmount DECIMAL(28,2), ActualAmount DECIMAL(28,2), AmountDiff DECIMAL(28,2), BudgetKg DECIMAL(28,3), ActualKg DECIMAL(28,3), KgDiff DECIMAL(28,3)," +
                "  BudgetPrice DECIMAL(28,4), ActualPrice DECIMAL(28,4));";
            if (ReportNoMonthSelected)
                return EmptyResultSql(create);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(FactSql());
            sb.AppendLine(create);
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, CurrentAccountCode, CurrentAccountName, ServiceCode, ServiceName, Mon, MonthName, BudgetAmount, ActualAmount, BudgetKg, ActualKg)");
            sb.AppendLine("SELECT ISNULL(c.CurrentAccountCode, N'') + N'|' + ISNULL(s.ServiceCode, N'') + N'|' + RIGHT(N'0' + CONVERT(NVARCHAR(2), f.Mon), 2), ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N''), f.Mon,");
            sb.AppendLine("  CASE f.Mon " + MonthNameCase() + " END,");
            sb.AppendLine("  SUM(f.BudAmt), SUM(f.ActAmt), SUM(f.BudKg), SUM(f.ActKg)");
            sb.AppendLine("FROM " + FactTable + " f");
            sb.AppendLine("LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = f.CurrentAccountId");
            sb.AppendLine("LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = f.ServiceCardId");
            sb.AppendLine("WHERE " + ReportMonthSql("f.Mon"));
            sb.AppendLine("GROUP BY ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N''), f.Mon;");
            sb.AppendLine(PriceUpdate());
            sb.Append(ReportKeepDeleteSql("BudgetAmount", "ActualAmount"));
            return sb.ToString();
        }

        internal static string MonthNameCase()
        {
            StringBuilder sb = new StringBuilder();
            for (int m = 1; m <= 12; m++)
                sb.Append(" WHEN " + m + " THEN " + Text(Caption(BudgetManagementConsts.MonthName(m))));
            return sb.ToString();
        }

        internal static string PriceUpdate()
        {
            return "UPDATE " + ResultTable + " SET AmountDiff = ActualAmount - BudgetAmount, KgDiff = ActualKg - BudgetKg,\r\n" +
                   "  BudgetPrice = CASE WHEN BudgetKg <> 0 THEN BudgetAmount / BudgetKg ELSE 0 END,\r\n" +
                   "  ActualPrice = CASE WHEN ActualKg <> 0 THEN ActualAmount / ActualKg ELSE 0 END;";
        }

        internal void AddCompareColumns(Statement statement)
        {
            bool amount = ReportShowAmount;
            bool quantity = ReportShowQuantity;
            bool price = ReportShowPrice;
            AddNumber(statement, "BudgetAmount", "Bütçe Tutarı", amount);
            AddNumber(statement, "ActualAmount", "Fiili Tutar", amount);
            AddNumber(statement, "AmountDiff", "Tutar Farkı", amount);
            AddNumber(statement, "BudgetKg", "Bütçe Kg", quantity, FieldUsage.Quantity);
            AddNumber(statement, "ActualKg", "Fiili Kg", quantity, FieldUsage.Quantity);
            AddNumber(statement, "KgDiff", "Kg Farkı", quantity, FieldUsage.Quantity);
            AddNumber(statement, "BudgetPrice", "Bütçe Kg Fiyatı", price, FieldUsage.UnitPrice);
            AddNumber(statement, "ActualPrice", "Fiili Kg Fiyatı", price, FieldUsage.UnitPrice);
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "CurrentAccountCode", "Cari Kodu");
            AddText(statement, "CurrentAccountName", "Cari Adı");
            AddText(statement, "ServiceCode", "Hizmet Kodu");
            AddText(statement, "ServiceName", "Hizmet Adı");
            bool showMonth = ReportSpan != WorkbookSpan.Yearly;
            AddNumber(statement, "Mon", "Ay No", false, FieldUsage.Integer);
            AddText(statement, "MonthName", "Ay", showMonth);
            AddCompareColumns(statement);
        }
    }

    /// <summary>Satış (tonaj): ocaktan seçilen aya kadar cari bazında kümülatif bütçe / fiili karşılaştırması.</summary>
    public class SalesTonajRpr : TonajReportBase
    {
        public const string ReportName = "SalesTonajRpr";
        const string MonthOption = "OptionsGroup2";

        public SalesTonajRpr(IContainerExtension container) : base(container, ReportName, "Satış (Tonaj) Raporu")
        {
        }

        int LastMonth
        {
            get
            {
                if (ReportSpan == WorkbookSpan.Seasonal)
                {
                    var months = ReportColumnMonths.ToList();
                    return months.Count == 0 ? 0 : months.Max();
                }
                if (ReportSpan == WorkbookSpan.Yearly)
                    return 12;
                return Math.Min(12, Math.Max(1, ReadInt(MonthOption, DateTime.Today.Month)));
            }
        }

        protected override string OrderBy => "StatusOrder, SortKey";

        protected override void LoadExtraOptions()
        {
            RepOps months = AddOptionGroup(MonthOption, Caption("Kümülatif Son Ay"), false, EditorType.ComboBox);
            for (int m = 1; m <= 12; m++)
                months.AddItem(m, BudgetManagementConsts.MonthName(m));
            months.SelItem(DateTime.Today.Month);
            base.LoadExtraOptions();
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            if (LastMonth > 0)
                AddReportSubInformation(Caption("Kümülatif") + " :", Caption("Ocak") + " - " + Caption(BudgetManagementConsts.MonthName(LastMonth)));
        }

        protected override string BuildSql()
        {
            string create =
                "CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(150), StatusOrder INT, Status NVARCHAR(100), CurrentAccountCode NVARCHAR(50), CurrentAccountName NVARCHAR(200), ServiceCode NVARCHAR(50), ServiceName NVARCHAR(200)," +
                "  BudgetAmount DECIMAL(28,2), ActualAmount DECIMAL(28,2), AmountDiff DECIMAL(28,2), BudgetKg DECIMAL(28,3), ActualKg DECIMAL(28,3), KgDiff DECIMAL(28,3)," +
                "  BudgetPrice DECIMAL(28,4), ActualPrice DECIMAL(28,4));";
            if (ReportNoMonthSelected || LastMonth <= 0)
                return EmptyResultSql(create);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(FactSql(LastMonth));
            sb.AppendLine(create);
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, CurrentAccountCode, CurrentAccountName, ServiceCode, ServiceName, BudgetAmount, ActualAmount, BudgetKg, ActualKg)");
            sb.AppendLine("SELECT ISNULL(c.CurrentAccountCode, N'') + N'|' + ISNULL(s.ServiceCode, N''), ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N''), SUM(f.BudAmt), SUM(f.ActAmt), SUM(f.BudKg), SUM(f.ActKg)");
            sb.AppendLine("FROM " + FactTable + " f");
            sb.AppendLine("LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = f.CurrentAccountId");
            sb.AppendLine("LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = f.ServiceCardId");
            sb.AppendLine("GROUP BY ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N'');");
            sb.AppendLine("UPDATE " + ResultTable + " SET");
            sb.AppendLine("  StatusOrder = CASE WHEN (BudgetAmount <> 0 OR BudgetKg <> 0) AND (ActualAmount <> 0 OR ActualKg <> 0) THEN 1 WHEN (BudgetAmount <> 0 OR BudgetKg <> 0) THEN 2 ELSE 3 END;");
            sb.AppendLine("UPDATE " + ResultTable + " SET Status = CASE StatusOrder WHEN 1 THEN " + Text(Caption("Karşılaştırmalı")) +
                          " WHEN 2 THEN " + Text(Caption("Bütçesi olup fiili olmayan")) + " ELSE " + Text(Caption("Bütçe girilmeyen, fiili olan")) + " END;");
            sb.AppendLine(CustomerTonajRpr.PriceUpdate());
            sb.Append(ReportKeepDeleteSql("BudgetAmount", "ActualAmount"));
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "Status", "Durum");
            AddText(statement, "CurrentAccountCode", "Cari Kodu");
            AddText(statement, "CurrentAccountName", "Cari Adı");
            AddText(statement, "ServiceCode", "Hizmet Kodu");
            AddText(statement, "ServiceName", "Hizmet Adı");
            bool amount = ReportShowAmount;
            bool quantity = ReportShowQuantity;
            bool price = ReportShowPrice;
            AddNumber(statement, "BudgetAmount", "Bütçe Tutarı", amount);
            AddNumber(statement, "ActualAmount", "Fiili Tutar", amount);
            AddNumber(statement, "AmountDiff", "Tutar Farkı", amount);
            AddNumber(statement, "BudgetKg", "Bütçe Kg", quantity, FieldUsage.Quantity);
            AddNumber(statement, "ActualKg", "Fiili Kg", quantity, FieldUsage.Quantity);
            AddNumber(statement, "KgDiff", "Kg Farkı", quantity, FieldUsage.Quantity);
            AddNumber(statement, "BudgetPrice", "Bütçe Kg Fiyatı", price, FieldUsage.UnitPrice);
            AddNumber(statement, "ActualPrice", "Fiili Kg Fiyatı", price, FieldUsage.UnitPrice);
        }
    }

    /// <summary>Fatura tonajı: fiili satış kilosu, cari × ay. Bütçe kolonu yoktur.</summary>
    public class InvoiceTonajRpr : TonajReportBase
    {
        public const string ReportName = "InvoiceTonajRpr";

        public InvoiceTonajRpr(IContainerExtension container) : base(container, ReportName, "Fatura Tonaj Raporu")
        {
        }

        protected override bool IncludeBudget => false;

        protected override bool IncludeWorkbookLayout => false;

        protected override string BuildSql()
        {
            string create =
                "CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(150), CurrentAccountCode NVARCHAR(50), CurrentAccountName NVARCHAR(200), ServiceCode NVARCHAR(50), ServiceName NVARCHAR(200), " +
                MonthDdl("M", "DECIMAL(28,3)") + ", Total DECIMAL(28,3), Amount DECIMAL(28,2));";
            if (ReportNoMonthSelected)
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
