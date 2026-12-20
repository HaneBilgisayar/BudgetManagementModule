using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Satış, gelir, gider ve kur iki yılı da fiili kümeden okur. Küme yoksa hücre boş kalır.</summary>
    public partial class YearComparePM : BudgetPMBase
    {
        DataTable _lines;
        DataTable _source;
        bool _ready;
        bool _optionGuard;
        YearComparePolicy _policy;
        public DataView LineView => _lines?.DefaultView;
        public ReportBase ActivePolicy => _policy;

        readonly List<KeyValuePair<string, string>> _pivotColumns = new List<KeyValuePair<string, string>>();
        public bool ShowResultOptions => Kind == YearCompareService.CompareResult || Kind == YearCompareService.CoverReport;

        public List<YearCompareKind> KindList { get; } = new List<YearCompareKind>
        {
            new YearCompareKind(YearCompareService.CoverReport, "Kapak Raporu", IconCover),
            new YearCompareKind(YearCompareService.CompareResult, "Bütçe / Fiili Karşılaştırma", IconCompare),
            new YearCompareKind(PriorActualService.Expense, "Muhasebe Gider", IconExpense),
            new YearCompareKind(PriorActualService.Income, "Muhasebe Gelir", IconIncome),
            new YearCompareKind(YearCompareService.ExpensePlace, "Gider Yerleri", IconPlace),
            new YearCompareKind(YearCompareService.BudgetGroup, "Bütçe Grup", IconGroup),
            new YearCompareKind(YearCompareService.CostCenter, "Masraf Yeri", IconCost),
            new YearCompareKind(YearCompareService.Project, "Proje", IconProject),
            new YearCompareKind(YearCompareService.Income, "Satış Gelir", IconSales),
            new YearCompareKind(YearCompareService.SalesTonnage, "Satış Tonaj", IconTonnage),
            new YearCompareKind(PriorActualService.Forex, "Kur", IconForex)
        };

        int _kind;
        public int Kind
        {
            get { return _kind; }
            set
            {
                if (_kind == value)
                    return;
                _kind = value;
                OnPropertyChanged(nameof(Kind));
                OnPropertyChanged(nameof(ShowResultOptions));
                _source = null;
                if (_lines != null)
                    _lines.Rows.Clear();
                OnPropertyChanged(nameof(LineView));
                ApplyResultColumns();
                StatusText = Text("Yenile bekleniyor.");
                if (_ready)
                    LoadLines(false);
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
                if (WantsAllMonths(_period))
                    ApplyAllMonths();
                if (_source != null)
                    Present();
            }
        }

        int _compareYear;
        public int CompareYear
        {
            get { return _compareYear; }
            set
            {
                if (value < 2000 || _compareYear == value)
                    return;
                _compareYear = value;
                OnPropertyChanged(nameof(CompareYear));
                if (_ready)
                    LoadLines(true);
            }
        }

        ValueSelection _choice = ValueSelection.Reels();

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public YearComparePM(IContainerExtension container)
            : this(container, PriorActualService.Expense)
        {
        }

        protected YearComparePM(IContainerExtension container, int kind)
            : base(container)
        {
            _kind = kind;
        }

        public override void Init()
        {
            base.Init();
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3813, "YearCompareRefreshCommand", Text("Yenile"), p => LoadLines(true), null);
            CmdList.AddCmd(3816, "YearCompareExcelCommand", Text("Excel'e aktar"), p => ExportExcel(), null);
            CmdList.AddCmd(3817, "YearCompareChartCommand", Text("Grafik Oluştur"), p => ShowChart(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Yıl Karşılaştırma");
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                if (_policy != null)
                    _policy.OptionsPanelExpanded = true;
            }
            if (_compareYear == 0)
                CompareYear = Year > 2000 ? Year - 1 : Year;
            ChartSeriesColors.Current.Load(BudgetDb.CompanyId);
            LoadLines();
            ApplyAllMonths();
            PushValueChoice();
            _ready = true;
        }

        void EnsurePolicy()
        {
            if (_policy != null)
                return;
            _policy = new YearComparePolicy(_container);
            _policy.LoadOptions();
            int compare = _policy.ReadInt(YearComparePolicy.CompareYearOption, Year > 2000 ? Year - 1 : Year);
            if (compare >= 2000 && _compareYear == 0)
                _compareYear = compare;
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
                return;
            }
            if (string.Equals(name, YearComparePolicy.CompareYearOption, StringComparison.OrdinalIgnoreCase))
            {
                int compare = _policy.ReadInt(YearComparePolicy.CompareYearOption, CompareYear);
                if (compare >= 2000 && compare != CompareYear)
                    CompareYear = compare;
                return;
            }
            if (string.Equals(name, YearComparePolicy.PeriodOption, StringComparison.OrdinalIgnoreCase))
            {
                Period = _policy.ReadString(YearComparePolicy.PeriodOption, Period);
                return;
            }
            if (string.Equals(name, YearComparePolicy.ValueChoiceOption, StringComparison.OrdinalIgnoreCase)
                || YearComparePolicy.IsValueKey(name))
            {
                string previous = _choice.LoadMode;
                PullChoice();
                if (!_ready)
                    return;
                if (previous != _choice.LoadMode && ReloadsForChoice())
                    LoadLines(false);
                else if (_source != null)
                    Present();
                return;
            }
            if (string.Equals(name, YearComparePolicy.DiffOption, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, YearComparePolicy.RateOption, StringComparison.OrdinalIgnoreCase))
            {
                if (_source != null)
                    Present();
                return;
            }
            if (string.Equals(name, YearComparePolicy.MonthGroup, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_policy?.ReadString(YearComparePolicy.PeriodOption, _period), "Dönemsel", StringComparison.CurrentCultureIgnoreCase)
                && _source != null)
                Present();
        }

        bool ShowDiff => _policy != null && _policy.ReadInt(YearComparePolicy.DiffOption, 0) == 1;

        bool ShowRate => _policy != null && _policy.ReadInt(YearComparePolicy.RateOption, 0) == 1;

        static bool WantsAllMonths(string period)
        {
            return string.Equals(period, "Aylık", StringComparison.CurrentCultureIgnoreCase)
                || string.Equals(period, "Dönemsel", StringComparison.CurrentCultureIgnoreCase);
        }

        void ApplyAllMonths()
        {
            if (_policy == null || !WantsAllMonths(Period))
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

        void SyncChoiceCaptions()
        {
            if (_policy == null)
                return;
            int compare = CompareYear > 0 ? CompareYear : Year - 1;
            _optionGuard = true;
            _policy.RetitleValueChoices(Year, compare);
            _optionGuard = false;
        }

        void PullChoice()
        {
            _choice = _policy != null ? _policy.ReadValueSelection() : ValueSelection.Reels();
        }

        /// <summary>Kapak dört sayıyı birden okur. Muhasebe ve kur yalnız reel tutar. Diğer sekmeler moda göre yeniden okunur.</summary>
        bool ReloadsForChoice()
        {
            return Kind >= YearCompareService.ExpensePlace && !ShowResultOptions;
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
            {
                PullChoice();
                picked = ops.selectedItem as IList;
            }
            if (picked == null || picked.Count == 0)
                return;
            _optionGuard = true;
            ops.selectedItem = picked;
            _optionGuard = false;
            MonthOptionMark.Push(root, ops, picked);
        }

        protected override void OnYearChanged()
        {
            if (_policy != null && !_optionGuard)
            {
                _optionGuard = true;
                RepOps yearOps = _policy.FindOption(YearComparePolicy.YearOption);
                yearOps?.SelItem(Year);
                _optionGuard = false;
            }
            LoadLines(true);
        }

        void LoadLines(bool reload = false)
        {
            SyncChoiceCaptions();
            PullChoice();
            if (reload)
            {
                BudgetDetailEngine.Forget(BudgetDb.CompanyId, Year);
                BudgetDetailEngine.Forget(BudgetDb.CompanyId, CompareYear > 0 ? CompareYear : Year - 1);
            }
            if (!PrepareActuals())
            {
                _lines = new DataTable();
                OnPropertyChanged(nameof(LineView));
                StatusText = Text(ActualSnapshot.EmptyText);
                return;
            }
            string error;
            DataTable grid;
            int compare = CompareYear > 0 ? CompareYear : Year - 1;
            if (Kind >= YearCompareService.ExpensePlace)
                error = YearCompareService.Load(BudgetDb.CompanyId, Year, compare, Kind, _choice.LoadMode, out grid);
            else
                error = PriorActualService.Compare(Year, compare, Kind, out grid);
            _source = error == null ? grid : null;
            if (error != null)
            {
                _lines = new DataTable();
                OnPropertyChanged(nameof(LineView));
                StatusText = Text(error);
                ApplyResultColumns();
                Warn(Text(error));
                return;
            }
            Present();
        }
    }
}
