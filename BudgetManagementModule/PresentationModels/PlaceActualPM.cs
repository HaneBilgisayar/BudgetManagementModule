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
    public class PlaceActualPM : BudgetPMBase
    {
        const string GridName = "gridPlaceActual";
        const string BaseTitle = PlaceActualService.ReportTitle;

        PlaceActualSnapshot _snapshot;
        DataTable _table;
        string _displayTitle = BaseTitle;
        bool _syncingTabs;

        public ObservableCollection<PlaceActualTab> SubTabs { get; } = new ObservableCollection<PlaceActualTab>();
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

        PlaceActualTab _selectedTab;
        public PlaceActualTab SelectedTab
        {
            get { return _selectedTab; }
            set
            {
                if (_selectedTab == value)
                    return;
                _selectedTab = value;
                OnPropertyChanged(nameof(SelectedTab));
                if (!_syncingTabs && _snapshot != null && value != null)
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

        public PlaceActualPM(IContainerExtension container)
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
            Year = BudgetSettings.WorkingYear;
            Month = DateTime.Today.Month;
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3824, "PlaceActualRefreshCommand", Text("Getir"), p => Getir(), null);
            CmdList.AddCmd(3825, "PlaceActualExcelCommand", Text("Excel'e aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = BaseTitle;
            _displayTitle = BaseTitle;
            Getir();
        }

        protected override void OnYearChanged()
        {
        }

        void Getir()
        {
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                StatusText = Text("Şirket seçili değil.");
                SubTabs.Clear();
                OnPropertyChanged(nameof(HasSubTabs));
                _table = PlaceActualService.ToTable(new List<PlaceActualRow>(), Year, Month);
                BindGrid();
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
                SubTabs.Clear();
                OnPropertyChanged(nameof(HasSubTabs));
                _table = PlaceActualService.ToTable(new List<PlaceActualRow>(), Year, Month);
                BindGrid();
                return;
            }

            try
            {
                _snapshot = PlaceActualService.Getir(companyId, Year, Month);
            }
            catch (Exception ex)
            {
                StatusText = ReadFailure(ex);
                SubTabs.Clear();
                OnPropertyChanged(nameof(HasSubTabs));
                _table = PlaceActualService.ToTable(new List<PlaceActualRow>(), Year, Month);
                BindGrid();
                return;
            }

            _displayTitle = Year.ToString(CultureInfo.InvariantCulture) + " Yılı " + BaseTitle;
            PmTitle = _displayTitle;

            _syncingTabs = true;
            try
            {
                SubTabs.Clear();
                foreach (PlaceActualTab tab in _snapshot.Tabs)
                    SubTabs.Add(tab);
                OnPropertyChanged(nameof(HasSubTabs));
                _selectedTab = SubTabs.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedTab));
            }
            finally
            {
                _syncingTabs = false;
            }

            if (_selectedTab != null)
                ShowTab(_selectedTab.Key);
            else
            {
                _table = PlaceActualService.ToTable(new List<PlaceActualRow>(), Year, Month);
                BindGrid();
            }
            StatusText = _snapshot.StatusNote;
        }

        void ShowTab(string key)
        {
            if (_snapshot == null || !_snapshot.RowsByTab.TryGetValue(key, out List<PlaceActualRow> rows))
                return;
            _table = PlaceActualService.ToTable(rows, _snapshot.Year, _snapshot.Month);
            BindGrid();
        }

        void BindGrid()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null)
                return;

            int month = _snapshot?.Month ?? Month;
            int year = _snapshot?.Year ?? Year;
            string headerBack = WorkbookPalette.HeaderBack(WorkbookTheme.Place);
            string headerFore = WorkbookPalette.HeaderFore(WorkbookTheme.Place);

            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                if (_table == null)
                    return;

                if (grid.View is TableView view)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.RowStyle = BuildRowStyle();
                }

                AddCol(grid, "Code", "Kod", 90, true, headerBack, headerFore, null);
                AddCol(grid, "Name", "Hesap Tanımı", 280, true, headerBack, headerFore, null);
                for (int m = 1; m <= month; m++)
                {
                    string field = "M" + m.ToString("00", CultureInfo.InvariantCulture);
                    string caption = BudgetManagementConsts.MonthName(m) + "\n" + year.ToString(CultureInfo.InvariantCulture);
                    AddCol(grid, field, caption, 100, false, headerBack, headerFore, caption);
                }
                AddCol(grid, "Total", "TOPLAM", 110, false, headerBack, headerFore, null);

                grid.CustomColumnDisplayText -= Grid_CustomColumnDisplayText;
                grid.CustomColumnDisplayText += Grid_CustomColumnDisplayText;
                BudgetGridMenu.Bind(grid, _table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static void AddCol(GridControl grid, string field, string caption, double width, bool fixedLeft, string back, string fore, string headerText)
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
                column.HeaderTemplate = HeaderTemplate(headerText ?? caption, back, fore);
            }
            catch (Exception)
            {
                // Şablon kurulamazsa kolon düz başlıkla kalır. Tutar değişmez.
            }
            grid.Columns.Add(column);
        }

        static DataTemplate HeaderTemplate(string caption, string back, string fore)
        {
            string[] lines = (caption ?? string.Empty).Split('\n');
            string inner;
            if (lines.Length >= 2)
            {
                inner = "<StackPanel>" +
                        "<TextBlock Text=\"" + Escape(lines[0]) + "\" Foreground=\"" + fore + "\" FontWeight=\"SemiBold\" TextAlignment=\"Center\"/>" +
                        "<TextBlock Text=\"" + Escape(lines[1]) + "\" Foreground=\"" + fore + "\" FontWeight=\"SemiBold\" TextAlignment=\"Center\"/>" +
                        "</StackPanel>";
            }
            else
            {
                inner = "<TextBlock Text=\"" + Escape(caption) + "\" Foreground=\"" + fore +
                        "\" FontWeight=\"SemiBold\" TextWrapping=\"Wrap\" TextAlignment=\"Center\"/>";
            }
            string xaml =
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
                "<Border Background=\"" + back + "\" Padding=\"4,2\">" + inner + "</Border></DataTemplate>";
            return (DataTemplate)XamlReader.Parse(xaml);
        }

        static string Escape(string text)
        {
            return (text ?? string.Empty).Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;");
        }

        static Style BuildRowStyle()
        {
            string xaml =
                "<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
                "xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" " +
                "TargetType=\"{x:Type dxg:RowControl}\">" +
                "<Style.Triggers>" +
                "<DataTrigger Binding=\"{Binding Row.Kind}\" Value=\"Total\"><Setter Property=\"Background\" Value=\"#0F2744\"/><Setter Property=\"Foreground\" Value=\"#FFFFFF\"/><Setter Property=\"FontWeight\" Value=\"Bold\"/></DataTrigger>" +
                "<DataTrigger Binding=\"{Binding Row.Kind}\" Value=\"Group\"><Setter Property=\"Background\" Value=\"#E8EEF4\"/><Setter Property=\"FontWeight\" Value=\"Bold\"/></DataTrigger>" +
                "<DataTrigger Binding=\"{Binding Row.IsBold}\" Value=\"True\"><Setter Property=\"FontWeight\" Value=\"Bold\"/></DataTrigger>" +
                "</Style.Triggers></Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        void Grid_CustomColumnDisplayText(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (_table == null || e.Column == null)
                return;
            string field = e.Column.FieldName;
            if (field == "Code" || field == "Name" || field == "Kind" || field == "IsBold")
                return;
            if (e.Value == null || e.Value == DBNull.Value)
            {
                e.DisplayText = string.Empty;
                return;
            }
            e.DisplayText = Convert.ToDecimal(e.Value).ToString("#,##0.00 ₺", CultureInfo.GetCultureInfo("tr-TR"));
        }

        void ExportExcel()
        {
            if (_snapshot == null)
            {
                Warn(Text("Aktarılacak veri yok. Getir'e basın."));
                return;
            }

            MessageBoxResult choice = MessageBox.Show(
                Text("Evet = Bütün rapor, Hayır = Aktif sayfa, İptal = Vazgeç"),
                Text("Excel'e aktar"),
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (choice == MessageBoxResult.Cancel)
                return;

            string title = _displayTitle ?? BaseTitle;
            List<KeyValuePair<string, DataTable>> sheets = new List<KeyValuePair<string, DataTable>>();
            if (choice == MessageBoxResult.Yes)
            {
                foreach (PlaceActualTab tab in _snapshot.Tabs)
                {
                    if (!_snapshot.RowsByTab.TryGetValue(tab.Key, out List<PlaceActualRow> rows))
                        continue;
                    sheets.Add(new KeyValuePair<string, DataTable>(tab.Title, PlaceActualService.ToTable(rows, _snapshot.Year, _snapshot.Month)));
                }
            }
            else
            {
                string name = SelectedTab?.Title ?? PlaceActualService.TabGroup03;
                sheets.Add(new KeyValuePair<string, DataTable>(name, _table ?? PlaceActualService.ToTable(new List<PlaceActualRow>(), Year, Month)));
            }

            string path = ExcelWrite.Prepare(PlaceActualExcel.FileNameFromTitle(title));
            string error = PlaceActualExcel.Save(path, title, sheets, _snapshot.Year, _snapshot.Month);
            if (error != null)
            {
                Warn(error);
                return;
            }
            ExcelWrite.Show(path);
        }
    }
}
