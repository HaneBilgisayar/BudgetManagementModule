using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using ClosedXML.Excel;
using Microsoft.Win32;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Cari hesap tonaj karşılaştırması. Liste Seçenekleri Bütçe Kapak kabuğundadır. Yenile fişi okur.</summary>
    public sealed class CustomerTonnageComparePM : BudgetPMBase
    {
        const string GridName = "gridCustomerTonnageCompare";

        CustomerTonnageComparePolicy _policy;
        CustomerTonnageCompareEngine.Source _source = new CustomerTonnageCompareEngine.Source();
        CustomerTonnageCompareEngine.Page _page = new CustomerTonnageCompareEngine.Page();
        DataTable _sheet;
        bool _optionGuard;
        bool _statusGuard;
        string _error;

        public ReportBase ActivePolicy => _policy;
        public string PathText => CustomerTonnageCompareEngine.Path;
        public string Banner { get; private set; } = CustomerTonnageCompareEngine.Menu;

        string _helpText = "";
        string _statusText = "";
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public CustomerTonnageComparePM(IContainerExtension container) : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            PmTitle = Text(CustomerTonnageCompareEngine.Menu);
            RefreshBanner();
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3985, "CustomerTonnageRefreshCommand", SLanguage.GetString("Yenile"), p => Load(), null);
            CmdList.AddCmd(3986, "CustomerTonnageExcelCommand", SLanguage.GetString("Excel'e aktar"), p => ExportExcel(), null);
            CmdList.AddCmd(3987, "CustomerTonnageHelpCommand", SLanguage.GetString("Açıklama"), p => ShowHelp(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                if (_policy != null)
                    _policy.OptionsPanelExpanded = true;
            }
            Load();
            if (WantsAllMonths(Period()))
                ApplyAllMonths();
        }

        protected override void OnYearChanged()
        {
            if (ActiveViewControl != null)
                Load();
        }

        void EnsurePolicy()
        {
            if (_policy != null)
                return;
            _policy = new CustomerTonnageComparePolicy(_container);
            _policy.LoadOptions();
            HashSet<RepOps> hooked = new HashSet<RepOps>();
            _policy.VisitAllOptions(ops =>
            {
                if (ops == null || !hooked.Add(ops))
                    return;
                ops.PropertyChanged += Option_PropertyChanged;
            });
            OnPropertyChanged(nameof(ActivePolicy));
        }

        void Option_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_optionGuard || ActiveViewControl == null)
                return;
            if (e.PropertyName != "selectedItem" && e.PropertyName != "IsChecked" && e.PropertyName != "selindex")
                return;
            RepOps ops = sender as RepOps;
            if (ops != null && string.Equals(ops.Name, CustomerTonnageComparePolicy.PeriodOption, StringComparison.OrdinalIgnoreCase))
            {
                if (WantsAllMonths(Period()))
                    ApplyAllMonths();
            }
            Present();
        }

        void Load()
        {
            RefreshBanner();
            _error = null;
            if (!PrepareActuals())
            {
                _source = new CustomerTonnageCompareEngine.Source { Year = Year, PriorYear = Year - 1, Archive = true };
                _error = Text(ActualSnapshot.EmptyText);
                Present();
                return;
            }
            try
            {
                _source = CustomerTonnageCompareEngine.Load(BudgetDb.CompanyId, Year);
            }
            catch (Exception ex)
            {
                _source = new CustomerTonnageCompareEngine.Source { Year = Year, PriorYear = Year - 1, Archive = true };
                _error = ReadFailure(ex);
            }
            Present();
        }

        void Present()
        {
            _page = CustomerTonnageCompareEngine.Present(_source, ReadOptions());
            _helpText = string.IsNullOrEmpty(_error) ? (_page.Info ?? "") : _error;
            StatusText = string.IsNullOrEmpty(_error) ? "" : _error;
            Bind();
        }

        CustomerTonnageCompareEngine.Options ReadOptions()
        {
            CustomerTonnageCompareEngine.Options options = new CustomerTonnageCompareEngine.Options();
            if (_policy == null)
                return options;
            options.Period = _policy.ReadString(CustomerTonnageComparePolicy.PeriodOption, "Aylık");
            options.Months = _policy.ReadMonths();
            options.Tonaj = _policy.ReadInt(CustomerTonnageComparePolicy.TonajOption, 1) == 1;
            options.Amount = _policy.ReadInt(CustomerTonnageComparePolicy.AmountOption, 0) == 1;
            options.Price = _policy.ReadInt(CustomerTonnageComparePolicy.PriceOption, 0) == 1;
            options.Matched = _policy.ReadChecked(CustomerTonnageComparePolicy.MatchedOption, true);
            options.PriorOnly = _policy.ReadChecked(CustomerTonnageComparePolicy.PriorOnlyOption, true);
            options.CurrentOnly = _policy.ReadChecked(CustomerTonnageComparePolicy.CurrentOnlyOption, true);
            options.ReportStatus = _policy.ReadInt(CustomerTonnageComparePolicy.ReportStatusOption, AccountReportStatus.All);
            return options;
        }

        string Period()
        {
            return _policy == null ? "Aylık" : _policy.ReadString(CustomerTonnageComparePolicy.PeriodOption, "Aylık");
        }

        static bool WantsAllMonths(string period)
        {
            return string.Equals(period, "Aylık", StringComparison.CurrentCultureIgnoreCase)
                || string.Equals(period, "Dönemsel", StringComparison.CurrentCultureIgnoreCase);
        }

        void ApplyAllMonths()
        {
            if (_policy == null)
                return;
            _optionGuard = true;
            _policy.SelectAllMonths();
            _optionGuard = false;
            DependencyObject root = ActiveViewControl as DependencyObject;
            if (root == null)
                return;
            MonthOptionMark.Later(root, () => PushMonthChecks(root));
        }

        void PushMonthChecks(DependencyObject root)
        {
            RepOps months = _policy?.FindOption(CustomerTonnageComparePolicy.MonthGroup);
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            _optionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            _optionGuard = false;
            MonthOptionMark.Push(root, months, all);
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null || _page.Columns == null)
                return;
            DataTable table = new DataTable();
            _sheet = table;
            table.Columns.Add("Look");
            foreach (CustomerTonnageCompareEngine.Column column in _page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
            }
            foreach (CustomerTonnageCompareEngine.Line line in _page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                foreach (CustomerTonnageCompareEngine.Column column in _page.Columns)
                {
                    string value;
                    row[column.Field] = line.Values != null && line.Values.TryGetValue(column.Field, out value) ? value : "";
                }
                table.Rows.Add(row);
            }
            _statusGuard = true;
            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                TableView view = grid.View as TableView;
                if (view != null)
                {
                    view.AllowEditing = true;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Cell;
                    view.AutoWidth = false;
                    view.AlternationCount = 0;
                    view.ShowingEditor -= OnStatusShowingEditor;
                    view.ShowingEditor += OnStatusShowingEditor;
                    view.CellValueChanged -= OnStatusChanged;
                    view.CellValueChanged += OnStatusChanged;
                    PaintRows(view);
                }
                foreach (CustomerTonnageCompareEngine.Column column in _page.Columns)
                {
                    GridColumn gridColumn = new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        CellStyle = Cell(column.Field == "Durum" || column.Field == "Kod" || column.Field == "Ad" || column.Field == "Deger")
                    };
                    if (column.Field == "Durum")
                        ContractStatusGrid.Open(gridColumn);
                    grid.Columns.Add(gridColumn);
                }
                grid.Columns.Add(new GridColumn { FieldName = "Look", Visible = false, ShowInColumnChooser = false });
                BudgetGridMenu.Bind(grid, table.DefaultView);
                ContractStatusGrid.KeepOpen(grid, "Durum");
            }
            finally
            {
                grid.EndDataUpdate();
                _statusGuard = false;
            }
        }

        void OnStatusShowingEditor(object sender, ShowingEditorEventArgs e)
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            DataRow row = ContractStatusGrid.Row(grid, e.RowHandle);
            string look = ContractStatusGrid.Cell(row, "Look");
            e.Cancel = e.Column == null
                || e.Column.FieldName != "Durum"
                || look == "Section"
                || look.StartsWith("Total", StringComparison.Ordinal)
                || !AccountReportStatus.CanEdit(ContractStatusGrid.Cell(row, "Kod"));
        }

        void OnStatusChanged(object sender, CellValueChangedEventArgs e)
        {
            if (_statusGuard || e.Column == null || e.Column.FieldName != "Durum")
                return;
            GridControl grid = FCtrl<GridControl>(GridName);
            DataRow row = ContractStatusGrid.Row(grid, e.RowHandle);
            string account = ContractStatusGrid.Cell(row, "Kod");
            string status = Convert.ToString(e.Value);
            string error = AccountReportStatus.Save(BudgetDb.CompanyId, account, status);
            if (error != null)
            {
                Warn(error);
                Present();
                return;
            }
            int code = AccountReportStatus.Code(status);
            if (_source?.Facts != null)
            {
                foreach (CustomerTonnageCompareEngine.Fact fact in _source.Facts)
                {
                    if (fact != null && string.Equals((fact.Code ?? "").Trim(), account, StringComparison.OrdinalIgnoreCase))
                        fact.ContractStatus = code;
                }
            }
            Present();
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
            Paint(view, "Tonaj", "#D1FAE5", false);
            Paint(view, "Tutar", "#DBEAFE", false);
            Paint(view, "Fiyat", "#FEF3C7", false);
            Paint(view, "TotalTonaj", "#6EE7B7", true);
            Paint(view, "TotalTutar", "#93C5FD", true);
            Paint(view, "TotalFiyat", "#FCD34D", true);
            Paint(view, "Section", "#FFEDD5", true);
        }

        static void Paint(TableView view, string look, string color, bool bold)
        {
            view.FormatConditions.Add(new FormatCondition
            {
                ApplyToRow = true,
                FieldName = "Look",
                ValueRule = ConditionRule.Equal,
                Value1 = look,
                Format = new Format
                {
                    Background = Brush(color),
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal
                }
            });
        }

        void RefreshBanner()
        {
            int prior = Year - 1;
            Banner = BudgetTitle.Words(CustomerTonnageCompareEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture) + " - " + prior.ToString(CultureInfo.InvariantCulture));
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
            if (_sheet == null || _sheet.Rows.Count == 0 || _page.Columns == null || _page.Columns.Count == 0)
            {
                Warn(SLanguage.GetString("Aktarılacak veri yok."));
                return;
            }
            string name = Banner;
            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, ' ');
            using (XLWorkbook wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.Worksheets.Add("Rapor");
                int width = _page.Columns.Count;
                if (width > 1)
                    ws.Range(1, 1, 1, width).Merge();
                IXLCell title = ws.Cell(1, 1);
                title.DataType = XLDataType.Text;
                title.SetValue(Banner ?? "");
                title.Style.Font.Bold = true;
                title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                int col = 1;
                foreach (CustomerTonnageCompareEngine.Column column in _page.Columns)
                {
                    IXLCell header = ws.Cell(2, col);
                    header.DataType = XLDataType.Text;
                    header.SetValue(ExcelCaption(column));
                    header.Style.Font.Bold = true;
                    col++;
                }
                int rowIndex = 3;
                foreach (CustomerTonnageCompareEngine.Line line in _page.Lines)
                {
                    string look = line.Look ?? "";
                    string fill = FillOf(look);
                    col = 1;
                    foreach (CustomerTonnageCompareEngine.Column column in _page.Columns)
                    {
                        IXLCell cell = ws.Cell(rowIndex, col);
                        WriteCell(cell, line, column.Field);
                        if (fill != null)
                        {
                            cell.Style.Fill.PatternType = XLFillPatternValues.Solid;
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
                        }
                        if (look.StartsWith("Total", StringComparison.Ordinal) || look == "Section")
                            cell.Style.Font.Bold = true;
                        col++;
                    }
                    rowIndex++;
                }
                ws.SheetView.FreezeRows(2);
                ws.Columns().AdjustToContents();
                ExcelWrite.Open(wb, name.Trim() + ".xlsx");
            }
        }

        string ExcelCaption(CustomerTonnageCompareEngine.Column column)
        {
            string field = column.Field ?? "";
            if (field == "Durum" || field == "Kod" || field == "Ad" || field == "Deger" || field.Length < 2)
                return column.Caption ?? "";
            char side = field[field.Length - 1];
            string label;
            if (field[0] == 'T')
                label = "Toplam";
            else if (int.TryParse(field.Substring(1, field.Length - 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int month) && month >= 1 && month <= 12)
                label = BudgetManagementConsts.MonthName(month);
            else
                return column.Caption ?? "";
            int prior = Year - 1;
            if (side == 'C')
                return Year.ToString(CultureInfo.InvariantCulture) + "-" + label;
            if (side == 'P')
                return prior.ToString(CultureInfo.InvariantCulture) + "-" + label;
            if (side == 'D')
                return label + " Fark";
            return label + " %";
        }

        static void WriteCell(IXLCell cell, CustomerTonnageCompareEngine.Line line, string field)
        {
            string text = "";
            if (line.Values != null)
                line.Values.TryGetValue(field ?? "", out text);
            decimal? number = null;
            if (line.Numbers != null && !string.IsNullOrEmpty(field))
                line.Numbers.TryGetValue(field, out number);
            if (number == null || line.Look == "Section" || !IsNumberField(field))
            {
                if (string.IsNullOrEmpty(text))
                    return;
                cell.DataType = XLDataType.Text;
                cell.SetValue(text);
                return;
            }
            cell.DataType = XLDataType.Number;
            cell.SetValue((double)number.Value);
            cell.Style.NumberFormat.Format = field[field.Length - 1] == 'R' ? "0.00%" : NumberFormat(line.Look);
        }

        static bool IsNumberField(string field)
        {
            if (string.IsNullOrEmpty(field) || field == "Durum" || field == "Kod" || field == "Ad" || field == "Deger")
                return false;
            char side = field[field.Length - 1];
            return side == 'C' || side == 'P' || side == 'D' || side == 'R';
        }

        static string NumberFormat(string look)
        {
            if (look == "Tonaj" || look == "TotalTonaj")
                return "#,##0.000";
            if (look == "Fiyat" || look == "TotalFiyat")
                return "#,##0.0000";
            return "#,##0.00";
        }

        static string FillOf(string look)
        {
            if (look == "Tonaj")
                return "#D1FAE5";
            if (look == "Tutar")
                return "#DBEAFE";
            if (look == "Fiyat")
                return "#FEF3C7";
            if (look == "TotalTonaj")
                return "#6EE7B7";
            if (look == "TotalTutar")
                return "#93C5FD";
            if (look == "TotalFiyat")
                return "#FCD34D";
            if (look == "Section")
                return "#FFEDD5";
            return null;
        }

        void ShowHelp()
        {
            string body = string.IsNullOrWhiteSpace(_helpText) ? "" : _helpText.Trim();
            new Window
            {
                Title = CustomerTonnageCompareEngine.Menu,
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
