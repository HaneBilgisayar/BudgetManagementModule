using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Windows;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using FastReport;
using FastReport.Data;
using FastReport.Format;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;
using FontStyle = System.Drawing.FontStyle;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Bütçe Kapak, Malzeme raporu kabuğunda açılır. Satırlar BudgetReportEngine ile kurulur.
    /// </summary>
    public class EstimatedBudgetCoverRpr : BudgetReportBase
    {
        public const string ReportName = "EstimatedBudgetCoverRpr";
        bool _opening;
        const string IdleOption = "OptionsGroup3";
        const string ValueOption = "OptionsGroup2";
        const string DiffOption = "OptionsGroup16";
        const string RateOption = "OptionsGroup17";

        public EstimatedBudgetCoverRpr(IContainerExtension container)
            : base(container, ReportName, "Bütçe Kapak")
        {
            SaveLayout = false;
        }

        [SupportedOSPlatform("windows")]
        public override void Init()
        {
            InitBegin();
            _opening = true;
            try
            {
                InitStatements(null);
                PaintRows();
            }
            finally
            {
                _opening = false;
            }
            InitEnd();
            EnsureTemplate();
        }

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
            if (SelectedDef == null || SelectedDef.RecID >= 0 || !string.IsNullOrWhiteSpace(SelectedDef.Defination))
                return;
            List<CoverReportTemplate.Field> fields = new List<CoverReportTemplate.Field>();
            foreach (Column column in Columns())
            {
                if (!column.Visible)
                    continue;
                fields.Add(new CoverReportTemplate.Field(column.SqlName, column.Integer, !column.Text && !column.Integer));
            }
            SelectedDef.Defination = CoverReportTemplate.Build(fields, Title, Year, ReportName);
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
                if (text == null || !(text.Parent is DataBand) || string.IsNullOrEmpty(text.Text))
                    continue;
                text.TextColor = System.Drawing.Color.Black;
                text.TextFill = new SolidFill(System.Drawing.Color.Black);
                foreach (object highlight in text.Highlight)
                {
                    HighlightCondition condition = highlight as HighlightCondition;
                    if (condition == null)
                        continue;
                    condition.ApplyTextFill = true;
                    condition.TextFill = new SolidFill(System.Drawing.Color.Black);
                }
                if (text.Text.IndexOf('[') < 0 || text.Text.IndexOf(".Sıra]", StringComparison.Ordinal) >= 0 || text.Text.IndexOf(".Kalem]", StringComparison.Ordinal) >= 0)
                    continue;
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

        [SupportedOSPlatform("windows")]
        public override void AfterCreateDataset()
        {
            base.AfterCreateDataset();
            PaintPrintRows();
        }

        protected override string OrderBy => Quote("Sıra");

        protected override string SelectSql =>
            "SELECT * FROM " + ResultTable + " " + Alias + " WHERE 1 = 1 " + ResultTable + "_SENTEZ_" + Alias + " ORDER BY " + OrderBy + ";";

        protected override void LoadExtraOptions()
        {
            LoadWorkbookOptions(WorkbookFeatures.None);

            RepOps idle = AddOptionGroup(IdleOption, Caption("Bakiye"), false, EditorType.ComboBox);
            idle.AddItem(0, Caption("Hepsi"));
            idle.AddItem(1, Caption("Bakiyeli"));
            idle.SelItem(0);

            RepOps value = AddOptionGroup(ValueOption, Caption("Veri Değerleri"), false, EditorType.ComboBox);
            value.AddItem(3, Caption("Fiili Değerler"));
            value.AddItem(2, Caption("Bütçe Değerler"));
            value.AddItem(1, Caption("Fiili - Bütçe"));
            value.SelItem(1);

            RepOps diff = AddOptionGroup(DiffOption, Caption("Fark"), false, EditorType.ComboBox);
            diff.AddItem(1, Caption("Evet"));
            diff.AddItem(0, Caption("Hayır"));
            diff.SelItem(1);

            RepOps rate = AddOptionGroup(RateOption, Caption("Oran"), false, EditorType.ComboBox);
            rate.AddItem(1, Caption("Evet"));
            rate.AddItem(0, Caption("Hayır"));
            rate.SelItem(1);
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AppendWorkbookSubInformation(false);
            AddReportSubInformation(Caption("Fiili") + " :", Caption(ValueCaption()));
            if (ValueMode == 1)
            {
                AddReportSubInformation(Caption("Fark") + " :", Caption(ShowDiff ? "Evet" : "Hayır"));
                AddReportSubInformation(Caption("Oran") + " :", Caption(ShowRate ? "Evet" : "Hayır"));
            }
            AddReportSubInformation(Caption("Bakiye") + " :", Caption(HideIdle ? "Bakiyeli" : "Hepsi"));
        }

        protected override bool UsesActual => ValueMode != 2;

        protected override string BuildSql()
        {
            if (_opening || ActualBlocked)
                return SchemaSql(null);
            return SchemaSql(RunTable());
        }

        string SchemaSql(DataTable table)
        {
            List<Column> columns = Columns();
            StringBuilder sb = new StringBuilder();
            sb.Append("CREATE TABLE ").Append(ResultTable).Append(" (");
            sb.Append(string.Join(", ", columns.Select(column => Quote(column.SqlName) + " " + column.SqlType)));
            sb.AppendLine(");");
            if (table == null)
                return sb.ToString();
            List<string> rows = new List<string>();
            foreach (DataRow row in table.Rows)
                rows.Add(ValueRow(row, columns));
            if (rows.Count > 0)
                sb.Append(InsertValues(string.Join(", ", columns.Select(column => Quote(column.SqlName))), rows));
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            foreach (Column column in Columns())
            {
                if (column.Text)
                    AddText(statement, column.SqlName, column.SqlName, column.Visible);
                else if (column.Integer)
                    AddNumber(statement, column.SqlName, column.SqlName, column.Visible, FieldUsage.Integer);
                else if (column.Rate)
                    AddNumber(statement, column.SqlName, column.SqlName, column.Visible, FieldUsage.Amount);
                else
                    AddNumber(statement, column.SqlName, column.SqlName, column.Visible);
            }
        }

        DataTable RunTable()
        {
            int mode = ValueMode;
            UsedReportSeed.Ensure(ActiveCompanyId, BudgetDb.UserId);
            BudgetReportRunResult result = BudgetReportEngine.Run(new BudgetReportRunOptions
            {
                CompanyId = ActiveCompanyId,
                Year = Year,
                ReportCode = EstimatedBudgetService.CoverCode,
                IncludeActual = mode != 2,
                Reload = true,
                ShowAccount = false,
                ShowCostCenter = false,
                GroupByReportCard = false
            });
            if (!string.IsNullOrEmpty(result.Error))
                throw new InvalidOperationException(result.Error);

            bool[] selected = new bool[13];
            for (int month = 1; month <= 12; month++)
                selected[month] = IsOpsChecked(MonthOptionPrefix + month.ToString("00", CultureInfo.InvariantCulture));
            return BudgetReportOptionGrid.Build(result.Rows, new BudgetReportOptionState
            {
                ValueMode = mode,
                HideUnbudgeted = HideIdle,
                HideQuietRows = HideIdle,
                Period = PeriodName,
                MonthSelected = selected,
                HasActual = mode != 2,
                ShowCostCenter = false
            });
        }

        int ValueMode
        {
            get
            {
                int mode = ReadInt(ValueOption, 1);
                return mode < 1 || mode > 3 ? 1 : mode;
            }
        }

        bool HideIdle => ReadInt(IdleOption, 0) == 1;
        bool ShowDiff => ValueMode == 1 && ReadInt(DiffOption, 1) == 1;
        bool ShowRate => ValueMode == 1 && ReadInt(RateOption, 1) == 1;

        string PeriodName
        {
            get
            {
                if (ReportSpan == WorkbookSpan.Yearly)
                    return "Yıllık";
                if (ReportSpan == WorkbookSpan.Seasonal)
                    return "Dönemsel";
                return "Aylık";
            }
        }

        string ValueCaption()
        {
            if (ValueMode == 2)
                return "Bütçe Değerler";
            if (ValueMode == 3)
                return "Fiili Değerler";
            return "Fiili - Bütçe";
        }

        List<Column> Columns()
        {
            HashSet<int> shown = new HashSet<int>(ReportColumnMonths);
            List<Column> columns = new List<Column>
            {
                new Column("Sira", "Sıra", "INT", false, true),
                new Column("Label", "Kalem", "NVARCHAR(200)", true, false),
                new Column("LineCode", "Satır Kodu", "NVARCHAR(40)", true, false, false),
                new Column("Grup", "Grup", "NVARCHAR(20)", true, false, false)
            };
            for (int month = 1; month <= 12; month++)
            {
                bool on = shown.Contains(month);
                columns.Add(Amount("M" + month, on && ValueMode != 3));
                columns.Add(Amount("A" + month, on && ValueMode != 2));
                columns.Add(Amount("D" + month, on && ShowDiff));
                columns.Add(Rate("S" + month, on && ShowRate));
            }
            columns.Add(Amount("Total", ValueMode != 3));
            columns.Add(Amount("ActualTotal", ValueMode != 2));
            columns.Add(Amount("DiffTotal", ShowDiff));
            columns.Add(Rate("SapmaTotal", ShowRate));
            return columns;
        }

        static Column Amount(string field, bool visible)
        {
            return new Column(field, StableName(field), "DECIMAL(28,4)", false, false, visible);
        }

        static Column Rate(string field, bool visible)
        {
            return new Column(field, StableName(field), "DECIMAL(28,4)", false, false, visible, true);
        }

        static string StableName(string field)
        {
            return BudgetReportOptionGrid.Caption(field, 1, "Aylık");
        }

        static string Quote(string name)
        {
            return "[" + (name ?? string.Empty).Replace("]", "]]") + "]";
        }

        void PaintRows()
        {
            if (DefaultFormatConditionValues == null)
                DefaultFormatConditionValues = new List<FormatConditionBase>();
            else
                DefaultFormatConditionValues.Clear();
            foreach (RowPaint paint in RowPaints)
                AddGroup(paint);
        }

        void AddGroup(RowPaint paint)
        {
            Format format = new Format
            {
                Background = BrushOf(paint.Back),
                FontWeight = paint.Bold ? FontWeights.Bold : FontWeights.Normal
            };
            DefaultFormatConditionValues.Add(new FormatCondition
            {
                ApplyToRow = true,
                FieldName = "Grup",
                ValueRule = ConditionRule.Equal,
                Value1 = paint.Tone,
                Format = format
            });
        }

        [SupportedOSPlatform("windows")]
        void PaintPrintRows()
        {
            if (fsReport == null)
                return;
            foreach (object item in fsReport.AllObjects)
            {
                TextObject text = item as TextObject;
                if (text == null || !(text.Parent is DataBand) || text.Text == null || text.Text.IndexOf('[') < 0)
                    continue;
                foreach (RowPaint paint in RowPaints)
                    EnsureHighlight(text, paint);
            }
        }

        [SupportedOSPlatform("windows")]
        static void EnsureHighlight(TextObject text, RowPaint paint)
        {
            string expression = "[" + ReportName + ".Grup] == \"" + paint.Tone + "\"";
            foreach (object item in text.Highlight)
            {
                HighlightCondition existing = item as HighlightCondition;
                if (existing != null && existing.Expression == expression)
                    return;
            }
            HighlightCondition condition = new HighlightCondition
            {
                Expression = expression,
                ApplyFill = true,
                Fill = new SolidFill(DrawingColor(paint.Back)),
                ApplyTextFill = true,
                TextFill = new SolidFill(System.Drawing.Color.Black)
            };
            if (!string.IsNullOrEmpty(paint.Fore))
            {
                condition.ApplyTextFill = true;
                condition.TextFill = new SolidFill(DrawingColor(paint.Fore));
            }
            if (paint.Bold)
            {
                condition.ApplyFont = true;
                System.Drawing.Font font = text.Font;
                float size = font != null && font.Size > 0f ? font.Size : 8f;
                condition.Font = new System.Drawing.Font(font != null ? font.FontFamily : System.Drawing.FontFamily.GenericSansSerif, size, FontStyle.Bold);
            }
            text.Highlight.Add(condition);
        }

        static readonly RowPaint[] RowPaints =
        {
            new RowPaint("Gelir", "#DCFCE7", null, false),
            new RowPaint("GelirBaslik", "#86EFAC", null, true),
            new RowPaint("Gider", "#FFEDD5", null, false),
            new RowPaint("GiderBaslik", "#FDBA74", null, true),
            new RowPaint("Toplam", "#93C5FD", null, true),
            new RowPaint("Sonuc", "#E0E7FF", null, false),
            new RowPaint("Ust", "#E2E8F0", null, false)
        };

        static System.Windows.Media.Brush BrushOf(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        [SupportedOSPlatform("windows")]
        static System.Drawing.Color DrawingColor(string hex)
        {
            return System.Drawing.Color.FromArgb(
                Convert.ToInt32(hex.Substring(1, 2), 16),
                Convert.ToInt32(hex.Substring(3, 2), 16),
                Convert.ToInt32(hex.Substring(5, 2), 16));
        }

        sealed class RowPaint
        {
            public RowPaint(string tone, string back, string fore, bool bold)
            {
                Tone = tone;
                Back = back;
                Fore = fore;
                Bold = bold;
            }

            public string Tone { get; }
            public string Back { get; }
            public string Fore { get; }
            public bool Bold { get; }
        }

        static string ValueRow(DataRow row, List<Column> columns)
        {
            StringBuilder sb = new StringBuilder("(");
            for (int index = 0; index < columns.Count; index++)
            {
                if (index > 0)
                    sb.Append(", ");
                sb.Append(SqlValue(row, columns[index]));
            }
            sb.Append(")");
            return sb.ToString();
        }

        static string SqlValue(DataRow row, Column column)
        {
            if (!row.Table.Columns.Contains(column.Field) || row.IsNull(column.Field))
                return "NULL";
            if (column.Rate)
                return RateSql(row, column.Field);
            if (column.Integer)
                return Convert.ToInt32(row[column.Field], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            if (column.Text)
                return Text(Convert.ToString(row[column.Field], CultureInfo.InvariantCulture));
            return Lit(Convert.ToDecimal(row[column.Field], CultureInfo.InvariantCulture));
        }

        static string RateSql(DataRow row, string field)
        {
            string budgetField = field == "SapmaTotal" ? "Total" : "M" + field.Substring(1);
            string actualField = field == "SapmaTotal" ? "ActualTotal" : "A" + field.Substring(1);
            if (!row.Table.Columns.Contains(budgetField) || row.IsNull(budgetField))
                return "NULL";
            decimal budget = Convert.ToDecimal(row[budgetField], CultureInfo.InvariantCulture);
            if (budget == 0m)
                return "NULL";
            decimal actual = 0m;
            if (row.Table.Columns.Contains(actualField) && !row.IsNull(actualField))
                actual = Convert.ToDecimal(row[actualField], CultureInfo.InvariantCulture);
            return Lit((actual - budget) / budget * 100m);
        }

        sealed class Column
        {
            public Column(string field, string sqlName, string sqlType, bool text, bool integer, bool visible = true, bool rate = false)
            {
                Field = field;
                SqlName = sqlName;
                SqlType = sqlType;
                Text = text;
                Integer = integer;
                Visible = visible;
                Rate = rate;
            }

            public string Field { get; }
            public string SqlName { get; }
            public string SqlType { get; }
            public bool Text { get; }
            public bool Integer { get; }
            public bool Visible { get; }
            public bool Rate { get; }
        }
    }
}
