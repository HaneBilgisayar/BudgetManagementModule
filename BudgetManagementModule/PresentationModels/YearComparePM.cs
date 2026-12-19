using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Satış, gelir, gider ve kur iki yılı da fiili kümeden okur. Küme yoksa hücre boş kalır.</summary>
    public class YearComparePM : BudgetPMBase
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
            root.Dispatcher.BeginInvoke(new Action(() => PushValueChoice(root, 0)), DispatcherPriority.ContextIdle);
        }

        void PushValueChoice(DependencyObject root, int attempt)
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
            bool found = MonthOptionMark.Apply(root, ops, picked);
            if (!found && attempt < 4)
                root.Dispatcher.BeginInvoke(new Action(() => PushValueChoice(root, attempt + 1)), DispatcherPriority.ApplicationIdle);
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

        void Present()
        {
            if (UsesCoverShape() && _source != null && _source.Columns.Contains("BudgetThis"))
                _lines = ShapeResult(_source);
            else if (Kind == PriorActualService.Sales && _source != null)
                _lines = ShapeSales(_source);
            else if (_source != null)
                _lines = ShapeStacked(_source);
            else
                _lines = new DataTable();
            if (_policy != null && _policy.HideQuietRows)
                QuietRowFilter.Drop(_lines);
            OnPropertyChanged(nameof(LineView));
            StatusText = ResultStatus();
            ApplyResultColumns();
            DressGrid("gridYearCompare");
            PlainHeaders();
            ScheduleColumns();
        }

        /// <summary>Izgara kolon tanımlarını veri bağlandıktan sonra kurar. İlk açılışta XAML kolonları tutarı boş bırakır.</summary>
        void ScheduleColumns()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>("gridYearCompare");
            if (grid == null)
                return;
            Action paint = () =>
            {
                ApplyResultColumns();
                DressGrid("gridYearCompare");
                PlainHeaders();
            };
            grid.Dispatcher.BeginInvoke(paint, DispatcherPriority.ApplicationIdle);
        }

        void PlainHeaders()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>("gridYearCompare");
            if (grid == null)
                return;
            foreach (GridColumn column in grid.Columns)
            {
                column.HeaderTemplate = null;
                if (BudgetGridTone.IsChromeColumn(column.FieldName)
                    || string.Equals(column.FieldName, "LineKind", StringComparison.Ordinal))
                    column.Visible = false;
            }
            if (grid.View is TableView view && !ShowResultOptions)
                view.RowStyle = null;
        }

        string ResultStatus()
        {
            int compare = CompareYear > 0 ? CompareYear : Year - 1;
            string mark = _policy == null
                ? Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Reel, " + compare.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Reel"
                : _policy.Describe(_choice, Year, compare);
            if (Kind == YearCompareService.ExpensePlace || Kind == YearCompareService.CostCenter || Kind == YearCompareService.BudgetGroup || Kind == YearCompareService.Project)
            {
                string face = Kind == YearCompareService.CostCenter ? "masraf yeri" : Kind == YearCompareService.BudgetGroup ? "bütçe grup" : Kind == YearCompareService.Project ? "proje" : "gider yeri";
                return Text(mark + " · " + face);
            }
            if (Kind == YearCompareService.Income)
                return Text(mark + " · satış gelir");
            if (Kind == YearCompareService.SalesTonnage)
                return Text(mark + " · satış tonaj");
            if (!ShowResultOptions)
                return Kind >= YearCompareService.ExpensePlace
                    ? Text(mark + " · bütçe kayıtları")
                    : Text(mark + " · fiili küme. Küme yoksa hücre boştur.");
            string span = _period == "Yıllık" ? "yıllık" : _period == "Dönemsel" ? "dönemsel" : "aylık";
            string sheet = Kind == YearCompareService.CoverReport ? "kapak raporu" : "bütçe / fiili";
            return Text(mark + " · " + span + " · " + sheet);
        }

        DataTable ShapeResult(DataTable source)
        {
            _pivotColumns.Clear();
            if (_period != "Yıllık")
                return ShapePivot(source);
            DataTable view = new DataTable("YearCompareResult");
            view.Columns.Add("Sira", typeof(int));
            view.Columns.Add("Month", typeof(int));
            view.Columns.Add("MonthName", typeof(string));
            view.Columns.Add("Code", typeof(string));
            view.Columns.Add("Name", typeof(string));
            view.Columns.Add("Detail", typeof(string));
            if (source.Columns.Contains(BudgetGridTone.ToneColumn))
                view.Columns.Add(BudgetGridTone.ToneColumn, typeof(string));
            if (source.Columns.Contains("LineKind"))
                view.Columns.Add("LineKind", typeof(string));
            foreach (string name in new[] { "SelBudget", "SelActual", "SelDiff", "SelRate", "CmpBudget", "CmpActual", "CmpDiff", "CmpRate", "Diff", "Rate" })
                view.Columns.Add(name, typeof(decimal));
            bool yearly = _period == "Yıllık";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in source.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                if (!yearly && (month < 1 || month > 12))
                    continue;
                string key = yearly
                    ? BudgetDb.Str(row["Code"]) + "|" + BudgetDb.Str(row["Detail"])
                    : month.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + BudgetDb.Str(row["Code"]) + "|" + BudgetDb.Str(row["Detail"]);
                if (!seen.Add(key))
                    continue;
                decimal selBudget = BudgetDb.Dec(row[yearly ? "YearBudget" : "BudgetThis"]);
                decimal selActual = BudgetDb.Dec(row[yearly ? "YearActual" : "ActualThis"]);
                decimal cmpBudget = BudgetDb.Dec(row[yearly ? "YearBudgetPrior" : "BudgetPrior"]);
                decimal cmpActual = BudgetDb.Dec(row[yearly ? "YearPrior" : "ActualPrior"]);
                DataRow target = view.NewRow();
                target["Sira"] = BudgetDb.Int(row["Sira"]);
                target["Month"] = yearly ? 0 : month;
                target["MonthName"] = yearly ? "" : row["MonthName"];
                target["Code"] = ShownCode(row);
                target["Name"] = row["Name"];
                target["Detail"] = row["Detail"];
                CopyTone(row, target);
                CopyLineKind(row, target);
                target["SelBudget"] = selBudget;
                target["SelActual"] = selActual;
                target["CmpBudget"] = cmpBudget;
                target["CmpActual"] = cmpActual;
                WriteChosen(target, string.Empty, string.Empty, selBudget, selActual, cmpBudget, cmpActual);
                view.Rows.Add(target);
            }
            view.DefaultView.Sort = "Sira, Code";
            return view;
        }

        static string ShownCode(DataRow row)
        {
            if (row.Table.Columns.Contains("DisplayCode"))
                return BudgetDb.Str(row["DisplayCode"]);
            return BudgetDb.Str(row["Code"]);
        }

        DataTable ShapePivot(DataTable source)
        {
            int[] months = ColumnMonths();
            DataTable view = new DataTable("YearCompareResult");
            view.Columns.Add("Sira", typeof(int));
            view.Columns.Add("Code", typeof(string));
            view.Columns.Add("Name", typeof(string));
            view.Columns.Add("Detail", typeof(string));
            if (source.Columns.Contains(BudgetGridTone.ToneColumn))
                view.Columns.Add(BudgetGridTone.ToneColumn, typeof(string));
            if (source.Columns.Contains("LineKind"))
                view.Columns.Add("LineKind", typeof(string));
            bool seasonal = _period == "Dönemsel";
            foreach (int month in months)
                AddMeasureFields(view, "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'), BudgetManagementConsts.MonthName(month), false);
            AddMeasureFields(view, "Pv", seasonal ? "Yıl Toplamı" : "Toplam", true);
            var lines = new Dictionary<string, PivotLine>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in source.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                string code = BudgetDb.Str(row["Code"]);
                string detail = BudgetDb.Str(row["Detail"]);
                string key = code + "|" + detail;
                PivotLine line;
                if (!lines.TryGetValue(key, out line))
                {
                    line = new PivotLine { Code = code, Name = BudgetDb.Str(row["Name"]), Detail = detail };
                    lines[key] = line;
                }
                int sira = BudgetDb.Int(row["Sira"]);
                if (line.Sira == 0 && sira > 0)
                    line.Sira = sira;
                string shown = ShownCode(row);
                if (line.Display.Length == 0 && shown.Length > 0)
                    line.Display = shown;
                if (line.Name.Length == 0)
                    line.Name = BudgetDb.Str(row["Name"]);
                if (line.Tone.Length == 0 && row.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                    line.Tone = BudgetDb.Str(row[BudgetGridTone.ToneColumn]);
                if (line.LineKind.Length == 0 && row.Table.Columns.Contains("LineKind"))
                    line.LineKind = BudgetDb.Str(row["LineKind"]);
                line.YearSelBudget = BudgetDb.Dec(row["YearBudget"]);
                line.YearSelActual = BudgetDb.Dec(row["YearActual"]);
                line.YearCmpBudget = BudgetDb.Dec(row["YearBudgetPrior"]);
                line.YearCmpActual = BudgetDb.Dec(row["YearPrior"]);
                if (month < 1 || month > 12)
                    continue;
                line.SelBudget[month] += BudgetDb.Dec(row["BudgetThis"]);
                line.SelActual[month] += BudgetDb.Dec(row["ActualThis"]);
                line.CmpBudget[month] += BudgetDb.Dec(row["BudgetPrior"]);
                line.CmpActual[month] += BudgetDb.Dec(row["ActualPrior"]);
            }
            foreach (PivotLine line in lines.Values)
            {
                decimal selBudget = line.YearSelBudget;
                decimal selActual = line.YearSelActual;
                decimal cmpBudget = line.YearCmpBudget;
                decimal cmpActual = line.YearCmpActual;
                DataRow target = view.NewRow();
                target["Sira"] = line.Sira;
                target["Code"] = line.Display;
                target["Name"] = line.Name;
                target["Detail"] = line.Detail;
                if (view.Columns.Contains(BudgetGridTone.ToneColumn))
                    target[BudgetGridTone.ToneColumn] = line.Tone ?? "";
                if (view.Columns.Contains("LineKind"))
                    target["LineKind"] = line.LineKind ?? "";
                foreach (int month in months)
                    WriteChosen(target, "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'), "", line.SelBudget[month], line.SelActual[month], line.CmpBudget[month], line.CmpActual[month]);
                WriteChosen(target, "Pv", "Total", selBudget, selActual, cmpBudget, cmpActual);
                view.Rows.Add(target);
            }
            view.DefaultView.Sort = "Sira, Code";
            return view;
        }

        /// <summary>Satış: hizmet ve cari bir satırdır. Aylık ve dönemsel ay kolonlarına döner, yıllık tek satırda toplanır.</summary>
        DataTable ShapeSales(DataTable source)
        {
            _pivotColumns.Clear();
            bool yearly = _period == "Yıllık";
            int[] months = yearly ? Array.Empty<int>() : ColumnMonths();
            HashSet<int> monthSet = new HashSet<int>(months);
            DataTable view = new DataTable("YearCompareSales");
            view.Columns.Add("Code", typeof(string));
            view.Columns.Add("Name", typeof(string));
            view.Columns.Add("Detail", typeof(string));
            view.Columns.Add("AccountName", typeof(string));
            if (yearly)
            {
                foreach (string name in new[] { "ThisAmount", "LastAmount", "ThisQuantity", "LastQuantity", "Diff", "Rate" })
                    view.Columns.Add(name, typeof(decimal));
            }
            else
            {
                foreach (int month in months)
                    AddSalesFields(view, "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'), BudgetManagementConsts.MonthName(month), false);
                AddSalesFields(view, "Pv", "Toplam", true);
            }
            var lines = new Dictionary<string, SalesLine>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in source.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                if (month < 1 || month > 12)
                    continue;
                if (!yearly && !monthSet.Contains(month))
                    continue;
                string code = BudgetDb.Str(row["Code"]);
                string detail = BudgetDb.Str(row["Detail"]);
                string key = code + "|" + detail;
                SalesLine line;
                if (!lines.TryGetValue(key, out line))
                {
                    line = new SalesLine
                    {
                        Code = code,
                        Name = BudgetDb.Str(row["Name"]),
                        Detail = detail,
                        AccountName = source.Columns.Contains("AccountName") ? BudgetDb.Str(row["AccountName"]) : string.Empty
                    };
                    lines[key] = line;
                }
                if (line.Name.Length == 0)
                    line.Name = BudgetDb.Str(row["Name"]);
                if (line.AccountName.Length == 0 && source.Columns.Contains("AccountName"))
                    line.AccountName = BudgetDb.Str(row["AccountName"]);
                line.ThisAmount[month] += BudgetDb.Dec(row["ThisAmount"]);
                line.LastAmount[month] += BudgetDb.Dec(row["LastAmount"]);
                line.ThisQuantity[month] += BudgetDb.Dec(row["ThisQuantity"]);
                line.LastQuantity[month] += BudgetDb.Dec(row["LastQuantity"]);
                line.Has[month] = true;
            }
            int[] yearMonths = Enumerable.Range(1, 12).ToArray();
            foreach (SalesLine line in lines.Values)
            {
                DataRow target = view.NewRow();
                target["Code"] = line.Code;
                target["Name"] = line.Name;
                target["Detail"] = line.Detail;
                target["AccountName"] = line.AccountName;
                if (yearly)
                    WriteSalesBundle(target, line, yearMonths, "ThisAmount", "LastAmount", "ThisQuantity", "LastQuantity", "Diff", "Rate");
                else
                {
                    foreach (int month in months)
                    {
                        string prefix = "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0');
                        WriteSalesBundle(target, line, new[] { month }, prefix + "ThisAmount", prefix + "LastAmount", prefix + "ThisQuantity", prefix + "LastQuantity", prefix + "Diff", prefix + "Pct");
                    }
                    WriteSalesBundle(target, line, months, "PvThisAmountTotal", "PvLastAmountTotal", "PvThisQuantityTotal", "PvLastQuantityTotal", "PvDiffTotal", "PvPctTotal");
                }
                view.Rows.Add(target);
            }
            view.DefaultView.Sort = "Code, Detail";
            return view;
        }

        /// <summary>Gider, gelir, kur ve bütçe kırılımları. Aylık ve dönemsel ay kolonlarına döner, yıllık tek satırda toplanır.</summary>
        DataTable ShapeStacked(DataTable source)
        {
            _pivotColumns.Clear();
            bool yearly = _period == "Yıllık";
            bool rateMeasure = ShowsForex();
            bool quantity = ShowsQuantity();
            string thisField = rateMeasure ? "ThisRate" : quantity ? "ThisQuantity" : "ThisAmount";
            string lastField = rateMeasure ? "LastRate" : quantity ? "LastQuantity" : "LastAmount";
            int[] months = yearly ? Enumerable.Range(1, 12).ToArray() : ColumnMonths();
            HashSet<int> monthSet = new HashSet<int>(months);
            string[] identity = { "Code", "Name", "Detail", "AccountName", "GroupCode", "GroupName", "AccountCode", "ProjectCode", "ProjectName", "CostCode", "CostName" };
            DataTable view = new DataTable("YearCompareStacked");
            if (source.Columns.Contains("Sira"))
                view.Columns.Add("Sira", typeof(int));
            foreach (string column in identity)
            {
                if (source.Columns.Contains(column))
                    view.Columns.Add(column, typeof(string));
            }
            if (yearly)
            {
                view.Columns.Add(thisField, typeof(decimal));
                view.Columns.Add(lastField, typeof(decimal));
                view.Columns.Add("Diff", typeof(decimal));
                view.Columns.Add("Rate", typeof(decimal));
            }
            else
            {
                foreach (int month in months)
                    AddStackFields(view, "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'), BudgetManagementConsts.MonthName(month), thisField, lastField, false, rateMeasure);
                AddStackFields(view, "Pv", rateMeasure ? "Ortalama" : "Toplam", thisField, lastField, true, rateMeasure);
            }
            var lines = new Dictionary<string, StackLine>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in source.Rows)
            {
                int month = source.Columns.Contains("Month") ? BudgetDb.Int(row["Month"]) : 0;
                if (month < 1 || month > 12)
                    continue;
                if (!yearly && !monthSet.Contains(month))
                    continue;
                string key = StackKey(row, Kind != PriorActualService.Expense);
                StackLine line;
                if (!lines.TryGetValue(key, out line))
                {
                    line = new StackLine();
                    lines[key] = line;
                }
                foreach (string column in identity)
                {
                    if (!source.Columns.Contains(column))
                        continue;
                    string text = BudgetDb.Str(row[column]);
                    if (text.Length == 0)
                        continue;
                    string current;
                    if (!line.Text.TryGetValue(column, out current) || current.Length == 0)
                        line.Text[column] = text;
                }
                if (source.Columns.Contains("Sira"))
                {
                    int sira = BudgetDb.Int(row["Sira"]);
                    if (line.Sira == 0 && sira > 0)
                        line.Sira = sira;
                }
                if (HasMeasure(row, thisField))
                {
                    line.This[month] += BudgetDb.Dec(row[thisField]);
                    line.HasThis[month] = true;
                }
                if (HasMeasure(row, lastField))
                {
                    line.Last[month] += BudgetDb.Dec(row[lastField]);
                    line.HasLast[month] = true;
                }
            }
            foreach (StackLine line in lines.Values)
            {
                DataRow target = view.NewRow();
                if (view.Columns.Contains("Sira"))
                    target["Sira"] = line.Sira;
                foreach (string column in identity)
                {
                    string text;
                    if (view.Columns.Contains(column) && line.Text.TryGetValue(column, out text))
                        target[column] = text;
                }
                if (yearly)
                    WriteStack(target, line, months, thisField, lastField, "Diff", "Rate", rateMeasure);
                else
                {
                    foreach (int month in months)
                    {
                        string prefix = "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0');
                        WriteStack(target, line, new[] { month }, prefix + thisField, prefix + lastField, prefix + "Diff", prefix + "Pct", rateMeasure);
                    }
                    WriteStack(target, line, months, "Pv" + thisField + "Total", "Pv" + lastField + "Total", "PvDiffTotal", "PvPctTotal", rateMeasure);
                }
                view.Rows.Add(target);
            }
            view.DefaultView.Sort = view.Columns.Contains("Sira") ? "Sira, Code" : "Code, Detail";
            return view;
        }

        void AddStackFields(DataTable view, string prefix, string caption, string thisField, string lastField, bool total, bool rateMeasure)
        {
            string year = Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string compare = (CompareYear > 0 ? CompareYear : Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string tail = total ? "Total" : string.Empty;
            bool showThis = ShowStackYear(true, rateMeasure);
            bool showLast = ShowStackYear(false, rateMeasure);
            string unit = StackWord(rateMeasure);
            if (showThis)
                AddField(view, prefix + thisField + tail, ValueHeader(total, year, caption, unit));
            if (showLast)
                AddField(view, prefix + lastField + tail, ValueHeader(total, compare, caption, unit));
            if (showThis && showLast)
            {
                AddField(view, prefix + "Diff" + tail, GapHeader(total, caption, CompareColumnCaption.Diff), ShowDiff);
                AddField(view, prefix + "Pct" + tail, GapHeader(total, caption, CompareColumnCaption.Rate), ShowRate);
            }
        }

        /// <summary>Bütçe serisi yalnız bütçe kaynağı olan sekmelerde vardır. Kur daima reel kurdur.</summary>
        bool ShowStackYear(bool current, bool rateMeasure)
        {
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            if (rateMeasure)
                return current ? choice.SelReel : choice.CmpReel;
            if (HasBudgetSeries() && choice.AnyBudget && !choice.AnyReel)
                return current ? choice.SelBudget : choice.CmpBudget;
            return current ? choice.SelReel : choice.CmpReel;
        }

        string StackWord(bool rateMeasure)
        {
            if (rateMeasure)
                return "Kur";
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            if (HasBudgetSeries() && choice.AnyBudget && !choice.AnyReel)
                return "Bütçe";
            return CompareColumnCaption.Fiili;
        }

        bool HasBudgetSeries()
        {
            return Kind >= YearCompareService.ExpensePlace;
        }

        static void WriteStack(DataRow target, StackLine line, int[] months, string thisColumn, string lastColumn, string diffColumn, string percentColumn, bool average)
        {
            decimal thisSum = 0m;
            decimal lastSum = 0m;
            int thisCount = 0;
            int lastCount = 0;
            foreach (int month in months)
            {
                if (month < 1 || month > 12)
                    continue;
                if (line.HasThis[month])
                {
                    thisSum += line.This[month];
                    thisCount++;
                }
                if (line.HasLast[month])
                {
                    lastSum += line.Last[month];
                    lastCount++;
                }
            }
            if (thisCount == 0 && lastCount == 0)
                return;
            if (thisCount > 0 && target.Table.Columns.Contains(thisColumn))
                target[thisColumn] = average ? thisSum / thisCount : thisSum;
            if (lastCount > 0 && target.Table.Columns.Contains(lastColumn))
                target[lastColumn] = average ? lastSum / lastCount : lastSum;
            if (thisCount == 0 || lastCount == 0)
                return;
            decimal left = average ? lastSum / lastCount : lastSum;
            decimal right = average ? thisSum / thisCount : thisSum;
            if (target.Table.Columns.Contains(diffColumn))
                target[diffColumn] = right - left;
            if (left != 0m && target.Table.Columns.Contains(percentColumn))
                target[percentColumn] = (right - left) / left;
        }

        static bool HasMeasure(DataRow row, string field)
        {
            return row.Table.Columns.Contains(field) && row[field] != DBNull.Value && BudgetDb.Dec(row[field]) != 0m;
        }

        static string StackKey(DataRow row, bool keepDetail)
        {
            string text = string.Empty;
            foreach (string column in new[] { "Code", "Detail", "AccountName", "GroupCode", "AccountCode", "ProjectCode", "CostCode" })
            {
                if (!keepDetail && column == "Detail")
                    continue;
                if (row.Table.Columns.Contains(column))
                    text += "|" + BudgetDb.Str(row[column]);
            }
            return text;
        }

        void AddSalesFields(DataTable view, string prefix, string caption, bool total)
        {
            string year = Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string compare = (CompareYear > 0 ? CompareYear : Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string tail = total ? "Total" : string.Empty;
            AddField(view, prefix + "ThisAmount" + tail, ValueHeader(total, year, caption, "Tutar"));
            AddField(view, prefix + "LastAmount" + tail, ValueHeader(total, compare, caption, "Tutar"));
            AddField(view, prefix + "ThisQuantity" + tail, ValueHeader(total, year, caption, "Miktar"));
            AddField(view, prefix + "LastQuantity" + tail, ValueHeader(total, compare, caption, "Miktar"));
            AddField(view, prefix + "Diff" + tail, GapHeader(total, caption, CompareColumnCaption.Diff), ShowDiff);
            AddField(view, prefix + "Pct" + tail, GapHeader(total, caption, CompareColumnCaption.Rate), ShowRate);
        }

        static void WriteSalesBundle(DataRow target, SalesLine line, int[] months, string thisAmount, string lastAmount, string thisQuantity, string lastQuantity, string diff, string percent)
        {
            decimal thisAmt = 0m;
            decimal lastAmt = 0m;
            decimal thisQty = 0m;
            decimal lastQty = 0m;
            bool any = false;
            foreach (int month in months)
            {
                if (month < 1 || month > 12 || !line.Has[month])
                    continue;
                any = true;
                thisAmt += line.ThisAmount[month];
                lastAmt += line.LastAmount[month];
                thisQty += line.ThisQuantity[month];
                lastQty += line.LastQuantity[month];
            }
            if (!any)
                return;
            target[thisAmount] = thisAmt;
            target[lastAmount] = lastAmt;
            target[thisQuantity] = thisQty;
            target[lastQuantity] = lastQty;
            bool hasThis = thisAmt != 0m || thisQty != 0m;
            bool hasLast = lastAmt != 0m || lastQty != 0m;
            if (!hasThis || !hasLast)
                return;
            decimal left = lastQty != 0m ? lastQty : lastAmt;
            decimal right = thisQty != 0m ? thisQty : thisAmt;
            if (target.Table.Columns.Contains(diff))
                target[diff] = right - left;
            if (left != 0m && target.Table.Columns.Contains(percent))
                target[percent] = (right - left) / left;
        }

        int[] ColumnMonths()
        {
            if (_period != "Dönemsel")
                return Enumerable.Range(1, 12).ToArray();
            int[] months = _policy?.ReadMonths();
            if (months == null || months.Length == 0)
                return Array.Empty<int>();
            return months;
        }

        void ShowChart()
        {
            PullChoice();
            DataRow row = CurrentGridRow("gridYearCompare");
            if (row == null)
            {
                Warn(Text("Grafik için bir satır seçin."));
                return;
            }
            ChartSeriesColors.Current.Load(BudgetDb.CompanyId);
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            List<ChartSeries> series = ChartSeriesOf(choice);
            if (series.Count == 0)
            {
                Warn(Text("Yıl Veri Değerleri seçilmedi."));
                return;
            }
            int[] months = _period == "Yıllık" ? Enumerable.Range(1, 12).ToArray() : ColumnMonths();
            if (months.Length == 0)
            {
                Warn(Text("Ay seçilmedi."));
                return;
            }
            string title = (BudgetDb.Str(row["Code"]) + " " + BudgetDb.Str(row["Name"])).Trim();
            if (title.Length == 0)
                title = Text("Karşılaştırma");
            var groups = new List<ChartGroup>();
            foreach (int month in months)
            {
                var bars = new List<ChartBar>();
                foreach (ChartSeries item in series)
                    bars.Add(new ChartBar(item.Caption, item.Brush, MonthAmount(row, month, item.Field)));
                groups.Add(new ChartGroup(BudgetManagementConsts.MonthName(month), bars));
            }
            string period = _period == "Yıllık" ? "Yıllık" : _period == "Dönemsel" ? "Dönemsel" : "Aylık";
            string values = string.Join(", ", series.Select(item => item.Caption));
            Rect work = SystemParameters.WorkArea;
            Window window = new Window
            {
                Title = title,
                WindowStartupLocation = WindowStartupLocation.Manual,
                WindowState = WindowState.Maximized,
                Left = work.Left,
                Top = work.Top,
                Width = work.Width,
                Height = work.Height,
                MinWidth = 960,
                MinHeight = 640,
                Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)),
                Content = ChartPage(title, period, values, groups)
            };
            window.Show();
        }

        List<ChartSeries> ChartSeriesOf(ValueSelection choice)
        {
            int compare = CompareYear > 0 ? CompareYear : Year - 1;
            var list = new List<ChartSeries>();
            if (choice.SelBudget)
                list.Add(new ChartSeries(YearComparePolicy.Caption(YearComparePolicy.SelBudgetKey, Year, compare), "BudgetThis", ChartSeriesColors.Current.Budget));
            if (choice.SelReel)
                list.Add(new ChartSeries(YearComparePolicy.Caption(YearComparePolicy.SelReelKey, Year, compare), "ActualThis", ChartSeriesColors.Current.Reel));
            if (choice.CmpBudget)
                list.Add(new ChartSeries(YearComparePolicy.Caption(YearComparePolicy.CmpBudgetKey, Year, compare), "BudgetPrior", ChartSeriesColors.Current.CompareBudget));
            if (choice.CmpReel)
                list.Add(new ChartSeries(YearComparePolicy.Caption(YearComparePolicy.CmpReelKey, Year, compare), "ActualPrior", ChartSeriesColors.Current.CompareReel));
            return list;
        }

        decimal MonthAmount(DataRow row, int month, string field)
        {
            string pivot = "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0') + PivotField(field);
            if (row.Table.Columns.Contains(pivot))
                return BudgetDb.Dec(row[pivot]);
            if (_source == null || !_source.Columns.Contains(field))
                return 0m;
            int sira = row.Table.Columns.Contains("Sira") ? BudgetDb.Int(row["Sira"]) : 0;
            string name = BudgetDb.Str(row["Name"]);
            string code = BudgetDb.Str(row["Code"]);
            decimal sum = 0m;
            foreach (DataRow source in _source.Rows)
            {
                if (BudgetDb.Int(source["Month"]) != month || !SameChartLine(source, sira, name, code))
                    continue;
                sum += BudgetDb.Dec(source[field]);
            }
            return sum;
        }

        static string PivotField(string sourceField)
        {
            if (sourceField == "BudgetThis")
                return "SelBudget";
            if (sourceField == "ActualThis")
                return "SelActual";
            if (sourceField == "BudgetPrior")
                return "CmpBudget";
            return "CmpActual";
        }

        static bool SameChartLine(DataRow source, int sira, string name, string code)
        {
            if (sira > 0 && source.Table.Columns.Contains("Sira") && BudgetDb.Int(source["Sira"]) == sira)
                return true;
            if (!string.Equals(BudgetDb.Str(source["Name"]), name, StringComparison.OrdinalIgnoreCase))
                return false;
            string shown = ShownCode(source);
            return string.Equals(shown, code, StringComparison.OrdinalIgnoreCase)
                || string.Equals(BudgetDb.Str(source["Code"]), code, StringComparison.OrdinalIgnoreCase);
        }

        static UIElement ChartPage(string title, string period, string values, List<ChartGroup> groups)
        {
            var root = new Grid { Margin = new Thickness(16, 14, 16, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            UIElement header = ChartHeader(title, period, values, groups);
            var plotHost = new Grid();
            var tableHost = new ContentControl();
            Grid.SetRow(plotHost, 1);
            Grid.SetRow(tableHost, 2);
            root.Children.Add(header);
            root.Children.Add(plotHost);
            root.Children.Add(tableHost);
            double drawnWidth = -1;
            double drawnHeight = -1;
            bool queued = false;
            void Draw()
            {
                double width = root.ActualWidth;
                double plotHeight = plotHost.ActualHeight;
                if (width < 80 || plotHeight < 80)
                    return;
                if (Math.Abs(width - drawnWidth) < 1 && Math.Abs(plotHeight - drawnHeight) < 1)
                    return;
                drawnWidth = width;
                drawnHeight = plotHeight;
                plotHost.Children.Clear();
                plotHost.Children.Add(ChartPlot(groups, width, plotHeight));
                tableHost.Content = ChartTable(groups, width);
            }
            void RequestDraw()
            {
                if (queued)
                    return;
                queued = true;
                root.Dispatcher.BeginInvoke(new Action(() =>
                {
                    queued = false;
                    Draw();
                }), DispatcherPriority.ContextIdle);
            }
            root.Loaded += (sender, args) => RequestDraw();
            root.SizeChanged += (sender, args) => RequestDraw();
            plotHost.SizeChanged += (sender, args) => RequestDraw();
            return root;
        }

        static UIElement ChartHeader(string title, string period, string values, List<ChartGroup> groups)
        {
            var header = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 14) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var excel = new Button
            {
                Content = "Excel Aktar",
                MinWidth = 108,
                MinHeight = 28,
                Margin = new Thickness(12, 0, 0, 0),
                Padding = new Thickness(10, 4, 10, 4)
            };
            excel.Click += (sender, args) => ExportChart(title, period, values, groups);
            actions.Children.Add(excel);
            DockPanel.SetDock(actions, Dock.Right);
            header.Children.Add(actions);
            var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
            if (groups.Count > 0)
            {
                foreach (ChartBar bar in groups[0].Bars)
                    legend.Children.Add(LegendItem(bar.Caption, bar.Brush));
            }
            DockPanel.SetDock(legend, Dock.Right);
            header.Children.Add(legend);
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)),
                VerticalAlignment = VerticalAlignment.Center
            });
            left.Children.Add(InfoChip("Dönem", period));
            left.Children.Add(InfoChip("Yıl Veri Değerleri", values));
            header.Children.Add(left);
            return header;
        }

        static UIElement SideCaption(string caption, Brush brush)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Height = 22 };
            item.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = brush,
                VerticalAlignment = VerticalAlignment.Center
            });
            item.Children.Add(new TextBlock
            {
                Text = caption,
                Margin = new Thickness(6, 0, 4, 0),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            return item;
        }

        static UIElement LegendItem(string caption, Brush brush)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            item.Children.Add(new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = brush,
                VerticalAlignment = VerticalAlignment.Center
            });
            item.Children.Add(new TextBlock
            {
                Text = caption,
                Margin = new Thickness(6, 0, 0, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
                VerticalAlignment = VerticalAlignment.Center
            });
            return item;
        }

        static UIElement InfoChip(string label, string value)
        {
            var chip = new Border
            {
                Margin = new Thickness(16, 0, 0, 0),
                Padding = new Thickness(10, 4, 10, 4),
                Background = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                VerticalAlignment = VerticalAlignment.Center
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = label, FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)) });
            stack.Children.Add(new TextBlock
            {
                Text = value,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420
            });
            chip.Child = stack;
            return chip;
        }

        const double ChartCardPad = 14;
        const double ChartLegend = 118;
        const double ChartGutter = 150;
        const double ChartValueFont = 10;
        const double ChartValueHeight = 16;
        const double ChartValueGap = 8;
        const double ChartHeaderGap = 22;
        const double ChartValueStack = 4;

        static double ChartMonthWidth(double width, int monthCount)
        {
            int count = Math.Max(1, monthCount);
            double inner = Math.Max(0, width - ChartCardPad * 2);
            return Math.Max(0, (inner - ChartLegend - ChartGutter) / count);
        }

        static UIElement ChartPlot(List<ChartGroup> groups, double width, double plotHeight)
        {
            const double depth = 5;
            int series = groups.Count == 0 ? 1 : Math.Max(1, groups[0].Bars.Count);
            int monthCount = Math.Max(1, groups.Count);
            double labelRoom = ChartHeaderGap + series * (ChartValueHeight + ChartValueStack) + ChartValueGap + depth;
            double barMax = Math.Max(180, plotHeight - 64);
            double column = ChartMonthWidth(width, monthCount);
            double face = Math.Max(10, (column - 18) / series - depth);
            decimal peak = 0m;
            decimal floor = 0m;
            foreach (ChartGroup group in groups)
            {
                foreach (ChartBar bar in group.Bars)
                {
                    peak = Math.Max(peak, bar.Value);
                    floor = Math.Min(floor, bar.Value);
                }
            }
            if (peak == floor)
                peak = floor + 1m;
            double span = (double)(peak - floor);
            var card = new Border
            {
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(ChartCardPad, 12, ChartCardPad, 12),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12)
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var legendHost = new Grid { Width = ChartLegend, Height = barMax + 64, VerticalAlignment = VerticalAlignment.Bottom };
            legendHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
            legendHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(barMax) });
            var legend = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (groups.Count > 0)
            {
                foreach (ChartBar sample in groups[0].Bars)
                    legend.Children.Add(SideCaption(sample.Caption, sample.Brush));
            }
            Grid.SetRow(legend, 1);
            legendHost.Children.Add(legend);
            row.Children.Add(legendHost);
            var axis = new Grid { Width = ChartGutter - 6, Height = barMax + 64, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 6, 0) };
            axis.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            axis.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            axis.RowDefinitions.Add(new RowDefinition { Height = new GridLength(barMax) });
            var ticks = new Grid { Height = barMax };
            double scale = Math.Max(1, barMax - labelRoom);
            for (int slice = 0; slice <= 4; slice++)
            {
                decimal mark = peak - (peak - floor) * slice / 4m;
                double y = span <= 0d ? labelRoom : labelRoom + (double)(peak - mark) / span * scale;
                var label = new TextBlock
                {
                    Text = Compact(mark),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, y - 6, 0, 0)
                };
                ticks.Children.Add(label);
            }
            Grid.SetRow(ticks, 2);
            axis.Children.Add(ticks);
            row.Children.Add(axis);
            double[] labelY = ChartLabelYs(groups, column, face, depth, barMax, peak, span, labelRoom);
            var months = new StackPanel { Orientation = Orientation.Horizontal };
            for (int index = 0; index < groups.Count; index++)
            {
                int count = groups[index].Bars.Count;
                double[] monthY = new double[count];
                for (int bar = 0; bar < count; bar++)
                    monthY[bar] = labelY[index * series + bar];
                months.Children.Add(MonthColumn(groups[index], index, column, face, depth, barMax, peak, span, labelRoom, monthY));
            }
            row.Children.Add(months);
            card.Child = row;
            return card;
        }

        static UIElement MonthColumn(ChartGroup group, int index, double column, double face, double depth, double barMax, decimal peak, double span, double labelRoom, double[] labelY)
        {
            Brush zebra = MonthZebra(index);
            var stack = new StackPanel { Width = column };
            stack.Children.Add(new Border
            {
                Height = 26,
                Margin = new Thickness(2, 2, 2, 4),
                Background = zebra,
                CornerRadius = new CornerRadius(8),
                Child = new TextBlock
                {
                    Text = group.Month,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.Black
                }
            });
            stack.Children.Add(SliceNames(group, face, depth));
            var plot = new StackPanel { Orientation = Orientation.Horizontal, Height = barMax, HorizontalAlignment = HorizontalAlignment.Center, Background = zebra };
            for (int bar = 0; bar < group.Bars.Count; bar++)
                plot.Children.Add(BarColumn(group.Bars[bar], face, depth, barMax, peak, span, labelRoom, group.Month, labelY[bar]));
            stack.Children.Add(plot);
            return stack;
        }

        static UIElement SliceNames(ChartGroup group, double face, double depth)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            foreach (ChartBar bar in group.Bars)
            {
                string line1;
                string line2;
                SplitCaption(bar.Caption, out line1, out line2);
                var name = new StackPanel { Width = face + depth + 4, VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(SliceLine(line1));
                name.Children.Add(SliceLine(line2));
                row.Children.Add(name);
            }
            return row;
        }

        static TextBlock SliceLine(string text)
        {
            return new TextBlock
            {
                Text = text ?? "",
                FontSize = 9,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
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

        static Brush MonthZebra(int index)
        {
            string key = index % 2 == 0 ? "CHART_MONTH_A" : "CHART_MONTH_B";
            string fallback = index % 2 == 0 ? "#DBEAFE" : "#DCFCE7";
            return SectionBrush(key, fallback);
        }

        static Brush SectionBrush(string key, string fallback)
        {
            ReportSectionPaint.Section section = ReportSectionPaint.Color(key, BudgetDb.CompanyId);
            Color color;
            if (section != null && TryHex(section.Back, out color))
                return Freeze(color);
            if (TryHex(fallback, out color))
                return Freeze(color);
            return Brushes.White;
        }

        static bool TryHex(string text, out Color color)
        {
            color = default;
            string raw = ReportSectionPaint.ColorOf(text);
            if (string.IsNullOrEmpty(raw) || raw.Length != 7)
                return false;
            color = Color.FromRgb(
                Convert.ToByte(raw.Substring(1, 2), 16),
                Convert.ToByte(raw.Substring(3, 2), 16),
                Convert.ToByte(raw.Substring(5, 2), 16));
            return true;
        }

        static UIElement BarColumn(ChartBar bar, double face, double depth, double barMax, decimal peak, double span, double labelRoom, string month, double labelY)
        {
            double top;
            double bottom;
            double capY;
            BarEnds(bar.Value, barMax, peak, span, labelRoom, depth, out top, out bottom, out capY);
            var host = new Grid
            {
                Width = face + depth + 4,
                Height = barMax,
                ClipToBounds = false,
                ToolTip = bar.Caption + " · " + month + " · " + bar.Value.ToString("N2", BudgetManagementConsts.Turkish)
            };
            Color color = bar.Brush is SolidColorBrush solid ? solid.Color : Colors.SteelBlue;
            if (bottom - top >= 0.5d && bar.Value != 0m)
            {
                host.Children.Add(Face(Box(new Rect(0, top, face, bottom - top)), bar.Brush));
                double shift = bar.Value > 0m ? -depth : depth;
                double cap = bar.Value > 0m ? top : bottom;
                host.Children.Add(Face(Quad(0, cap, depth, cap + shift, face + depth, cap + shift, face, cap), Freeze(Shift(color, 0.42))));
                host.Children.Add(Face(Quad(face, top, face + depth, top + shift, face + depth, bottom + shift, face, bottom), Freeze(Shift(color, -0.32))));
            }
            host.Children.Add(new TextBlock
            {
                Text = bar.Value.ToString("N2", BudgetManagementConsts.Turkish),
                FontSize = ChartValueFont,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, labelY, 0, 0),
                ToolTip = bar.Caption + " · " + month + " · " + bar.Value.ToString("N2", BudgetManagementConsts.Turkish)
            });
            return host;
        }

        static double[] ChartLabelYs(List<ChartGroup> groups, double column, double face, double depth, double barMax, decimal peak, double span, double labelRoom)
        {
            int months = groups.Count;
            int series = months == 0 ? 0 : groups[0].Bars.Count;
            int total = months * series;
            var y = new double[total];
            if (total == 0)
                return y;
            double colW = face + depth + 4;
            double barsWidth = series * colW;
            double inset = Math.Max(0, (column - barsWidth) / 2d);
            var desired = new double[total];
            var x = new double[total];
            var w = new double[total];
            var positive = new bool[total];
            int slot = 0;
            for (int month = 0; month < months; month++)
            {
                for (int bar = 0; bar < series; bar++)
                {
                    ChartBar item = groups[month].Bars[bar];
                    string text = item.Value.ToString("N2", BudgetManagementConsts.Turkish);
                    double top;
                    double bottom;
                    double capY;
                    BarEnds(item.Value, barMax, peak, span, labelRoom, depth, out top, out bottom, out capY);
                    double raw = item.Value >= 0m
                        ? capY - ChartValueGap - ChartValueHeight
                        : capY + ChartValueGap;
                    desired[slot] = Math.Max(ChartHeaderGap, Math.Min(barMax - ChartValueHeight, raw));
                    w[slot] = LabelWidth(text);
                    x[slot] = month * column + inset + bar * colW + (colW - w[slot]) / 2d;
                    positive[slot] = item.Value >= 0m;
                    slot++;
                }
            }
            return PlaceLabels(desired, x, w, positive, ChartValueHeight, ChartValueStack, ChartHeaderGap, barMax - ChartValueHeight);
        }

        static double[] PlaceLabels(double[] desired, double[] x, double[] w, bool[] positive, double height, double gap, double minY, double maxY)
        {
            int count = desired.Length;
            var y = new double[count];
            int[] order = Enumerable.Range(0, count).OrderBy(index => desired[index]).ThenBy(index => index).ToArray();
            var placed = new List<int>();
            foreach (int index in order)
            {
                double candidate = Math.Max(minY, Math.Min(maxY, desired[index]));
                for (int step = 0; step < count + 1; step++)
                {
                    int hit = -1;
                    foreach (int other in placed)
                    {
                        if (LabelsOverlap(x[index], candidate, w[index], height, x[other], y[other], w[other], height))
                        {
                            hit = other;
                            break;
                        }
                    }
                    if (hit < 0)
                        break;
                    double up = y[hit] - height - gap;
                    double down = y[hit] + height + gap;
                    double next;
                    if (positive[index] && up >= minY)
                        next = up;
                    else if (down <= maxY)
                        next = down;
                    else if (up >= minY)
                        next = up;
                    else
                        break;
                    if (Math.Abs(next - candidate) < 0.5d)
                        break;
                    candidate = next;
                }
                y[index] = Math.Max(minY, Math.Min(maxY, candidate));
                placed.Add(index);
            }
            return y;
        }

        static bool LabelsOverlap(double x, double y, double w, double h, double otherX, double otherY, double otherW, double otherH)
        {
            const double pad = 3;
            return x < otherX + otherW + pad && x + w + pad > otherX && y < otherY + otherH + pad && y + h + pad > otherY;
        }

        static double LabelWidth(string text)
        {
            var formatted = new FormattedText(
                text ?? "",
                BudgetManagementConsts.Turkish,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                ChartValueFont,
                Brushes.Black,
                1d);
            return Math.Max(ChartValueHeight, formatted.Width);
        }

        static void BarEnds(decimal value, double barMax, decimal peak, double span, double labelRoom, double depth, out double top, out double bottom, out double capY)
        {
            double scale = Math.Max(1, barMax - labelRoom);
            double yValue = span <= 0d ? labelRoom : labelRoom + (double)(peak - value) / span * scale;
            double yZero = span <= 0d ? labelRoom : labelRoom + (double)peak / span * scale;
            top = Math.Min(yValue, yZero);
            bottom = Math.Max(yValue, yZero);
            capY = value >= 0m ? top - depth : bottom;
        }

        static Path Face(Geometry data, Brush fill)
        {
            return new Path { Data = data, Fill = fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        }

        static UIElement ChartTable(List<ChartGroup> groups, double width)
        {
            int months = Math.Max(1, groups.Count);
            double cell = ChartMonthWidth(width, months);
            var card = new Border
            {
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(ChartCardPad, 8, ChartCardPad, 10),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ChartLegend + ChartGutter) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var labels = new StackPanel();
            labels.Children.Add(new Border { Height = 26, BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)), BorderThickness = new Thickness(0, 0, 0, 1) });
            int series = groups.Count == 0 ? 0 : groups[0].Bars.Count;
            for (int s = 0; s < series; s++)
            {
                ChartBar sample = groups[0].Bars[s];
                var line = new StackPanel { Orientation = Orientation.Horizontal, Height = 28 };
                line.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = sample.Brush,
                    VerticalAlignment = VerticalAlignment.Center
                });
                line.Children.Add(new TextBlock
                {
                    Text = sample.Caption,
                    Margin = new Thickness(8, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                labels.Children.Add(line);
            }
            var body = new StackPanel();
            var heads = new StackPanel { Orientation = Orientation.Horizontal, Height = 26 };
            for (int month = 0; month < groups.Count; month++)
            {
                ChartGroup group = groups[month];
                heads.Children.Add(new Border
                {
                    Width = cell,
                    Background = MonthZebra(month),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Child = new TextBlock
                    {
                        Text = group.Month,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A))
                    }
                });
            }
            body.Children.Add(heads);
            for (int s = 0; s < series; s++)
            {
                var cells = new StackPanel { Orientation = Orientation.Horizontal, Height = 28 };
                for (int month = 0; month < groups.Count; month++)
                {
                    ChartBar bar = groups[month].Bars[s];
                    cells.Children.Add(new Border
                    {
                        Width = cell,
                        Background = MonthZebra(month),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)),
                        BorderThickness = new Thickness(0, 0, 0, 1),
                        Child = new TextBlock
                        {
                            Text = bar.Value.ToString("N2", BudgetManagementConsts.Turkish),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            FontSize = 11,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Brushes.Black
                        }
                    });
                }
                body.Children.Add(cells);
            }
            Grid.SetColumn(body, 1);
            grid.Children.Add(labels);
            grid.Children.Add(body);
            card.Child = grid;
            return card;
        }

        static void ExportChart(string title, string period, string values, List<ChartGroup> groups)
        {
            if (groups.Count == 0 || groups[0].Bars.Count == 0)
                return;
            const int header = 5;
            const string sheetName = "Grafik";
            int series = groups[0].Bars.Count;
            var colors = new List<string>();
            var categories = new List<string>();
            var seriesNames = new List<string>();
            var seriesValues = new List<IList<decimal>>();
            foreach (ChartGroup group in groups)
                categories.Add(group.Month ?? "");
            for (int row = 0; row < series; row++)
            {
                seriesNames.Add(groups[0].Bars[row].Caption ?? "");
                var numbers = new List<decimal>();
                for (int column = 0; column < groups.Count; column++)
                    numbers.Add(groups[column].Bars[row].Value);
                colors.Add(Hex(groups[0].Bars[row].Brush));
                seriesValues.Add(numbers);
            }
            string chartTitle = title ?? "";
            if (!string.IsNullOrWhiteSpace(period))
                chartTitle += " · " + period;
            if (!string.IsNullOrWhiteSpace(values))
                chartTitle += " · " + values;
            string path = ExcelWrite.Prepare(title + " grafik");
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet sheet = book.Worksheets.Add(sheetName);
                sheet.Cell(1, 1).Value = BudgetTitle.Words(title ?? "");
                sheet.Cell(1, 1).Style.Font.Bold = true;
                sheet.Cell(1, 1).Style.Font.FontSize = 14;
                sheet.Cell(2, 1).Value = "Dönem";
                sheet.Cell(2, 1).Style.Font.Bold = true;
                sheet.Cell(2, 2).Value = period ?? "";
                sheet.Cell(3, 1).Value = "Yıl Veri Değerleri";
                sheet.Cell(3, 1).Style.Font.Bold = true;
                sheet.Cell(3, 2).Value = values ?? "";
                ExcelWrite.Header(sheet.Cell(header, 1), "Değer");
                for (int month = 0; month < groups.Count; month++)
                    ExcelWrite.Header(sheet.Cell(header, month + 2), groups[month].Month);
                for (int row = 0; row < series; row++)
                {
                    ExcelWrite.Header(sheet.Cell(header + 1 + row, 1), seriesNames[row]);
                    for (int month = 0; month < groups.Count; month++)
                    {
                        IXLCell cell = sheet.Cell(header + 1 + row, month + 2);
                        cell.Value = seriesValues[row][month];
                        cell.Style.NumberFormat.Format = "#,##0.00";
                    }
                }
                sheet.SheetView.FreezeRows(header);
                sheet.Columns().AdjustToContents();
                ReportStamp.Save(book, path);
            }
            WashKgExcelChart.Add(path, sheetName, header, series, groups.Count, chartTitle, colors, categories, seriesValues, seriesNames);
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

        static string Compact(decimal value)
        {
            decimal abs = Math.Abs(value);
            string sign = value < 0m ? "-" : "";
            if (abs >= 1000000m)
                return sign + (abs / 1000000m).ToString("0.#", BudgetManagementConsts.Turkish) + " Mn";
            if (abs >= 1000m)
                return sign + (abs / 1000m).ToString("0.#", BudgetManagementConsts.Turkish) + " B";
            return value.ToString("N0", BudgetManagementConsts.Turkish);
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

        static SolidColorBrush Freeze(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            if (brush.CanFreeze)
                brush.Freeze();
            return brush;
        }

        sealed class ChartSeries
        {
            public readonly string Caption;
            public readonly string Field;
            public readonly Brush Brush;
            public ChartSeries(string caption, string field, Brush brush)
            {
                Caption = caption;
                Field = field;
                Brush = brush ?? Brushes.SteelBlue;
            }
        }

        sealed class ChartGroup
        {
            public readonly string Month;
            public readonly List<ChartBar> Bars;
            public ChartGroup(string month, List<ChartBar> bars)
            {
                Month = month;
                Bars = bars;
            }
        }

        sealed class ChartBar
        {
            public readonly string Caption;
            public readonly Brush Brush;
            public readonly decimal Value;
            public ChartBar(string caption, Brush brush, decimal value)
            {
                Caption = caption;
                Brush = brush;
                Value = value;
            }
        }

        void ExportExcel()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>("gridYearCompare");
            if (grid == null || _lines == null || _lines.Rows.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok."));
                return;
            }
            List<GridColumn> columns = new List<GridColumn>();
            foreach (GridColumn column in grid.Columns)
            {
                string field = column.FieldName ?? string.Empty;
                if (column.Visible && field.Length > 0 && _lines.Columns.Contains(field))
                    columns.Add(column);
            }
            columns.Sort((left, right) => left.VisibleIndex.CompareTo(right.VisibleIndex));
            if (columns.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok."));
                return;
            }
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet sheet = book.Worksheets.Add(ExcelSheetName());
                for (int col = 0; col < columns.Count; col++)
                {
                    string header = columns[col].Header as string;
                    if (string.IsNullOrWhiteSpace(header))
                        header = columns[col].FieldName;
                    IXLCell title = sheet.Cell(1, col + 1);
                    title.Value = header;
                    title.Style.Font.Bold = true;
                }
                int excelRow = 2;
                foreach (DataRowView item in _lines.DefaultView)
                {
                    for (int col = 0; col < columns.Count; col++)
                    {
                        object value = item.Row[columns[col].FieldName];
                        if (value == null || value == DBNull.Value)
                            continue;
                        IXLCell cell = sheet.Cell(excelRow, col + 1);
                        if (value is decimal number)
                        {
                            cell.Value = number;
                            cell.Style.NumberFormat.Format = "#,##0.00";
                        }
                        else if (value is int whole)
                            cell.Value = whole;
                        else
                            cell.Value = Convert.ToString(value);
                    }
                    if (ShowResultOptions && item.Row.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                        BudgetScreenGrid.PaintExcelRow(sheet.Range(excelRow, 1, excelRow, columns.Count), BudgetDb.Str(item.Row[BudgetGridTone.ToneColumn]));
                    excelRow++;
                }
                sheet.SheetView.FreezeRows(1);
                sheet.Columns().AdjustToContents();
                int compare = CompareYear > 0 ? CompareYear : Year - 1;
                ExcelWrite.Open(book, KindTitle() + " " + Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + compare.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        void AddMeasureFields(DataTable view, string prefix, string caption, bool total)
        {
            string year = Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string compare = (CompareYear > 0 ? CompareYear : Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string tail = total ? "Total" : string.Empty;
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            if (choice.SelBudget)
                AddField(view, prefix + "SelBudget" + tail, ValueHeader(total, year, caption, CompareColumnCaption.Budget));
            if (choice.SelReel)
                AddField(view, prefix + "SelActual" + tail, ValueHeader(total, year, caption, CompareColumnCaption.Fiili));
            if (choice.SelBudget && choice.SelReel)
            {
                AddField(view, prefix + "SelDiff" + tail, YearGapHeader(total, year, caption, CompareColumnCaption.Diff), ShowDiff);
                AddField(view, prefix + "SelRate" + tail, YearGapHeader(total, year, caption, CompareColumnCaption.Rate), ShowRate);
            }
            if (choice.CmpBudget)
                AddField(view, prefix + "CmpBudget" + tail, ValueHeader(total, compare, caption, CompareColumnCaption.Budget));
            if (choice.CmpReel)
                AddField(view, prefix + "CmpActual" + tail, ValueHeader(total, compare, caption, CompareColumnCaption.Fiili));
            if (choice.CmpBudget && choice.CmpReel)
            {
                AddField(view, prefix + "CmpDiff" + tail, YearGapHeader(total, compare, caption, CompareColumnCaption.Diff), ShowDiff);
                AddField(view, prefix + "CmpRate" + tail, YearGapHeader(total, compare, caption, CompareColumnCaption.Rate), ShowRate);
            }
            if (choice.CrossYear)
            {
                AddField(view, prefix + "Diff" + tail, GapHeader(total, caption, CompareColumnCaption.Diff), ShowDiff);
                AddField(view, prefix + "Rate" + tail, GapHeader(total, caption, CompareColumnCaption.Rate), ShowRate);
            }
        }

        void WriteChosen(DataRow target, string prefix, string tail, decimal selBudget, decimal selActual, decimal cmpBudget, decimal cmpActual)
        {
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            Put(target, prefix + "SelBudget" + tail, selBudget);
            Put(target, prefix + "SelActual" + tail, selActual);
            Put(target, prefix + "CmpBudget" + tail, cmpBudget);
            Put(target, prefix + "CmpActual" + tail, cmpActual);
            if (choice.SelBudget && choice.SelReel)
                YearCompareService.WriteGap(target, prefix + "SelDiff" + tail, prefix + "SelRate" + tail, selActual, selBudget);
            if (choice.CmpBudget && choice.CmpReel)
                YearCompareService.WriteGap(target, prefix + "CmpDiff" + tail, prefix + "CmpRate" + tail, cmpActual, cmpBudget);
            if (!choice.CrossYear)
                return;
            decimal left = choice.SelBudget ? selBudget : selActual;
            decimal right = choice.CmpBudget ? cmpBudget : cmpActual;
            YearCompareService.WriteGap(target, prefix + "Diff" + tail, prefix + "Rate" + tail, left, right);
        }

        static void Put(DataRow target, string column, decimal value)
        {
            if (target.Table.Columns.Contains(column))
                target[column] = value;
        }

        int CompareYearOrPrior()
        {
            return CompareYear > 0 ? CompareYear : Year - 1;
        }

        static string ValueHeader(bool total, string year, string caption, string value)
        {
            int.TryParse(year, out int number);
            return total ? CompareColumnCaption.Total(number, value) : CompareColumnCaption.Month(number, caption, value);
        }

        static string YearGapHeader(bool total, string year, string caption, string word)
        {
            int.TryParse(year, out int number);
            return total ? CompareColumnCaption.YearGap(number, word) : CompareColumnCaption.Month(number, caption, word);
        }

        static string GapHeader(bool total, string caption, string word)
        {
            return total ? word : CompareColumnCaption.MonthGap(caption, word);
        }

        void AddField(DataTable view, string field, string header, bool show = true)
        {
            if (!view.Columns.Contains(field))
                view.Columns.Add(field, typeof(decimal));
            if (show)
                _pivotColumns.Add(new KeyValuePair<string, string>(field, header));
        }

        static decimal Sum(decimal[] values, int last)
        {
            decimal total = 0m;
            for (int month = 1; month <= last && month < values.Length; month++)
                total += values[month];
            return total;
        }

        void ApplyResultColumns()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>("gridYearCompare");
            if (grid == null)
                return;
            RemovePivotColumns(grid);
            bool result = UsesCoverShape();
            bool sales = Kind == PriorActualService.Sales;
            bool salesPivot = sales && _period != "Yıllık";
            bool stackPivot = !result && !sales && _period != "Yıllık";
            bool pivot = (result && _period != "Yıllık") || salesPivot || stackPivot;
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            bool showThis = ShowStackYear(true, false);
            bool showLast = ShowStackYear(false, false);
            bool showThisRate = ShowStackYear(true, true);
            bool showLastRate = ShowStackYear(false, true);
            string year = Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string compare = (CompareYear > 0 ? CompareYear : Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (GridColumn column in grid.Columns)
            {
                string field = column.FieldName ?? string.Empty;
                if (field == "Sira")
                {
                    column.Visible = ShowResultOptions;
                    column.VisibleIndex = 0;
                    column.Header = "Sıra";
                }
                else if (field == "Code")
                {
                    column.Header = CodeHeader(result);
                    column.Visible = Kind != YearCompareService.MainGroup;
                    if (result)
                        column.VisibleIndex = 1;
                }
                else if (field == "Name")
                {
                    column.Header = NameHeader(result);
                    column.Visible = Kind != YearCompareService.MainGroup;
                    if (result)
                        column.VisibleIndex = 2;
                }
                else if (field == "Detail")
                {
                    column.Visible = ShowsDetail() && !SplitsLine() && (!result || ReadsVariance() || Kind == YearCompareService.Workbook || Kind == YearCompareService.Cover);
                    column.Header = DetailHeader(sales);
                }
                else if (field == "GroupCode" || field == "GroupName")
                {
                    column.Visible = SplitsLine();
                    column.Header = field == "GroupCode" ? "Grup Kodu" : "Grup Adı";
                }
                else if (field == "AccountCode" || field == "AccountName")
                {
                    bool accountLine = Kind == YearCompareService.ExpensePlace || Kind == YearCompareService.MainGroup;
                    column.Visible = field == "AccountName" ? sales || accountLine : accountLine;
                    column.Header = sales && field == "AccountName" ? "Cari Adı" : (field == "AccountCode" ? "Hesap Kodu" : "Hesap Adı");
                }
                else if (field == "ProjectCode" || field == "ProjectName")
                {
                    column.Visible = Kind == YearCompareService.ExpenseAccount || Kind == YearCompareService.MainGroup;
                    column.Header = field == "ProjectCode" ? "Proje Kodu" : "Proje Adı";
                }
                else if (field == "CostCode" || field == "CostName")
                {
                    column.Visible = SplitsLine();
                    bool kindName = Kind == YearCompareService.MainGroup;
                    column.Header = field == "CostCode"
                        ? (kindName ? "Gider Çeşidi Kodu" : "Masraf Kodu")
                        : (kindName ? "Gider Çeşidi" : "Masraf Adı");
                }
                else if (field == "MonthName")
                    column.Visible = false;
                else if (field == "Amount")
                    column.Visible = false;
                else if (field == "ThisAmount" || field == "LastAmount")
                {
                    bool current = field == "ThisAmount";
                    column.Visible = !pivot && !result && ShowsAmount() && (current ? showThis : showLast);
                    column.Header = CompareColumnCaption.Total(current ? Year : CompareYearOrPrior(), StackWord(false));
                }
                else if (field == "ThisQuantity" || field == "LastQuantity")
                {
                    bool current = field == "ThisQuantity";
                    column.Visible = !pivot && ShowsQuantity() && (current ? showThis : showLast);
                    column.Header = CompareColumnCaption.Total(current ? Year : CompareYearOrPrior(), StackWord(false));
                }
                else if (field == "ThisRate" || field == "LastRate")
                {
                    bool current = field == "ThisRate";
                    column.Visible = !pivot && !result && ShowsForex() && (current ? showThisRate : showLastRate);
                    column.Header = CompareColumnCaption.Total(current ? Year : CompareYearOrPrior(), "Kur");
                }
                else if (field == "SelBudget")
                    Show(column, result && !pivot && choice.SelBudget, CompareColumnCaption.Total(Year, CompareColumnCaption.Budget));
                else if (field == "SelActual")
                    Show(column, result && !pivot && choice.SelReel, CompareColumnCaption.Total(Year, CompareColumnCaption.Fiili));
                else if (field == "CmpBudget")
                    Show(column, result && !pivot && choice.CmpBudget, CompareColumnCaption.Total(CompareYearOrPrior(), CompareColumnCaption.Budget));
                else if (field == "CmpActual")
                    Show(column, result && !pivot && choice.CmpReel, CompareColumnCaption.Total(CompareYearOrPrior(), CompareColumnCaption.Fiili));
                else if (field == "SelDiff")
                    Show(column, ShowDiff && result && !pivot && choice.SelBudget && choice.SelReel, CompareColumnCaption.YearGap(Year, CompareColumnCaption.Diff));
                else if (field == "SelRate")
                    Show(column, ShowRate && result && !pivot && choice.SelBudget && choice.SelReel, CompareColumnCaption.YearGap(Year, CompareColumnCaption.Rate));
                else if (field == "CmpDiff")
                    Show(column, ShowDiff && result && !pivot && choice.CmpBudget && choice.CmpReel, CompareColumnCaption.YearGap(CompareYearOrPrior(), CompareColumnCaption.Diff));
                else if (field == "CmpRate")
                    Show(column, ShowRate && result && !pivot && choice.CmpBudget && choice.CmpReel, CompareColumnCaption.YearGap(CompareYearOrPrior(), CompareColumnCaption.Rate));
                else if (field == "Diff")
                {
                    bool bothYears = result ? choice.CrossYear : showThis && showLast;
                    column.Visible = ShowDiff && !pivot && bothYears;
                    column.Header = CompareColumnCaption.Diff;
                }
                else if (field == "Rate")
                {
                    bool bothYears = result ? choice.CrossYear : showThis && showLast;
                    column.Visible = ShowRate && !pivot && bothYears;
                    column.Header = CompareColumnCaption.Rate;
                }
            }
            if (pivot)
                AddPivotColumns(grid);
            PinIdentity(grid);
        }

        static readonly string[] PinnedFields =
        {
            "Sira", "Code", "Name", "Detail",
            "GroupCode", "GroupName", "AccountCode", "AccountName",
            "ProjectCode", "ProjectName", "CostCode", "CostName"
        };

        /// <summary>Satır kimliği solda kalır. Ay tutarları yatay kaydırmayla gider.</summary>
        static void PinIdentity(LiveGridControl grid)
        {
            var pinned = new List<GridColumn>();
            var rest = new List<GridColumn>();
            foreach (GridColumn column in grid.Columns)
            {
                string field = column.FieldName ?? string.Empty;
                bool identity = false;
                foreach (string name in PinnedFields)
                {
                    if (string.Equals(field, name, StringComparison.Ordinal))
                    {
                        identity = true;
                        break;
                    }
                }
                if (identity && column.Visible)
                    pinned.Add(column);
                else
                {
                    column.Fixed = FixedStyle.None;
                    if (column.Visible)
                        rest.Add(column);
                }
            }
            pinned.Sort((left, right) => Array.IndexOf(PinnedFields, left.FieldName).CompareTo(Array.IndexOf(PinnedFields, right.FieldName)));
            rest.Sort((left, right) => left.VisibleIndex.CompareTo(right.VisibleIndex));
            grid.Columns.BeginUpdate();
            try
            {
                int index = 0;
                foreach (GridColumn column in pinned)
                {
                    column.Fixed = FixedStyle.Left;
                    column.VisibleIndex = index++;
                }
                foreach (GridColumn column in rest)
                    column.VisibleIndex = index++;
            }
            finally
            {
                grid.Columns.EndUpdate();
            }
        }

        bool UsesCoverShape()
        {
            if (ShowResultOptions)
                return true;
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            if (!choice.BothSides || Kind == YearCompareService.CustomerTonnage)
                return false;
            return Kind == YearCompareService.Income || ReadsChoice();
        }

        bool ReadsChoice()
        {
            return ReadsVariance()
                || Kind == YearCompareService.Workbook
                || Kind == YearCompareService.Cover
                || Kind == YearCompareService.CustomerTonnage
                || Kind == YearCompareService.SalesTonnage;
        }

        bool SplitsLine()
        {
            return Kind == YearCompareService.ExpensePlace
                || Kind == YearCompareService.ExpenseAccount
                || Kind == YearCompareService.MainGroup;
        }

        bool ReadsVariance()
        {
            return Kind == YearCompareService.ExpensePlace
                || Kind == YearCompareService.CostCenter
                || Kind == YearCompareService.BudgetGroup
                || Kind == YearCompareService.Project
                || Kind == YearCompareService.ExpenseAccount
                || Kind == YearCompareService.MainGroup;
        }

        string CodeHeader(bool result)
        {
            if (result && !ReadsVariance())
                return "Kod";
            if (Kind == YearCompareService.ExpensePlace || Kind == YearCompareService.Project)
                return "Proje Kodu";
            if (Kind == YearCompareService.CostCenter)
                return "Masraf Kodu";
            if (Kind == YearCompareService.BudgetGroup)
                return "Grup Kodu";
            if (Kind == YearCompareService.Income || Kind == YearCompareService.SalesTonnage)
                return "Cari Kodu";
            if (Kind == YearCompareService.ExpenseAccount || Kind == PriorActualService.Expense || Kind == PriorActualService.Income)
                return "Hesap Kodu";
            if (Kind == YearCompareService.MainGroup)
                return "Grup Kodu";
            if (Kind == PriorActualService.Sales || Kind == YearCompareService.SalesTonnage)
                return Kind == PriorActualService.Sales ? "Hizmet Kodu" : "Cari Kodu";
            if (Kind == YearCompareService.CustomerTonnage)
                return "Cari Kodu";
            if (Kind == PriorActualService.Forex)
                return "Döviz Kodu";
            return "Kod";
        }

        string NameHeader(bool result)
        {
            if (result && !ReadsVariance())
                return "Kalem";
            if (Kind == YearCompareService.ExpensePlace || Kind == YearCompareService.Project)
                return "Proje Adı";
            if (Kind == YearCompareService.CostCenter)
                return "Masraf Adı";
            if (Kind == YearCompareService.BudgetGroup)
                return "Grup Adı";
            if (Kind == YearCompareService.Income || Kind == YearCompareService.SalesTonnage || Kind == YearCompareService.CustomerTonnage)
                return "Cari Adı";
            if (Kind == YearCompareService.ExpenseAccount || Kind == PriorActualService.Expense || Kind == PriorActualService.Income)
                return "Hesap Adı";
            if (Kind == YearCompareService.MainGroup)
                return "Grup Adı";
            if (Kind == PriorActualService.Sales)
                return "Hizmet Adı";
            if (Kind == PriorActualService.Forex)
                return "Döviz Adı";
            return "Ad";
        }

        string DetailHeader(bool sales)
        {
            if (sales)
                return "Cari Kodu";
            if (Kind == YearCompareService.CustomerTonnage)
                return "Hizmet";
            return "Ayrıntı";
        }

        /// <summary>Tutar: gider, gelir ve bütçe kırılımları. Satış hem tutar hem miktar taşır.</summary>
        bool ShowsAmount()
        {
            return Kind != PriorActualService.Forex
                && Kind != YearCompareService.CustomerTonnage
                && Kind != YearCompareService.SalesTonnage;
        }

        /// <summary>Miktar: satış ve tonaj. Gider ve kurda yoktur.</summary>
        bool ShowsQuantity()
        {
            return Kind == PriorActualService.Sales
                || Kind == YearCompareService.CustomerTonnage
                || Kind == YearCompareService.SalesTonnage;
        }

        /// <summary>Kur yalnız döviz sekmesindedir.</summary>
        bool ShowsForex()
        {
            return Kind == PriorActualService.Forex;
        }

        /// <summary>Ayrıntı: satışta cari, rapor satırında hesap.</summary>
        bool ShowsDetail()
        {
            return Kind == PriorActualService.Sales
                || Kind == YearCompareService.Workbook
                || Kind == YearCompareService.Cover
                || Kind == YearCompareService.CustomerTonnage;
        }

        void RemovePivotColumns(LiveGridControl grid)
        {
            for (int i = grid.Columns.Count - 1; i >= 0; i--)
            {
                string field = grid.Columns[i].FieldName ?? string.Empty;
                if (field.StartsWith("Pv", StringComparison.Ordinal))
                    grid.Columns.RemoveAt(i);
            }
        }

        void AddPivotColumns(LiveGridControl grid)
        {
            int index = 0;
            foreach (GridColumn column in grid.Columns)
            {
                string field = column.FieldName ?? string.Empty;
                if (!column.Visible)
                    continue;
                if (field == "Sira" || field == "Code" || field == "Name" || field == "Detail" || field == "AccountName"
                    || field == "GroupCode" || field == "GroupName" || field == "AccountCode"
                    || field == "ProjectCode" || field == "ProjectName" || field == "CostCode" || field == "CostName")
                    index = Math.Max(index, column.VisibleIndex + 1);
            }
            foreach (KeyValuePair<string, string> item in _pivotColumns)
            {
                bool forex = item.Key.IndexOf("ThisRate", StringComparison.Ordinal) >= 0
                    || item.Key.IndexOf("LastRate", StringComparison.Ordinal) >= 0;
                bool rate = !forex && (item.Key.IndexOf("Rate", StringComparison.Ordinal) >= 0
                    || item.Key.IndexOf("Pct", StringComparison.Ordinal) >= 0);
                GridColumn column = new GridColumn
                {
                    FieldName = item.Key,
                    Header = item.Value,
                    Width = new GridColumnWidth(rate ? 90 : 124),
                    Visible = true,
                    ReadOnly = true
                };
                column.VisibleIndex = index++;
                grid.Columns.Add(column);
            }
        }

        sealed class SalesLine
        {
            public string Code;
            public string Name = "";
            public string Detail;
            public string AccountName = "";
            public readonly decimal[] ThisAmount = new decimal[13];
            public readonly decimal[] LastAmount = new decimal[13];
            public readonly decimal[] ThisQuantity = new decimal[13];
            public readonly decimal[] LastQuantity = new decimal[13];
            public readonly bool[] Has = new bool[13];
        }

        sealed class StackLine
        {
            public readonly Dictionary<string, string> Text = new Dictionary<string, string>(StringComparer.Ordinal);
            public int Sira;
            public readonly decimal[] This = new decimal[13];
            public readonly decimal[] Last = new decimal[13];
            public readonly bool[] HasThis = new bool[13];
            public readonly bool[] HasLast = new bool[13];
        }

        sealed class PivotLine
        {
            public int Sira;
            public string Code;
            public string Name = "";
            public string Display = "";
            public string Detail;
            public readonly decimal[] SelBudget = new decimal[13];
            public readonly decimal[] SelActual = new decimal[13];
            public readonly decimal[] CmpBudget = new decimal[13];
            public readonly decimal[] CmpActual = new decimal[13];
            public decimal YearSelBudget;
            public decimal YearSelActual;
            public decimal YearCmpBudget;
            public decimal YearCmpActual;
            public string Tone = "";
            public string LineKind = "";
        }

        static void CopyLineKind(DataRow source, DataRow target)
        {
            if (source == null || target == null || !target.Table.Columns.Contains("LineKind"))
                return;
            if (!source.Table.Columns.Contains("LineKind"))
                return;
            target["LineKind"] = BudgetDb.Str(source["LineKind"]);
        }

        string KindTitle()
        {
            foreach (YearCompareKind item in KindList)
            {
                if (item.Kind == Kind)
                    return item.Title;
            }
            return Text("Karşılaştırma");
        }

        string ExcelSheetName()
        {
            if (Kind == YearCompareService.CoverReport)
                return "Kapak";
            if (Kind == YearCompareService.CompareResult)
                return "Bütçe Fiili";
            return "Kapak";
        }

        static void CopyTone(DataRow source, DataRow target)
        {
            if (source == null || target == null || !target.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                return;
            if (!source.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                return;
            target[BudgetGridTone.ToneColumn] = BudgetDb.Str(source[BudgetGridTone.ToneColumn]);
        }

        static void Show(DevExpress.Xpf.Grid.GridColumn column, bool visible, string header)
        {
            column.Visible = visible;
            column.Header = header;
        }

        public sealed class YearCompareKind
        {
            public YearCompareKind(int kind, string title, Geometry icon)
            {
                Kind = kind;
                Title = title;
                Icon = icon;
            }

            public int Kind { get; }
            public string Title { get; }
            public Geometry Icon { get; }
        }

        static Geometry Mark(string data)
        {
            Geometry geometry = Geometry.Parse(data);
            geometry.Freeze();
            return geometry;
        }

        static readonly Geometry IconCover = Mark("M3.5,2 H9.2 L13,5.8 V14 H3.5 Z M9.2,2 V5.8 H13 M5.5,8.2 H11 M5.5,11 H11");
        static readonly Geometry IconCompare = Mark("M3,4 H7 V13 H3 Z M9,7 H13 V13 H9 Z");
        static readonly Geometry IconExpense = Mark("M2.5,2.5 H13.5 V13.5 H2.5 Z M2.5,6 H13.5 M6,6 V13.5");
        static readonly Geometry IconIncome = Mark("M2.4,11.6 L6.2,7.4 L8.8,9.6 L13.6,4.2 M10.2,4.2 H13.6 V7.6");
        static readonly Geometry IconPlace = Mark("M8,1.6 C5.1,1.6 2.8,3.8 2.8,6.5 C2.8,9.8 8,14.6 8,14.6 C8,14.6 13.2,9.8 13.2,6.5 C13.2,3.8 10.9,1.6 8,1.6 Z M8,6.5 m-1.6,0 a1.6,1.6 0 1 0 3.2,0 a1.6,1.6 0 1 0 -3.2,0");
        static readonly Geometry IconGroup = Mark("M2,5 L8,2 L14,5 L8,8 Z M2.5,9.2 L8,12.2 L13.5,9.2 M2.5,12 L8,15 L13.5,12");
        static readonly Geometry IconCost = Mark("M3.2,3.2 H8.4 L13.2,8 L8,13.2 L3.2,8.4 Z M6.1,6.1 m-0.9,0 a0.9,0.9 0 1 0 1.8,0 a0.9,0.9 0 1 0 -1.8,0");
        static readonly Geometry IconProject = Mark("M2.2,14.2 V7.2 L8,2.6 L13.8,7.2 V14.2 H2.2 M6,14.2 V9.6 H10 V14.2");
        static readonly Geometry IconSales = Mark("M8,2.2 V13.8 M5.2,4.6 H9.6 A2.2,2.2 0 0 1 9.6,9 H6.2 A2.2,2.2 0 0 0 6.2,13.4 H11");
        static readonly Geometry IconTonnage = Mark("M2.4,5.2 L8,2.2 L13.6,5.2 L8,8.2 Z M2.4,5.2 V10.8 L8,13.8 L13.6,10.8 V5.2 M8,8.2 V13.8");
        static readonly Geometry IconForex = Mark("M2,4.8 H12.2 M9.2,2.2 L12.4,4.8 L9.2,7.4 M14,11.2 H3.8 M6.8,8.6 L3.6,11.2 L6.8,13.8");
    }
}
