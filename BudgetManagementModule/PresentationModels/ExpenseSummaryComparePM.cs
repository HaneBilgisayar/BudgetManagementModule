using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Markup;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using DevExpress.Xpf.Grid;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public class ExpenseSummaryComparePM : BudgetPMBase
    {
        const string GridName = "gridExpenseSummary";
        const string BaseTitle = ExpenseSummaryCompareService.ReportTitle;

        ExpenseSummarySnapshot _snapshot;
        DataTable _table;
        bool _filled;
        string _displayTitle = BaseTitle;

        public DataView LineView => _table?.DefaultView;

        public ObservableCollection<ExpenseSummaryTab> SubTabs { get; } = new ObservableCollection<ExpenseSummaryTab>();

        public List<KeyValuePair<int, string>> MonthList { get; } = new List<KeyValuePair<int, string>>();

        int _month = DateTime.Today.Month;
        public int Month
        {
            get { return _month; }
            set
            {
                if (_month == value)
                    return;
                _month = value;
                OnPropertyChanged(nameof(Month));
            }
        }

        ExpenseSummaryTab _selectedTab;
        public ExpenseSummaryTab SelectedTab
        {
            get { return _selectedTab; }
            set
            {
                if (_selectedTab == value)
                    return;
                _selectedTab = value;
                OnPropertyChanged(nameof(SelectedTab));
                if (_snapshot != null && value != null)
                    ShowTab(value.Key);
            }
        }

        public bool HasSubTabs => SubTabs.Count > 0;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        string _legendText = "Renk seçilen aya göredir. Yeşil: bütçe > fiili · Kırmızı: fiili > bütçe · Mavi: bütçe = fiili · Sarı: bütçe = 0";
        public string LegendText
        {
            get { return _legendText; }
            set { _legendText = value; OnPropertyChanged(nameof(LegendText)); }
        }

        public ExpenseSummaryComparePM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            YearList.Clear();
            int max = BudgetSettings.YearHigh(1);
            for (int y = max; y >= BudgetSettings.YearLow(2015); y--)
                YearList.Add(y);

            MonthList.Clear();
            for (int m = 1; m <= 12; m++)
                MonthList.Add(new KeyValuePair<int, string>(m, BudgetManagementConsts.MonthName(m)));

            DateTime session = DateTime.Today;
            try
            {
                if (ActiveSession?.ActiveCompany != null)
                    session = DateTime.Today;
            }
            catch
            {
            }
            Year = BudgetSettings.WorkingYear;
            Month = session.Month;
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3820, "ExpenseSummaryRefreshCommand", Text("Getir"), p => Getir(), null);
            CmdList.AddCmd(3821, "ExpenseSummaryExcelCommand", Text("Excel'e aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = BaseTitle;
            _displayTitle = BaseTitle;
            LoadSkeleton();
            BindGrid();
        }

        protected override void OnYearChanged()
        {
        }

        void LoadSkeleton()
        {
            int companyId = BudgetDb.CompanyId;
            SubTabs.Clear();
            OnPropertyChanged(nameof(HasSubTabs));
            _snapshot = null;
            _filled = false;
            _displayTitle = BaseTitle;
            PmTitle = BaseTitle;

            if (companyId <= 0)
            {
                _table = ExpenseSummaryCompareService.ToTable(new List<ExpenseSummaryRow>(), Year, Month, false);
                OnPropertyChanged(nameof(LineView));
                StatusText = Text("Şirket seçili değil.");
                return;
            }

            List<ExpenseSummaryRow> skeleton = ExpenseSummaryCompareService.LoadSkeleton(companyId);
            _table = ExpenseSummaryCompareService.ToTable(skeleton, Year, Month, false);
            OnPropertyChanged(nameof(LineView));
            StatusText = skeleton.Count <= 1
                ? Text("Gider bütçe grubuna bağlı masraf yeri yok.")
                : Text("Kod ve hesap tanımları geldi. Tutarlar için Getir'e basın.");
        }

        void Getir()
        {
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                StatusText = Text("Şirket seçili değil.");
                Warn(StatusText);
                return;
            }
            if (Month < 1 || Month > 12)
            {
                StatusText = Text("Ay seçilmedi.");
                Warn(StatusText);
                return;
            }
            if (!PrepareActuals())
            {
                StatusText = Text(ActualSnapshot.EmptyText);
                _filled = false;
                _table = ExpenseSummaryCompareService.ToTable(new List<ExpenseSummaryRow>(), Year, Month, false);
                BindGrid();
                return;
            }

            try
            {
                _snapshot = ExpenseSummaryCompareService.Getir(companyId, Year, Month);
            }
            catch (Exception ex)
            {
                StatusText = ReadFailure(ex);
                _filled = false;
                _table = ExpenseSummaryCompareService.ToTable(new List<ExpenseSummaryRow>(), Year, Month, false);
                BindGrid();
                return;
            }

            if (_snapshot.CostCenterCount == 0 && (_snapshot.Skeleton == null || _snapshot.Skeleton.Count <= 1))
            {
                _filled = false;
                _table = ExpenseSummaryCompareService.ToTable(_snapshot.Skeleton, Year, Month, false);
                SubTabs.Clear();
                OnPropertyChanged(nameof(LineView));
                OnPropertyChanged(nameof(HasSubTabs));
                StatusText = _snapshot.StatusNote;
                BindGrid();
                return;
            }

            _filled = true;
            _displayTitle = BudgetManagementConsts.MonthName(Month) + " - " + Year.ToString(CultureInfo.InvariantCulture) + " - " + BaseTitle;
            PmTitle = _displayTitle;

            SubTabs.Clear();
            foreach (ExpenseSummaryTab tab in _snapshot.Tabs)
                SubTabs.Add(tab);
            OnPropertyChanged(nameof(HasSubTabs));

            ExpenseSummaryTab first = SubTabs.FirstOrDefault();
            _selectedTab = null;
            SelectedTab = first;
            StatusText = _snapshot.StatusNote;
            BindGrid();
        }

        void ShowTab(string key)
        {
            if (_snapshot == null || !_snapshot.RowsByTab.TryGetValue(key, out List<ExpenseSummaryRow> rows))
                return;
            _table = ExpenseSummaryCompareService.ToTable(rows, _snapshot.Year, _snapshot.Month, true);
            OnPropertyChanged(nameof(LineView));
            BindGrid();
        }

        void BindGrid()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null)
                return;

            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                if (_table == null)
                    return;

                string monthCap = _table.ExtendedProperties["MonthCaption"] as string ?? BudgetManagementConsts.MonthName(Month);
                string periodCap = _table.ExtendedProperties["PeriodCaption"] as string
                    ?? (Month == 1 ? monthCap : BudgetManagementConsts.MonthName(1) + "–" + monthCap);

                if (grid.View is TableView view)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.RowStyle = BuildRowStyle();
                }

                string headerBack = WorkbookPalette.HeaderBack(WorkbookTheme.Place);
                string headerFore = WorkbookPalette.HeaderFore(WorkbookTheme.Place);
                AddCol(grid, "Code", "Kod", 80, true, headerBack, headerFore);
                AddCol(grid, "Name", "Hesap Tanımı", 260, true, headerBack, headerFore);
                AddCol(grid, "MonthBudget", monthCap + " Bütçe", 110, false, headerBack, headerFore);
                AddCol(grid, "MonthActual", monthCap + " Fiili", 110, false, headerBack, headerFore);
                AddCol(grid, "MonthDiff", monthCap + " Sapma", 110, false, headerBack, headerFore);
                AddCol(grid, "MonthPct", monthCap + " %", 70, false, headerBack, headerFore);
                AddCol(grid, "PeriodBudget", periodCap + " Bütçe", 110, false, headerBack, headerFore);
                AddCol(grid, "PeriodActual", periodCap + " Fiili", 110, false, headerBack, headerFore);
                AddCol(grid, "PeriodDiff", periodCap + " Sapma", 110, false, headerBack, headerFore);
                AddCol(grid, "PeriodPct", periodCap + " %", 70, false, headerBack, headerFore);

                grid.CustomColumnDisplayText -= Grid_CustomColumnDisplayText;
                grid.CustomColumnDisplayText += Grid_CustomColumnDisplayText;
                BudgetGridMenu.Bind(grid, _table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static void AddCol(GridControl grid, string field, string caption, double width, bool fixedLeft, string headerBack, string headerFore)
        {
            GridColumn column = new GridColumn
            {
                FieldName = field,
                Header = caption,
                Width = width,
                Fixed = fixedLeft ? FixedStyle.Left : FixedStyle.None,
                AllowSorting = DevExpress.Utils.DefaultBoolean.False
            };
            try
            {
                column.HeaderTemplate = HeaderTemplate(caption, headerBack, headerFore);
            }
            catch
            {
            }
            grid.Columns.Add(column);
        }

        static DataTemplate HeaderTemplate(string caption, string back, string fore)
        {
            string xaml =
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
                "<Border Background=\"" + back + "\" Padding=\"4,2\">" +
                "<TextBlock Text=\"" + Escape(caption) + "\" Foreground=\"" + fore +
                "\" FontWeight=\"SemiBold\" TextWrapping=\"Wrap\" TextAlignment=\"Center\"/></Border></DataTemplate>";
            return (DataTemplate)XamlReader.Parse(xaml);
        }

        static string Escape(string text)
        {
            return (text ?? string.Empty).Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;");
        }

        void Grid_CustomColumnDisplayText(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (_table == null || e.ListSourceIndex < 0 || e.ListSourceIndex >= _table.DefaultView.Count)
                return;
            DataRow row = _table.DefaultView[e.ListSourceIndex].Row;
            bool has = row["HasAmounts"] != DBNull.Value && Convert.ToBoolean(row["HasAmounts"]);
            string field = e.Column?.FieldName;
            if (field == "MonthPct" || field == "PeriodPct")
            {
                if (!has || e.Value == null || e.Value == DBNull.Value)
                {
                    e.DisplayText = string.Empty;
                    return;
                }
                e.DisplayText = Convert.ToInt32(e.Value).ToString(CultureInfo.InvariantCulture) + "%";
                return;
            }
            if (field == "MonthBudget" || field == "MonthActual" || field == "MonthDiff"
                || field == "PeriodBudget" || field == "PeriodActual" || field == "PeriodDiff")
            {
                if (!has || e.Value == null || e.Value == DBNull.Value)
                {
                    e.DisplayText = string.Empty;
                    return;
                }
                e.DisplayText = Convert.ToDecimal(e.Value).ToString("#,##0.00 ₺", CultureInfo.GetCultureInfo("tr-TR"));
            }
        }

        static Style BuildRowStyle()
        {
            // xmlns:x zorunlu: {x:Type ...} için (aksi halde "'x' öneki bir ad alanına eşlenmiyor")
            string xaml =
                "<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
                "xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" " +
                "TargetType=\"{x:Type dxg:RowControl}\">" +
                "<Style.Triggers>" +
                "<DataTrigger Binding=\"{Binding Row.Tone}\" Value=\"Yellow\"><Setter Property=\"Background\" Value=\"#FEF3C7\"/></DataTrigger>" +
                "<DataTrigger Binding=\"{Binding Row.Tone}\" Value=\"Green\"><Setter Property=\"Background\" Value=\"#DCFCE7\"/></DataTrigger>" +
                "<DataTrigger Binding=\"{Binding Row.Tone}\" Value=\"Red\"><Setter Property=\"Background\" Value=\"#FEE2E2\"/></DataTrigger>" +
                "<DataTrigger Binding=\"{Binding Row.Tone}\" Value=\"Blue\"><Setter Property=\"Background\" Value=\"#DBEAFE\"/></DataTrigger>" +
                "<DataTrigger Binding=\"{Binding Row.IsBold}\" Value=\"True\"><Setter Property=\"FontWeight\" Value=\"Bold\"/></DataTrigger>" +
                "</Style.Triggers></Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        void ExportExcel()
        {
            MessageBoxResult choice = MessageBox.Show(
                Text("Evet = Bütün rapor, Hayır = Aktif sayfa, İptal = Vazgeç"),
                Text("Excel'e aktar"),
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (choice == MessageBoxResult.Cancel)
                return;

            string title = _displayTitle ?? BaseTitle;
            List<KeyValuePair<string, DataTable>> sheets = new List<KeyValuePair<string, DataTable>>();
            if (choice == MessageBoxResult.Yes && _snapshot != null && _filled)
            {
                foreach (ExpenseSummaryTab tab in _snapshot.Tabs)
                {
                    if (!_snapshot.RowsByTab.TryGetValue(tab.Key, out List<ExpenseSummaryRow> rows))
                        continue;
                    sheets.Add(new KeyValuePair<string, DataTable>(tab.Title, ExpenseSummaryCompareService.ToTable(rows, _snapshot.Year, _snapshot.Month, true)));
                }
            }
            else
            {
                string sheetName = _filled ? (SelectedTab?.Title ?? "Toplam") : "Şablon";
                sheets.Add(new KeyValuePair<string, DataTable>(sheetName, _table ?? ExpenseSummaryCompareService.ToTable(new List<ExpenseSummaryRow>(), Year, Month, false)));
            }

            string path = ExcelWrite.Prepare(ExpenseSummaryCompareExcel.FileNameFromTitle(title));
            string error = ExpenseSummaryCompareExcel.Save(path, title, sheets);
            if (error != null)
            {
                Warn(error);
                return;
            }
            ExcelWrite.Show(path);
        }
    }
}
