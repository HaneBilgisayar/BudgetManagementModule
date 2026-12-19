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
    public sealed class IncomeStatementPM : BudgetPMBase
    {
        const string GridName = "gridIncomeStatement";
        readonly ObservableCollection<LaundryMonth> _months = new ObservableCollection<LaundryMonth>();
        IncomeStatementEngine.Source _source = new IncomeStatementEngine.Source();
        IncomeStatementEngine.Page _page = new IncomeStatementEngine.Page();
        bool _ready;

        public ObservableCollection<LaundryMonth> Months => _months;
        public string[] PeriodList { get; } = { "Yıllık", "Aylık", "Dönemsel" };
        public string[] LayoutList { get; } = { "Sütun", "Satır" };
        public string Banner { get; private set; } = IncomeStatementEngine.Menu;
        public string InfoText { get; private set; } = "";
        public string StatusText { get; private set; } = "";
        public bool ShowMonthList { get { return _period == "Dönemsel"; } }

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
            set
            {
                _layout = value == "Satır" ? "Satır" : "Sütun";
                OnPropertyChanged(nameof(Layout));
                Present();
            }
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

        public IncomeStatementPM(IContainerExtension container) : base(container)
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
            Year = BudgetSettings.WorkingYear;
            PmTitle = Text(IncomeStatementEngine.Menu);
            Banner = BudgetTitle.Words(IncomeStatementEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3901, "IncomeStatementRefreshCommand", Text("Yenile"), p => Load(), null);
            CmdList.AddCmd(3902, "IncomeStatementHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
            CmdList.AddCmd(3903, "IncomeStatementPreviewCommand", Text("Önizleme"), p => Preview(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            _ready = true;
            Load();
        }

        protected override void OnYearChanged()
        {
            Banner = BudgetTitle.Words(IncomeStatementEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture));
            OnPropertyChanged(nameof(Banner));
            if (_ready)
                Load();
        }

        void OnMonth()
        {
            Present();
        }

        bool _readFailed;

        void Load()
        {
            _readFailed = false;
            if (!PrepareActuals())
            {
                _source = new IncomeStatementEngine.Source { Note = Text(ActualSnapshot.EmptyText) };
                Present();
                return;
            }
            try
            {
                _source = IncomeStatementEngine.Load(BudgetDb.CompanyId, Year);
            }
            catch (Exception ex)
            {
                _readFailed = true;
                _source = new IncomeStatementEngine.Source { Note = ex.Message };
            }
            Present();
        }

        void Present()
        {
            if (!_ready && _source.Rows.Count == 0 && string.IsNullOrEmpty(_source.Note))
                return;
            _page = IncomeStatementEngine.Present(_source, _period, _months.Where(month => month.IsSelected).Select(month => month.Number).ToArray(), _hideBudget, _hideActual, _hideIdle);
            InfoText = _page.Note ?? "";
            int count = _page.Lines == null ? 0 : _page.Lines.Count;
            if (_readFailed)
                StatusText = Text("Veri okunamadı.") + " " + (_source.Note ?? "");
            else if (count == 0 && !string.IsNullOrWhiteSpace(InfoText))
                StatusText = InfoText;
            else
                StatusText = count.ToString(CultureInfo.InvariantCulture) + " satır";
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
            foreach (IncomeStatementEngine.Column column in _page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
            }
            foreach (IncomeStatementEngine.Line line in _page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                foreach (IncomeStatementEngine.Column column in _page.Columns)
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
                foreach (IncomeStatementEngine.Column column in _page.Columns)
                {
                    grid.Columns.Add(new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        CellStyle = Cell()
                    });
                }
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static Style Cell()
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Right));
            foreach (ReportSectionPaint.Section section in ReportSectionPaint.Load(BudgetDb.CompanyId))
                Paint(style, section.Key, section.Back, section.Fore, section.Bold ? FontWeights.Bold : FontWeights.Normal);
            Paint(style, "Header", "#E2E8F0", null, FontWeights.Bold);
            Paint(style, "Over", "#FECACA", null, FontWeights.Normal);
            Paint(style, "Under", "#BBF7D0", null, FontWeights.Normal);
            Paint(style, "Unbudgeted", "#FDE68A", null, FontWeights.Normal);
            Paint(style, "Zero", "#E2E8F0", null, FontWeights.Normal);
            return style;
        }

        static void Paint(Style style, string key, string back, string fore, FontWeight weight)
        {
            DataTrigger trigger = new DataTrigger { Binding = new Binding("RowData.Row.Look"), Value = key };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, Brush(back)));
            if (!string.IsNullOrEmpty(fore))
                trigger.Setters.Add(new Setter(Control.ForegroundProperty, Brush(fore)));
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
            string path = ExcelWrite.Prepare("Gelir Tablosu " + Year.ToString(CultureInfo.InvariantCulture));
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet ws = book.Worksheets.Add("Gelir tablosu");
                for (int c = 0; c < _page.Columns.Count; c++)
                    ws.Cell(1, c + 1).Value = (_page.Columns[c].Caption ?? "").Replace("\n", " ");
                int rowNo = 2;
                foreach (IncomeStatementEngine.Line line in _page.Lines)
                {
                    for (int c = 0; c < _page.Columns.Count; c++)
                    {
                        string value = "";
                        bool found = line.Values != null && line.Values.TryGetValue(_page.Columns[c].Field, out value);
                        if (_page.Columns[c].Amount)
                            ExcelWrite.DisplayNumber(ws.Cell(rowNo, c + 1), found ? value : "");
                        else
                            ws.Cell(rowNo, c + 1).Value = found ? value : "";
                    }
                    PaintExcel(ws.Range(rowNo, 1, rowNo, _page.Columns.Count), line.Look);
                    rowNo++;
                }
                ReportStamp.Save(book, path);
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        static void PaintExcel(IXLRange range, string look)
        {
            if (range == null || string.IsNullOrEmpty(look))
                return;
            string back = null;
            string fore = null;
            bool bold = false;
            if (look == "Over")
                back = "#FECACA";
            else if (look == "Under")
                back = "#BBF7D0";
            else if (look == "Unbudgeted")
                back = "#FDE68A";
            else if (look == "Zero" || look == "Header")
                back = "#E2E8F0";
            else
            {
                ReportSectionPaint.Section section = ReportSectionPaint.Color(look, BudgetDb.CompanyId);
                if (section == null)
                    return;
                back = section.Back;
                fore = section.Fore;
                bold = section.Bold;
            }
            range.Style.Fill.BackgroundColor = XLColor.FromHtml(back);
            if (!string.IsNullOrEmpty(fore))
                range.Style.Font.FontColor = XLColor.FromHtml(fore);
            if (bold || look == "Header")
                range.Style.Font.Bold = true;
        }

        void ShowHelp()
        {
            Window window = new Window
            {
                Title = IncomeStatementEngine.Menu,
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
                            "Fiili gelir tablosu\r\n\r\nBu ekran seçili dönemin gelir tablosunu fiili bakiyelerden kurar. Satırlar gelir tablosu şablonundaki kalemlerdir. Grup satırı alt kalemlerin toplamıdır.\r\n\r\nHesap bakiyesi alacak ağırlıklıysa artı, borç ağırlıklıysa eksi yazılır. İade ve iskonto gider yönünde yazılır. Fark, fiili eksi bütçedir. Bütçe sıfırsa sapma çizgidir. " + BudgetManagementConsts.CanteenProjectCode + @" Yemekhane okumaya girmez. Başlık ve formül satırı sıfır kutularında da durur. Sütun ve Satır aynı tabloyu bırakır."
                    }
                }
            };
            window.ShowDialog();
        }
    }
}
