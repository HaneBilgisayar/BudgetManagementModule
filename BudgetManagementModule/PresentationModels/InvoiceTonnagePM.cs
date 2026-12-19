using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Grid;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public sealed class InvoiceTonnagePM : BudgetPMBase
    {
        const string GridName = "gridInvoiceTonnage";
        readonly ObservableCollection<LaundryMonth> _months = new ObservableCollection<LaundryMonth>();
        List<InvoiceTonnageEngine.Fact> _facts = new List<InvoiceTonnageEngine.Fact>();
        InvoiceTonnageEngine.Page _page = new InvoiceTonnageEngine.Page();
        bool _ready;
        bool _yearGuard;
        DateTime _dateFrom = new DateTime(BudgetSettings.WorkingYear, 1, 1);
        DateTime _dateTo = new DateTime(BudgetSettings.WorkingYear, 12, 31);

        public ObservableCollection<LaundryMonth> Months => _months;
        public string[] PeriodList { get; } = { "Yıllık", "Aylık", "Dönemsel" };
        public string[] LayoutList { get; } = { "Sütun", "Satır" };
        public string Banner { get; private set; } = InvoiceTonnageEngine.Menu;
        public string InfoText { get; private set; } = "";
        public string StatusText { get; private set; } = "";
        public bool ShowMonthList { get { return _period == "Dönemsel"; } }

        public DateTime DateFrom
        {
            get { return _dateFrom; }
            set
            {
                if (_dateFrom.Date == value.Date)
                    return;
                _dateFrom = value.Date;
                OnPropertyChanged(nameof(DateFrom));
            }
        }

        public DateTime DateTo
        {
            get { return _dateTo; }
            set
            {
                if (_dateTo.Date == value.Date)
                    return;
                _dateTo = value.Date;
                OnPropertyChanged(nameof(DateTo));
            }
        }

        string _period = "Yıllık";
        public string Period
        {
            get { return _period; }
            set
            {
                if (_period == value)
                    return;
                _period = PeriodList.Contains(value) ? value : "Yıllık";
                OnPropertyChanged(nameof(Period));
                OnPropertyChanged(nameof(ShowMonthList));
                Present();
            }
        }

        string _layout = "Sütun";
        public string Layout
        {
            get { return _layout; }
            set { _layout = value == "Satır" ? "Satır" : "Sütun"; OnPropertyChanged(nameof(Layout)); Present(); }
        }

        bool _hideBudget;
        public bool HideZeroBudget
        {
            get { return _hideBudget; }
            set { _hideBudget = value; OnPropertyChanged(nameof(HideZeroBudget)); Present(); }
        }
        bool _hideActual;
        public bool HideZeroActual
        {
            get { return _hideActual; }
            set { _hideActual = value; OnPropertyChanged(nameof(HideZeroActual)); Present(); }
        }
        bool _hideIdle;
        public bool HideIdle
        {
            get { return _hideIdle; }
            set { _hideIdle = value; OnPropertyChanged(nameof(HideIdle)); Present(); }
        }

        public InvoiceTonnagePM(IContainerExtension container) : base(container)
        {
            for (int month = 1; month <= 12; month++)
                _months.Add(new LaundryMonth(month, BudgetManagementConsts.MonthName(month), true, OnMonth));
        }

        public override void Init()
        {
            base.Init();
            YearList.Clear();
            for (int year = BudgetSettings.YearHigh(1); year >= BudgetSettings.YearLow(2015); year--)
                YearList.Add(year);
            _yearGuard = true;
            Year = BudgetSettings.WorkingYear;
            _yearGuard = false;
            DateFrom = new DateTime(Year, 1, 1);
            DateTo = new DateTime(Year, 12, 31);
            PmTitle = Text(InvoiceTonnageEngine.Menu);
            Banner = BudgetTitle.Words(InvoiceTonnageEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3891, "InvoiceTonnageRefreshCommand", Text("Yenile"), p => Load(), null);
            CmdList.AddCmd(3892, "InvoiceTonnageHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
            CmdList.AddCmd(3893, "InvoiceTonnagePreviewCommand", Text("Önizleme"), p => Preview(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            _ready = true;
            Load();
        }

        protected override void OnYearChanged()
        {
            if (_yearGuard || !_ready)
                return;
            DateFrom = new DateTime(Year, 1, 1);
            DateTo = new DateTime(Year, 12, 31);
            Banner = BudgetTitle.Words(InvoiceTonnageEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture));
            OnPropertyChanged(nameof(Banner));
            Load();
        }

        void OnMonth()
        {
            Present();
        }

        void Load()
        {
            try
            {
                if (DateTo.Date < DateFrom.Date)
                {
                    _facts = new List<InvoiceTonnageEngine.Fact>();
                    _page = new InvoiceTonnageEngine.Page { Note = "Bitiş tarihi başlangıçtan önce olamaz." };
                    Publish();
                    return;
                }
                ActualSnapshot.ResetAsk();
                int companyId = BudgetDb.CompanyId;
                bool ready = ActualSnapshot.Ensure(companyId, DateFrom.Year);
                if (ready && DateTo.Year != DateFrom.Year)
                    ready = ActualSnapshot.Ensure(companyId, DateTo.Year);
                if (!ready)
                {
                    _facts = new List<InvoiceTonnageEngine.Fact>();
                    _page = new InvoiceTonnageEngine.Page { Note = Text(ActualSnapshot.EmptyText) };
                    Publish();
                    return;
                }
                _facts = InvoiceTonnageEngine.Read(BudgetDb.CompanyId, DateFrom, DateTo);
            }
            catch (Exception ex)
            {
                _facts = new List<InvoiceTonnageEngine.Fact>();
                _page = new InvoiceTonnageEngine.Page { Note = ex.Message };
                Publish();
                return;
            }
            Present();
        }

        void Present()
        {
            if (!_ready)
                return;
            _page = InvoiceTonnageEngine.Present(_facts, DateFrom, DateTo, _period, _months.Where(month => month.IsSelected).Select(month => month.Number).ToArray(), _hideBudget, _hideActual, _hideIdle);
            Publish();
        }

        void Publish()
        {
            InfoText = _page.Note ?? "";
            int count = _page.Lines == null ? 0 : _page.Lines.Count;
            StatusText = count == 0 && !string.IsNullOrWhiteSpace(InfoText)
                ? InfoText
                : count.ToString(CultureInfo.InvariantCulture) + " satır";
            OnPropertyChanged(nameof(InfoText));
            OnPropertyChanged(nameof(StatusText));
            Bind();
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null || _page.Columns == null)
                return;
            DataTable table = new DataTable();
            table.Columns.Add("Look");
            foreach (InvoiceTonnageEngine.Column column in _page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
            }
            foreach (InvoiceTonnageEngine.Line line in _page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                foreach (InvoiceTonnageEngine.Column column in _page.Columns)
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
                if (grid.View is TableView view)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.AutoWidth = false;
                }
                foreach (InvoiceTonnageEngine.Column column in _page.Columns)
                {
                    grid.Columns.Add(new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        CellStyle = Cell(column.Amount)
                    });
                }
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static Style Cell(bool amount)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, amount ? HorizontalAlignment.Right : HorizontalAlignment.Left));
            Paint(style, "Price", "#FEF9C3", FontWeights.Normal);
            Paint(style, "Total", "#DBEAFE", FontWeights.Bold);
            return style;
        }

        static void Paint(Style style, string key, string back, FontWeight weight)
        {
            DataTrigger trigger = new DataTrigger { Binding = new Binding("RowData.Row.Look"), Value = key };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, Brush(back)));
            trigger.Setters.Add(new Setter(Control.FontWeightProperty, weight));
            style.Triggers.Add(trigger);
        }

        static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        void Preview()
        {
            if (_page.Lines == null || _page.Lines.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            string path = ExcelWrite.Prepare("Fatura Tonaj " + DateFrom.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + " " + DateTo.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet ws = book.Worksheets.Add(_page.Yearly ? "Yıllık" : "Aylık");
                ws.Cell(1, 1).Value = Banner + "  " + (InfoText ?? "");
                for (int c = 0; c < _page.Columns.Count; c++)
                    ws.Cell(3, c + 1).Value = _page.Columns[c].Caption ?? "";
                int rowNo = 4;
                foreach (InvoiceTonnageEngine.Line line in _page.Lines)
                {
                    for (int c = 0; c < _page.Columns.Count; c++)
                    {
                        string value = "";
                        IXLCell cell = ws.Cell(rowNo, c + 1);
                        bool found = line.Values != null && line.Values.TryGetValue(_page.Columns[c].Field, out value);
                        if (_page.Columns[c].Amount)
                            ExcelWrite.DisplayNumber(cell, found ? value : "");
                        else
                            cell.Value = found ? value : "";
                        if (line.Look == "Total")
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DBEAFE");
                        else if (line.Look == "Price")
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FEF9C3");
                    }
                    rowNo++;
                }
                ReportStamp.Save(book, path);
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        void ShowHelp()
        {
            Window window = new Window
            {
                Title = InvoiceTonnageEngine.Menu,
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
                        Text = (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                            "Fatura tonajı nasıl okunur\r\n\r\nBu rapor onaylı satış faturalarının tonajını listeler. Fiş tipi ve cari ticari grup parametrededir. Kilo, fatura başlığındaki UD_Kilo alanıdır. İrsaliyesi silinmiş veya hizmet kategorisi boş fatura girmez. Boş beyan Temiz sayılır. Sözleşme bedelsizinde bedelsiz kilo temiz tondan düşer.\r\n\r\nTarih aralığı seçili yıl ile açılır. Tarih kutusu değişince fiş kendiliğinden okunmaz; Yenile o aralığı okur. Dönem ve kutular fişi yeniden okumaz. Satış bütçesi planı bu tabloya girmez. Aylık düzende her caride on dört kalem vardır. Aralık 36 aydan uzunsa tablo boşalır."
                    }
                }
            };
            window.ShowDialog();
        }
    }
}
