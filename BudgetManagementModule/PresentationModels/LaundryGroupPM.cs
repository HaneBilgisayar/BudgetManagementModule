using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using ClosedXML.Excel;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Laundry Grup. Seçenek değişimi fişi yeniden okumaz. Rapor kutusu okur.</summary>
    public sealed class LaundryGroupPM : BudgetPMBase
    {
        const string BodyName = "gridLaundryBody";
        const string FootName = "gridLaundryFoot";
        static readonly string[] MonthNames =
        {
            "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };

        readonly ObservableCollection<LaundryGroupEngine.Sheet> _tabs = new ObservableCollection<LaundryGroupEngine.Sheet>();
        LaundryGroupEngine.DataSet _data;
        int _dataYear;
        bool _dataPlace;
        bool _presenting;
        bool _monthGuard;
        List<LaundryColumn> _columns = new List<LaundryColumn>();
        bool _scrollHooked;

        public ObservableCollection<LaundryGroupEngine.Sheet> Tabs => _tabs;
        public ObservableCollection<LaundryMonth> Months { get; } = new ObservableCollection<LaundryMonth>();
        public const string ValueActual = "Fiili";
        public const string ValueBudget = "Bütçe";
        public const string ValueBoth = "Bütçe Fiili";

        public string[] PeriodList { get; } = { "Yıllık", "Aylık", "Dönemsel" };
        public string[] ShapeList { get; } = { LaundryGroupEngine.ShapeBudget, LaundryGroupEngine.ShapePlace };
        public string[] ValueList { get; } = { ValueActual, ValueBudget, ValueBoth };

        LaundryGroupEngine.Sheet _selected;
        public LaundryGroupEngine.Sheet SelectedTab
        {
            get { return _selected; }
            set
            {
                if (_selected == value)
                    return;
                _selected = value;
                OnPropertyChanged(nameof(SelectedTab));
                if (!_presenting)
                    BindRows();
            }
        }

        string _period = "Yıllık";
        public string Period
        {
            get { return _period; }
            set
            {
                string next = string.IsNullOrWhiteSpace(value) ? "Yıllık" : value.Trim();
                if (string.Equals(_period, next, StringComparison.CurrentCultureIgnoreCase))
                    return;
                _period = next;
                OnPropertyChanged(nameof(Period));
                OnPropertyChanged(nameof(ShowMonthList));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        public bool ShowMonthList => string.Equals(_period, "Dönemsel", StringComparison.CurrentCultureIgnoreCase);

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
                    foreach (LaundryMonth month in Months)
                        month.SetSelected(value);
                }
                finally
                {
                    _monthGuard = false;
                }
                if (ActiveViewControl != null)
                    Present();
            }
        }

        string _shape = LaundryGroupEngine.ShapeBudget;
        public string Shape
        {
            get { return _shape; }
            set
            {
                string next = value == LaundryGroupEngine.ShapePlace ? LaundryGroupEngine.ShapePlace : LaundryGroupEngine.ShapeBudget;
                if (_shape == next)
                    return;
                _shape = next;
                OnPropertyChanged(nameof(Shape));
                OnPropertyChanged(nameof(ShowAccountChoice));
                OnPropertyChanged(nameof(ShowValueChoice));
                OnPropertyChanged(nameof(Banner));
                if (ActiveViewControl != null)
                    Load();
            }
        }

        public bool ShowAccountChoice => _shape != LaundryGroupEngine.ShapePlace;
        public bool ShowValueChoice => _shape == LaundryGroupEngine.ShapeBudget;

        const bool BesideColumns = true;

        string _valueMode = ValueActual;
        public string ValueMode
        {
            get { return _valueMode; }
            set
            {
                string next = value == ValueBudget || value == ValueBoth ? value : ValueActual;
                if (_valueMode == next)
                    return;
                _valueMode = next;
                OnPropertyChanged(nameof(ValueMode));
                OnPropertyChanged(nameof(Banner));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        bool _hideZeroBudget;
        public bool HideZeroBudget
        {
            get { return _hideZeroBudget; }
            set { SetFlag(ref _hideZeroBudget, value, nameof(HideZeroBudget)); }
        }

        bool _hideZeroActual;
        public bool HideZeroActual
        {
            get { return _hideZeroActual; }
            set { SetFlag(ref _hideZeroActual, value, nameof(HideZeroActual)); }
        }

        bool _hideIdle;
        public bool HideIdle
        {
            get { return _hideIdle; }
            set { SetFlag(ref _hideIdle, value, nameof(HideIdle)); }
        }

        bool _omitAccount = true;
        public bool OmitAccountYes
        {
            get { return _omitAccount; }
            set
            {
                if (!value || _omitAccount)
                    return;
                _omitAccount = true;
                OnPropertyChanged(nameof(OmitAccountYes));
                OnPropertyChanged(nameof(OmitAccountNo));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        public bool OmitAccountNo
        {
            get { return !_omitAccount; }
            set
            {
                if (!value || !_omitAccount)
                    return;
                _omitAccount = false;
                OnPropertyChanged(nameof(OmitAccountYes));
                OnPropertyChanged(nameof(OmitAccountNo));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        string _info = string.Empty;
        public string InfoText
        {
            get { return _info; }
            set { _info = value ?? string.Empty; OnPropertyChanged(nameof(InfoText)); }
        }

        string _status = string.Empty;
        public string StatusText
        {
            get { return _status; }
            set { _status = value ?? string.Empty; OnPropertyChanged(nameof(StatusText)); }
        }

        public string Banner => BudgetTitle.Words(Year + " Laundry Grup Bütçe Raporu — " + _shape
            + (ShowValueChoice ? " · " + _valueMode : string.Empty));

        public bool OptionsPanelExpanded { get; set; } = true;

        public LaundryGroupPM(IContainerExtension container) : base(container)
        {
            for (int m = 1; m <= 12; m++)
                Months.Add(new LaundryMonth(m, MonthNames[m], true, OnMonth));
        }

        public override void Init()
        {
            base.Init();
            YearList.Clear();
            int max = BudgetSettings.YearHigh(1);
            for (int y = max; y >= BudgetSettings.YearLow(2015); y--)
                YearList.Add(y);
            Year = BudgetSettings.WorkingYear;
            PmTitle = Text("Laundry Grup Bütçe Raporu");
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3841, "LaundryRefreshCommand", Text("Yenile"), p => Load(), null);
            CmdList.AddCmd(3842, "LaundryExcelCommand", Text("Excel'e aktar"), p => Export(false), null);
            CmdList.AddCmd(3843, "LaundryPreviewCommand", Text("Önizleme"), p => Export(true), null);
            CmdList.AddCmd(3844, "LaundryCalcCommand", Text("Hesaplama Tablosu"), p => ShowCalculation(), null);
            CmdList.AddCmd(3845, "LaundryHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                OptionsPanelExpanded = true;
            }
            Load();
        }

        protected override void OnYearChanged()
        {
            OnPropertyChanged(nameof(Banner));
            if (ActiveViewControl != null)
                Load();
        }

        void SetFlag(ref bool field, bool value, string name)
        {
            if (field == value)
                return;
            field = value;
            OnPropertyChanged(name);
            if (ActiveViewControl != null)
                Present();
        }

        void OnMonth()
        {
            if (_monthGuard)
                return;
            _monthGuard = true;
            try
            {
                bool all = Months.All(m => m.IsSelected);
                if (_allMonths != all)
                {
                    _allMonths = all;
                    OnPropertyChanged(nameof(AllMonths));
                }
            }
            finally
            {
                _monthGuard = false;
            }
            if (ActiveViewControl != null && ShowMonthList)
                Present();
        }

        void Load()
        {
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                _data = null;
                _tabs.Clear();
                InfoText = string.Empty;
                StatusText = Text("Şirket seçili değil.");
                BindRows();
                return;
            }
            if (!PrepareActuals())
            {
                _data = null;
                _tabs.Clear();
                InfoText = string.Empty;
                StatusText = Text(ActualSnapshot.EmptyText);
                BindRows();
                return;
            }

            bool place = _shape == LaundryGroupEngine.ShapePlace;
            try
            {
                _data = LaundryGroupEngine.Load(companyId, Year, place);
                _dataYear = Year;
                _dataPlace = place;
            }
            catch (Exception ex)
            {
                _data = null;
                StatusText = Text("Veri okunamadı.") + " " + ex.Message;
                Warn(StatusText);
                return;
            }
            Present();
        }

        void Present()
        {
            if (_data == null || _dataYear != Year || _dataPlace != (_shape == LaundryGroupEngine.ShapePlace))
            {
                Load();
                return;
            }

            string keep = _selected?.Key ?? string.Empty;
            string info;
            List<LaundryGroupEngine.Sheet> sheets = LaundryGroupEngine.Present(_data, Options(), out info);
            _presenting = true;
            try
            {
                _tabs.Clear();
                foreach (LaundryGroupEngine.Sheet sheet in sheets)
                    _tabs.Add(sheet);
                _selected = _tabs.FirstOrDefault(s => s.Key == keep) ?? _tabs.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedTab));
            }
            finally
            {
                _presenting = false;
            }
            InfoText = info;
            StatusText = (_selected?.Body.Rows.Count ?? 0).ToString(CultureInfo.GetCultureInfo("tr-TR")) + " satır.";
            OnPropertyChanged(nameof(Banner));
            BindRows();
        }

        LaundryGroupEngine.Options Options()
        {
            LaundryGroupEngine.Options options = new LaundryGroupEngine.Options
            {
                Beside = BesideColumns,
                HideZeroBudget = _hideZeroBudget,
                HideZeroActual = _hideZeroActual,
                HideIdle = _hideIdle,
                OmitAccount = _omitAccount,
                Period = _period
            };
            foreach (LaundryMonth month in Months)
                options.MonthOn[month.Number] = month.IsSelected;
            return options;
        }

        void BindRows()
        {
            GridControl body = FCtrl<GridControl>(BodyName);
            GridControl foot = FCtrl<GridControl>(FootName);
            if (body == null)
                return;
            _columns = Columns();
            Fill(body, _selected?.Body, true);
            Fill(foot, _selected?.Foot, false);
            if (foot != null)
            {
                int rows = Math.Max(1, _selected?.Foot.Rows.Count ?? 1);
                foot.Height = rows * 28 + 22;
            }
            HookScroll(body, foot);
        }

        void Fill(GridControl grid, DataTable table, bool headers)
        {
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
                    view.RowStyle = RowStyle();
                    view.ShowColumnHeaders = headers;
                }
                foreach (LaundryColumn column in _columns)
                {
                    GridColumn gridColumn = new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        AllowColumnFiltering = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        Fixed = column.Fixed ? FixedStyle.Left : FixedStyle.None
                    };
                    if (column.Amount)
                        gridColumn.EditSettings = new TextEditSettings { DisplayFormat = "n2", HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right };
                    else if (column.Field == "TD" || column.Field == "TO")
                        gridColumn.EditSettings = new TextEditSettings { HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right };
                    gridColumn.HeaderTemplate = null;
                    grid.Columns.Add(gridColumn);
                }
                grid.CustomColumnDisplayText -= Grid_CustomColumnDisplayText;
                grid.CustomColumnDisplayText += Grid_CustomColumnDisplayText;
                BudgetGridMenu.Bind(grid, table == null ? null : table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        void Grid_CustomColumnDisplayText(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (e.Column == null)
                return;
            LaundryColumn column = _columns.FirstOrDefault(c => c.Field == e.Column.FieldName);
            if (column == null || !column.Amount)
                return;
            if (e.Value == null || e.Value == DBNull.Value)
            {
                e.DisplayText = string.Empty;
                return;
            }
            e.DisplayText = Convert.ToDecimal(e.Value).ToString("N2", CultureInfo.GetCultureInfo("tr-TR"));
        }

        List<LaundryColumn> Columns()
        {
            bool accounts = ShowAccountChoice && !_omitAccount;
            bool beside = BesideColumns;
            List<LaundryColumn> list = new List<LaundryColumn>
            {
                new LaundryColumn("Seq", "Sıra", 56, false, true, "#E2E8F0"),
                new LaundryColumn("Gd", "GD", 90, false, true, "#E2E8F0"),
                new LaundryColumn("Name", "Gider çeşidi", 280, false, true, "#E2E8F0")
            };
            if (accounts)
            {
                list.Add(new LaundryColumn("AccountCode", "Muhasebe hesap kodu", 160, false, true, "#E2E8F0"));
                list.Add(new LaundryColumn("AccountName", "Hesap adı", 220, false, true, "#E2E8F0"));
                list.Add(new LaundryColumn("Prefix", "Hesap kodu", 100, false, true, "#E2E8F0"));
            }
            bool compare = !ShowValueChoice || _valueMode == ValueBoth;
            bool budgetOnly = ShowValueChoice && _valueMode == ValueBudget;
            foreach (int month in LaundryGroupEngine.ColumnMonths(Options()))
            {
                if (compare)
                {
                    list.Add(new LaundryColumn("M" + month, beside ? MonthNames[month] + " Bütçe" : MonthNames[month], 118, true, false, beside ? "#FDE047" : "#E2E8F0"));
                    if (!beside)
                        continue;
                    list.Add(new LaundryColumn("A" + month, MonthNames[month] + " Fiili", 118, true, false, "#86EFAC"));
                    list.Add(new LaundryColumn("D" + month, MonthNames[month] + " Fark", 118, false, false, "#FDBA74"));
                    list.Add(new LaundryColumn("P" + month, MonthNames[month] + " Oran", 90, false, false, "#C4B5FD"));
                }
                else if (budgetOnly)
                    list.Add(new LaundryColumn("M" + month, MonthNames[month], 118, true, false, "#FDE047"));
                else
                    list.Add(new LaundryColumn("A" + month, MonthNames[month], 118, true, false, "#86EFAC"));
            }
            if (compare)
            {
                list.Add(new LaundryColumn("TB", "Toplam Bütçe", 124, true, false, "#FDE047"));
                list.Add(new LaundryColumn("TF", "Toplam Fiili", 124, true, false, "#86EFAC"));
                list.Add(new LaundryColumn("TD", "Toplam Fark", 124, false, false, "#FDBA74"));
                list.Add(new LaundryColumn("TO", "Toplam Oran", 100, false, false, "#C4B5FD"));
            }
            else if (budgetOnly)
                list.Add(new LaundryColumn("TB", "Toplam", 124, true, false, "#FDE047"));
            else
                list.Add(new LaundryColumn("TF", "Toplam", 124, true, false, "#86EFAC"));
            return list;
        }

        void HookScroll(GridControl body, GridControl foot)
        {
            if (_scrollHooked || body == null || foot == null)
                return;
            _scrollHooked = true;
            body.LayoutUpdated += (s, e) => SyncScroll(body, foot);
        }

        static void SyncScroll(GridControl body, GridControl foot)
        {
            ScrollViewer main = WidestScroll(body);
            ScrollViewer bar = WidestScroll(foot);
            if (main == null || bar == null)
                return;
            if (Math.Abs(bar.HorizontalOffset - main.HorizontalOffset) > 0.5)
                bar.ScrollToHorizontalOffset(main.HorizontalOffset);
        }

        static ScrollViewer WidestScroll(DependencyObject root)
        {
            ScrollViewer best = null;
            foreach (ScrollViewer viewer in Scrolls(root))
            {
                if (best == null || viewer.ExtentWidth > best.ExtentWidth)
                    best = viewer;
            }
            return best;
        }

        static IEnumerable<ScrollViewer> Scrolls(DependencyObject root)
        {
            if (root == null)
                yield break;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is ScrollViewer viewer)
                    yield return viewer;
                foreach (ScrollViewer nested in Scrolls(child))
                    yield return nested;
            }
        }

        void Export(bool preview)
        {
            if (_tabs.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok. Yenile'ye basın."));
                return;
            }
            string path = ExcelWrite.Prepare(FileName());
            try
            {
                using (XLWorkbook book = new XLWorkbook())
                {
                    IEnumerable<LaundryGroupEngine.Sheet> sheets = preview
                        ? new[] { _selected ?? _tabs[0] }
                        : _tabs.Cast<LaundryGroupEngine.Sheet>();
                    HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (LaundryGroupEngine.Sheet sheet in sheets)
                    {
                        IXLWorksheet ws = book.Worksheets.Add(SheetName(sheet.Header, used));
                        WriteSheet(ws, sheet);
                    }
                    SaveWorkbook(book, ref path);
                }
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        static void SaveWorkbook(XLWorkbook book, ref string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
                ReportStamp.Save(book, path);
            }
            catch (IOException)
            {
                string folder = Path.GetDirectoryName(path) ?? Path.GetTempPath();
                string name = Path.GetFileNameWithoutExtension(path);
                path = Path.Combine(folder, name + " " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".xlsx");
                ReportStamp.Save(book, path);
            }
        }

        void WriteSheet(IXLWorksheet ws, LaundryGroupEngine.Sheet sheet)
        {
            ws.Cell(1, 1).Value = Banner;
            ws.Cell(1, 1).Style.Font.Bold = true;
            for (int c = 0; c < _columns.Count; c++)
            {
                IXLCell cell = ws.Cell(3, c + 1);
                cell.Value = _columns[c].Caption;
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(_columns[c].Back);
            }
            int rowNo = 4;
            rowNo = WriteRows(ws, sheet.Body, rowNo);
            WriteRows(ws, sheet.Foot, rowNo);
            ws.SheetView.FreezeRows(3);
            ws.Columns().AdjustToContents();
        }

        int WriteRows(IXLWorksheet ws, DataTable table, int rowNo)
        {
            if (table == null)
                return rowNo;
            foreach (DataRow dataRow in table.Rows)
            {
                for (int c = 0; c < _columns.Count; c++)
                {
                    LaundryColumn column = _columns[c];
                    IXLCell cell = ws.Cell(rowNo, c + 1);
                    object value = dataRow.Table.Columns.Contains(column.Field) ? dataRow[column.Field] : null;
                    if (column.Amount)
                    {
                        cell.Style.NumberFormat.Format = "#,##0.00";
                        if (value != null && value != DBNull.Value)
                            cell.Value = Convert.ToDecimal(value);
                    }
                    else if (ExcelCells.DiffField(column.Field))
                        ExcelCells.WriteMoney(cell, value);
                    else if (ExcelCells.RateField(column.Field))
                        ExcelCells.WritePercent(cell, value);
                    else if (value != null && value != DBNull.Value)
                        cell.Value = Convert.ToString(value);
                }
                Paint(ws.Range(rowNo, 1, rowNo, _columns.Count), Convert.ToString(dataRow["Look"]), SectionOf(dataRow));
                rowNo++;
            }
            return rowNo;
        }

        static string SectionOf(DataRow row)
        {
            return row != null && row.Table.Columns.Contains("Section") ? Convert.ToString(row["Section"]) : string.Empty;
        }

        static void Paint(IXLRange range, string look, string section)
        {
            string back = null;
            string fore = null;
            bool bold = false;
            bool italic = false;
            switch (look)
            {
                case "Over": back = "#FECACA"; break;
                case "Under": back = "#BBF7D0"; break;
                case "Unbudgeted": back = "#FDE68A"; break;
                case "Zero": back = "#E2E8F0"; break;
                case "Actual": back = "#ECFDF5"; italic = true; break;
            }
            if (back == null)
            {
                ReportSectionPaint.Section color = ReportSectionPaint.Color(section, BudgetDb.CompanyId);
                if (color == null)
                    return;
                back = color.Back;
                fore = color.Fore;
                bold = color.Bold;
            }
            if (back == null)
                return;
            range.Style.Fill.BackgroundColor = XLColor.FromHtml(back);
            if (fore != null)
                range.Style.Font.FontColor = XLColor.FromHtml(fore);
            if (bold)
                range.Style.Font.Bold = true;
            if (italic)
                range.Style.Font.Italic = true;
        }

        string FileName()
        {
            string name = string.IsNullOrWhiteSpace(PmTitle) ? "Laundry Grup Bütçe Raporu" : PmTitle.Trim();
            foreach (char bad in Path.GetInvalidFileNameChars())
                name = name.Replace(bad, ' ');
            return name.Trim() + ".xlsx";
        }

        static string SheetName(string header, HashSet<string> used)
        {
            string raw = string.IsNullOrWhiteSpace(header) ? "Sayfa" : header.Trim();
            foreach (char bad in new[] { '\\', '/', '*', '?', ':', '[', ']' })
                raw = raw.Replace(bad, ' ');
            if (raw.Length > 31)
                raw = raw.Substring(0, 31);
            string name = raw;
            int n = 2;
            while (!used.Add(name))
            {
                string suffix = " " + n++;
                name = (raw.Length + suffix.Length > 31 ? raw.Substring(0, 31 - suffix.Length) : raw) + suffix;
            }
            return name;
        }

        void ShowCalculation()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sıra");
            table.Columns.Add("Kalem");
            table.Columns.Add("Bütçe");
            table.Columns.Add("Fiili");
            int no = 1;
            WriteCalc(table, _selected?.Body, ref no);
            WriteCalc(table, _selected?.Foot, ref no);
            Window window = new Window
            {
                Title = "Hesaplama Tablosu",
                Width = 860,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = CalcGrid(table)
            };
            window.ShowDialog();
        }

        static void WriteCalc(DataTable table, DataTable source, ref int no)
        {
            if (source == null)
                return;
            foreach (DataRow row in source.Rows)
            {
                string look = Convert.ToString(row["Look"]) ?? string.Empty;
                if (look == "Actual")
                    continue;
                string label = Convert.ToString(row["Name"]) ?? string.Empty;
                if (label.Trim().Length == 0)
                    label = Convert.ToString(row["Gd"]) ?? string.Empty;
                string budget;
                string actual;
                if (look.IndexOf("Header", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    budget = "Başlık";
                    actual = "Başlık";
                }
                else if (look.IndexOf("Total", StringComparison.OrdinalIgnoreCase) >= 0
                    || label.IndexOf("toplam", StringComparison.CurrentCultureIgnoreCase) >= 0)
                {
                    budget = "Görünen satırların toplamı";
                    actual = "Görünen satırların toplamı";
                }
                else
                {
                    string name = label.Trim().Length == 0 ? Convert.ToString(row["AccountCode"]) : label.Trim();
                    bool income = look.StartsWith("Income", StringComparison.OrdinalIgnoreCase);
                    budget = (income ? "Onaylı gelir bütçesi, " : "Onaylı gider bütçesi, ") + name;
                    actual = (income ? "Gerçekleşen gelir, " : "Gerçekleşen gider, ") + name;
                }
                table.Rows.Add(no.ToString(CultureInfo.InvariantCulture), label, budget, actual);
                no++;
            }
        }

        static DataGrid CalcGrid(DataTable table)
        {
            DataGrid grid = new DataGrid
            {
                ItemsSource = table.DefaultView,
                AutoGenerateColumns = true,
                IsReadOnly = true,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };
            grid.LoadingRow += (s, e) =>
            {
                if (e.Row.Item is DataRowView view)
                {
                    string budget = Convert.ToString(view["Bütçe"]);
                    if (budget == "Başlık")
                        e.Row.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE047"));
                }
            };
            return grid;
        }

        void ShowHelp()
        {
            TextBlock text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16),
                FontSize = 14,
                Text =
                    (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                    "Grup bütçe tablosu\r\n\r\n" +
                    "Bu rapor ana sayfadaki Bütçe Tabloları bölümündedir. ANT-Grup, yönetim, 740 hizmet ve satış bütçelerini aynı ekranda tutar. Toplam sayfası gelir gruplarını ve üç bütçenin gider kalemlerini ay ay birleştirir. ANT-Yönetim sekmesi aynı gelir gruplarıyla açılır. Ardından ANT-Hizmet 740 ve ANT-Satış sekmeleri durur. Projeler onların ardından 6100, 6200 sırasında gelir. Genel toplam sayfanın altında sabit durur.\r\n\r\n" +
                    "Veri Değerleri\r\n\r\n" +
                    "Bütçe Ana Grup’ta kolonun hangi tutarı göstereceğini seçer. Varsayılan Fiili’dir. Fiili, gerçekleşen tutardır. Bütçe, onaylı bütçedir. Bütçe Fiili, her ayı ve toplamı bütçe, fiili, fark ve oran olarak açar. Fark, fiili eksi bütçedir. Oran, farkın bütçeye bölümüdür. Bütçe sıfırsa oran çizgi olur.\r\n\r\n" +
                    "Dönem\r\n\r\n" +
                    "Aylık ve dönemsel seçilen ayları kolon yapar. Yıllıkta ay kolonları kapanır, toplam durur.\r\n\r\n" +
                    "Excel\r\n\r\n" +
                    "Excel, açık sekmelerin hepsini ayrı sayfa olarak yazar. Yeşil başlık, mavi grup ve lacivert genel toplam satırının rengi dosyada da durur."
            };
            Window window = new Window
            {
                Title = "Bütçe Ana Grup",
                Width = 720,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer { Content = text }
            };
            window.ShowDialog();
        }

        static Style RowStyle()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" ");
            sb.Append("xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" ");
            sb.Append("xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" ");
            sb.Append("TargetType=\"{x:Type dxg:RowControl}\"><Style.Triggers>");
            foreach (ReportSectionPaint.Section section in ReportSectionPaint.Load(BudgetDb.CompanyId))
                Field(sb, "Section", section.Key, section.Back, section.Fore, section.Bold, false);
            Look(sb, "Over", "#FECACA", null, false, false);
            Look(sb, "Under", "#BBF7D0", null, false, false);
            Look(sb, "Unbudgeted", "#FDE68A", null, false, false);
            Look(sb, "Zero", "#E2E8F0", null, false, false);
            Look(sb, "Actual", "#ECFDF5", null, false, true);
            sb.Append("</Style.Triggers></Style>");
            return (Style)XamlReader.Parse(sb.ToString());
        }

        static void Look(StringBuilder sb, string key, string back, string fore, bool bold, bool italic)
        {
            Field(sb, "Look", key, back, fore, bold, italic);
        }

        static void Field(StringBuilder sb, string field, string key, string back, string fore, bool bold, bool italic)
        {
            sb.Append("<DataTrigger Binding=\"{Binding Row.").Append(field).Append("}\" Value=\"").Append(key).Append("\">");
            sb.Append("<Setter Property=\"Background\" Value=\"").Append(back).Append("\"/>");
            if (fore != null)
                sb.Append("<Setter Property=\"Foreground\" Value=\"").Append(fore).Append("\"/>");
            if (bold)
                sb.Append("<Setter Property=\"FontWeight\" Value=\"Bold\"/>");
            if (italic)
                sb.Append("<Setter Property=\"FontStyle\" Value=\"Italic\"/>");
            sb.Append("</DataTrigger>");
        }

        sealed class LaundryColumn
        {
            public readonly string Field;
            public readonly string Caption;
            public readonly double Width;
            public readonly bool Amount;
            public readonly bool Fixed;
            public readonly string Back;
            public LaundryColumn(string field, string caption, double width, bool amount, bool pinned, string back)
            {
                Field = field;
                Caption = caption;
                Width = width;
                Amount = amount;
                Fixed = pinned;
                Back = back;
            }
        }
    }

    public sealed class LaundryMonth : System.ComponentModel.INotifyPropertyChanged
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
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
                _changed();
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        public LaundryMonth(int number, string name, bool selected, Action changed)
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
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }
}
