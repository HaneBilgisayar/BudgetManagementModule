using System;
using System.Globalization;
using System.Text;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Cari bazında satış bütçesi (tip 1: miktar = kg, tutar) ile fatura fiilisini (kg = UD_Kilo, tutar = ara toplam) birleştirir.
    /// Fatura süzgeci: "Bütçe Modülü Parametreleri" ekranındaki fatura fiş tipi ve cari ticari grup.
    /// UD_Kilo alanı veritabanında yoksa fiili kg 0 gelir.
    /// </summary>
    public abstract class TonajReportBase : BudgetReportBase
    {
        protected const string FactTable = "#BudgetTonajFact";

        protected TonajReportBase(IContainerExtension container, string name, string title)
            : base(container, name, title)
        {
        }

        protected virtual bool IncludeBudget => true;

        protected string FactSql(int lastMonth = 12)
        {
            string receiptType = BudgetSettings.InvoiceTonajReceiptType.ToString(CultureInfo.InvariantCulture);
            string tradingGroup = BudgetSettings.InvoiceTonajTradingGroupId.ToString(CultureInfo.InvariantCulture);
            string end = lastMonth >= 12 ? YearEnd : "DATEFROMPARTS(" + Year.ToString(CultureInfo.InvariantCulture) + ", " + (lastMonth + 1) + ", 1)";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("IF OBJECT_ID('tempdb.." + FactTable + "') IS NOT NULL DROP TABLE " + FactTable + ";");
            sb.AppendLine("CREATE TABLE " + FactTable + " (CurrentAccountId INT, Mon INT, BudKg DECIMAL(28,3), BudAmt DECIMAL(28,2), ActKg DECIMAL(28,3), ActAmt DECIMAL(28,2));");
            if (IncludeBudget)
            {
                sb.AppendLine("INSERT INTO " + FactTable + " (CurrentAccountId, Mon, BudKg, BudAmt, ActKg, ActAmt)");
                sb.AppendLine("SELECT i.CurrentAccountId, MONTH(i.StartDate), SUM(ISNULL(i.Quantity, 0)), SUM(ISNULL(i.Amount, 0)), 0, 0");
                sb.AppendLine("FROM Erp_BudgetItem i WITH (NOLOCK)");
                sb.AppendLine("INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId");
                sb.AppendLine("WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.SalesBudgetType);
                sb.AppendLine("  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0");
                sb.AppendLine("  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0");
                sb.AppendLine("  AND ISNULL(i.CurrentAccountId, 0) <> 0");
                sb.AppendLine("  AND i.StartDate >= " + YearStart + " AND i.StartDate < " + end);
                sb.AppendLine("GROUP BY i.CurrentAccountId, MONTH(i.StartDate);");
            }
            sb.AppendLine("DECLARE @TonajSql NVARCHAR(MAX) = N'INSERT INTO " + FactTable + " (CurrentAccountId, Mon, BudKg, BudAmt, ActKg, ActAmt)");
            sb.AppendLine("SELECT inv.CurrentAccountId, MONTH(inv.ReceiptDate), 0, 0, SUM(' + CASE WHEN COL_LENGTH('Erp_Invoice', 'UD_Kilo') IS NULL THEN N'0' ELSE N'ISNULL(inv.UD_Kilo, 0)' END + N'), SUM(ISNULL(inv.SubTotal, 0))");
            sb.AppendLine("FROM Erp_Invoice inv WITH (NOLOCK)");
            sb.AppendLine("INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = inv.CurrentAccountId");
            sb.AppendLine("WHERE inv.CompanyId = " + CompanySql + " AND inv.ReceiptType = " + receiptType + " AND c.TradingGroupId = " + tradingGroup);
            sb.AppendLine("  AND ISNULL(inv.IsDeleted, 0) = 0 AND ISNULL(inv.IsCancelled, 0) = 0");
            sb.AppendLine("  AND inv.ReceiptDate >= " + YearStart + " AND inv.ReceiptDate < " + end);
            sb.AppendLine("GROUP BY inv.CurrentAccountId, MONTH(inv.ReceiptDate)';");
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
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(FactSql());
            sb.AppendLine("CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(100), CurrentAccountCode NVARCHAR(50), CurrentAccountName NVARCHAR(200), Mon INT, MonthName NVARCHAR(20),");
            sb.AppendLine("  BudgetAmount DECIMAL(28,2), ActualAmount DECIMAL(28,2), AmountDiff DECIMAL(28,2), BudgetKg DECIMAL(28,3), ActualKg DECIMAL(28,3), KgDiff DECIMAL(28,3),");
            sb.AppendLine("  BudgetPrice DECIMAL(28,4), ActualPrice DECIMAL(28,4));");
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, CurrentAccountCode, CurrentAccountName, Mon, MonthName, BudgetAmount, ActualAmount, BudgetKg, ActualKg)");
            sb.AppendLine("SELECT ISNULL(c.CurrentAccountCode, N'') + N'|' + RIGHT(N'0' + CONVERT(NVARCHAR(2), f.Mon), 2), ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), f.Mon,");
            sb.AppendLine("  CASE f.Mon " + MonthNameCase() + " END,");
            sb.AppendLine("  SUM(f.BudAmt), SUM(f.ActAmt), SUM(f.BudKg), SUM(f.ActKg)");
            sb.AppendLine("FROM " + FactTable + " f");
            sb.AppendLine("LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = f.CurrentAccountId");
            sb.AppendLine("WHERE f.Mon BETWEEN 1 AND 12");
            sb.AppendLine("GROUP BY ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), f.Mon;");
            sb.AppendLine(PriceUpdate());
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

        internal static void AddCompareColumns(Statement statement)
        {
            AddNumber(statement, "BudgetAmount", "Bütçe Tutarı");
            AddNumber(statement, "ActualAmount", "Fiili Tutar");
            AddNumber(statement, "AmountDiff", "Tutar Farkı");
            AddNumber(statement, "BudgetKg", "Bütçe Kg", true, FieldUsage.Quantity);
            AddNumber(statement, "ActualKg", "Fiili Kg", true, FieldUsage.Quantity);
            AddNumber(statement, "KgDiff", "Kg Farkı", true, FieldUsage.Quantity);
            AddNumber(statement, "BudgetPrice", "Bütçe Kg Fiyatı", true, FieldUsage.UnitPrice);
            AddNumber(statement, "ActualPrice", "Fiili Kg Fiyatı", true, FieldUsage.UnitPrice);
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "CurrentAccountCode", "Cari Kodu");
            AddText(statement, "CurrentAccountName", "Cari Adı");
            AddNumber(statement, "Mon", "Ay No", false, FieldUsage.Integer);
            AddText(statement, "MonthName", "Ay");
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

        int LastMonth => Math.Min(12, Math.Max(1, ReadInt(MonthOption, DateTime.Today.Month)));

        protected override string OrderBy => "StatusOrder, SortKey";

        protected override void LoadExtraOptions()
        {
            RepOps months = AddOptionGroup(MonthOption, Caption("Kümülatif Son Ay"), false, EditorType.ComboBox);
            for (int m = 1; m <= 12; m++)
                months.AddItem(m, BudgetManagementConsts.MonthName(m));
            months.SelItem(DateTime.Today.Month);
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AddReportSubInformation(Caption("Dönem") + " :", Caption("Ocak") + " - " + Caption(BudgetManagementConsts.MonthName(LastMonth)));
        }

        protected override string BuildSql()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(FactSql(LastMonth));
            sb.AppendLine("CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(100), StatusOrder INT, Status NVARCHAR(100), CurrentAccountCode NVARCHAR(50), CurrentAccountName NVARCHAR(200),");
            sb.AppendLine("  BudgetAmount DECIMAL(28,2), ActualAmount DECIMAL(28,2), AmountDiff DECIMAL(28,2), BudgetKg DECIMAL(28,3), ActualKg DECIMAL(28,3), KgDiff DECIMAL(28,3),");
            sb.AppendLine("  BudgetPrice DECIMAL(28,4), ActualPrice DECIMAL(28,4));");
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, CurrentAccountCode, CurrentAccountName, BudgetAmount, ActualAmount, BudgetKg, ActualKg)");
            sb.AppendLine("SELECT ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), SUM(f.BudAmt), SUM(f.ActAmt), SUM(f.BudKg), SUM(f.ActKg)");
            sb.AppendLine("FROM " + FactTable + " f");
            sb.AppendLine("LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = f.CurrentAccountId");
            sb.AppendLine("GROUP BY ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N'');");
            sb.AppendLine("UPDATE " + ResultTable + " SET");
            sb.AppendLine("  StatusOrder = CASE WHEN (BudgetAmount <> 0 OR BudgetKg <> 0) AND (ActualAmount <> 0 OR ActualKg <> 0) THEN 1 WHEN (BudgetAmount <> 0 OR BudgetKg <> 0) THEN 2 ELSE 3 END;");
            sb.AppendLine("UPDATE " + ResultTable + " SET Status = CASE StatusOrder WHEN 1 THEN " + Text(Caption("Karşılaştırmalı")) +
                          " WHEN 2 THEN " + Text(Caption("Bütçesi olup fiili olmayan")) + " ELSE " + Text(Caption("Bütçe girilmeyen, fiili olan")) + " END;");
            sb.AppendLine(CustomerTonajRpr.PriceUpdate());
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "Status", "Durum");
            AddText(statement, "CurrentAccountCode", "Cari Kodu");
            AddText(statement, "CurrentAccountName", "Cari Adı");
            CustomerTonajRpr.AddCompareColumns(statement);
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

        protected override string BuildSql()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(FactSql());
            sb.AppendLine("CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(100), CurrentAccountCode NVARCHAR(50), CurrentAccountName NVARCHAR(200), " + MonthDdl("M", "DECIMAL(28,3)") + ", Total DECIMAL(28,3), Amount DECIMAL(28,2));");
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, CurrentAccountCode, CurrentAccountName, " + MonthList("M") + ", Amount)");
            sb.AppendLine("SELECT ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''), " + MonthPivot("f.ActKg", "f.Mon") + ", SUM(f.ActAmt)");
            sb.AppendLine("FROM " + FactTable + " f");
            sb.AppendLine("LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = f.CurrentAccountId");
            sb.AppendLine("GROUP BY ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N'');");
            sb.AppendLine("UPDATE " + ResultTable + " SET Total = " + MonthSum("M") + ";");
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "CurrentAccountCode", "Cari Kodu");
            AddText(statement, "CurrentAccountName", "Cari Adı");
            AddMonths(statement, "M", "Kg", true, FieldUsage.Quantity);
            AddNumber(statement, "Total", "Toplam Kg", true, FieldUsage.Quantity);
            AddNumber(statement, "Amount", "Fatura Ara Toplamı", false);
        }
    }
}
