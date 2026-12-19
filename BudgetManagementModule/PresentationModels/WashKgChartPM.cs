using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Yıkama Kg ve Net Gelir grafikleri. Bütçe Grup, Kar / Zarar ekranının üçüncü sayfasıdır.</summary>
    public class WashKgChartPM : BudgetPMBase
    {
        const int PageKg = 0;
        const int PageNet = 1;
        const int PageGroup = 2;
        const double BarMax = 336;
        const double MeterMax = 148;
        const double Depth = 5;
        const double PlotTop = 8;

        static Brush BudgetBrush => ChartSeriesColors.Current.Budget;
        static Brush ReelBrush => ChartSeriesColors.Current.Reel;
        static Brush CompareBudgetBrush => ChartSeriesColors.Current.CompareBudget;
        static Brush CompareReelBrush => ChartSeriesColors.Current.CompareReel;
        static readonly Brush GapBrush = Freeze(Color.FromRgb(0xC2, 0x41, 0x0C));
        static readonly Brush GapDownBrush = Freeze(Color.FromRgb(0xB9, 0x1C, 0x1C));

        YearComparePolicy _policy;
        ValueSelection _choice = ValueSelection.Reels();
        bool _ready;
        bool _optionGuard;
        string _period = "Aylık";
        int _compareYear;
        readonly bool _profit;
        readonly bool _groupScreen;
        int _profitKind;
        int _page;
        string _shape = "Bar";
        string _amountFormat = "N0";
        double _axisMin;
        double _axisMax = 1;
        DataTable _groupGrid;
        bool _groupGuard;
        decimal[] _budget = new decimal[13];
        decimal[] _actual = new decimal[13];
        decimal[] _budgetPrior = new decimal[13];
        decimal[] _actualPrior = new decimal[13];
        decimal[] _wBudget = new decimal[13];
        decimal[] _wActual = new decimal[13];
        decimal[] _wBudgetPrior = new decimal[13];
        decimal[] _wActualPrior = new decimal[13];
        decimal[] _eBudget = new decimal[13];
        decimal[] _eActual = new decimal[13];
        decimal[] _eBudgetPrior = new decimal[13];
        decimal[] _eActualPrior = new decimal[13];
        int _dataYear;
        int _dataCompare;
        int _dataPage = -1;
        bool _fitHooked;
        double _face = 10;
        Geometry _trackFront = Geometry.Empty;
        Geometry _trackTop = Geometry.Empty;
        Geometry _trackSide = Geometry.Empty;

        public ReportBase ActivePolicy => _policy;
        public List<WashBar> Totals { get; private set; } = new List<WashBar>();
        public List<WashBar> Legend { get; private set; } = new List<WashBar>();
        public List<WashGroup> Months { get; private set; } = new List<WashGroup>();
        public List<WashTableRow> TableRows { get; private set; } = new List<WashTableRow>();
        public double ColumnWidth { get; private set; } = 72;
        public double BarWidth { get; private set; } = 16;
        public string AxisTop { get; private set; } = "";
        public string AxisMid { get; private set; } = "";
        public List<string> AxisTicks { get; private set; } = new List<string>();
        public string AxisBottom { get; private set; } = "0";
        public List<string> GroupChoices { get; private set; } = new List<string>();
        public string SelectedGroup
        {
            get => _selectedGroup;
            set
            {
                if (_groupGuard || string.Equals(_selectedGroup, value, StringComparison.Ordinal))
                    return;
                _selectedGroup = value ?? "";
                OnPropertyChanged(nameof(SelectedGroup));
                OnPropertyChanged(nameof(ChartSubtitle));
                if (_ready && _page == PageGroup && _groupGrid != null)
                {
                    SliceGroup();
                    Present();
                }
            }
        }
        string _selectedGroup = "";
        public bool IsKgPage
        {
            get => _page == PageKg;
            set { if (value) UsePage(PageKg); }
        }
        public bool IsNetPage
        {
            get => _page == PageNet;
            set { if (value) UsePage(PageNet); }
        }
        public bool IsGroupPage
        {
            get => _page == PageGroup;
            set { if (value) UsePage(PageGroup); }
        }
        public bool IsKarPage
        {
            get => _profit && _page != PageGroup && _profitKind == 0;
            set { if (value) UseProfit(0); }
        }
        public bool IsAmortPage
        {
            get => _profit && _page != PageGroup && _profitKind == 1;
            set { if (value) UseProfit(1); }
        }
        public bool IsEbitdaPage
        {
            get => _profit && _page != PageGroup && _profitKind == 2;
            set { if (value) UseProfit(2); }
        }
        public string ChartTitle
        {
            get
            {
                if (_page == PageGroup)
                    return "Bütçe Grup";
                if (_profit)
                    return _profitKind == 2 ? "E Bitda Kar / Zarar" : _profitKind == 1 ? "Amortisman Hariç Kar / Zarar" : "Kar / Zarar";
                if (_page == PageNet)
                    return "Yıkama Kg Net Gelir";
                return "Yıkama Kg";
            }
        }
        public string ChartSubtitle
        {
            get
            {
                if (_page == PageGroup)
                    return string.IsNullOrWhiteSpace(_selectedGroup) ? "Bütçe grup" : _selectedGroup;
                if (_profit)
                    return "Kapak karşılaştırması";
                if (_page == PageNet)
                    return "Net gelir kg";
                return "Kapak tonajı";
            }
        }
        public Visibility TabsVisibility => _profit || _groupScreen ? Visibility.Collapsed : Visibility.Visible;
        public Visibility ProfitTabsVisibility => _profit ? Visibility.Visible : Visibility.Collapsed;
        public GridLength LabelColumnWidth => new GridLength(190);
        public Visibility ClassicVisibility { get; private set; } = Visibility.Visible;
        public Visibility TrendVisibility { get; private set; } = Visibility.Collapsed;
        public Visibility PieVisibility { get; private set; } = Visibility.Collapsed;
        public Visibility LabelRowVisibility { get; private set; } = Visibility.Visible;
        public Visibility GroupPickVisibility { get; private set; } = Visibility.Collapsed;
        public Visibility TotalVisibility { get; private set; } = Visibility.Collapsed;
        public string PlotCaption { get; private set; } = "";
        public string PeriodLabel { get; private set; } = "";
        public string ValueLabel { get; private set; } = "";
        public Visibility PlotVisibility { get; private set; } = Visibility.Visible;
        public Visibility EmptyVisibility { get; private set; } = Visibility.Collapsed;
        public string StatusText { get; private set; } = "";

        public WashKgChartPM(IContainerExtension container)
            : this(container, false)
        {
        }

        protected WashKgChartPM(IContainerExtension container, bool profit)
            : this(container, profit, false)
        {
        }

        protected WashKgChartPM(IContainerExtension container, bool profit, bool groupScreen)
            : base(container)
        {
            _profit = profit;
            _groupScreen = groupScreen;
            if (groupScreen)
                _page = PageGroup;
            ChartSeriesColors.Watch(this);
        }

        internal void RepaintSeriesColors()
        {
            if (!_ready)
                return;
            DispatcherObject view = ActiveViewControl as DispatcherObject;
            if (view == null)
                return;
            if (!view.Dispatcher.CheckAccess())
            {
                view.Dispatcher.BeginInvoke(new Action(RepaintSeriesColors));
                return;
            }
            Present();
        }

        public override void Init()
        {
            base.Init();
            ChartSeriesColors.Current.Load(BudgetDb.CompanyId);
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            int refresh = _groupScreen ? 3875 : _profit ? 3897 : 3894;
            CmdList.AddCmd(refresh, "WashKgRefreshCommand", Text("Yenile"), p => Load(true), null);
            CmdList.AddCmd(refresh + 1, "WashKgPrintCommand", Text("Yazdır"), p => PrintChart(), null);
            CmdList.AddCmd(refresh + 2, "WashKgExcelCommand", Text("Excel Aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text(ChartTitle);
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                if (_policy != null)
                    _policy.OptionsPanelExpanded = true;
            }
            if (_compareYear == 0)
                _compareYear = Year > 2000 ? Year - 1 : Year;
            Load(false);
            ApplyAllMonths();
            PushValueChoice();
            EnsureFit();
            _ready = true;
        }

        protected override void OnYearChanged()
        {
            if (_policy == null || _optionGuard)
                return;
            _optionGuard = true;
            _policy.FindOption(YearComparePolicy.YearOption)?.SelItem(Year);
            _optionGuard = false;
            Load(true);
        }

        void EnsurePolicy()
        {
            if (_policy != null)
                return;
            _policy = new YearComparePolicy(_container);
            _policy.LoadOptions();
            _policy.AddChartShape();
            _policy.AddChartTotal();
            SyncShapeOption();
            int compare = _policy.ReadInt(YearComparePolicy.CompareYearOption, Year > 2000 ? Year - 1 : Year);
            if (compare >= 2000)
                _compareYear = compare;
            _period = _policy.ReadString(YearComparePolicy.PeriodOption, _period);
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
            string name = ops?.Name ?? string.Empty;
            if (string.Equals(name, YearComparePolicy.YearOption, StringComparison.OrdinalIgnoreCase))
            {
                int year = _policy.ReadInt(YearComparePolicy.YearOption, Year);
                if (year >= 2000 && year != Year)
                    Year = year;
                else if (_ready)
                    Load(true);
                return;
            }
            if (string.Equals(name, YearComparePolicy.CompareYearOption, StringComparison.OrdinalIgnoreCase))
            {
                int compare = _policy.ReadInt(YearComparePolicy.CompareYearOption, _compareYear);
                if (compare >= 2000)
                    _compareYear = compare;
                if (_ready)
                    Load(true);
                return;
            }
            if (string.Equals(name, YearComparePolicy.PeriodOption, StringComparison.OrdinalIgnoreCase))
            {
                _period = _policy.ReadString(YearComparePolicy.PeriodOption, _period);
                if (WantsAllMonths(_period))
                    ApplyAllMonths();
                if (_ready)
                    Present();
                return;
            }
            if (string.Equals(name, YearComparePolicy.ValueChoiceOption, StringComparison.OrdinalIgnoreCase)
                || YearComparePolicy.IsValueKey(name))
            {
                PullChoice();
                if (_ready)
                    Present();
                return;
            }
            if (string.Equals(name, YearComparePolicy.ShapeOption, StringComparison.OrdinalIgnoreCase))
            {
                if (_ready)
                    Present();
                return;
            }
            if (string.Equals(name, YearComparePolicy.DiffOption, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, YearComparePolicy.RateOption, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, YearComparePolicy.TotalOption, StringComparison.OrdinalIgnoreCase))
            {
                if (_ready)
                    Present();
                return;
            }
            if (string.Equals(name, YearComparePolicy.MonthGroup, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_policy?.ReadString(YearComparePolicy.PeriodOption, _period), "Dönemsel", StringComparison.CurrentCultureIgnoreCase)
                && _ready)
                Present();
        }

        void Load(bool reload)
        {
            SyncChoiceCaptions();
            PullChoice();
            int year = _policy != null ? _policy.ReadInt(YearComparePolicy.YearOption, Year) : Year;
            if (year < 2000)
                year = Year > 2000 ? Year : BudgetSettings.WorkingYear;
            int compare = _compareYear > 0 ? _compareYear : year - 1;
            if (_policy != null)
                compare = _policy.ReadInt(YearComparePolicy.CompareYearOption, compare);
            _period = _policy != null ? _policy.ReadString(YearComparePolicy.PeriodOption, _period) : _period;
            try
            {
                int companyId = BudgetDb.CompanyId;
                if (companyId <= 0)
                {
                    _budget = _actual = _budgetPrior = _actualPrior = new decimal[13];
                    StatusText = Text("Şirket seçili değil.");
                    ClearChart();
                    ApplyHeader(year, compare);
                    Raise();
                    return;
                }
                if (reload || _dataYear != year || _dataCompare != compare || _dataPage != _page)
                {
                    if (reload)
                    {
                        BudgetCoverService.Forget(companyId, year);
                        BudgetCoverService.Forget(companyId, compare);
                    }
                    if (_page == PageGroup)
                        ReadGroup(companyId, year, compare);
                    else if (_profit)
                        ReadProfit(companyId, year, compare);
                    else
                    {
                        ReadSeries(companyId, year, true, out _budget, out _wBudget);
                        ReadSeries(companyId, year, false, out _actual, out _wActual);
                        ReadSeries(companyId, compare, true, out _budgetPrior, out _wBudgetPrior);
                        ReadSeries(companyId, compare, false, out _actualPrior, out _wActualPrior);
                    }
                    _dataYear = year;
                    _dataCompare = compare;
                    _dataPage = _page;
                }
            }
            catch (Exception ex)
            {
                StatusText = ex.Message;
                ClearChart();
                ApplyHeader(year, compare);
                Raise();
                return;
            }
            Present();
        }

        void UsePage(int page)
        {
            if (_page == page)
                return;
            _page = page;
            OnPropertyChanged(nameof(IsKgPage));
            OnPropertyChanged(nameof(IsNetPage));
            OnPropertyChanged(nameof(IsGroupPage));
            OnPropertyChanged(nameof(IsKarPage));
            OnPropertyChanged(nameof(IsAmortPage));
            OnPropertyChanged(nameof(IsEbitdaPage));
            OnPropertyChanged(nameof(ChartTitle));
            OnPropertyChanged(nameof(ChartSubtitle));
            OnPropertyChanged(nameof(GroupPickVisibility));
            PmTitle = Text(ChartTitle);
            if (_ready)
                Load(true);
        }

        void Present()
        {
            _amountFormat = !_profit && _page == PageNet ? "N2" : "N0";
            _shape = _page == PageGroup ? ReadShape() : "Bar";
            SyncShapeOption();
            int year = _dataYear > 0 ? _dataYear : Year;
            int compare = _dataCompare > 0 ? _dataCompare : (_compareYear > 0 ? _compareYear : year - 1);
            ApplyHeader(year, compare);
            int[] months = ColumnMonths();
            WashGroup total = BuildGroup(_period == "Dönemsel" ? "Yıl Toplamı" : "Toplam", year, compare, AllMonths());
            Meter(total.Bars);
            Totals = total.Bars;
            Legend = total.Bars.Select(bar => new WashBar { Caption = bar.Caption, Brush = bar.Brush }).ToList();
            var monthsGroups = new List<WashGroup>();
            if (_period == "Yıllık")
                monthsGroups.Add(BuildGroup(year.ToString(System.Globalization.CultureInfo.InvariantCulture), year, compare, AllMonths()));
            else
            {
                foreach (int month in months)
                    monthsGroups.Add(BuildGroup(BudgetManagementConsts.MonthName(month), year, compare, new[] { month }));
                if (ShowTotals && monthsGroups.Count > 0 && !months.Contains(12))
                    monthsGroups.Add(BuildGroup("Toplam", year, compare, months.Length == 0 ? AllMonths() : months));
            }
            bool hasTotal = monthsGroups.Count > 1
                && string.Equals(monthsGroups[monthsGroups.Count - 1].Title, "Toplam", StringComparison.OrdinalIgnoreCase);
            bool shareScale = _profit || !hasTotal || _page != PageKg || _period == "Yıllık" || monthsGroups.Count < 2;
            double min = 0d;
            double max = 0d;
            int last = shareScale ? monthsGroups.Count : Math.Max(0, monthsGroups.Count - 1);
            for (int index = 0; index < last; index++)
            foreach (WashBar bar in monthsGroups[index].Bars)
            {
                double value = (double)bar.Value;
                if (_profit || _page == PageGroup)
                {
                    min = Math.Min(min, value);
                    max = Math.Max(max, value);
                }
                else
                    max = Math.Max(max, Math.Abs(value));
            }
            if (max <= min)
                max = min + 1d;
            _axisMin = min;
            _axisMax = max;
            if (shareScale)
                Scale(monthsGroups);
            else
            {
                Scale(monthsGroups.Take(monthsGroups.Count - 1).ToList());
                Scale(new List<WashGroup> { monthsGroups[monthsGroups.Count - 1] });
            }
            Months = monthsGroups;
            TableRows = BuildTable(monthsGroups);
            AxisTop = Compact((decimal)max);
            AxisMid = Compact((decimal)(min + (max - min) / 2d));
            AxisTicks = Ticks(min, max);
            AxisBottom = Compact((decimal)min);
            bool groupPage = _page == PageGroup;
            ClassicVisibility = groupPage ? Visibility.Collapsed : Visibility.Visible;
            TrendVisibility = (groupPage && _shape != "Pasta") || (!groupPage && _profit) ? Visibility.Visible : Visibility.Collapsed;
            PieVisibility = groupPage && _shape == "Pasta" ? Visibility.Visible : Visibility.Collapsed;
            LabelRowVisibility = _page == PageGroup ? Visibility.Hidden : Visibility.Visible;
            GroupPickVisibility = _page == PageGroup ? Visibility.Visible : Visibility.Collapsed;
            TotalVisibility = ShowTotals ? Visibility.Visible : Visibility.Collapsed;
            PlotCaption = _period == "Yıllık" ? "Yıllık" : "Aylar";
            PlotVisibility = monthsGroups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyVisibility = _period != "Yıllık" && monthsGroups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            string span = _period == "Yıllık" ? "yıllık" : _period == "Dönemsel" ? "dönemsel" : "aylık";
            string face = _page == PageGroup ? "bütçe grup" : _profit ? (_profitKind == 2 ? "e bitda kar" : _profitKind == 1 ? "amortisman hariç kar" : "kar / zarar") : _page == PageNet ? "net gelir kg" : "yıkama kg";
            StatusText = Text(ValueLabel + " · " + span + " · " + face + (_page == PageGroup ? " · " + _shape : ""));
            Raise();
            FrameworkElement host = FCtrl("ChartColumns") as FrameworkElement;
            if (host != null)
                host.Dispatcher.BeginInvoke(new Action(EnsureFit), DispatcherPriority.Loaded);
        }

        void EnsureFit()
        {
            FrameworkElement host = FCtrl("ChartColumns") as FrameworkElement;
            if (host == null)
                return;
            if (!_fitHooked)
            {
                _fitHooked = true;
                host.SizeChanged += (sender, args) => ApplyFit(args.NewSize.Width);
            }
            ApplyFit(host.ActualWidth);
        }

        void ApplyFit(double hostWidth)
        {
            int count = Months == null ? 0 : Months.Count;
            if (count == 0 || hostWidth < 40)
            {
                DrawOverlay();
                return;
            }
            int series = 1;
            foreach (WashGroup group in Months)
                series = Math.Max(series, group.Bars == null ? 0 : group.Bars.Count);
            double column = Math.Floor(hostWidth / count);
            if (column < 28)
                column = 28;
            double slot = Math.Floor(column / series);
            if (slot < 8)
                slot = 8;
            double face = slot - Depth;
            if (face < 4)
                face = 4;
            if (Math.Abs(column - ColumnWidth) < 0.5 && Math.Abs(slot - BarWidth) < 0.5 && Math.Abs(face - _face) < 0.5)
            {
                DrawOverlay();
                return;
            }
            ColumnWidth = column;
            BarWidth = slot;
            _face = face;
            RebuildTracks();
            foreach (WashGroup group in Months)
            foreach (WashBar bar in group.Bars)
                Faces(bar);
            OnPropertyChanged(nameof(ColumnWidth));
            OnPropertyChanged(nameof(BarWidth));
            OnPropertyChanged(nameof(Months));
            DrawOverlay();
        }

        void RebuildTracks()
        {
            _trackFront = Box(new Rect(0, Depth, _face, BarMax));
            _trackTop = Quad(0, Depth, Depth, 0, _face + Depth, 0, _face, Depth);
            _trackSide = Quad(_face, Depth, _face + Depth, 0, _face + Depth, BarMax, _face, Depth + BarMax);
        }

        void ApplyHeader(int year, int compare)
        {
            PeriodLabel = string.IsNullOrWhiteSpace(_period) ? "" : _period;
            ValueLabel = _policy == null
                ? year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Reel, " + compare.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Reel"
                : _policy.Describe(_choice, year, compare);
        }

        void ExportExcel()
        {
            if (Months == null || Months.Count == 0 || TableRows == null || TableRows.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            string sheetName = _page == PageGroup ? "Butce Grup" : _profit ? (_profitKind == 2 ? "E Bitda" : _profitKind == 1 ? "Amortisman Haric" : "Kar Zarar") : _page == PageNet ? "Net Gelir" : "Yıkama Kg";
            string name = ChartTitle;
            if (!string.IsNullOrWhiteSpace(PeriodLabel))
                name += " " + PeriodLabel;
            string title = ChartTitle;
            if (!string.IsNullOrWhiteSpace(PeriodLabel))
                title += " · " + PeriodLabel;
            if (!string.IsNullOrWhiteSpace(ValueLabel))
                title += " · " + ValueLabel;
            const int header = 5;
            var colors = new List<string>();
            var categories = new List<string>();
            var seriesNames = new List<string>();
            var seriesValues = new List<IList<decimal>>();
            foreach (WashGroup month in Months)
                categories.Add(month.Title ?? "");
            for (int row = 0; row < TableRows.Count; row++)
            {
                seriesNames.Add(TableRows[row].Caption ?? "");
                var numbers = new List<decimal>();
                string color = "1D4ED8";
                for (int column = 0; column < Months.Count; column++)
                {
                    WashBar bar = Months[column].Bars != null && row < Months[column].Bars.Count ? Months[column].Bars[row] : null;
                    numbers.Add(bar == null ? 0m : bar.Value);
                    if (column == 0 && bar != null)
                        color = Hex(bar.Brush);
                }
                colors.Add(color);
                seriesValues.Add(numbers);
            }
            string path = ExcelWrite.Prepare(name);
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet sheet = book.Worksheets.Add(sheetName);
                sheet.Cell(1, 1).Value = BudgetTitle.Words(ChartTitle);
                sheet.Cell(1, 1).Style.Font.Bold = true;
                sheet.Cell(1, 1).Style.Font.FontSize = 14;
                sheet.Cell(2, 1).Value = "Dönem";
                sheet.Cell(2, 2).Value = PeriodLabel ?? "";
                sheet.Cell(3, 1).Value = "Yıl Veri Değerleri";
                sheet.Cell(3, 2).Value = ValueLabel ?? "";
                ExcelWrite.Header(sheet.Cell(header, 1), "");
                for (int column = 0; column < Months.Count; column++)
                    ExcelWrite.Header(sheet.Cell(header, column + 2), Months[column].Title);
                for (int row = 0; row < TableRows.Count; row++)
                {
                    ExcelWrite.Header(sheet.Cell(header + 1 + row, 1), seriesNames[row]);
                    for (int column = 0; column < seriesValues[row].Count; column++)
                    {
                        IXLCell cell = sheet.Cell(header + 1 + row, column + 2);
                        cell.Value = seriesValues[row][column];
                        cell.Style.NumberFormat.Format = _page == PageNet ? "#,##0.00" : "#,##0";
                    }
                }
                sheet.SheetView.FreezeRows(header);
                sheet.Columns().AdjustToContents();
                ReportStamp.Save(book, path);
            }
            WashKgExcelChart.Add(path, sheetName, header, TableRows.Count, Months.Count, title, colors, categories, seriesValues, seriesNames);
            ExcelWrite.Show(path);
        }

        static string Hex(Brush brush)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            if (solid == null)
                return "1D4ED8";
            Color color = solid.Color;
            return color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        void PrintChart()
        {
            FrameworkElement header = FCtrl("ChartHeader") as FrameworkElement;
            FrameworkElement cards = FCtrl("ChartCards") as FrameworkElement;
            if (header == null || header.ActualWidth < 1)
            {
                Warn(Text("Yazdırılacak grafik yok."));
                return;
            }

            PrintDialog dialog = new PrintDialog();
            try
            {
                if (dialog.PrintTicket == null)
                    dialog.PrintTicket = new PrintTicket();
                dialog.PrintTicket.PageOrientation = PageOrientation.Landscape;
            }
            catch (Exception ex)
            {
                Warn(Text("Yazıcı yatay sayfa düzenini kabul etmedi.") + " " + ex.Message);
            }

            bool? accepted;
            try
            {
                accepted = dialog.ShowDialog();
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            if (accepted != true)
                return;

            FrameworkElement button = FCtrl("ChartActions") as FrameworkElement;
            FrameworkElement axis = FCtrl("ChartSide") as FrameworkElement ?? FCtrl("ChartAxis") as FrameworkElement;
            FrameworkElement months = FCtrl("ChartMonths") as FrameworkElement;
            FrameworkElement empty = FCtrl("ChartEmpty") as FrameworkElement;
            FrameworkElement tableLabels = FCtrl("ChartTableLabels") as FrameworkElement;
            FrameworkElement tableBody = FCtrl("ChartTableBody") as FrameworkElement;
            Visibility buttonVisibility = Visibility.Visible;
            if (button != null)
            {
                buttonVisibility = button.Visibility;
                button.Visibility = Visibility.Collapsed;
                header.UpdateLayout();
            }
            try
            {
                double y = 0;
                double width = header.ActualWidth;
                double height = header.ActualHeight;
                if (cards != null)
                {
                    width = Math.Max(width, cards.ActualWidth);
                    height += 14 + cards.ActualHeight;
                }
                bool plot = PlotVisibility == Visibility.Visible && months != null && months.ActualWidth > 1 && months.ActualHeight > 1;
                double axisW = plot && axis != null ? axis.ActualWidth : 0;
                double axisH = plot && axis != null ? axis.ActualHeight : 0;
                double monthsW = plot ? months.ActualWidth : 0;
                double monthsH = plot ? months.ActualHeight : 0;
                if (plot)
                {
                    width = Math.Max(width, axisW + monthsW);
                    height += 14 + Math.Max(axisH, monthsH);
                }
                else if (EmptyVisibility == Visibility.Visible && empty != null)
                    height += 14 + Math.Max(24, empty.ActualHeight);
                bool table = PlotVisibility == Visibility.Visible && tableBody != null && tableBody.ActualWidth > 1 && tableBody.ActualHeight > 1;
                double tableLabelsW = table && tableLabels != null ? tableLabels.ActualWidth : 0;
                if (table)
                {
                    width = Math.Max(width, tableLabelsW + tableBody.ActualWidth);
                    height += 14 + Math.Max(tableBody.ActualHeight, tableLabels != null ? tableLabels.ActualHeight : 0);
                }
                if (width < 1 || height < 1)
                {
                    Warn(Text("Yazdırılacak grafik yok."));
                    return;
                }

                const double margin = 28;
                double availW = Math.Max(1, dialog.PrintableAreaWidth - margin * 2);
                double availH = Math.Max(1, dialog.PrintableAreaHeight - margin * 2);
                double scale = Math.Min(availW / width, availH / height);
                if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0)
                    scale = 1;
                if (scale > 1)
                    scale = 1;
                double offsetX = margin + Math.Max(0, (availW - width * scale) / 2);

                DrawingVisual page = new DrawingVisual();
                using (DrawingContext dc = page.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));
                    dc.PushTransform(new TranslateTransform(offsetX, margin));
                    dc.PushTransform(new ScaleTransform(scale, scale));
                    Paint(dc, header, 0, y, header.ActualWidth, header.ActualHeight);
                    y += header.ActualHeight + 14;
                    if (cards != null && cards.ActualHeight > 1)
                    {
                        Paint(dc, cards, 0, y, cards.ActualWidth, cards.ActualHeight);
                        y += cards.ActualHeight + 14;
                    }
                    if (plot)
                    {
                        const double axisGap = 0;
                        double plotW = axisW + axisGap + monthsW;
                        double plotH = Math.Max(axisH, monthsH);
                        Pen border = new Pen(Freeze(Color.FromRgb(0xE2, 0xE8, 0xF0)), 1);
                        border.Freeze();
                        dc.DrawRectangle(Brushes.White, border, new Rect(0, y, plotW, plotH));
                        if (axis != null)
                            Paint(dc, axis, 0, y + Math.Max(0, plotH - axisH), axisW, axisH);
                        Paint(dc, months, axisW + axisGap, y + Math.Max(0, plotH - monthsH), monthsW, monthsH);
                        y += plotH + 14;
                    }
                    else if (EmptyVisibility == Visibility.Visible && empty != null)
                    {
                        Paint(dc, empty, 0, y, Math.Max(empty.ActualWidth, 240), Math.Max(empty.ActualHeight, 24));
                        y += Math.Max(empty.ActualHeight, 24) + 14;
                    }
                    if (table)
                    {
                        if (tableLabels != null)
                            Paint(dc, tableLabels, 0, y, tableLabelsW, tableLabels.ActualHeight);
                        Paint(dc, tableBody, tableLabelsW, y, tableBody.ActualWidth, tableBody.ActualHeight);
                    }
                    dc.Pop();
                    dc.Pop();
                    FormattedText stamp = new FormattedText(
                        ReportStamp.Append(ChartTitle, Year),
                        CultureInfo.GetCultureInfo("tr-TR"),
                        FlowDirection.LeftToRight,
                        new Typeface("Segoe UI"),
                        11,
                        Brushes.Black,
                        1.0);
                    stamp.MaxTextWidth = Math.Max(1, dialog.PrintableAreaWidth - margin * 2);
                    dc.DrawText(stamp, new Point(margin, Math.Max(margin, dialog.PrintableAreaHeight - margin - stamp.Height)));
                }
                string job = ChartTitle;
                if (!string.IsNullOrWhiteSpace(PeriodLabel) || !string.IsNullOrWhiteSpace(ValueLabel))
                    job = ChartTitle + " - " + PeriodLabel + " - " + ValueLabel;
                dialog.PrintVisual(page, job);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
            finally
            {
                if (button != null)
                    button.Visibility = buttonVisibility;
            }
        }

        static void Paint(DrawingContext dc, Visual visual, double x, double y, double width, double height)
        {
            if (visual == null || width < 1 || height < 1)
                return;
            VisualBrush brush = new VisualBrush(visual)
            {
                Stretch = Stretch.None,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, width, height),
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, width, height)
            };
            dc.DrawRectangle(brush, null, new Rect(x, y, width, height));
        }

        static List<WashTableRow> BuildTable(List<WashGroup> groups)
        {
            var rows = new List<WashTableRow>();
            if (groups == null || groups.Count == 0)
                return rows;
            int series = 0;
            foreach (WashGroup group in groups)
                series = Math.Max(series, group.Bars == null ? 0 : group.Bars.Count);
            for (int index = 0; index < series; index++)
            {
                WashBar sample = null;
                foreach (WashGroup group in groups)
                {
                    if (group.Bars != null && index < group.Bars.Count)
                    {
                        sample = group.Bars[index];
                        break;
                    }
                }
                if (sample == null)
                    continue;
                var row = new WashTableRow { Caption = sample.Caption, Brush = sample.Brush };
                foreach (WashGroup group in groups)
                {
                    WashBar bar = group.Bars != null && index < group.Bars.Count ? group.Bars[index] : null;
                    row.Cells.Add(new WashTableCell
                    {
                        Text = bar == null ? "" : bar.TableText,
                        Brush = bar == null ? sample.Brush : bar.Brush
                    });
                }
                rows.Add(row);
            }
            return rows;
        }

        WashGroup BuildGroup(string title, int year, int compare, int[] months)
        {
            if (_profit && _page != PageGroup)
                return BuildProfitGroup(title, year, compare, months);
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            decimal selBudget = Aggregate(_budget, _wBudget, months);
            decimal selReel = Aggregate(_actual, _wActual, months);
            decimal cmpBudget = Aggregate(_budgetPrior, _wBudgetPrior, months);
            decimal cmpReel = Aggregate(_actualPrior, _wActualPrior, months);
            string left = year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string right = compare.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var bars = new List<WashBar>();
            if (choice.SelBudget)
                bars.Add(Bar(left + " Bütçe", selBudget, BudgetBrush));
            if (choice.SelReel)
                bars.Add(Bar(left + " Reel", selReel, ReelBrush));
            if (ShowDiff && choice.SelBudget && choice.SelReel)
                bars.Add(GapBar(left + " Fark", selReel, selBudget));
            if (choice.CmpBudget)
                bars.Add(Bar(right + " Bütçe", cmpBudget, CompareBudgetBrush));
            if (choice.CmpReel)
                bars.Add(Bar(right + " Reel", cmpReel, CompareReelBrush));
            if (ShowDiff && choice.CmpBudget && choice.CmpReel)
                bars.Add(GapBar(right + " Fark", cmpReel, cmpBudget));
            if (ShowDiff && choice.CrossYear)
            {
                decimal current = choice.SelBudget ? selBudget : selReel;
                decimal basis = choice.CmpBudget ? cmpBudget : cmpReel;
                bars.Add(GapBar("Fark", current, basis));
            }
            return new WashGroup { Title = title, Bars = bars };
        }

        void UseProfit(int kind)
        {
            if (!_profit)
                return;
            if (kind < 0 || kind > 2)
                kind = 0;
            bool leaveGroup = _page == PageGroup;
            if (!leaveGroup && _profitKind == kind)
                return;
            _profitKind = kind;
            if (leaveGroup)
                _page = PageKg;
            OnPropertyChanged(nameof(IsKarPage));
            OnPropertyChanged(nameof(IsAmortPage));
            OnPropertyChanged(nameof(IsEbitdaPage));
            OnPropertyChanged(nameof(IsGroupPage));
            OnPropertyChanged(nameof(ChartTitle));
            OnPropertyChanged(nameof(ChartSubtitle));
            PmTitle = Text(ChartTitle);
            if (!_ready)
                return;
            if (leaveGroup)
                Load(true);
            else
                Present();
        }

        WashGroup BuildProfitGroup(string title, int year, int compare, int[] months)
        {
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            decimal[] budget = _profitKind == 2 ? _eBudget : _profitKind == 1 ? _wBudget : _budget;
            decimal[] actual = _profitKind == 2 ? _eActual : _profitKind == 1 ? _wActual : _actual;
            decimal[] budgetPrior = _profitKind == 2 ? _eBudgetPrior : _profitKind == 1 ? _wBudgetPrior : _budgetPrior;
            decimal[] actualPrior = _profitKind == 2 ? _eActualPrior : _profitKind == 1 ? _wActualPrior : _actualPrior;
            decimal selBudget = Sum(budget, months);
            decimal selReel = Sum(actual, months);
            decimal cmpBudget = Sum(budgetPrior, months);
            decimal cmpReel = Sum(actualPrior, months);
            string left = year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string right = compare.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var bars = new List<WashBar>();
            if (choice.SelBudget)
                bars.Add(Bar(left + " Bütçe", selBudget, BudgetBrush));
            if (choice.SelReel)
                bars.Add(Bar(left + " Reel", selReel, ReelBrush));
            if (ShowDiff && choice.SelBudget && choice.SelReel)
                bars.Add(GapBar(left + " Fark", selReel, selBudget));
            if (choice.CmpBudget)
                bars.Add(Bar(right + " Bütçe", cmpBudget, CompareBudgetBrush));
            if (choice.CmpReel)
                bars.Add(Bar(right + " Reel", cmpReel, CompareReelBrush));
            if (ShowDiff && choice.CmpBudget && choice.CmpReel)
                bars.Add(GapBar(right + " Fark", cmpReel, cmpBudget));
            if (ShowDiff && choice.CrossYear)
            {
                decimal current = choice.SelBudget ? selBudget : selReel;
                decimal basis = choice.CmpBudget ? cmpBudget : cmpReel;
                bars.Add(GapBar("Fark", current, basis));
            }
            return new WashGroup { Title = title, Bars = bars };
        }

        WashBar GapBar(string caption, decimal current, decimal basis)
        {
            decimal gap = current - basis;
            WashBar bar = Bar(caption, gap, gap < 0m ? GapDownBrush : GapBrush);
            if (ShowRate && basis != 0m)
            {
                string rate = ((gap / basis) * 100m).ToString("N1", BudgetManagementConsts.Turkish) + "%";
                bar.ValueText += "\n" + rate;
                bar.TableText += "  " + rate;
            }
            return bar;
        }

        WashBar Bar(string caption, decimal value, Brush brush)
        {
            string text = Amount(value);
            string line1;
            string line2;
            SplitCaption(caption, out line1, out line2);
            return new WashBar
            {
                Caption = caption,
                NameLine1 = line1,
                NameLine2 = line2,
                Value = value,
                ValueText = text,
                TableText = text,
                CompactText = Compact(value),
                Tip = caption + "  " + text,
                Brush = brush,
                LabelBrush = Brushes.Black
            };
        }

        static void Meter(List<WashBar> bars)
        {
            double top = 0d;
            foreach (WashBar bar in bars)
                top = Math.Max(top, Math.Abs((double)bar.Value));
            foreach (WashBar bar in bars)
                bar.Share = top <= 0d || bar.Value == 0m ? 0d : Math.Max(8d, MeterMax * Math.Abs((double)bar.Value) / top);
        }

        void Scale(List<WashGroup> groups)
        {
            double top = 0d;
            foreach (WashGroup group in groups)
            foreach (WashBar bar in group.Bars)
                top = Math.Max(top, Math.Abs((double)bar.Value));
            foreach (WashGroup group in groups)
            foreach (WashBar bar in group.Bars)
            {
                bar.Height = top <= 0d || bar.Value == 0m ? 0d : Math.Max(8d, BarMax * Math.Abs((double)bar.Value) / top);
                Faces(bar);
            }
        }

        /// <summary>Kolonun ön, üst ve yan yüzü. Üst açık, yan koyu olduğunda kolon derin görünür.</summary>
        void Faces(WashBar bar)
        {
            if (_trackFront == Geometry.Empty)
                RebuildTracks();
            bar.TrackFront = _trackFront;
            bar.TrackTop = _trackTop;
            bar.TrackSide = _trackSide;
            Color color = SourceColor(bar.Brush);
            bar.TopBrush = Freeze(Shift(color, 0.42));
            bar.SideBrush = Freeze(Shift(color, -0.32));
            if (_profit && _page != PageGroup)
            {
                FaceFromZero(bar);
                return;
            }
            if (bar.Height <= 0d)
            {
                bar.FrontFace = Geometry.Empty;
                bar.TopFace = Geometry.Empty;
                bar.SideFace = Geometry.Empty;
                PlaceValue(bar, Depth + BarMax);
                return;
            }
            double y = Depth + (BarMax - bar.Height);
            bar.FrontFace = Box(new Rect(0, y, _face, bar.Height));
            bar.TopFace = Quad(0, y, Depth, y - Depth, _face + Depth, y - Depth, _face, y);
            bar.SideFace = Quad(_face, y, _face + Depth, y - Depth, _face + Depth, y + bar.Height - Depth, _face, y + bar.Height);
            PlaceValue(bar, y - Depth);
        }

        static Geometry Box(Rect rect)
        {
            RectangleGeometry geometry = new RectangleGeometry(rect);
            geometry.Freeze();
            return geometry;
        }

        static Geometry Quad(double x1, double y1, double x2, double y2, double x3, double y3, double x4, double y4)
        {
            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(new Point(x1, y1), true, true);
                context.LineTo(new Point(x2, y2), true, false);
                context.LineTo(new Point(x3, y3), true, false);
                context.LineTo(new Point(x4, y4), true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        static Color SourceColor(Brush brush)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            return solid == null ? Colors.SteelBlue : solid.Color;
        }

        static Color Shift(Color color, double amount)
        {
            double target = amount >= 0d ? 255d : 0d;
            double span = Math.Abs(amount);
            byte Mix(byte channel)
            {
                return (byte)Math.Max(0d, Math.Min(255d, channel + (target - channel) * span));
            }
            return Color.FromRgb(Mix(color.R), Mix(color.G), Mix(color.B));
        }

        string Amount(decimal value)
        {
            return value.ToString(_amountFormat, BudgetManagementConsts.Turkish);
        }

        List<string> Ticks(double min, double max)
        {
            var ticks = new List<string>(10);
            double span = max - min;
            for (int slice = 10; slice >= 1; slice--)
                ticks.Add(Compact((decimal)(min + span * slice / 10d)));
            return ticks;
        }

        string ReadShape()
        {
            string shape = _policy == null ? "Çizgi" : _policy.ReadString(YearComparePolicy.ShapeOption, "Çizgi");
            if (shape == "Bar" || shape == "Nokta" || shape == "Pasta" || shape == "Çizgi")
                return shape;
            return "Çizgi";
        }

        /// <summary>Grafik görseli yalnız Bütçe Grup sayfasında işler. Diğer sayfalarda liste seçeneği gizlenir.</summary>
        void SyncShapeOption()
        {
            RepOps shape = _policy?.FindOption(YearComparePolicy.ShapeOption);
            if (shape == null)
                return;
            Visibility show = _page == PageGroup ? Visibility.Visible : Visibility.Collapsed;
            if (shape.Visibility != show)
                shape.Visibility = show;
        }

        string Compact(decimal value)
        {
            decimal abs = Math.Abs(value);
            string sign = value < 0m ? "-" : "";
            if (abs >= 1000000m)
                return sign + (abs / 1000000m).ToString("0.#", BudgetManagementConsts.Turkish) + " Mn";
            if (abs >= 1000m)
                return sign + (abs / 1000m).ToString("0.#", BudgetManagementConsts.Turkish) + " B";
            return Amount(value);
        }

        void ReadGroup(int companyId, int year, int compare)
        {
            DataTable grid;
            string error = YearCompareService.Load(companyId, year, compare, YearCompareService.BudgetGroup, "Bütçe Fiili", out grid);
            _groupGrid = string.IsNullOrEmpty(error) ? grid : null;
            if (!string.IsNullOrEmpty(error))
                StatusText = error;
            RebuildGroupChoices();
            SliceGroup();
        }

        void RebuildGroupChoices()
        {
            var choices = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_groupGrid != null)
            {
                foreach (DataRow row in _groupGrid.Rows)
                {
                    string code = BudgetDb.Str(row["Code"]);
                    if (code.Length == 0 || !seen.Add(code))
                        continue;
                    string name = BudgetDb.Str(row["Name"]);
                    choices.Add(name.Length == 0 ? code : code + " — " + name);
                }
            }
            choices.Sort(StringComparer.CurrentCultureIgnoreCase);
            string keep = _selectedGroup;
            _groupGuard = true;
            GroupChoices = choices;
            _selectedGroup = "";
            foreach (string choice in choices)
            {
                if (string.Equals(choice, keep, StringComparison.Ordinal) || string.Equals(GroupKey(choice), GroupKey(keep), StringComparison.OrdinalIgnoreCase))
                {
                    _selectedGroup = choice;
                    break;
                }
            }
            if (_selectedGroup.Length == 0 && choices.Count > 0)
                _selectedGroup = choices[0];
            _groupGuard = false;
            OnPropertyChanged(nameof(GroupChoices));
            OnPropertyChanged(nameof(SelectedGroup));
            OnPropertyChanged(nameof(ChartSubtitle));
        }

        void SliceGroup()
        {
            _budget = new decimal[13];
            _actual = new decimal[13];
            _budgetPrior = new decimal[13];
            _actualPrior = new decimal[13];
            _wBudget = new decimal[13];
            _wActual = new decimal[13];
            _wBudgetPrior = new decimal[13];
            _wActualPrior = new decimal[13];
            if (_groupGrid == null)
                return;
            string code = GroupKey(_selectedGroup);
            if (code.Length == 0)
                return;
            foreach (DataRow row in _groupGrid.Rows)
            {
                if (!string.Equals(BudgetDb.Str(row["Code"]), code, StringComparison.OrdinalIgnoreCase))
                    continue;
                int month = BudgetDb.Int(row["Month"]);
                if (month < 1 || month > 12)
                    continue;
                _budget[month] += BudgetDb.Dec(row["BudgetThis"]);
                _actual[month] += BudgetDb.Dec(row["ActualThis"]);
                _budgetPrior[month] += BudgetDb.Dec(row["BudgetPrior"]);
                _actualPrior[month] += BudgetDb.Dec(row["ActualPrior"]);
            }
        }

        static string GroupKey(string choice)
        {
            if (string.IsNullOrWhiteSpace(choice))
                return "";
            int cut = choice.IndexOf(" — ", StringComparison.Ordinal);
            return (cut < 0 ? choice : choice.Substring(0, cut)).Trim();
        }

        void DrawOverlay()
        {
            Canvas trend = FCtrl("ChartTrend") as Canvas;
            Canvas pie = FCtrl("ChartPie") as Canvas;
            if (trend != null)
                trend.Children.Clear();
            if (pie != null)
                pie.Children.Clear();
            if (Months == null || Months.Count == 0)
                return;
            if (_profit && _page != PageGroup)
            {
                if (trend != null)
                    DrawZero(trend);
                return;
            }
            if (_page != PageGroup)
                return;
            double width = ColumnWidth * Months.Count;
            if (width < 8)
                return;
            if (_shape == "Pasta")
            {
                if (pie != null)
                    DrawPie(pie, width);
                return;
            }
            if (trend != null)
                DrawTrend(trend, width);
        }

        void DrawZero(Canvas canvas)
        {
            if (canvas == null || Months == null || Months.Count == 0)
                return;
            double width = ColumnWidth * Months.Count;
            if (width < 8)
                return;
            canvas.Width = width;
            double span = _axisMax - _axisMin;
            if (span <= 0d)
                span = 1d;
            double y = PlotTop + _axisMax / span * BarMax;
            canvas.Children.Add(new Line
            {
                X1 = 0,
                X2 = width,
                Y1 = y,
                Y2 = y,
                Stroke = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                StrokeThickness = 1.2
            });
        }

        void FaceFromZero(WashBar bar)
        {
            double span = _axisMax - _axisMin;
            if (span <= 0d)
                span = 1d;
            double yValue = PlotTop + (_axisMax - (double)bar.Value) / span * BarMax;
            double yZero = PlotTop + _axisMax / span * BarMax;
            double top = Math.Min(yValue, yZero);
            double bottom = Math.Max(yValue, yZero);
            if (bar.Value == 0m || bottom - top < 0.5d)
            {
                bar.FrontFace = Geometry.Empty;
                bar.TopFace = Geometry.Empty;
                bar.SideFace = Geometry.Empty;
                PlaceValue(bar, yZero);
                return;
            }
            bar.FrontFace = Box(new Rect(0, top, _face, bottom - top));
            double shift = bar.Value > 0m ? -Depth : Depth;
            double cap = bar.Value > 0m ? top : bottom;
            bar.TopFace = Quad(0, cap, Depth, cap + shift, _face + Depth, cap + shift, _face, cap);
            bar.SideFace = Quad(_face, top, _face + Depth, top + shift, _face + Depth, bottom + shift, _face, bottom);
            PlaceValue(bar, bar.Value > 0m ? cap + shift : bottom + 2);
        }

        static void PlaceValue(WashBar bar, double capY)
        {
            double top = capY - 24;
            if (top < 0)
                top = 0;
            bar.ValueMargin = new Thickness(0, top, 0, 0);
        }

        static void SplitCaption(string caption, out string line1, out string line2)
        {
            string text = caption ?? "";
            int space = text.IndexOf(' ');
            if (space <= 0)
            {
                line1 = text;
                line2 = "";
                return;
            }
            line1 = text.Substring(0, space);
            line2 = text.Substring(space + 1);
        }

        void DrawTrend(Canvas canvas, double width)
        {
            canvas.Width = width;
            double span = _axisMax - _axisMin;
            if (span <= 0d)
                span = 1d;
            double Y(double value)
            {
                return PlotTop + (_axisMax - value) / span * BarMax;
            }
            DrawZero(canvas);
            int series = 0;
            foreach (WashGroup group in Months)
                series = Math.Max(series, group.Bars == null ? 0 : group.Bars.Count);
            if (series == 0)
                return;
            bool bars = _shape == "Bar";
            bool line = _shape == "Çizgi";
            bool dots = _shape != "Bar";
            for (int s = 0; s < series; s++)
            {
                Brush brush = Brushes.SteelBlue;
                var points = new PointCollection();
                Polyline stroke = null;
                if (line)
                {
                    stroke = new Polyline
                    {
                        Points = points,
                        StrokeThickness = 2.2,
                        StrokeLineJoin = PenLineJoin.Round
                    };
                    canvas.Children.Add(stroke);
                }
                for (int i = 0; i < Months.Count; i++)
                {
                    WashBar bar = Months[i].Bars != null && s < Months[i].Bars.Count ? Months[i].Bars[s] : null;
                    if (bar == null)
                        continue;
                    brush = bar.Brush ?? brush;
                    double x = bars
                        ? i * ColumnWidth + s * (ColumnWidth / series) + (ColumnWidth / series) / 2d
                        : i * ColumnWidth + ColumnWidth / 2d;
                    double y = Y((double)bar.Value);
                    points.Add(new Point(x, y));
                    if (bars)
                    {
                        double zeroY = Y(0);
                        double top = Math.Min(y, zeroY);
                        double height = Math.Max(1d, Math.Abs(zeroY - y));
                        double slot = Math.Max(4d, ColumnWidth / series - 4d);
                        var column = new Rectangle
                        {
                            Width = slot,
                            Height = height,
                            Fill = brush,
                            RadiusX = 2,
                            RadiusY = 2
                        };
                        Canvas.SetLeft(column, x - slot / 2d);
                        Canvas.SetTop(column, top);
                        canvas.Children.Add(column);
                    }
                    if (dots)
                    {
                        var dot = new Ellipse
                        {
                            Width = 8,
                            Height = 8,
                            Fill = brush,
                            Stroke = Brushes.White,
                            StrokeThickness = 1.5
                        };
                        Canvas.SetLeft(dot, x - 4);
                        Canvas.SetTop(dot, y - 4);
                        canvas.Children.Add(dot);
                    }
                    double labelWidth = Math.Max(44d, ColumnWidth - 6d);
                    var label = new TextBlock
                    {
                        Text = bar.ValueText,
                        Width = labelWidth,
                        TextAlignment = TextAlignment.Center,
                        FontSize = 9,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.Black
                    };
                    double labelY = bar.Value >= 0m ? y - 16 - s * 11 : y + 6 + s * 11;
                    Canvas.SetLeft(label, x - labelWidth / 2d);
                    Canvas.SetTop(label, labelY);
                    canvas.Children.Add(label);
                }
                if (stroke != null)
                    stroke.Stroke = brush;
            }
        }

        void DrawPie(Canvas canvas, double width)
        {
            canvas.Width = width;
            int series = 0;
            int columns = Months.Count;
            bool dropTotal = columns > 1 && string.Equals(Months[columns - 1].Title, "Toplam", StringComparison.OrdinalIgnoreCase);
            int used = dropTotal ? columns - 1 : columns;
            if (used <= 0)
                return;
            foreach (WashGroup group in Months)
                series = Math.Max(series, group.Bars == null ? 0 : group.Bars.Count);
            if (series == 0)
                return;
            double pieWidth = Math.Max(160d, width / series);
            double radius = Math.Min(120d, pieWidth / 2d - 36d);
            if (radius < 36d)
                radius = 36d;
            double cy = PlotTop + radius + 8d;
            for (int s = 0; s < series; s++)
            {
                double total = 0d;
                var values = new double[used];
                string caption = "";
                for (int i = 0; i < used; i++)
                {
                    WashBar bar = Months[i].Bars != null && s < Months[i].Bars.Count ? Months[i].Bars[s] : null;
                    values[i] = bar == null ? 0d : Math.Abs((double)bar.Value);
                    total += values[i];
                    if (caption.Length == 0 && bar != null)
                        caption = bar.Caption ?? "";
                }
                double cx = pieWidth * s + pieWidth / 2d;
                var title = new TextBlock
                {
                    Text = caption,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A))
                };
                Canvas.SetLeft(title, cx - radius);
                Canvas.SetTop(title, 0);
                canvas.Children.Add(title);
                if (total <= 0d)
                    continue;
                double angle = -90d;
                for (int i = 0; i < used; i++)
                {
                    if (values[i] <= 0d)
                        continue;
                    double sweep = values[i] / total * 360d;
                    Brush fill = MonthBrush(i);
                    if (sweep >= 359.9d)
                    {
                        var disk = new Ellipse { Width = radius * 2, Height = radius * 2, Fill = fill };
                        Canvas.SetLeft(disk, cx - radius);
                        Canvas.SetTop(disk, cy - radius);
                        canvas.Children.Add(disk);
                    }
                    else
                        canvas.Children.Add(Wedge(cx, cy, radius, angle, sweep, fill));
                    if (sweep >= 18d)
                    {
                        double mid = (angle + sweep / 2d) * Math.PI / 180d;
                        var tag = new TextBlock
                        {
                            Text = Months[i].Title,
                            FontSize = 10,
                            Foreground = Brushes.White,
                            FontWeight = FontWeights.SemiBold
                        };
                        Canvas.SetLeft(tag, cx + Math.Cos(mid) * radius * 0.62 - 16);
                        Canvas.SetTop(tag, cy + Math.Sin(mid) * radius * 0.62 - 8);
                        canvas.Children.Add(tag);
                    }
                    angle += sweep;
                }
            }
        }

        static System.Windows.Shapes.Path Wedge(double cx, double cy, double radius, double start, double sweep, Brush brush)
        {
            double a0 = start * Math.PI / 180d;
            double a1 = (start + sweep) * Math.PI / 180d;
            var figure = new PathFigure { StartPoint = new Point(cx, cy), IsClosed = true };
            figure.Segments.Add(new LineSegment(new Point(cx + Math.Cos(a0) * radius, cy + Math.Sin(a0) * radius), true));
            figure.Segments.Add(new ArcSegment(
                new Point(cx + Math.Cos(a1) * radius, cy + Math.Sin(a1) * radius),
                new Size(radius, radius),
                0,
                sweep > 180d,
                SweepDirection.Clockwise,
                true));
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            geometry.Freeze();
            return new System.Windows.Shapes.Path { Data = geometry, Fill = brush };
        }

        Brush MonthBrush(int month)
        {
            Color[] colors =
            {
                Color.FromRgb(0x1D, 0x4E, 0xD8),
                Color.FromRgb(0x15, 0x80, 0x3D),
                Color.FromRgb(0xC2, 0x41, 0x0C),
                Color.FromRgb(0x6D, 0x28, 0xD9),
                Color.FromRgb(0x0F, 0x76, 0x6E),
                Color.FromRgb(0xB4, 0x53, 0x09),
                Color.FromRgb(0xBE, 0x12, 0x3C),
                Color.FromRgb(0x1E, 0x40, 0xAF),
                Color.FromRgb(0x4D, 0x7C, 0x0F),
                Color.FromRgb(0x7C, 0x3A, 0xED),
                Color.FromRgb(0x0E, 0x74, 0x90),
                Color.FromRgb(0xB9, 0x1C, 0x1C)
            };
            int index = month < 0 ? 0 : month % colors.Length;
            return Freeze(colors[index]);
        }

        void ClearChart()
        {
            Totals = new List<WashBar>();
            Legend = new List<WashBar>();
            Months = new List<WashGroup>();
            TableRows = new List<WashTableRow>();
            ColumnWidth = 72;
            BarWidth = 16;
            AxisTop = "";
            AxisMid = "";
            AxisTicks = Ticks(0, 0);
            AxisBottom = "0";
            PlotCaption = "";
            PlotVisibility = Visibility.Collapsed;
            EmptyVisibility = Visibility.Visible;
        }

        decimal Aggregate(decimal[] values, decimal[] weight, int[] months)
        {
            if (_page != PageNet)
                return Sum(values, months);
            decimal numerator = 0m;
            decimal kg = 0m;
            if (values == null || months == null)
                return 0m;
            foreach (int month in months)
            {
                if (month < 1 || month >= values.Length)
                    continue;
                decimal w = weight != null && month < weight.Length ? weight[month] : 0m;
                if (w == 0m)
                    continue;
                numerator += values[month] * w;
                kg += w;
            }
            return kg == 0m ? 0m : numerator / kg;
        }

        static decimal Sum(decimal[] values, int[] months)
        {
            decimal total = 0m;
            if (values == null || months == null)
                return total;
            foreach (int month in months)
                if (month >= 1 && month < values.Length)
                    total += values[month];
            return total;
        }

        void ReadProfit(int companyId, int year, int compare)
        {
            ReadProfitYear(companyId, year, out _budget, out _actual, out _wBudget, out _wActual, out _eBudget, out _eActual);
            ReadProfitYear(companyId, compare, out _budgetPrior, out _actualPrior, out _wBudgetPrior, out _wActualPrior, out _eBudgetPrior, out _eActualPrior);
        }

        /// <summary>Karşılaştırma Sonuçları kapak satırı. Bütçe Months, fiili ActualMonths.</summary>
        static void ReadProfitYear(int companyId, int year, out decimal[] karBudget, out decimal[] karActual, out decimal[] ahBudget, out decimal[] ahActual, out decimal[] ebitdaBudget, out decimal[] ebitdaActual)
        {
            karBudget = new decimal[13];
            karActual = new decimal[13];
            ahBudget = new decimal[13];
            ahActual = new decimal[13];
            ebitdaBudget = new decimal[13];
            ebitdaActual = new decimal[13];
            foreach (BudgetReportResultRow row in BudgetDetailEngine.CoverCompareRows(companyId, year, true))
            {
                if (row?.LineCode == null)
                    continue;
                if (row.LineCode.Equals("KAR", StringComparison.OrdinalIgnoreCase))
                {
                    CopyMonths(row.Months, karBudget);
                    CopyMonths(row.ActualMonths, karActual);
                }
                else if (row.LineCode.Equals("KAR_AMORT", StringComparison.OrdinalIgnoreCase))
                {
                    CopyMonths(row.Months, ahBudget);
                    CopyMonths(row.ActualMonths, ahActual);
                }
                else if (row.LineCode.Equals("EBITDA", StringComparison.OrdinalIgnoreCase))
                {
                    CopyMonths(row.Months, ebitdaBudget);
                    CopyMonths(row.ActualMonths, ebitdaActual);
                }
            }
        }

        static void CopyMonths(decimal[] source, decimal[] target)
        {
            if (source == null || target == null)
                return;
            Array.Copy(source, target, Math.Min(source.Length, target.Length));
        }

        void ReadSeries(int companyId, int year, bool budget, out decimal[] values, out decimal[] weight)
        {
            values = new decimal[13];
            weight = new decimal[13];
            CoverData data = budget
                ? BudgetCoverService.ReadBudget(companyId, year)
                : BudgetCoverService.ReadActual(companyId, year);
            if (data == null)
                return;
            bool[] use = new bool[13];
            for (int month = 1; month <= 12; month++)
                use[month] = true;
            if (_page != PageNet)
            {
                if (data.Tonaj != null)
                    values = data.Tonaj;
                return;
            }
            CoverLine picked = null;
            CoverLine ton = null;
            foreach (CoverLine line in BudgetCoverService.BuildForm(data, use, false))
            {
                if (line == null)
                    continue;
                if (line.Code == "NET_KG")
                    picked = line;
                else if (line.Code == "TONAJ")
                    ton = line;
            }
            if (picked?.Months != null)
                values = picked.Months;
            if (ton?.Months != null)
                weight = ton.Months;
        }

        static int[] AllMonths()
        {
            return Enumerable.Range(1, 12).ToArray();
        }

        int[] ColumnMonths()
        {
            if (_period != "Dönemsel")
                return AllMonths();
            int[] months = _policy?.ReadMonths();
            return months == null || months.Length == 0 ? Array.Empty<int>() : months;
        }

        bool ShowTotals => _policy != null && _policy.ReadInt(YearComparePolicy.TotalOption, 0) == 1;

        bool ShowDiff => _policy != null && _policy.ReadInt(YearComparePolicy.DiffOption, 0) == 1;

        bool ShowRate => _policy != null && _policy.ReadInt(YearComparePolicy.RateOption, 0) == 1;

        static bool WantsAllMonths(string period)
        {
            return string.Equals(period, "Aylık", StringComparison.CurrentCultureIgnoreCase)
                || string.Equals(period, "Dönemsel", StringComparison.CurrentCultureIgnoreCase);
        }

        void PullChoice()
        {
            _choice = _policy != null ? _policy.ReadValueSelection() : ValueSelection.Reels();
        }

        void SyncChoiceCaptions()
        {
            if (_policy == null)
                return;
            int year = _policy.ReadInt(YearComparePolicy.YearOption, Year);
            int compare = _policy.ReadInt(YearComparePolicy.CompareYearOption, _compareYear > 0 ? _compareYear : year - 1);
            _optionGuard = true;
            _policy.RetitleValueChoices(year, compare);
            _optionGuard = false;
        }

        void ApplyAllMonths()
        {
            if (_policy == null || !WantsAllMonths(_period))
                return;
            DependencyObject root = ActiveViewControl as DependencyObject;
            if (root == null)
                return;
            root.Dispatcher.BeginInvoke(new Action(() => PushMonthChecks(root, 0)), DispatcherPriority.ContextIdle);
        }

        void PushMonthChecks(DependencyObject root, int attempt)
        {
            RepOps months = _policy?.MonthOption;
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            _optionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            _optionGuard = false;
            bool found = MonthOptionMark.Apply(root, months, all);
            if (!found && attempt < 4)
                root.Dispatcher.BeginInvoke(new Action(() => PushMonthChecks(root, attempt + 1)), DispatcherPriority.ApplicationIdle);
        }

        void PushValueChoice()
        {
            DependencyObject root = ActiveViewControl as DependencyObject;
            if (root == null)
                return;
            root.Dispatcher.BeginInvoke(new Action(() => PushValueChoice(root, 0)), DispatcherPriority.ContextIdle);
        }

        void PushValueChoice(DependencyObject root, int attempt)
        {
            RepOps ops = _policy?.ValueChoiceOps;
            if (ops?.Items == null || ops.Items.Count == 0)
                return;
            IList picked = ops.selectedItem as IList;
            if (picked == null || picked.Count == 0)
                return;
            _optionGuard = true;
            ops.selectedItem = picked;
            _optionGuard = false;
            bool found = MonthOptionMark.Apply(root, ops, picked);
            if (!found && attempt < 4)
                root.Dispatcher.BeginInvoke(new Action(() => PushValueChoice(root, attempt + 1)), DispatcherPriority.ApplicationIdle);
        }

        void Raise()
        {
            OnPropertyChanged(nameof(Totals));
            OnPropertyChanged(nameof(Legend));
            OnPropertyChanged(nameof(Months));
            OnPropertyChanged(nameof(TableRows));
            OnPropertyChanged(nameof(ColumnWidth));
            OnPropertyChanged(nameof(BarWidth));
            OnPropertyChanged(nameof(AxisTop));
            OnPropertyChanged(nameof(AxisMid));
            OnPropertyChanged(nameof(AxisTicks));
            OnPropertyChanged(nameof(AxisBottom));
            OnPropertyChanged(nameof(ClassicVisibility));
            OnPropertyChanged(nameof(TrendVisibility));
            OnPropertyChanged(nameof(PieVisibility));
            OnPropertyChanged(nameof(LabelRowVisibility));
            OnPropertyChanged(nameof(GroupPickVisibility));
            OnPropertyChanged(nameof(TotalVisibility));
            OnPropertyChanged(nameof(GroupChoices));
            OnPropertyChanged(nameof(SelectedGroup));
            OnPropertyChanged(nameof(ChartTitle));
            OnPropertyChanged(nameof(ChartSubtitle));
            OnPropertyChanged(nameof(PlotCaption));
            OnPropertyChanged(nameof(PeriodLabel));
            OnPropertyChanged(nameof(ValueLabel));
            OnPropertyChanged(nameof(PlotVisibility));
            OnPropertyChanged(nameof(EmptyVisibility));
            OnPropertyChanged(nameof(StatusText));
        }

        static SolidColorBrush Freeze(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    public sealed class WashGroup
    {
        public string Title { get; set; }
        public List<WashBar> Bars { get; set; } = new List<WashBar>();
    }

    public sealed class WashTableRow
    {
        public string Caption { get; set; }
        public Brush Brush { get; set; }
        public List<WashTableCell> Cells { get; set; } = new List<WashTableCell>();
    }

    public sealed class WashTableCell
    {
        public string Text { get; set; }
        public Brush Brush { get; set; }
    }

    public sealed class WashBar
    {
        public string Caption { get; set; }
        public string NameLine1 { get; set; }
        public string NameLine2 { get; set; }
        public string ValueText { get; set; }
        public string TableText { get; set; }
        public string CompactText { get; set; }
        public Thickness ValueMargin { get; set; }
        public string Tip { get; set; }
        public decimal Value { get; set; }
        public double Height { get; set; }
        public double Share { get; set; }
        public Thickness LabelMargin { get; set; }
        public Brush Brush { get; set; }
        public Brush TopBrush { get; set; }
        public Brush SideBrush { get; set; }
        public Brush LabelBrush { get; set; }
        public Geometry FrontFace { get; set; }
        public Geometry TopFace { get; set; }
        public Geometry SideFace { get; set; }
        public Geometry TrackFront { get; set; }
        public Geometry TrackTop { get; set; }
        public Geometry TrackSide { get; set; }
    }
}
