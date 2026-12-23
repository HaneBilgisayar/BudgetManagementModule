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
    public partial class WashKgChartPM : BudgetPMBase
    {
        const int PageKg = 0;
        const int PageNet = 1;
        const int PageGroup = 2;
        const double BarMax = 336;
        const double MeterMax = 148;
        const double PlotTop = 8;
        const double LabelStep = 12;
        double Depth => _shape == ChartShape.Bar3D ? 11d : _shape == ChartShape.Column3D ? 8d : _shape == ChartShape.Pyramid3D ? 10d : _shape == ChartShape.IsoBar ? 12d : 5d;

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
        string _shape = ChartShape.Column3D;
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
        bool _needFaces;
        double _face = 10;
        double _drawnDepth = 5;
        double _labelHeadroom = 46;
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
        public Visibility TrackVisibility { get; private set; } = Visibility.Visible;
        public Visibility BaseVisibility { get; private set; } = Visibility.Collapsed;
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
            _policy.AddChartShape(ChartShape.Fallback(_page == PageGroup));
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
            _shape = ReadShape();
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
            int series = 1;
            foreach (WashGroup group in monthsGroups)
            {
                series = Math.Max(series, group.Bars == null ? 0 : group.Bars.Count);
                if (group.Bars == null)
                    continue;
                for (int barIndex = 0; barIndex < group.Bars.Count; barIndex++)
                    group.Bars[barIndex].SeriesIndex = barIndex;
            }
            _labelHeadroom = 10 + series * LabelStep;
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
            double usable = Math.Max(1d, BarMax - _labelHeadroom);
            if (min < 0d)
            {
                double extra = (max - min) * _labelHeadroom / usable;
                min -= extra;
                max += extra;
            }
            else
                max = max * BarMax / usable;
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
            _needFaces = ChartShape.IsSolid3D(_shape);
            TableRows = BuildTable(monthsGroups);
            AxisTop = Compact((decimal)max);
            AxisMid = Compact((decimal)(min + (max - min) / 2d));
            AxisTicks = Ticks(min, max);
            AxisBottom = Compact((decimal)min);
            bool groupPage = _page == PageGroup;
            bool solid = ChartShape.IsSolid3D(_shape);
            ClassicVisibility = solid ? Visibility.Visible : Visibility.Collapsed;
            TrendVisibility = ChartShape.IsOverlay(_shape) || (_profit && !ChartShape.IsPie(_shape)) ? Visibility.Visible : Visibility.Collapsed;
            PieVisibility = ChartShape.IsPie(_shape) ? Visibility.Visible : Visibility.Collapsed;
            TrackVisibility = _shape == ChartShape.Column3D ? Visibility.Visible : Visibility.Collapsed;
            BaseVisibility = _shape == ChartShape.Bar3D ? Visibility.Visible : Visibility.Collapsed;
            LabelRowVisibility = _page == PageGroup ? Visibility.Hidden : Visibility.Visible;
            GroupPickVisibility = _page == PageGroup ? Visibility.Visible : Visibility.Collapsed;
            TotalVisibility = ShowTotals ? Visibility.Visible : Visibility.Collapsed;
            PlotCaption = _period == "Yıllık" ? "Yıllık" : "Aylar";
            PlotVisibility = monthsGroups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyVisibility = _period != "Yıllık" && monthsGroups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            string span = _period == "Yıllık" ? "yıllık" : _period == "Dönemsel" ? "dönemsel" : "aylık";
            string face = _page == PageGroup ? "bütçe grup" : _profit ? (_profitKind == 2 ? "e bitda kar" : _profitKind == 1 ? "amortisman hariç kar" : "kar / zarar") : _page == PageNet ? "net gelir kg" : "yıkama kg";
            StatusText = Text(ValueLabel + " · " + span + " · " + face + " · " + _shape);
            Raise();
            EnsureFit();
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
            bool sameSize = Math.Abs(column - ColumnWidth) < 0.5 && Math.Abs(slot - BarWidth) < 0.5 && Math.Abs(face - _face) < 0.5 && Math.Abs(Depth - _drawnDepth) < 0.5;
            if (sameSize && !_needFaces)
            {
                DrawOverlay();
                return;
            }
            ColumnWidth = column;
            BarWidth = slot;
            _face = face;
            _drawnDepth = Depth;
            if (ChartShape.IsSolid3D(_shape))
            {
                RebuildTracks();
                foreach (WashGroup group in Months)
                foreach (WashBar bar in group.Bars)
                    Faces(bar);
                MarkCallouts(Months);
            }
            _needFaces = false;
            if (!sameSize)
            {
                OnPropertyChanged(nameof(ColumnWidth));
                OnPropertyChanged(nameof(BarWidth));
                OnPropertyChanged(nameof(Months));
            }
            else if (ChartShape.IsSolid3D(_shape))
                OnPropertyChanged(nameof(Months));
            DrawOverlay();
        }

        void ApplyHeader(int year, int compare)
        {
            PeriodLabel = string.IsNullOrWhiteSpace(_period) ? "" : _period;
            ValueLabel = _policy == null
                ? year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Reel, " + compare.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Reel"
                : _policy.Describe(_choice, year, compare);
        }


        string ReadShape()
        {
            string fallback = ChartShape.Fallback(_page == PageGroup);
            string shape = _policy == null ? fallback : _policy.ReadString(YearComparePolicy.ShapeOption, fallback);
            return ChartShape.Normalize(shape, fallback);
        }

        /// <summary>Grafik görseli bütün grafik sayfalarında listededir.</summary>
        void SyncShapeOption()
        {
            RepOps shape = _policy?.FindOption(YearComparePolicy.ShapeOption);
            if (shape == null)
                return;
            if (shape.Visibility != Visibility.Visible)
                shape.Visibility = Visibility.Visible;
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
            MonthOptionMark.Later(root, () => PushMonthChecks(root));
        }

        void PushMonthChecks(DependencyObject root)
        {
            RepOps months = _policy?.MonthOption;
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            _optionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            _optionGuard = false;
            MonthOptionMark.Push(root, months, all);
        }

        void PushValueChoice()
        {
            DependencyObject root = ActiveViewControl as DependencyObject;
            if (root == null)
                return;
            MonthOptionMark.Later(root, () => PushValueChoice(root));
        }

        void PushValueChoice(DependencyObject root)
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
            MonthOptionMark.Push(root, ops, picked);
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
            OnPropertyChanged(nameof(TrackVisibility));
            OnPropertyChanged(nameof(BaseVisibility));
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
}
