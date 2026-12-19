using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gelir Tablosu Bütçe Fiili. Liste Seçenekleri Bütçe Kapak kabuğundadır. Yenile fişi okur.</summary>
    public sealed class RevenueBudgetActualPM : BudgetReportScreenPMBase
    {
        const string GridName = "gridRevenueBudgetActual";

        RevenueBudgetActualEngine.Source _source = new RevenueBudgetActualEngine.Source();
        RevenueBudgetActualEngine.Page _page = new RevenueBudgetActualEngine.Page();

        RevenueBudgetActualPolicy Options => Policy as RevenueBudgetActualPolicy;
        protected override string YearOptionName => RevenueBudgetActualPolicy.YearOption;

        public string PathText => RevenueBudgetActualEngine.Path;
        public string Banner { get; private set; } = BudgetTitle.Words(RevenueBudgetActualEngine.BannerTitle);

        string _helpText = "";
        string _statusText = "";
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public RevenueBudgetActualPM(IContainerExtension container) : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            PmTitle = Text(RevenueBudgetActualEngine.Menu);
            RefreshBanner();
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3991, "RevenueBudgetActualRefreshCommand", SLanguage.GetString("Yenile"), p => LoadReport(), null);
            CmdList.AddCmd(3992, "RevenueBudgetActualExcelCommand", SLanguage.GetString("Excel'e aktar"), p => ExportExcel(), null);
            CmdList.AddCmd(3993, "RevenueBudgetActualHelpCommand", SLanguage.GetString("Açıklama"), p => ShowHelp(), null);
        }

        protected override void AfterViewLoaded()
        {
            ApplyAllMonths();
        }

        protected override BudgetOptionPolicy CreatePolicy()
        {
            return new RevenueBudgetActualPolicy(_container);
        }

        protected override void LoadReport()
        {
            RefreshBanner();
            if (!PrepareActuals())
            {
                _source = new RevenueBudgetActualEngine.Source { Note = Text(ActualSnapshot.EmptyText) };
                PresentReport();
                return;
            }
            try
            {
                _source = RevenueBudgetActualEngine.Load(BudgetDb.CompanyId, Year);
            }
            catch (Exception ex)
            {
                _source = new RevenueBudgetActualEngine.Source { Note = ex.Message };
                PresentReport();
                StatusText = ReadFailure(ex);
                return;
            }
            PresentReport();
        }

        protected override void PresentReport()
        {
            _page = RevenueBudgetActualEngine.Present(_source, ReadOptions(), Year);
            _helpText = _page.Info ?? "";
            bool trouble = _source != null && (!string.IsNullOrEmpty(_source.Note) || !string.IsNullOrEmpty(_source.SideNote));
            StatusText = trouble ? _helpText : "";
            Bind();
        }

        RevenueBudgetActualEngine.Options ReadOptions()
        {
            RevenueBudgetActualEngine.Options options = new RevenueBudgetActualEngine.Options();
            if (Options == null)
                return options;
            options.Period = Options.ReadString(RevenueBudgetActualPolicy.PeriodOption, "Yıllık");
            options.Months = Options.ReadMonths();
            options.HideIdle = Options.ReadInt(RevenueBudgetActualPolicy.HideOption, 1) == 1;
            options.ByGroup = Options.ReadInt(RevenueBudgetActualPolicy.LayoutOption, 1) == 1;
            return options;
        }

        void ApplyAllMonths()
        {
            if (Options == null)
                return;
            OptionGuard = true;
            Options.SelectAllMonths();
            OptionGuard = false;
            DependencyObject root = ActiveViewControl as DependencyObject;
            if (root == null)
                return;
            root.Dispatcher.BeginInvoke(new Action(() => PushMonthChecks(root)), DispatcherPriority.ContextIdle);
        }

        void PushMonthChecks(DependencyObject root)
        {
            RepOps months = Options?.FindOption(RevenueBudgetActualPolicy.MonthGroup);
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            OptionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            OptionGuard = false;
            MonthOptionMark.Apply(root, months, all);
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null || _page.Columns == null)
                return;
            DataTable table = new DataTable();
            table.Columns.Add("Look");
            foreach (RevenueBudgetActualEngine.Column column in _page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
            }
            foreach (RevenueBudgetActualEngine.Line line in _page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                foreach (RevenueBudgetActualEngine.Column column in _page.Columns)
                {
                    string value;
                    row[column.Field] = line.Values != null && line.Values.TryGetValue(column.Field, out value) ? value : "";
                }
                table.Rows.Add(row);
            }
            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                TableView view = grid.View as TableView;
                if (view != null)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.AutoWidth = false;
                    view.AlternationCount = 0;
                    PaintRows(view);
                }
                foreach (RevenueBudgetActualEngine.Column column in _page.Columns)
                {
                    grid.Columns.Add(new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        CellStyle = Cell(column.Text)
                    });
                }
                grid.Columns.Add(new GridColumn { FieldName = "Look", Visible = false, ShowInColumnChooser = false });
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static Style Cell(bool text)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, text ? HorizontalAlignment.Left : HorizontalAlignment.Right));
            return style;
        }

        static void PaintRows(TableView view)
        {
            view.FormatConditions.Clear();
            Paint(view, "Meta", "#BBF7D0", "#111827", false);
            Paint(view, "MetaOver", "#FECACA", "#111827", false);
            Paint(view, "HeaderIncome", "#166534", "#FFFFFF", true);
            Paint(view, "LineIncome", "#DCFCE7", "#111827", false);
            Paint(view, "TotalIncome", "#14532D", "#FFFFFF", true);
            Paint(view, "HeaderExpense", "#9F1239", "#FFFFFF", true);
            Paint(view, "LineExpense", "#FCE7F3", "#111827", false);
            Paint(view, "TotalExpense", "#881337", "#FFFFFF", true);
            Paint(view, "Profit", "#1E3A5F", "#FFFFFF", true);
            Paint(view, "Price", "#FEF08A", "#1E293B", true);
        }

        static void Paint(TableView view, string look, string back, string fore, bool bold)
        {
            view.FormatConditions.Add(new FormatCondition
            {
                ApplyToRow = true,
                FieldName = "Look",
                ValueRule = ConditionRule.Equal,
                Value1 = look,
                Format = new Format
                {
                    Background = Brush(back),
                    Foreground = Brush(fore),
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal
                }
            });
        }

        protected override void RefreshBanner()
        {
            Banner = BudgetTitle.Words(RevenueBudgetActualEngine.BannerTitle + " " + Year.ToString(CultureInfo.InvariantCulture));
            OnPropertyChanged(nameof(Banner));
        }

        static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        void ExportExcel()
        {
            if (_page.Lines == null || _page.Lines.Count == 0 || _page.Columns == null || _page.Columns.Count == 0)
            {
                Warn(SLanguage.GetString("Aktarılacak satır yok."));
                return;
            }
            string path = ExcelWrite.Prepare("Gelir Tablosu Bütçe Fiili " + Year.ToString(CultureInfo.InvariantCulture));
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet ws = book.Worksheets.Add("Karşılaştırma");
                int width = _page.Columns.Count;
                if (width > 1)
                    ws.Range(1, 1, 1, width).Merge();
                IXLCell title = ws.Cell(1, 1);
                title.DataType = XLDataType.Text;
                title.SetValue(Banner ?? RevenueBudgetActualEngine.Menu);
                title.Style.Font.Bold = true;
                title.Style.Font.FontSize = 16;
                title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                for (int c = 0; c < width; c++)
                {
                    IXLCell header = ws.Cell(2, c + 1);
                    header.DataType = XLDataType.Text;
                    header.SetValue(_page.Columns[c].Caption ?? "");
                    header.Style.Font.Bold = true;
                    header.Style.Font.FontColor = XLColor.White;
                    header.Style.Fill.PatternType = XLFillPatternValues.Solid;
                    header.Style.Fill.BackgroundColor = XLColor.FromHtml("#16A34A");
                }
                int rowNo = 3;
                foreach (RevenueBudgetActualEngine.Line line in _page.Lines)
                {
                    string fill = FillOf(line.Look);
                    bool light = fill == "#BBF7D0" || fill == "#FECACA" || fill == "#DCFCE7" || fill == "#FCE7F3" || fill == "#FEF08A";
                    for (int c = 0; c < width; c++)
                    {
                        RevenueBudgetActualEngine.Column column = _page.Columns[c];
                        IXLCell cell = ws.Cell(rowNo, c + 1);
                        WriteExcelValue(cell, line, column);
                        if (fill != null)
                        {
                            cell.Style.Fill.PatternType = XLFillPatternValues.Solid;
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
                            if (!light)
                                cell.Style.Font.FontColor = XLColor.White;
                        }
                        if (line.Bold)
                            cell.Style.Font.Bold = true;
                    }
                    rowNo++;
                }
                ws.SheetView.FreezeRows(2);
                ws.SheetView.FreezeColumns(4);
                ws.Columns().AdjustToContents();
                ReportStamp.Save(book, path);
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        static void WriteExcelValue(IXLCell cell, RevenueBudgetActualEngine.Line line, RevenueBudgetActualEngine.Column column)
        {
            decimal number;
            if (column != null && !column.Text && line.Numbers != null && line.Numbers.TryGetValue(column.Field, out number))
            {
                cell.DataType = XLDataType.Number;
                cell.SetValue((double)number);
                if (column.Field == "TS")
                    cell.Style.NumberFormat.Format = "0.0%";
                else if (line.Format == "Qty" || line.Format == "Fx")
                    cell.Style.NumberFormat.Format = "#,##0.000";
                else if (line.Format == "Rate")
                    cell.Style.NumberFormat.Format = "#,##0.00";
                else
                    cell.Style.NumberFormat.NumberFormatId = 7;
                return;
            }
            string text;
            if (line.Values != null && column != null && line.Values.TryGetValue(column.Field, out text) && !string.IsNullOrEmpty(text))
            {
                cell.DataType = XLDataType.Text;
                cell.SetValue(text);
            }
        }

        static string FillOf(string look)
        {
            if (look == "Meta")
                return "#BBF7D0";
            if (look == "MetaOver")
                return "#FECACA";
            if (look == "HeaderIncome")
                return "#166534";
            if (look == "LineIncome")
                return "#DCFCE7";
            if (look == "TotalIncome")
                return "#14532D";
            if (look == "HeaderExpense")
                return "#9F1239";
            if (look == "LineExpense")
                return "#FCE7F3";
            if (look == "TotalExpense")
                return "#881337";
            if (look == "Profit")
                return "#1E3A5F";
            if (look == "Price")
                return "#FEF08A";
            return null;
        }

        void ShowHelp()
        {
            string body = string.IsNullOrWhiteSpace(_helpText) ? "" : _helpText.Trim();
            new Window
            {
                Title = RevenueBudgetActualEngine.Menu,
                Width = 720,
                Height = 420,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer
                {
                    Content = new TextBlock
                    {
                        Margin = new Thickness(16),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 14,
                        Text = body
                    }
                }
            }.ShowDialog();
        }
    }
}
