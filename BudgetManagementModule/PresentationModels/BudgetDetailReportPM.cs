using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Bütçe Detay Raporu. Fiili Karşılaştır Hayır iken yalnız bütçe tutarı okunur.</summary>
    public class BudgetDetailReportPM : BudgetPMBase
    {
        const string GridName = "gridBudgetDetailReport";
        static readonly string[] MonthNames =
        {
            "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };

        readonly string _initialShape;
        BudgetDetailReportPolicy _policy;
        BudgetDetailEngine.Book _book;
        BudgetDetailEngine.Page _page;
        int _loadedYear;
        bool _ready;
        bool _monthGuard;
        bool _optionGuard;

        public ReportBase ActivePolicy => _policy;
        public string Banner { get; private set; } = "";

        public ObservableCollection<DetailMonth> Months { get; } = new ObservableCollection<DetailMonth>();
        public string[] ShapeList { get; } = { BudgetDetailEngine.ShapeGroup, BudgetDetailEngine.ShapeCost, BudgetDetailEngine.ShapeAccount };
        public string[] PeriodList { get; } = { "Yıllık", "Aylık", "Dönemsel" };
        public virtual string ModeTitle => Text("Bütçe Detay Raporu");

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        string _shape;
        public string Shape
        {
            get { return _shape; }
            set
            {
                string next = value == BudgetDetailEngine.ShapeCost || value == BudgetDetailEngine.ShapeAccount
                    ? value
                    : BudgetDetailEngine.ShapeGroup;
                if (_shape == next)
                    return;
                _shape = next;
                OnPropertyChanged(nameof(Shape));
                if (_ready)
                    Present();
            }
        }

        string _period = "Aylık";
        public string Period
        {
            get { return _period; }
            set
            {
                string next = value == "Yıllık" || value == "Dönemsel" ? value : "Aylık";
                if (_period == next)
                    return;
                _period = next;
                OnPropertyChanged(nameof(Period));
                OnPropertyChanged(nameof(ShowMonthList));
                if (_ready)
                    Present();
            }
        }

        public bool ShowMonthList => _period == "Dönemsel";

        bool _allMonths = true;
        public bool AllMonths
        {
            get { return _allMonths; }
            set
            {
                if (_allMonths == value || _monthGuard)
                    return;
                _allMonths = value;
                OnPropertyChanged(nameof(AllMonths));
                _monthGuard = true;
                try
                {
                    foreach (DetailMonth month in Months)
                        month.SetSelected(value);
                }
                finally
                {
                    _monthGuard = false;
                }
                if (_ready)
                    Present();
            }
        }

        bool _hideZero = true;
        bool _compareActual;
        bool _actualTried;
        public bool HideZero
        {
            get { return _hideZero; }
            set
            {
                if (!value || _hideZero == value)
                    return;
                _hideZero = true;
                OnPropertyChanged(nameof(HideZero));
                OnPropertyChanged(nameof(ShowZero));
                if (_ready)
                    Present();
            }
        }
        public bool ShowZero
        {
            get { return !_hideZero; }
            set
            {
                if (!value || !_hideZero)
                    return;
                _hideZero = false;
                OnPropertyChanged(nameof(HideZero));
                OnPropertyChanged(nameof(ShowZero));
                if (_ready)
                    Present();
            }
        }

        public BudgetDetailReportPM(IContainerExtension container) : this(container, BudgetDetailEngine.ShapeGroup)
        {
        }

        public BudgetDetailReportPM(IContainerExtension container, string initialShape) : base(container)
        {
            _initialShape = initialShape;
            _shape = initialShape == BudgetDetailEngine.ShapeCost || initialShape == BudgetDetailEngine.ShapeAccount
                ? initialShape
                : BudgetDetailEngine.ShapeGroup;
            for (int month = 1; month <= 12; month++)
                Months.Add(new DetailMonth(month, MonthNames[month], true, MonthChanged));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3941, "BudgetDetailReportRefreshCommand", Text("Yenile"), p => LoadLines(true), null);
            CmdList.AddCmd(3942, "BudgetDetailReportExcelCommand", Text("Excel'e aktar"), p => Export(), null);
            CmdList.AddCmd(3943, "BudgetDetailReportCalcCommand", Text("Hesaplama Tablosu"), p => ShowCalculation(), null);
        }

        public override void Init()
        {
            base.Init();
            if (string.IsNullOrEmpty(_shape))
                _shape = _initialShape;
            PmTitle = ModeTitle;
            RefreshBanner();
            EnsurePolicy();
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = ModeTitle;
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                if (_policy != null)
                    _policy.OptionsPanelExpanded = true;
            }
            LoadLines();
            ApplyAllMonths();
            HookAccountMenu();
            _ready = true;
        }

        void HookAccountMenu()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            BudgetAccountRowMenu.Attach(grid, new BudgetAccountRowMenu.Host
            {
                Year = () => Year,
                Period = () => Period,
                AccountCode = row => BudgetAccountRowMenu.Cell(row, "Account"),
                AccountName = row => BudgetAccountRowMenu.Cell(row, "Name"),
                SideOf = BudgetMoveSide,
                Warn = Warn,
                Status = text => StatusText = text
            });
        }

        int BudgetMoveSide(string field)
        {
            int month = BudgetAccountRowMenu.MonthOf(field);
            if (month == 0)
                return BudgetAccountRowMenu.SideNone;
            if (!_compareActual)
                return BudgetAccountRowMenu.SideBudget;
            if (field.StartsWith("A", StringComparison.OrdinalIgnoreCase))
                return BudgetAccountRowMenu.SideActual;
            if (field.StartsWith("D", StringComparison.OrdinalIgnoreCase) || field.StartsWith("S", StringComparison.OrdinalIgnoreCase))
                return BudgetAccountRowMenu.SideBoth;
            return BudgetAccountRowMenu.SideBudget;
        }

        void RefreshBanner()
        {
            Banner = BudgetTitle.Words(Year.ToString(CultureInfo.InvariantCulture) + " " + ModeTitle);
            OnPropertyChanged(nameof(Banner));
        }

        void EnsurePolicy()
        {
            if (_policy != null)
                return;
            _policy = new BudgetDetailReportPolicy(_container, _shape);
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
            if (_optionGuard || !_ready || ActiveViewControl == null)
                return;
            if (e.PropertyName != "selectedItem" && e.PropertyName != "IsChecked" && e.PropertyName != "selindex")
                return;
            RepOps ops = sender as RepOps;
            if (ops != null && string.Equals(ops.Name, BudgetDetailReportPolicy.YearOption, StringComparison.OrdinalIgnoreCase))
            {
                int year = _policy.ReadInt(BudgetDetailReportPolicy.YearOption, Year);
                if (year >= 2000 && year != Year)
                    Year = year;
                return;
            }
            Present();
        }

        void ReadOptions()
        {
            if (_policy == null)
                return;
            string shape = _policy.ReadString(BudgetDetailReportPolicy.ShapeOption, _shape);
            _shape = shape == BudgetDetailEngine.ShapeCost || shape == BudgetDetailEngine.ShapeAccount
                ? shape
                : BudgetDetailEngine.ShapeGroup;
            string period = _policy.ReadString(BudgetDetailReportPolicy.PeriodOption, "Aylık");
            _period = period == "Yıllık" || period == "Dönemsel" ? period : "Aylık";
            _hideZero = _policy.ReadString(BudgetDetailReportPolicy.BalanceOption, "Bakiyeli") != "Hepsi";
            _compareActual = _policy.ReadInt(BudgetDetailReportPolicy.ActualCompareOption, 0) == 1;
        }

        protected override void OnYearChanged()
        {
            if (ActiveViewControl != null && _ready)
                LoadLines(true);
        }

        void MonthChanged()
        {
            if (_monthGuard)
                return;
            bool all = true;
            foreach (DetailMonth month in Months)
            {
                if (!month.IsSelected)
                    all = false;
            }
            _monthGuard = true;
            try
            {
                _allMonths = all;
                OnPropertyChanged(nameof(AllMonths));
            }
            finally
            {
                _monthGuard = false;
            }
            if (_ready)
                Present();
        }

        void LoadLines(bool reload = false)
        {
            RefreshBanner();
            int companyId = BudgetDb.CompanyId;
            if (reload)
                BudgetDetailEngine.Forget(companyId, Year);
            ReadOptions();
            bool actualReady = _compareActual && ActualSnapshot.Ensure(companyId, Year);
            _actualTried = _compareActual;
            try
            {
                _book = BudgetDetailEngine.LoadDetail(companyId, Year, actualReady);
                _loadedYear = Year;
            }
            catch (Exception ex)
            {
                _book = new BudgetDetailEngine.Book { Year = Year };
                Warn(ex.Message);
            }
            Present();
        }

        void Present()
        {
            ReadOptions();
            RefreshBanner();
            if (_compareActual && !_actualTried)
            {
                LoadLines();
                return;
            }
            if (_book == null)
                _book = new BudgetDetailEngine.Book { Year = Year };
            BudgetDetailEngine.Options options = new BudgetDetailEngine.Options
            {
                Shape = _shape,
                Period = _period,
                HideZero = _hideZero,
                CompareActual = _compareActual
            };
            int[] picked = _policy == null ? Enumerable.Range(1, 12).ToArray() : _policy.ReadMonths();
            for (int month = 1; month <= 12; month++)
                options.Months[month] = _period != "Dönemsel" || Array.IndexOf(picked, month) >= 0;
            _page = BudgetDetailEngine.Present(_book, options);
            BindGrid();
            StatusText = _page == null ? "" : _page.Status;
        }

        void BindGrid()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            DataTable table = _page == null ? null : _page.Grid;
            if (grid == null)
                return;
            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                if (grid.View is TableView view)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.ShowColumnHeaders = true;
                }
                if (_page != null)
                {
                    foreach (BudgetDetailEngine.Column column in _page.Columns)
                    {
                        GridColumn gridColumn = new GridColumn
                        {
                            FieldName = column.Field,
                            Header = column.Caption,
                            Width = new GridColumnWidth(column.Width),
                            AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                            ReadOnly = true,
                            Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None
                        };
                        if (column.Amount)
                        {
                            gridColumn.EditSettings = new TextEditSettings
                            {
                                HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right
                            };
                        }
                        grid.Columns.Add(gridColumn);
                    }
                }
                if (table != null && _hideZero)
                    QuietRowFilter.Drop(table);
                grid.ItemsSource = table == null ? null : table.DefaultView;
                grid.CustomColumnDisplayText -= OnDisplay;
                grid.CustomColumnDisplayText += OnDisplay;
            }
            finally
            {
                grid.EndDataUpdate();
            }
            BudgetScreenGrid.Apply(grid, false);
            PaintValueHeaders(grid);
        }

        static void PaintValueHeaders(GridControl grid)
        {
            if (grid == null)
                return;
            foreach (GridColumn column in grid.Columns)
            {
                string caption = column.Header as string;
                if (string.IsNullOrEmpty(caption) || caption.IndexOf('\n') < 0)
                    continue;
                string[] lines = caption.Split('\n');
                if (lines.Length < 2)
                    continue;
                string xaml =
                    "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
                    "<StackPanel MinHeight=\"36\" VerticalAlignment=\"Center\">" +
                    "<TextBlock Text=\"" + HeaderEscape(lines[0]) + "\" FontWeight=\"SemiBold\" TextAlignment=\"Center\" HorizontalAlignment=\"Center\"/>" +
                    "<TextBlock Text=\"" + HeaderEscape(lines[1]) + "\" TextAlignment=\"Center\" HorizontalAlignment=\"Center\"/>" +
                    "</StackPanel></DataTemplate>";
                column.HeaderTemplate = (System.Windows.DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
            }
        }

        static string HeaderEscape(string text)
        {
            return (text ?? string.Empty).Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;");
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
            RepOps months = _policy?.FindOption(BudgetDetailReportPolicy.MonthGroup);
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            _optionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            _optionGuard = false;
            MonthOptionMark.Push(root, months, all);
        }

        void OnDisplay(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (e.Column == null)
                return;
            string field = e.Column.FieldName ?? "";
            bool sapma = field.EndsWith("Pct", StringComparison.Ordinal);
            if (!sapma)
                return;
            if (e.Value == null || e.Value == DBNull.Value)
            {
                e.DisplayText = "—";
                return;
            }
            decimal value;
            if (decimal.TryParse(Convert.ToString(e.Value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                || e.Value is decimal)
            {
                if (e.Value is decimal)
                    value = (decimal)e.Value;
                e.DisplayText = value.ToString("N2", BudgetManagementConsts.Turkish) + "%";
            }
        }

        void ShowCalculation()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sıra");
            table.Columns.Add("Kod");
            table.Columns.Add("Kalem");
            table.Columns.Add("Kaynak");
            table.Columns.Add("Bütçe");
            table.Columns.Add("Formül");
            if (_page != null && _page.Calculation != null)
            {
                foreach (BudgetDetailEngine.CalcRow line in _page.Calculation)
                {
                    DataRow row = table.NewRow();
                    row["Sıra"] = line.No.ToString(CultureInfo.InvariantCulture);
                    row["Kod"] = line.Code;
                    row["Kalem"] = line.Label;
                    row["Kaynak"] = line.Text;
                    row["Bütçe"] = line.Text;
                    row["Formül"] = line.Text;
                    table.Rows.Add(row);
                }
            }
            DataGrid grid = new DataGrid
            {
                ItemsSource = table.DefaultView,
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };
            Window window = new Window
            {
                Title = "Hesaplama Tablosu",
                Width = 980,
                Height = 640,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = grid
            };
            window.ShowDialog();
        }

        void Export()
        {
            DataTable table = _page == null ? null : _page.Grid;
            if (table == null || table.Rows.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok."));
                return;
            }
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet sheet = book.Worksheets.Add("Detay");
                List<BudgetDetailEngine.Column> columns = new List<BudgetDetailEngine.Column>();
                foreach (BudgetDetailEngine.Column column in _page.Columns)
                {
                    if (table.Columns.Contains(column.Field))
                        columns.Add(column);
                }
                int width = columns.Count;
                const int headerRow = 3;
                WriteHeading(sheet, width);
                for (int excelCol = 1; excelCol <= width; excelCol++)
                {
                    BudgetDetailEngine.Column column = columns[excelCol - 1];
                    ExcelWrite.Header(sheet.Cell(headerRow, excelCol), (column.Caption ?? string.Empty).Replace("\n", " "));
                    for (int row = 0; row < table.Rows.Count; row++)
                    {
                        object value = table.Rows[row][column.Field];
                        IXLCell cell = sheet.Cell(row + headerRow + 1, excelCol);
                        if (value == null || value == DBNull.Value)
                        {
                            if (column.Sapma)
                                cell.Value = "—";
                            continue;
                        }
                        if (column.Amount && value is decimal number)
                        {
                            if (column.Sapma)
                            {
                                cell.Value = number / 100m;
                                cell.Style.NumberFormat.Format = "0.00%";
                            }
                            else
                            {
                                cell.Value = number;
                                cell.Style.NumberFormat.Format = ExcelFormat(table.Rows[row]);
                            }
                        }
                        else
                            cell.Value = Convert.ToString(value);
                    }
                }
                if (width > 0)
                {
                    sheet.SheetView.FreezeRows(headerRow);
                    for (int row = 0; row < table.Rows.Count; row++)
                        BudgetScreenGrid.PaintExcelRow(sheet.Range(row + headerRow + 1, 1, row + headerRow + 1, width), BudgetDb.Str(table.Rows[row][BudgetGridTone.ToneColumn]));
                }
                sheet.Columns().AdjustToContents();
                ExcelWrite.Open(book, "Bütçe Detay " + _loadedYear + " " + Shape);
            }
        }

        void WriteHeading(IXLWorksheet sheet, int width)
        {
            if (width < 1)
                return;
            string company = BudgetDb.Session?.ActiveCompany?.CompanyName ?? string.Empty;
            company = company.Trim();
            string title = BudgetTitle.Words(string.IsNullOrEmpty(company)
                ? Year + " " + ModeTitle
                : Year + " " + company + " " + ModeTitle);
            if (width > 1)
                sheet.Range(1, 1, 1, width).Merge();
            IXLCell titleCell = sheet.Cell(1, 1);
            titleCell.Value = title;
            titleCell.Style.Font.Bold = true;
            titleCell.Style.Font.FontSize = 16;
            titleCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

            string info = _page == null ? string.Empty : _page.Status;
            if (string.IsNullOrWhiteSpace(info))
                info = Year + " " + _shape + " · " + BudgetDetailEngine.ViewBudget + " · " + _period;
            string balance = _hideZero ? Text("Bakiyeli") : Text("Hepsi");
            info = info + " · " + Text("Bakiye") + " " + balance;
            if (width > 1)
                sheet.Range(2, 1, 2, width).Merge();
            IXLCell infoCell = sheet.Cell(2, 1);
            infoCell.Value = info;
            infoCell.Style.Font.Bold = true;
        }

        static string ExcelFormat(DataRow row)
        {
            string format = BudgetDb.Str(row[BudgetGridTone.FormatColumn]);
            if (format == BudgetGridTone.Qty)
                return "#,##0.000";
            if (format == BudgetGridTone.Rate)
                return "#,##0.0000";
            if (format == BudgetGridTone.Fx)
                return "#,##0.000";
            return "#,##0.00";
        }
    }

    public class BudgetDetailReportAccountPM : BudgetDetailReportPM
    {
        public BudgetDetailReportAccountPM(IContainerExtension container) : base(container, BudgetDetailEngine.ShapeAccount) { }
    }

    public class BudgetDetailReportCostPM : BudgetDetailReportPM
    {
        public BudgetDetailReportCostPM(IContainerExtension container) : base(container, BudgetDetailEngine.ShapeCost) { }
    }

    public sealed class DetailMonth : INotifyPropertyChanged
    {
        readonly Action _changed;
        public int Number { get; }
        public string Name { get; }
        bool _selected;

        public bool IsSelected
        {
            get { return _selected; }
            set
            {
                if (_selected == value)
                    return;
                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                _changed();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public DetailMonth(int number, string name, bool selected, Action changed)
        {
            Number = number;
            Name = name;
            _selected = selected;
            _changed = changed;
        }

        public void SetSelected(bool value)
        {
            if (_selected == value)
                return;
            _selected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }
}
