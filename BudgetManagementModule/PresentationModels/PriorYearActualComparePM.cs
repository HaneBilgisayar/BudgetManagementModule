using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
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
    /// <summary>
    /// Geçmiş yıl fiili karşılaştırması. Liste seçenekleri Karşılaştırma Sonuçları düzenindedir.
    /// </summary>
    public sealed class PriorYearActualComparePM : BudgetPMBase
    {
        const string GridName = "gridAylikBody";

        PriorYearActualPolicy _policy;
        readonly ObservableCollection<MonthlyBudgetActualEngine.Tab> _tabs = new ObservableCollection<MonthlyBudgetActualEngine.Tab>();
        readonly Dictionary<string, BudgetReportRunResult> _sheets = new Dictionary<string, BudgetReportRunResult>(StringComparer.OrdinalIgnoreCase);
        PriorYearActualEngine.Sheet _sheet = new PriorYearActualEngine.Sheet();
        ValueSelection _choice = ValueSelection.Reels();
        bool _ready;
        bool _tabsBusy;
        bool _optionGuard;
        int _compareYear;

        public ObservableCollection<MonthlyBudgetActualEngine.Tab> Tabs => _tabs;
        public ReportBase ActivePolicy => _policy;
        public string Banner => BudgetTitle.Words(Heading(_selected == null || _selected.IsGroup, _selected?.Header));

        MonthlyBudgetActualEngine.Tab _selected;
        public MonthlyBudgetActualEngine.Tab SelectedTab
        {
            get { return _selected; }
            set
            {
                if (value == null || ReferenceEquals(_selected, value))
                    return;
                _selected = value;
                OnPropertyChanged(nameof(SelectedTab));
                if (_ready && !_tabsBusy)
                    Present();
            }
        }

        string _info = "";
        public string InfoText
        {
            get { return _info; }
            private set { _info = value ?? string.Empty; OnPropertyChanged(nameof(InfoText)); }
        }

        string _status = "";
        public string StatusText
        {
            get { return _status; }
            set { _status = value ?? string.Empty; OnPropertyChanged(nameof(StatusText)); }
        }

        public PriorYearActualComparePM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            Year = BudgetSettings.WorkingYear;
            _compareYear = PriorYearActualEngine.PriorYear(Year);
            PmTitle = Text(PriorYearActualEngine.Menu);
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3861, "MonthlyBudgetActualRefreshCommand", Text("Yenile"), p => Load(true), null);
            CmdList.AddCmd(3862, "MonthlyBudgetActualExcelCommand", Text("Excel Aktar"), p => Export(), null);
            CmdList.AddCmd(3863, "MonthlyBudgetActualHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                if (_policy != null)
                    _policy.OptionsPanelExpanded = true;
            }
            ChartSeriesColors.Current.Load(BudgetDb.CompanyId);
            Load();
            ApplyAllMonths();
            PushValueChoice();
            _ready = true;
        }

        protected override void OnYearChanged()
        {
            OnPropertyChanged(nameof(Banner));
            if (ActiveViewControl != null && !_optionGuard)
                Load(true);
        }

        void EnsurePolicy()
        {
            if (_policy != null)
                return;
            _policy = new PriorYearActualPolicy(_container);
            _policy.LoadOptions();
            int compare = _policy.ReadInt(YearComparePolicy.CompareYearOption, _compareYear);
            if (compare >= 2000)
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
            if (ops == null || _policy == null)
                return;
            string name = ops.Name ?? string.Empty;
            if (string.Equals(name, YearComparePolicy.YearOption, StringComparison.OrdinalIgnoreCase))
            {
                int year = _policy.ReadInt(YearComparePolicy.YearOption, Year);
                if (year >= 2000 && year != Year)
                    Year = year;
                return;
            }
            if (string.Equals(name, YearComparePolicy.CompareYearOption, StringComparison.OrdinalIgnoreCase))
            {
                int compare = _policy.ReadInt(YearComparePolicy.CompareYearOption, _compareYear);
                if (compare >= 2000 && compare != _compareYear)
                {
                    _compareYear = compare;
                    if (_ready)
                        Load(true);
                }
                return;
            }
            if (string.Equals(name, YearComparePolicy.PeriodOption, StringComparison.OrdinalIgnoreCase))
            {
                if (WantsAllMonths(Period()))
                    ApplyAllMonths();
                if (_ready)
                    Present();
                return;
            }
            if (string.Equals(name, PriorYearActualPolicy.RowShapeOption, StringComparison.OrdinalIgnoreCase))
            {
                if (_ready)
                    Load(false);
                return;
            }
            if (_ready)
                Present();
        }

        string Period()
        {
            return _policy == null ? "Aylık" : _policy.ReadString(YearComparePolicy.PeriodOption, "Aylık");
        }

        string Shape()
        {
            string shape = _policy == null
                ? MonthlyBudgetActualEngine.ShapeGroup
                : _policy.ReadString(PriorYearActualPolicy.RowShapeOption, MonthlyBudgetActualEngine.ShapeGroup);
            return MonthlyBudgetActualEngine.NormalizeShape(shape);
        }

        int CompareYear()
        {
            return _compareYear > 0 ? _compareYear : PriorYearActualEngine.PriorYear(Year);
        }

        static string SheetKey(string tabKey, string shape, int year)
        {
            return year.ToString(CultureInfo.InvariantCulture) + "|" + (shape ?? MonthlyBudgetActualEngine.ShapeGroup) + "|" + (tabKey ?? "");
        }

        void Load(bool reload = false)
        {
            if (reload)
            {
                ActualSnapshot.Forget(BudgetDb.CompanyId, Year);
                int prior = CompareYear();
                if (prior > 0)
                    ActualSnapshot.Forget(BudgetDb.CompanyId, prior);
                BudgetDetailEngine.Forget(BudgetDb.CompanyId, Year);
                if (prior > 0)
                    BudgetDetailEngine.Forget(BudgetDb.CompanyId, prior);
            }
            _ready = false;
            _sheets.Clear();
            SyncChoiceCaptions();
            _choice = _policy != null ? _policy.ReadValueSelection() : ValueSelection.Reels();
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                StatusText = Text("Şirket seçili değil.");
                InfoText = string.Empty;
                Bind(new PriorYearActualEngine.Sheet());
                _ready = true;
                return;
            }
            if (!ActualSnapshot.Ensure(companyId, Year))
            {
                StatusText = Text(ActualSnapshot.EmptyText);
                InfoText = string.Empty;
                Bind(new PriorYearActualEngine.Sheet());
                _ready = true;
                return;
            }
            int compare = CompareYear();
            if (compare <= 0 || !ActualSnapshot.Ensure(companyId, compare))
            {
                StatusText = Text("Karşılaştırma yılı fiili değerleri bulunamadı.");
                InfoText = string.Empty;
                Bind(new PriorYearActualEngine.Sheet());
                _ready = true;
                return;
            }

            string shape = Shape();
            FillTabs(TabCodes(companyId), MonthlyBudgetActualEngine.ProjectNames(companyId));
            _ready = true;
            Present();
        }

        IEnumerable<string> TabCodes(int companyId)
        {
            SortedSet<string> codes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string code in BudgetDetailEngine.ExpenseProjectCodes(companyId, Year))
                codes.Add(code);
            int compare = CompareYear();
            if (compare > 0)
            {
                foreach (string code in BudgetDetailEngine.ExpenseProjectCodes(companyId, compare))
                    codes.Add(code);
            }
            return codes;
        }

        void FillTabs(IEnumerable<string> codes, IReadOnlyDictionary<string, string> names)
        {
            string keep = _selected?.Key ?? "";
            IReadOnlyList<MonthlyBudgetActualEngine.Tab> pages = MonthlyBudgetActualEngine.Tabs(codes, names);
            _tabsBusy = true;
            _tabs.Clear();
            foreach (MonthlyBudgetActualEngine.Tab page in pages)
                _tabs.Add(page);
            _selected = _tabs.FirstOrDefault(tab => string.Equals(tab.Key, keep, StringComparison.OrdinalIgnoreCase)) ?? _tabs[0];
            OnPropertyChanged(nameof(SelectedTab));
            _tabsBusy = false;
        }

        void Present()
        {
            MonthlyBudgetActualEngine.Tab tab = _selected;
            bool group = tab == null || tab.IsGroup;
            string shape = Shape();
            _choice = _policy != null ? _policy.ReadValueSelection() : ValueSelection.Reels();
            BudgetReportRunResult current = Sheet(tab, shape, Year);
            BudgetReportRunResult compare = Sheet(tab, shape, CompareYear());
            int[] months = _policy == null ? Enumerable.Range(1, 12).ToArray() : _policy.ReadMonths();
            bool hideQuiet = _policy == null || _policy.HideQuietRows;
            bool showDiff = _policy != null && _policy.ReadInt(YearComparePolicy.DiffOption, 1) == 1;
            bool showRate = _policy != null && _policy.ReadInt(YearComparePolicy.RateOption, 1) == 1;
            _sheet = PriorYearActualEngine.Build(current, compare, shape, group, Period(), months, Year, CompareYear(), _choice, showDiff, showRate, hideQuiet);
            Bind(_sheet);
            OnPropertyChanged(nameof(Banner));
            if (!string.IsNullOrEmpty(_sheet.Error))
            {
                StatusText = _sheet.Error;
                InfoText = string.Empty;
                return;
            }
            InfoText = Heading(group, tab?.Header) + ". Dönem " + Period() + ". Fark, seçilen yıl eksi karşılaştırma yılıdır. Oran, farkın karşılaştırma yılına bölümüdür. Karşılaştırma yılı sıfırsa oran boş kalır.";
            StatusText = (_sheet.Table == null ? 0 : _sheet.Table.Rows.Count).ToString(CultureInfo.InvariantCulture) + " satır";
        }

        BudgetReportRunResult Sheet(MonthlyBudgetActualEngine.Tab tab, string shape, int year)
        {
            string key = SheetKey(tab?.Key ?? "", shape, year);
            if (_sheets.TryGetValue(key, out BudgetReportRunResult found))
                return found;
            BudgetReportRunResult built = new BudgetReportRunResult { ShowCostCenter = true };
            try
            {
                built.Rows.AddRange(BudgetDetailEngine.ReportRows(
                    BudgetDb.CompanyId,
                    year,
                    true,
                    tab?.Codes,
                    MonthlyBudgetActualEngine.DetailShape(shape)));
            }
            catch (Exception ex)
            {
                built.Error = ex.Message;
            }
            _sheets[key] = built;
            return built;
        }

        void Bind(PriorYearActualEngine.Sheet sheet)
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null)
                return;
            DataTable table = sheet?.Table ?? new DataTable();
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
                    view.RowStyle = RowStyle();
                }
                if (sheet != null)
                {
                    foreach (PriorYearActualEngine.Column column in sheet.Columns)
                        AddColumn(grid, column);
                }
                grid.CustomColumnDisplayText -= OnRateDisplay;
                grid.CustomColumnDisplayText += OnRateDisplay;
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static void AddColumn(GridControl grid, PriorYearActualEngine.Column spec)
        {
            bool amount = spec.Field != "GroupCode" && spec.Field != "DetailCode" && spec.Field != "Label";
            GridColumn column = new GridColumn
            {
                FieldName = spec.Field,
                Header = spec.Header,
                Width = new GridColumnWidth(amount ? (spec.Rate ? 90 : 128) : (spec.Field == "Label" ? 280 : 120)),
                AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                AllowColumnFiltering = DevExpress.Utils.DefaultBoolean.False,
                ReadOnly = true
            };
            if (amount)
            {
                column.HorizontalHeaderContentAlignment = HorizontalAlignment.Right;
                column.CellStyle = AmountStyle();
            }
            grid.Columns.Add(column);
        }

        static Style AmountStyle()
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Right));
            return style;
        }

        void OnRateDisplay(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (e.Column == null)
                return;
            string field = e.Column.FieldName ?? string.Empty;
            if (field == "GroupCode" || field == "DetailCode" || field == "Label")
                return;
            CultureInfo turkish = CultureInfo.GetCultureInfo("tr-TR");
            if (field.EndsWith("Rate", StringComparison.Ordinal))
            {
                if (e.Value == null || e.Value == DBNull.Value)
                {
                    e.DisplayText = "—";
                    return;
                }
                if (TryAmount(e.Value, out decimal rate))
                    e.DisplayText = rate.ToString("P1", turkish);
                return;
            }
            if (e.Value == null || e.Value == DBNull.Value || !TryAmount(e.Value, out decimal amount))
                return;
            e.DisplayText = amount.ToString(AmountFormat(e.ListSourceIndex), turkish);
        }

        string AmountFormat(int index)
        {
            if (_sheet?.Table == null || index < 0 || index >= _sheet.Table.DefaultView.Count)
                return "N2";
            string kind = BudgetDb.Str(_sheet.Table.DefaultView[index]["Kind"]);
            if (string.Equals(kind, BudgetReportValueKinds.Quantity, StringComparison.OrdinalIgnoreCase))
                return "N0";
            if (string.Equals(kind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase))
                return "N3";
            return "N2";
        }

        static string ExcelFormat(string kind)
        {
            if (string.Equals(kind, BudgetReportValueKinds.Quantity, StringComparison.OrdinalIgnoreCase))
                return "#,##0";
            if (string.Equals(kind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase))
                return "#,##0.000";
            return "#,##0.00";
        }

        static bool TryAmount(object value, out decimal amount)
        {
            if (value is decimal number)
            {
                amount = number;
                return true;
            }
            return decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out amount);
        }

        static Style RowStyle()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" ");
            sb.Append("xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" ");
            sb.Append("xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" ");
            sb.Append("TargetType=\"{x:Type dxg:RowControl}\"><Style.Triggers>");
            foreach (ReportSectionPaint.Section section in ReportSectionPaint.Load(BudgetDb.CompanyId))
                Look(sb, section.Key, section.Back, section.Fore, section.Bold);
            Look(sb, BudgetGridTone.Empty, "#FECACA", "#7F1D1D", false);
            Look(sb, BudgetGridTone.Meta, "#FEF3C7", null, true);
            Look(sb, BudgetGridTone.Section, "#FDE047", null, true);
            Look(sb, BudgetGridTone.Account, "#DBEAFE", null, true);
            Look(sb, BudgetGridTone.Group, "#E8EEF4", null, true);
            Look(sb, BudgetGridTone.Total, "#BFDBFE", null, true);
            Look(sb, BudgetGridTone.Ratio, "#FBCFE8", null, true);
            Look(sb, BudgetGridTone.Result, "#DCFCE7", null, true);
            Look(sb, BudgetGridTone.Over, "#FECACA", null, false);
            Look(sb, BudgetGridTone.Under, "#BBF7D0", null, false);
            Look(sb, BudgetGridTone.Unbudgeted, "#FDE68A", null, false);
            Look(sb, BudgetGridTone.Zero, "#E2E8F0", null, false);
            sb.Append("<DataTrigger Binding=\"{Binding Row.Bold}\" Value=\"True\"><Setter Property=\"FontWeight\" Value=\"Bold\"/></DataTrigger>");
            sb.Append("</Style.Triggers></Style>");
            return (Style)XamlReader.Parse(sb.ToString());
        }

        static void Look(StringBuilder sb, string key, string back, string fore, bool bold)
        {
            sb.Append("<DataTrigger Binding=\"{Binding Row.Look}\" Value=\"").Append(key).Append("\">");
            sb.Append("<Setter Property=\"Background\" Value=\"").Append(back).Append("\"/>");
            if (!string.IsNullOrEmpty(fore))
                sb.Append("<Setter Property=\"Foreground\" Value=\"").Append(fore).Append("\"/>");
            if (bold)
                sb.Append("<Setter Property=\"FontWeight\" Value=\"Bold\"/>");
            sb.Append("</DataTrigger>");
        }

        void SyncChoiceCaptions()
        {
            if (_policy == null)
                return;
            _optionGuard = true;
            _policy.RetitleValueChoices(Year, CompareYear());
            _optionGuard = false;
        }

        static bool WantsAllMonths(string period)
        {
            return string.Equals(period, "Aylık", StringComparison.CurrentCultureIgnoreCase)
                || string.Equals(period, "Dönemsel", StringComparison.CurrentCultureIgnoreCase);
        }

        void ApplyAllMonths()
        {
            if (_policy == null || !WantsAllMonths(Period()))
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
            {
                _choice = _policy.ReadValueSelection();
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

        string Heading(bool group, string tabHeader)
        {
            string period = Period();
            if (string.Equals(period, "Aylık", StringComparison.CurrentCultureIgnoreCase))
                period = "Aylık";
            return PriorYearActualEngine.Title(Year, CompareYear(), period, tabHeader, group);
        }

        void Export()
        {
            if (_sheet?.Table == null || _sheet.Table.Rows.Count == 0)
            {
                base.Warn(Text("Aktarılacak satır yok."));
                return;
            }
            string name = Banner;
            foreach (char bad in Path.GetInvalidFileNameChars())
                name = name.Replace(bad, ' ');
            try
            {
                using (XLWorkbook book = new XLWorkbook())
                {
                    string sheetName = _selected?.Header;
                    if (string.IsNullOrWhiteSpace(sheetName))
                        sheetName = "Grup";
                    foreach (char bad in new[] { '\\', '/', '*', '?', ':', '[', ']' })
                        sheetName = sheetName.Replace(bad, ' ');
                    if (sheetName.Length > 31)
                        sheetName = sheetName.Substring(0, 31);
                    IXLWorksheet ws = book.Worksheets.Add(sheetName);
                    ws.Cell(1, 1).Value = Banner;
                    ws.Cell(1, 1).Style.Font.Bold = true;
                    ws.Cell(1, 1).Style.Font.FontSize = 16;
                    int col = 1;
                    foreach (PriorYearActualEngine.Column spec in _sheet.Columns)
                    {
                        IXLCell cell = ws.Cell(2, col);
                        cell.Value = spec.Header;
                        cell.Style.Font.Bold = true;
                        col++;
                    }
                    ws.Range(1, 1, 1, Math.Max(1, _sheet.Columns.Count)).Merge();
                    int rowNo = 3;
                    foreach (DataRow row in _sheet.Table.Rows)
                    {
                        col = 1;
                        foreach (PriorYearActualEngine.Column spec in _sheet.Columns)
                        {
                            IXLCell cell = ws.Cell(rowNo, col);
                            object value = row[spec.Field];
                            if (value == null || value == DBNull.Value)
                                cell.Value = spec.Rate ? "—" : "";
                            else if (value is decimal number)
                            {
                                cell.Value = number;
                                cell.Style.NumberFormat.Format = spec.Rate ? "0.0%" : ExcelFormat(BudgetDb.Str(row["Kind"]));
                            }
                            else
                                cell.Value = Convert.ToString(value);
                            col++;
                        }
                        string fill = BudgetDb.Str(row["Fill"]);
                        if (!string.IsNullOrEmpty(fill))
                            ws.Range(rowNo, 1, rowNo, _sheet.Columns.Count).Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
                        if (row["Bold"] is bool bold && bold)
                            ws.Range(rowNo, 1, rowNo, _sheet.Columns.Count).Style.Font.Bold = true;
                        rowNo++;
                    }
                    ws.SheetView.FreezeRows(2);
                    ws.Columns().AdjustToContents();
                    ExcelWrite.Open(book, name.Trim() + ".xlsx");
                }
            }
            catch (Exception ex)
            {
                base.Warn(ex.Message);
            }
        }

        void ShowHelp()
        {
            TextBlock text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16),
                FontSize = 14,
                Text = HelpBody()
            };
            Window window = new Window
            {
                Title = PriorYearActualEngine.Menu,
                Width = 720,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer { Content = text }
            };
            window.ShowDialog();
        }

        string HelpBody()
        {
            return "Fiili yıl ve karşılaştırma yılı\r\n\r\n" +
                "Liste seçenekleri Karşılaştırma Sonuçları ile aynıdır. Fiili Yıl ve Karşılaştırma Yılı ayrı seçilir. Dönem Aylık, Dönemsel veya Yıllık olur. Aylık on iki ayı açar. Dönemsel işaretli ayları açar. Yıllık yalnız yıl toplamını bırakır.\r\n\r\n" +
                "Yıl Değer Renk Seçenekleri, hangi yılın bütçe ve fiili kolonunun duracağını seçer. Ön değer iki yılın fiilisidir.\r\n\r\n" +
                "Kolon başlığı yıl / ay / değer biçimindedir. Toplam kolonunda ay yoktur. Fark, seçilen yıl eksi karşılaştırma yılıdır. Oran, farkın karşılaştırma yılına bölümüdür.\r\n\r\n" +
                "Satır, Grup Kodu, Masraf yeri veya Muhasebe Hesap düzenini seçer. Üstte sekmeler durur. Yenile iki yılın fiilisini yeniden okur.";
        }

    }
}
