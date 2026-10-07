using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Bütçe raporlarının ortak tabanı: yıl seçeneği, #BudgetRpr geçici tablosu ve ay kolonu yardımcıları.
    /// SQL yalnızca SQL Server (T-SQL) içindir.
    /// </summary>
    public abstract class BudgetReportBase : ReportBase
    {
        protected const string YearOption = "OptionsGroup1";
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

        protected virtual void LoadExtraOptions()
        {
        }

        public override void InitStatements(object prm)
        {
            Year = ReadInt(YearOption, DateTime.Today.Year);
            LoadReportSubInformation();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SET NOCOUNT ON;");
            sb.AppendLine("IF OBJECT_ID('tempdb.." + ResultTable + "') IS NOT NULL DROP TABLE " + ResultTable + ";");
            sb.AppendLine(BuildSql());
            sb.AppendLine("SELECT * FROM " + ResultTable + " ORDER BY " + OrderBy + ";");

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
            int current = DateTime.Today.Year;
            for (int y = current - 5; y <= current + 2; y++)
                years.AddItem(y, y.ToString(CultureInfo.InvariantCulture));
            years.SelItem(current);
            LoadExtraOptions();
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
    }
}
