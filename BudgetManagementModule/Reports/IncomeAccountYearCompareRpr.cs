using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using FastReport;
using FastReport.Data;
using FastReport.Format;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Yıllık Gelir Karşılaştırma. Seçilen yılın 6’lı gelir fiilisi, karşılaştırma yılının fiilisi ile yan yana durur.
    /// İki yıl da onaylı fiili kümesinden okunur. Live standart raporudur.
    /// </summary>
    public class IncomeAccountYearCompareRpr : BudgetReportBase
    {
        public const string ReportName = "IncomeAccountYearCompareRpr";
        const string CompareYearOption = "OptionsGroup2";
        const string SortOption = "OptionsGroup3";

        public IncomeAccountYearCompareRpr(IContainerExtension container)
            : this(container, ReportName, "Yıllık Gelir Karşılaştırma Raporu")
        {
        }

        protected IncomeAccountYearCompareRpr(IContainerExtension container, string name, string title)
            : base(container, name, title)
        {
        }

        public override void Init()
        {
            base.Init();
            ReportTitleChrome.Apply(Title);
        }

        protected virtual string FactTableName => "#IncomeYearFact";

        protected virtual string AccountFrom => "N'6'";

        protected virtual string AccountTo => "N'7'";

        protected virtual string AmountSql => "SUM(ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0))";

        public override void LoadStandartReports()
        {
            base.LoadStandartReports();
            if (DefaultDef != null && DefaultDef.RecID < 0)
                DefaultDef.Explanation = Title;
        }

        protected override bool UsesActual => true;

        [SupportedOSPlatform("windows")]
        public override void LoadReport()
        {
            EnsureTemplate();
            base.LoadReport();
        }

        [SupportedOSPlatform("windows")]
        public override void LoadReportMin()
        {
            EnsureTemplate();
            base.LoadReportMin();
        }

        [SupportedOSPlatform("windows")]
        void EnsureTemplate()
        {
            if (SelectedDef == null || SelectedDef.RecID >= 0)
                return;
            SelectedDef.Defination = IncomeYearCompareTemplate.Build(PrintFields(), Title, Year, CompareYear, ReportName);
        }

        [SupportedOSPlatform("windows")]
        public override void PrepReport(bool inDesign = false)
        {
            base.PrepReport(inDesign);
            DataSourceBase source = fsReport == null ? null : fsReport.GetDataSource(ReportName);
            if (source == null)
                return;
            source.Enabled = true;
            foreach (object item in fsReport.AllObjects)
            {
                DataBand band = item as DataBand;
                if (band == null)
                    continue;
                if (band.DataSource == null || band.DataSource.Name == ReportName)
                    band.DataSource = source;
            }
            FormatNumbers();
        }

        [SupportedOSPlatform("windows")]
        void FormatNumbers()
        {
            if (fsReport == null)
                return;
            foreach (object item in fsReport.AllObjects)
            {
                TextObject text = item as TextObject;
                if (text == null || !(text.Parent is DataBand) || string.IsNullOrEmpty(text.Text) || text.Text.IndexOf('[') < 0)
                    continue;
                if (text.Text.IndexOf(".Sira]", StringComparison.Ordinal) >= 0
                    || text.Text.IndexOf(".GroupCode]", StringComparison.Ordinal) >= 0
                    || text.Text.IndexOf(".GroupName]", StringComparison.Ordinal) >= 0
                    || text.Text.IndexOf(".PlaceCode]", StringComparison.Ordinal) >= 0
                    || text.Text.IndexOf(".PlaceName]", StringComparison.Ordinal) >= 0
                    || text.Text.IndexOf(".AccountCode]", StringComparison.Ordinal) >= 0
                    || text.Text.IndexOf(".AccountName]", StringComparison.Ordinal) >= 0)
                    continue;
                text.TextColor = System.Drawing.Color.Black;
                text.TextFill = new SolidFill(System.Drawing.Color.Black);
                text.Formats.Clear();
                text.Format = new NumberFormat
                {
                    UseLocale = false,
                    DecimalDigits = 2,
                    DecimalSeparator = ",",
                    GroupSeparator = ".",
                    NegativePattern = 1
                };
            }
        }

        List<IncomeYearCompareTemplate.Field> PrintFields()
        {
            string current = Year.ToString(CultureInfo.InvariantCulture);
            string prior = CompareYear.ToString(CultureInfo.InvariantCulture);
            List<IncomeYearCompareTemplate.Field> fields = new List<IncomeYearCompareTemplate.Field>
            {
                new IncomeYearCompareTemplate.Field("Sira", Caption("Sıra"), true, false, "id")
            };
            if (ShowGroup)
            {
                fields.Add(new IncomeYearCompareTemplate.Field("GroupCode", Caption("Bütçe Grup Kodu"), false, false, "id"));
                fields.Add(new IncomeYearCompareTemplate.Field("GroupName", Caption("Bütçe Grup Adı"), false, false, "id"));
            }
            if (ShowCostCenter)
            {
                fields.Add(new IncomeYearCompareTemplate.Field("PlaceCode", Caption("Masraf Yeri Kodu"), false, false, "id"));
                fields.Add(new IncomeYearCompareTemplate.Field("PlaceName", Caption("Masraf Yeri Adı"), false, false, "id"));
            }
            if (ShowAccount)
            {
                fields.Add(new IncomeYearCompareTemplate.Field("AccountCode", Caption("Kod"), false, false, "id"));
                fields.Add(new IncomeYearCompareTemplate.Field("AccountName", Caption("Ad"), false, false, "id"));
            }
            for (int month = 1; month <= 12; month++)
            {
                if (!ReportMonthVisible(month))
                    continue;
                string name = Caption(BudgetManagementConsts.MonthName(month));
                fields.Add(new IncomeYearCompareTemplate.Field(Col("C", month), name + " " + current, false, true, "current"));
                fields.Add(new IncomeYearCompareTemplate.Field(Col("P", month), name + " " + prior, false, true, "prior"));
                fields.Add(new IncomeYearCompareTemplate.Field(Col("D", month), name + " " + Caption("Fark"), false, true, "diff"));
                fields.Add(new IncomeYearCompareTemplate.Field(Col("R", month), name + " %", false, true, "rate"));
            }
            fields.Add(new IncomeYearCompareTemplate.Field("TotalCurrent", Caption("Toplam") + " " + current, false, true, "current"));
            fields.Add(new IncomeYearCompareTemplate.Field("TotalPrior", Caption("Toplam") + " " + prior, false, true, "prior"));
            fields.Add(new IncomeYearCompareTemplate.Field("TotalDiff", Caption("Toplam Fark"), false, true, "diff"));
            fields.Add(new IncomeYearCompareTemplate.Field("TotalRate", Caption("Toplam") + " %", false, true, "rate"));
            return fields;
        }

        protected override void LoadExtraOptions()
        {
            int current = BudgetSettings.WorkingYear;
            int compare = current > 2000 ? current - 1 : current;
            RepOps years = AddOptionGroup(CompareYearOption, SLanguage.GetString("Karşılaştırma Yılı"), false, EditorType.ComboBox);
            for (int year = BudgetSettings.YearLow(DateTime.Today.Year - 5); year <= BudgetSettings.YearHigh(2); year++)
                years.AddItem(year, year.ToString(CultureInfo.InvariantCulture));
            years.SelItem(compare);

            RepOps sort = AddOptionGroup(SortOption, SLanguage.GetString("Sıralama"), false, EditorType.ComboBox);
            sort.AddItem(0, SLanguage.GetString("Bütçe Grup"));
            sort.AddItem(1, SLanguage.GetString("Hesap Kodu"));
            sort.SelItem(1);
            AddBreakdownOptions();
            LoadWorkbookOptions(WorkbookFeatures.None);
        }

        protected virtual void AddBreakdownOptions()
        {
        }

        protected virtual bool ShowGroup => true;

        protected virtual bool ShowCostCenter => false;

        protected virtual bool ShowAccount => true;

        int CompareYear
        {
            get
            {
                int fallback = Year > 2000 ? Year - 1 : BudgetSettings.WorkingYear - 1;
                int value = ReadInt(CompareYearOption, fallback);
                return value >= 2000 && value <= 2100 ? value : fallback;
            }
        }

        bool SortByGroup => ReadInt(SortOption, 1) == 0;

        public override void InitStatements(object prm)
        {
            base.InitStatements(prm);
            LoadDefaultColumnPreset();
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AppendWorkbookSubInformation(false);
            AddReportSubInformation(Caption("Karşılaştırma yılı") + " :", CompareYear.ToString(CultureInfo.InvariantCulture));
            AddReportSubInformation(Caption("Sıralama") + " :", Caption(SortByGroup ? "Bütçe Grup" : "Hesap Kodu"));
            int last = TotalThrough();
            if (ReportSpan == WorkbookSpan.Seasonal && last > 0)
                AddReportSubInformation(Caption("Toplam") + " :", Caption("Ocak") + (last == 1 ? string.Empty : " - " + Caption(BudgetManagementConsts.MonthName(last))));
        }

        protected override string SelectSql
        {
            get
            {
                List<string> columns = new List<string> { "Sira" };
                if (ShowGroup)
                {
                    columns.Add("GroupCode");
                    columns.Add("GroupName");
                }
                if (ShowCostCenter)
                {
                    columns.Add("PlaceCode");
                    columns.Add("PlaceName");
                }
                if (ShowAccount)
                {
                    columns.Add("AccountCode");
                    columns.Add("AccountName");
                }
                foreach (int month in ReportColumnMonths)
                {
                    columns.Add(Col("C", month));
                    columns.Add(Col("P", month));
                    columns.Add(Col("D", month));
                    columns.Add(Col("R", month));
                }
                columns.Add("TotalCurrent");
                columns.Add("TotalPrior");
                columns.Add("TotalDiff");
                columns.Add("TotalRate");
                return "SELECT " + string.Join(", ", columns) + " FROM " + ResultTable + " ORDER BY " + OrderBy + ";";
            }
        }

        protected override string BuildSql()
        {
            bool place = ShowCostCenter;
            bool account = ShowAccount;
            bool group = ShowGroup;
            bool grain = account || group || place;
            string create = "CREATE TABLE " + ResultTable + " (SortKey NVARCHAR(300), LineKey NVARCHAR(300), Sira INT, GroupCode NVARCHAR(50), GroupName NVARCHAR(200), PlaceCode NVARCHAR(50), PlaceName NVARCHAR(200), AccountCode NVARCHAR(50), AccountName NVARCHAR(250), "
                + MonthDdl("C") + ", " + MonthDdl("P") + ", " + MonthDdl("D") + ", " + MonthDdl("R", "DECIMAL(28,4)") + ", "
                + "TotalCurrent DECIMAL(28,2), TotalPrior DECIMAL(28,2), TotalDiff DECIMAL(28,2), TotalRate DECIMAL(28,4));";
            if (ReportNoMonthSelected || ActualBlocked)
                return EmptyResultSql(create);

            int compareYear = CompareYear;
            bool priorReady = ActualSnapshot.HasData(ActiveCompanyId, compareYear);
            int last = TotalThrough();
            string lastSql = last.ToString(CultureInfo.InvariantCulture);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("IF OBJECT_ID('tempdb.." + FactTableName + "') IS NOT NULL DROP TABLE " + FactTableName + ";");
            sb.AppendLine("CREATE TABLE " + FactTableName + " (Code NVARCHAR(50), Name NVARCHAR(200), GroupCode NVARCHAR(50), GroupName NVARCHAR(200)"
                + (place ? ", PlaceCode NVARCHAR(50), PlaceName NVARCHAR(200)" : "")
                + ", Mon INT, Amt DECIMAL(28,2), Side TINYINT);");
            sb.AppendLine(FactInsert(Year, 1, place));
            if (priorReady)
                sb.AppendLine(FactInsert(compareYear, 0, place));
            sb.AppendLine(create);
            if (grain)
            {
                string band = "CASE WHEN LTRIM(RTRIM(MAX(ISNULL(f.GroupCode, N'')))) = N'' THEN N'3' WHEN UPPER(LTRIM(RTRIM(MAX(ISNULL(f.GroupCode, N''))))) LIKE N'GL%' THEN N'0' WHEN UPPER(LTRIM(RTRIM(MAX(ISNULL(f.GroupCode, N''))))) LIKE N'GD%' THEN N'2' ELSE N'1' END";
                string groupPart = "LTRIM(RTRIM(MAX(ISNULL(f.GroupCode, N''))))";
                string placePart = place ? "LTRIM(RTRIM(MAX(ISNULL(f.PlaceCode, N''))))" : "N''";
                string accountPart = account ? "f.Code" : "N''";
                string sortKey = !place && account
                    ? (SortByGroup ? band + " + N'|' + " + groupPart + " + N'|' + f.Code" : "f.Code")
                    : (SortByGroup
                        ? band + " + N'|' + " + groupPart + " + N'|' + " + placePart + " + N'|' + " + accountPart
                        : accountPart + " + N'|' + " + placePart + " + N'|' + " + groupPart);
                string lineKey = groupPart + " + N'|' + " + placePart + " + N'|' + " + accountPart;
                string accountName = "CASE WHEN LTRIM(RTRIM(MAX(ISNULL(f.Name, N'')))) = N'' THEN N'Tutar' ELSE LTRIM(RTRIM(MAX(ISNULL(f.Name, N'')))) + N' · Tutar' END";
                List<string> groupBy = new List<string>();
                if (account)
                    groupBy.Add("f.Code");
                else if (group)
                    groupBy.Add("ISNULL(f.GroupCode, N'')");
                if (place)
                    groupBy.Add("ISNULL(f.PlaceCode, N'')");
                sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, LineKey, GroupCode, GroupName, PlaceCode, PlaceName, AccountCode, AccountName, " + MonthList("C") + ", " + MonthList("P") + ")");
                sb.AppendLine("SELECT " + sortKey + ", " + lineKey + ",");
                sb.AppendLine("  " + (group || account ? "MAX(ISNULL(f.GroupCode, N''))" : "N''") + ", " + (group || account ? "MAX(ISNULL(f.GroupName, N''))" : "N''") + ",");
                sb.AppendLine("  " + (place ? "MAX(ISNULL(f.PlaceCode, N''))" : "N''") + ", " + (place ? "MAX(ISNULL(f.PlaceName, N''))" : "N''") + ",");
                sb.AppendLine("  " + (account ? "f.Code" : "N''") + ", " + (account ? accountName : "N''") + ",");
                sb.AppendLine("  " + MonthPivot("CASE WHEN f.Side = 1 THEN f.Amt ELSE 0 END", "f.Mon") + ",");
                sb.AppendLine("  " + (priorReady
                    ? MonthPivot("CASE WHEN f.Side = 0 THEN f.Amt ELSE 0 END", "f.Mon")
                    : Months(m => "CAST(NULL AS DECIMAL(28,2))")));
                sb.AppendLine("FROM " + FactTableName + " f");
                sb.AppendLine("WHERE ISNULL(f.Code, N'') <> N''");
                sb.AppendLine("GROUP BY " + string.Join(", ", groupBy));
                sb.AppendLine("HAVING SUM(CASE WHEN f.Side = 1 AND f.Mon BETWEEN 1 AND " + lastSql + " THEN f.Amt ELSE 0 END) <> 0");
                sb.AppendLine("    OR SUM(CASE WHEN f.Side = 0 AND f.Mon BETWEEN 1 AND " + lastSql + " THEN f.Amt ELSE 0 END) <> 0;");
                sb.AppendLine(MeasureUpdate(priorReady, last));
                sb.AppendLine(";WITH n AS (SELECT LineKey, ROW_NUMBER() OVER (ORDER BY SortKey, LineKey) No FROM " + ResultTable + ")");
                sb.AppendLine("UPDATE r SET Sira = n.No FROM " + ResultTable + " r INNER JOIN n ON n.LineKey = r.LineKey;");
            }
            string totalGroupName = !account && !place && group ? "N'Genel Toplam'" : "N''";
            string totalPlaceName = !account && place ? "N'Genel Toplam'" : "N''";
            string totalAccountName = account || (!group && !place) ? "N'Genel Toplam'" : "N''";
            sb.AppendLine("IF EXISTS (SELECT 1 FROM " + (grain ? ResultTable : FactTableName) + ")");
            sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, LineKey, Sira, GroupCode, GroupName, PlaceCode, PlaceName, AccountCode, AccountName, " + MonthList("C") + ", " + MonthList("P") + ", " + MonthList("D") + ", " + MonthList("R") + ", TotalCurrent, TotalPrior, TotalDiff, TotalRate)");
            if (grain)
            {
                sb.AppendLine("SELECT N'zzzz', N'zzzz', NULL, N'', " + totalGroupName + ", N'', " + totalPlaceName + ", N'', " + totalAccountName + ", " + MonthSumList("C") + ", " + MonthSumList("P") + ", " + MonthSumList("D") + ", " + MonthSumList("R") + ",");
                sb.AppendLine("  SUM(TotalCurrent), SUM(TotalPrior), SUM(TotalDiff),");
                sb.AppendLine("  CASE WHEN SUM(ISNULL(TotalPrior, 0)) <> 0 THEN SUM(ISNULL(TotalDiff, 0)) / SUM(TotalPrior) * 100 ELSE NULL END");
                sb.AppendLine("FROM " + ResultTable + ";");
            }
            else
            {
                sb.AppendLine("SELECT N'zzzz', N'zzzz', NULL, N'', N'', N'', N'', N'', N'Genel Toplam',");
                sb.AppendLine("  " + MonthPivot("CASE WHEN f.Side = 1 AND f.Mon BETWEEN 1 AND " + lastSql + " THEN f.Amt ELSE 0 END", "f.Mon") + ",");
                sb.AppendLine("  " + (priorReady
                    ? MonthPivot("CASE WHEN f.Side = 0 AND f.Mon BETWEEN 1 AND " + lastSql + " THEN f.Amt ELSE 0 END", "f.Mon")
                    : Months(m => "CAST(NULL AS DECIMAL(28,2))")) + ",");
                sb.AppendLine("  " + Months(m => "CAST(NULL AS DECIMAL(28,2))") + ", " + Months(m => "CAST(NULL AS DECIMAL(28,4))") + ", NULL, NULL, NULL, NULL");
                sb.AppendLine("FROM " + FactTableName + " f;");
                sb.AppendLine(MeasureUpdate(priorReady, last));
            }
            sb.AppendLine("UPDATE " + ResultTable + " SET " + Months(m => Col("R", m) + " = NULL") + " WHERE SortKey = N'zzzz';");
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddNumber(statement, "Sira", "Sıra", true, FieldUsage.Integer);
            if (ShowGroup)
            {
                AddText(statement, "GroupCode", "Bütçe Grup Kodu");
                AddText(statement, "GroupName", "Bütçe Grup Adı");
            }
            if (ShowCostCenter)
            {
                AddText(statement, "PlaceCode", "Masraf Yeri Kodu");
                AddText(statement, "PlaceName", "Masraf Yeri Adı");
            }
            if (ShowAccount)
            {
                AddText(statement, "AccountCode", "Kod");
                AddText(statement, "AccountName", "Ad");
            }
            string current = Year.ToString(CultureInfo.InvariantCulture);
            string prior = CompareYear.ToString(CultureInfo.InvariantCulture);
            foreach (int month in ReportColumnMonths)
            {
                string name = Caption(BudgetManagementConsts.MonthName(month));
                AddNumber(statement, Col("C", month), name + " " + current);
                AddNumber(statement, Col("P", month), name + " " + prior);
                AddNumber(statement, Col("D", month), name + " " + Caption("Fark"));
                AddNumber(statement, Col("R", month), name + " %");
            }
            AddNumber(statement, "TotalCurrent", Caption("Toplam") + " " + current);
            AddNumber(statement, "TotalPrior", Caption("Toplam") + " " + prior);
            AddNumber(statement, "TotalDiff", Caption("Toplam Fark"));
            AddNumber(statement, "TotalRate", Caption("Toplam") + " %");
        }

        int TotalThrough()
        {
            if (ReportSpan != WorkbookSpan.Seasonal)
                return 12;
            List<int> months = ReportColumnMonths.ToList();
            return months.Count == 0 ? 0 : months.Max();
        }

        string MeasureUpdate(bool priorReady, int last)
        {
            if (!priorReady || last <= 0)
            {
                string currentOnly = string.Join(", ", Enumerable.Range(1, last <= 0 ? 0 : last).Select(m => "ISNULL(" + Col("C", m) + ", 0)"));
                if (currentOnly.Length == 0)
                    currentOnly = "0";
                return "UPDATE " + ResultTable + " SET TotalCurrent = " + currentOnly + ";";
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("UPDATE " + ResultTable + " SET ");
            sb.Append(Months(m =>
                Col("D", m) + " = ISNULL(" + Col("C", m) + ", 0) - ISNULL(" + Col("P", m) + ", 0), " +
                Col("R", m) + " = CASE WHEN ISNULL(" + Col("P", m) + ", 0) = 0 THEN NULL ELSE (ISNULL(" + Col("C", m) + ", 0) - ISNULL(" + Col("P", m) + ", 0)) / " + Col("P", m) + " * 100 END"));
            string current = string.Join(" + ", Enumerable.Range(1, last).Select(m => "ISNULL(" + Col("C", m) + ", 0)"));
            string previous = string.Join(" + ", Enumerable.Range(1, last).Select(m => "ISNULL(" + Col("P", m) + ", 0)"));
            sb.Append(", TotalCurrent = " + current);
            sb.Append(", TotalPrior = " + previous);
            sb.Append(", TotalDiff = (" + current + ") - (" + previous + ")");
            sb.Append(", TotalRate = CASE WHEN (" + previous + ") = 0 THEN NULL ELSE ((" + current + ") - (" + previous + ")) / (" + previous + ") * 100 END;");
            return sb.ToString();
        }

        static string MonthSumList(string prefix)
        {
            return Months(m => "SUM(" + Col(prefix, m) + ")");
        }

        string FactInsert(int year, int side, bool place)
        {
            string y = year.ToString(CultureInfo.InvariantCulture);
            string columns = "Code, Name, GroupCode, GroupName" + (place ? ", PlaceCode, PlaceName" : "") + ", Mon, Amt, Side";
            string placeSelect = place
                ? ", LTRIM(RTRIM(ISNULL(cc.CostCenterCode, N''))), MAX(LTRIM(RTRIM(ISNULL(cc.CostCenterName, N''))))"
                : "";
            string placeJoin = place
                ? "LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(gli.CostCenterId, 0)\r\n"
                : "";
            string placeGroup = place ? ", LTRIM(RTRIM(ISNULL(cc.CostCenterCode, N'')))" : "";
            return "INSERT INTO " + FactTableName + " (" + columns + ")\r\n" +
                   "SELECT LTRIM(RTRIM(ISNULL(a.AccountCode, N''))), MAX(LTRIM(RTRIM(ISNULL(a.AccountName, N'')))), MAX(LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N'')))), MAX(LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))))" + placeSelect + ", MONTH(gli.ReceiptDate), " + AmountSql + ", " + side + "\r\n" +
                   "FROM " + ReceiptLines + " gli\r\n" +
                   "INNER JOIN " + ReceiptHeaders + " gl ON gl.RecId = gli.GLReceiptId\r\n" +
                   "INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId\r\n" +
                   "LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0\r\n" +
                   placeJoin +
                   "WHERE gl.CompanyId = " + CompanySql + "\r\n" +
                   "  AND gli.ReceiptDate >= DATEFROMPARTS(" + y + ", 1, 1) AND gli.ReceiptDate < DATEFROMPARTS(" + (year + 1).ToString(CultureInfo.InvariantCulture) + ", 1, 1)\r\n" +
                   "  AND gl.ReceiptType IN (1, 2, 3)\r\n" +
                   "  AND NOT EXISTS (SELECT 1 FROM " + ReceiptLines + " rx WHERE rx.GLReceiptId = gl.RecId AND ISNULL(rx.IsDeleted, 0) = 0 AND ISNULL(rx.IsReflecting, 0) = 1)\r\n" +
                   "  AND a.AccountCode >= " + AccountFrom + " AND a.AccountCode < " + AccountTo + "\r\n" +
                   "  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0\r\n" +
                   "  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gl.IsCancelled, 0) = 0\r\n" +
                   "  AND ISNULL(gli.IsApproved, 0) = 1 AND ISNULL(gli.IsCancelled, 0) = 0\r\n" +
                   "GROUP BY a.AccountCode" + placeGroup + ", MONTH(gli.ReceiptDate);";
        }

        const string ReceiptLines = BudgetSql.ApprovedActual;

        const string ReceiptHeaders =
            "(SELECT a.RecId, a.CompanyId, CAST(1 AS smallint) AS ReceiptType, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled " +
            "FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1)";
    }
}
