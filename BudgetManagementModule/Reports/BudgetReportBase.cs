using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Bütçe raporlarının ortak tabanı: yıl seçeneği, kitap seçenekleri, #BudgetRpr geçici tablosu ve ay kolonu yardımcıları.
    /// SQL yalnızca SQL Server (T-SQL) içindir. OptionsGroup1–3 anlamı korunur; kitap seçenekleri OptionsGroup10’dan başlar.
    /// </summary>
    public abstract class BudgetReportBase : ReportBase
    {
        protected const string YearOption = "OptionsGroup1";
        protected const string SpanOption = "OptionsGroup10";
        protected const string LayoutOption = "OptionsGroup11";
        protected const string FilterOption = "OptionsGroup12";
        protected const string MonthOptionPrefix = "BudgetMonth";
        protected const string MeasureOption = "OptionsGroup13";
        protected const string AccountToggleOption = "OptionsGroup14";
        protected const string ResultTable = "#BudgetRpr";
        protected const string Alias = "BudgetRpr";

        protected int Year { get; private set; }

        protected int ActiveCompanyId => activeSession?.ActiveCompany?.RecId ?? BudgetDb.CompanyId;

        protected string CompanySql => ActiveCompanyId.ToString(CultureInfo.InvariantCulture);

        protected BudgetReportBase(IContainerExtension container, string name, string title)
            : base(container)
        {
            Name = name;
            Title = SLanguage.GetString(title);
            WorkMode = ReportWorkMode.Report;
        }

        public override void Init()
        {
            InitBegin();
            InitStatements(null);
            InitEnd();
        }

        /// <summary>#BudgetRpr tablosunu oluşturan ve dolduran T-SQL gövdesi.</summary>
        protected abstract string BuildSql();

        /// <summary>Kolon tanımları; alan adları #BudgetRpr kolonlarıyla aynı olmalıdır.</summary>
        protected abstract void AddColumns(Statement statement);

        protected virtual string OrderBy => "SortKey";

        /// <summary>Sonuç seçimi. Kapak raporu filtre yerini bu metne koyar.</summary>
        protected virtual string SelectSql => "SELECT * FROM " + ResultTable + " ORDER BY " + OrderBy + ";";

        protected virtual void LoadExtraOptions()
        {
        }

        /// <summary>Rapor fiili kolon okuyorsa true. Kayıt yokken soru sorulur.</summary>
        protected virtual bool UsesActual => false;

        /// <summary>Hayır denmişse rapor gövdesi boş sonuç döner.</summary>
        protected bool ActualBlocked { get; private set; }

        public override void InitStatements(object prm)
        {
            Year = ReadInt(YearOption, BudgetSettings.WorkingYear);
            LoadReportSubInformation();
            ActualBlocked = false;
            if (UsesActual)
            {
                ActualSnapshot.ResetAsk();
                ActualBlocked = !ActualSnapshot.Ensure(ActiveCompanyId, Year);
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SET NOCOUNT ON;");
            sb.AppendLine("IF OBJECT_ID('tempdb.." + ResultTable + "') IS NOT NULL DROP TABLE " + ResultTable + ";");
            sb.AppendLine(BuildSql());
            sb.AppendLine(SelectSql);

            Statement statement = new Statement(Name);
            statement.UseSchema = false;
            statement.UseSqlOm = false;
            statement.AddTable(ResultTable, Alias);
            statement.LoadAllFields(false);
            statement.AddSql(sb.ToString());
            statement.SetBaseTable(Alias);
            statement.SetViewTable(Alias);
            AddColumns(statement);

            AddStatement(statement);
            ViewStatement = statement;
        }

        public override void LoadOptions()
        {
            base.LoadOptions();
            RepOps years = AddOptionGroup(YearOption, SLanguage.GetString("Yıl"), false, EditorType.ComboBox);
            int current = BudgetSettings.WorkingYear;
            for (int y = BudgetSettings.YearLow(DateTime.Today.Year - 5); y <= BudgetSettings.YearHigh(2); y++)
                years.AddItem(y, y.ToString(CultureInfo.InvariantCulture));
            years.SelItem(current);
            LoadExtraOptions();
            RepOps quiet = AddOptionGroup(BudgetOptionPolicy.QuietRowOption, SLanguage.GetString("Sıfır satır"), false, EditorType.ComboBox);
            quiet.AddItem(BudgetOptionPolicy.QuietHide, SLanguage.GetString("Gizle"));
            quiet.AddItem(BudgetOptionPolicy.QuietShow, SLanguage.GetString("Göster"));
            quiet.SelItem(BudgetOptionPolicy.QuietHide);
        }

        /// <summary>
        /// Kod Standart şablonu yeni kolon listesiyle kurulur. Şirkette kayıtlı Standart varsa o seçili kalır;
        /// yeni ay/yerleşim kolonlarının görünmesi için Standart bir kez yeniden kaydedilir (kullanıcı şablonları silinmez).
        /// </summary>
        public override void LoadStandartReports()
        {
            base.LoadStandartReports();
            if (DefaultDef != null && DefaultDef.RecID < 0)
                DefaultDef.Explanation = (Title ?? Name) + " — 2026-10-12";
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AddReportSubInformation(SLanguage.GetString("Yıl") + " :", Year.ToString(CultureInfo.InvariantCulture));
        }

        protected int ReadInt(string optionName, int defaultValue)
        {
            object selected = SelectedOpsItem(optionName);
            if (selected == null)
                return defaultValue;
            return int.TryParse(selected.ToString(), out int value) ? value : defaultValue;
        }

        protected string YearStart => "DATEFROMPARTS(" + Year.ToString(CultureInfo.InvariantCulture) + ", 1, 1)";

        protected string YearEnd => "DATEFROMPARTS(" + (Year + 1).ToString(CultureInfo.InvariantCulture) + ", 1, 1)";

        protected static string Months(Func<int, string> item, string separator = ", ")
        {
            return string.Join(separator, Enumerable.Range(1, 12).Select(item));
        }

        protected static string Col(string prefix, int month)
        {
            return prefix + month.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>"B01 DECIMAL(28,2), ..., B12 DECIMAL(28,2)"</summary>
        protected static string MonthDdl(string prefix, string sqlType = "DECIMAL(28,2)")
        {
            return Months(m => Col(prefix, m) + " " + sqlType);
        }

        /// <summary>"SUM(CASE WHEN Mon = 1 THEN expr ELSE 0 END), ..."</summary>
        protected static string MonthPivot(string valueExpr, string monthExpr = "Mon")
        {
            return Months(m => "SUM(CASE WHEN " + monthExpr + " = " + m + " THEN " + valueExpr + " ELSE 0 END)");
        }

        protected static string MonthList(string prefix)
        {
            return Months(m => Col(prefix, m));
        }

        protected static string MonthSum(string prefix)
        {
            return Months(m => "ISNULL(" + Col(prefix, m) + ", 0)", " + ");
        }

        protected static string Lit(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        protected static string Text(string value)
        {
            return "N'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }

        protected static string Caption(string text)
        {
            return SLanguage.GetString(text);
        }

        protected static void AddText(Statement statement, string field, string caption, bool visible = true)
        {
            statement.AddCol(field, Alias, Caption(caption), "", SqlAggregationFunction.None, visible, false, FieldUsage.None);
        }

        protected static void AddNumber(Statement statement, string field, string caption, bool visible = true, FieldUsage usage = FieldUsage.Amount)
        {
            statement.AddCol(field, Alias, Caption(caption), 0, SqlAggregationFunction.None, visible, false, usage);
        }

        protected static void AddMonths(Statement statement, string prefix, string suffix, bool visible = true, FieldUsage usage = FieldUsage.Amount)
        {
            for (int m = 1; m <= 12; m++)
            {
                string caption = Caption(BudgetManagementConsts.MonthName(m)) + (string.IsNullOrEmpty(suffix) ? string.Empty : " " + Caption(suffix));
                statement.AddCol(Col(prefix, m), Alias, caption, 0, SqlAggregationFunction.None, visible, false, usage);
            }
        }

        /// <summary>Satırları VALUES ile #BudgetRpr'a yazan INSERT blokları (SQL Server tek INSERT en çok 1000 satır alır).</summary>
        protected static string InsertValues(string columns, IList<string> rows)
        {
            StringBuilder sb = new StringBuilder();
            for (int start = 0; start < rows.Count; start += 900)
            {
                sb.AppendLine("INSERT INTO " + ResultTable + " (" + columns + ") VALUES");
                sb.AppendLine(string.Join(",\r\n", rows.Skip(start).Take(900)) + ";");
            }
            return sb.ToString();
        }

        /// <summary>Kitap araç çubuğundaki seçenekleri Rapor Seçenekleri paneline ekler. Bayrak WorkbookFeatures ile aynıdır.</summary>
        protected void LoadWorkbookOptions(WorkbookFeatures features)
        {
            bool layout = (features & WorkbookFeatures.Layout) == WorkbookFeatures.Layout;
            bool filters = (features & WorkbookFeatures.RowFilters) == WorkbookFeatures.RowFilters;
            bool balance = (features & WorkbookFeatures.BalanceFilter) == WorkbookFeatures.BalanceFilter;
            bool measures = (features & WorkbookFeatures.Measures) == WorkbookFeatures.Measures;
            bool toggles = (features & WorkbookFeatures.AccountToggles) == WorkbookFeatures.AccountToggles;

            RepOps span = AddOptionGroup(SpanOption, Caption("Dönem"), false, EditorType.ComboBox);
            span.AddItem(0, Caption("Yıllık"));
            span.AddItem(1, Caption("Aylık"));
            span.AddItem(2, Caption("Dönemsel"));
            span.SelItem(1);

            RepOps months = AddOptionGroup("OptionsGroup15", Caption("Dönemsel Aylar"), true, EditorType.CheckBox);
            for (int m = 1; m <= 12; m++)
            {
                RepOps box = months.AddOption(MonthOptionPrefix + m.ToString("00", CultureInfo.InvariantCulture), Caption(BudgetManagementConsts.MonthName(m)), Visibility.Visible);
                box.IsChecked = true;
            }

            if (layout)
            {
                RepOps place = AddOptionGroup(LayoutOption, Caption("Yerleşim"), false, EditorType.ComboBox);
                place.AddItem(0, Caption("Satır"));
                place.AddItem(1, Caption("Sütun"));
                place.SelItem(1);
            }

            if (filters || balance)
            {
                RepOps filter = AddOptionGroup(FilterOption, Caption("Filtre"), true, EditorType.CheckBox);
                if (filters)
                {
                    filter.AddOption("HideIdle", Caption("Boş satır gizle"), Visibility.Visible).IsChecked = true;
                    filter.AddOption("HideZeroBudget", Caption("Bütçesi sıfır gizle"), Visibility.Visible).IsChecked = false;
                    filter.AddOption("HideZeroActual", Caption("Fiili sıfır gizle"), Visibility.Visible).IsChecked = false;
                }
                if (balance)
                    filter.AddOption("HideZeroBalance", Caption("Sıfır bakiye gizle"), Visibility.Visible).IsChecked = false;
            }

            if (toggles)
            {
                RepOps cols = AddOptionGroup(AccountToggleOption, Caption("Kolon"), true, EditorType.CheckBox);
                cols.AddOption("ShowMainGroup", Caption("Ana grup"), Visibility.Visible).IsChecked = true;
                cols.AddOption("ShowCostCenter", Caption("Masraf yeri"), Visibility.Visible).IsChecked = true;
            }

            if (measures)
            {
                RepOps measure = AddOptionGroup(MeasureOption, Caption("Ölçü"), true, EditorType.CheckBox);
                measure.AddOption("ShowAmount", Caption("Tutar"), Visibility.Visible).IsChecked = true;
                measure.AddOption("ShowQuantity", Caption("Miktar"), Visibility.Visible).IsChecked = true;
                measure.AddOption("ShowPrice", Caption("Fiyat"), Visibility.Visible).IsChecked = true;
            }
        }

        protected WorkbookSpan ReportSpan
        {
            get
            {
                int value = ReadInt(SpanOption, 1);
                if (value == 0)
                    return WorkbookSpan.Yearly;
                if (value == 2)
                    return WorkbookSpan.Seasonal;
                return WorkbookSpan.Monthly;
            }
        }

        protected bool ReportBeside => ReadInt(LayoutOption, 1) == 1;

        protected bool ReportHideIdle => IsOpsChecked("HideIdle");
        protected bool ReportHideZeroBudget => IsOpsChecked("HideZeroBudget");
        protected bool ReportHideZeroActual => IsOpsChecked("HideZeroActual");
        protected bool ReportHideZeroBalance => IsOpsChecked("HideZeroBalance");
        protected bool ReportShowMainGroup => IsOpsChecked("ShowMainGroup");
        protected bool ReportShowCostCenter => IsOpsChecked("ShowCostCenter");
        protected bool ReportShowAmount => IsOpsChecked("ShowAmount");
        protected bool ReportShowQuantity => IsOpsChecked("ShowQuantity");
        protected bool ReportShowPrice => IsOpsChecked("ShowPrice");

        /// <summary>Toplama giren aylar: yıllık/aylık 1–12; dönemselde Ocak–son işaretli ay. İşaret yoksa hepsi false.</summary>
        protected bool[] ReportTotalMonths
        {
            get
            {
                if (ReportSpan != WorkbookSpan.Seasonal)
                    return WorkbookMath.AllMonths();
                int last = 0;
                for (int m = 1; m <= 12; m++)
                    if (IsOpsChecked(MonthOptionPrefix + m.ToString("00", CultureInfo.InvariantCulture)))
                        last = m;
                bool[] window = new bool[13];
                for (int m = 1; m <= last; m++)
                    window[m] = true;
                return window;
            }
        }

        /// <summary>Kolonu yazılacak aylar. Yıllıkta boş; dönemselde işaretliler; aylıkta 1–12.</summary>
        protected IEnumerable<int> ReportColumnMonths
        {
            get
            {
                if (ReportSpan == WorkbookSpan.Yearly)
                    return Enumerable.Empty<int>();
                if (ReportSpan == WorkbookSpan.Seasonal)
                    return Enumerable.Range(1, 12).Where(m => IsOpsChecked(MonthOptionPrefix + m.ToString("00", CultureInfo.InvariantCulture)));
                return Enumerable.Range(1, 12);
            }
        }

        protected bool ReportNoMonthSelected => ReportSpan == WorkbookSpan.Seasonal && !ReportColumnMonths.Any();

        protected bool ReportMonthVisible(int month, bool monthlyEnabled = true)
        {
            if (!monthlyEnabled || ReportSpan == WorkbookSpan.Yearly)
                return false;
            if (ReportSpan == WorkbookSpan.Seasonal)
                return ReportColumnMonths.Contains(month);
            return true;
        }

        /// <summary>SQL WHERE için ay filtresi. Dönemselde işaretli aylar; işaret yoksa 1=0.</summary>
        protected string ReportMonthSql(string monthExpr = "s.Mon")
        {
            if (ReportNoMonthSelected)
                return "1 = 0";
            if (ReportSpan != WorkbookSpan.Seasonal)
                return monthExpr + " BETWEEN 1 AND 12";
            return monthExpr + " IN (" + string.Join(", ", ReportColumnMonths) + ")";
        }

        /// <summary>Dağıtım gibi aralık isteyen raporlarda dönemsel min–max; aksi halde 1–12.</summary>
        protected void ReportMonthRange(out int startMonth, out int endMonth)
        {
            startMonth = 1;
            endMonth = 12;
            if (ReportSpan != WorkbookSpan.Seasonal)
                return;
            List<int> months = ReportColumnMonths.ToList();
            if (months.Count == 0)
            {
                startMonth = 0;
                endMonth = 0;
                return;
            }
            startMonth = months.Min();
            endMonth = months.Max();
        }

        protected bool ReportKeep(decimal budget, decimal actual)
        {
            if ((ReportHideIdle || ReportHideZeroBalance) && budget == 0m && actual == 0m)
                return false;
            if (ReportHideZeroBudget && budget == 0m)
                return false;
            if (ReportHideZeroActual && actual == 0m)
                return false;
            return true;
        }

        protected string ReportKeepDeleteSql(string budgetCol = "BudgetTotal", string actualCol = "ActualTotal")
        {
            StringBuilder sb = new StringBuilder();
            if (ReportHideIdle || ReportHideZeroBalance)
                sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(" + budgetCol + ", 0) = 0 AND ISNULL(" + actualCol + ", 0) = 0;");
            if (ReportHideZeroBudget)
                sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(" + budgetCol + ", 0) = 0;");
            if (ReportHideZeroActual)
                sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(" + actualCol + ", 0) = 0;");
            return sb.ToString();
        }

        protected string EmptyResultSql(string createTableSql)
        {
            return createTableSql + Environment.NewLine;
        }

        protected void AppendWorkbookSubInformation(bool showLayout)
        {
            string spanName = ReportSpan == WorkbookSpan.Yearly ? "Yıllık" : ReportSpan == WorkbookSpan.Seasonal ? "Dönemsel" : "Aylık";
            AddReportSubInformation(Caption("Dönem") + " :", Caption(spanName));
            if (ReportSpan == WorkbookSpan.Seasonal)
            {
                if (ReportNoMonthSelected)
                    AddReportSubInformation(Caption("Ay") + " :", Caption("Ay seçilmedi"));
                else
                    AddReportSubInformation(Caption("Aylar") + " :", string.Join(", ", ReportColumnMonths.Select(m => Caption(BudgetManagementConsts.MonthName(m)))));
            }
            if (showLayout)
                AddReportSubInformation(Caption("Yerleşim") + " :", Caption(ReportBeside ? "Sütun" : "Satır"));
        }
    }
}
