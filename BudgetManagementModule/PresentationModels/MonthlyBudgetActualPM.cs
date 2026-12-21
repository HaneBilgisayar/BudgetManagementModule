using System;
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
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Aylık bütçe-fiili. Ay ve sekme fişi yeniden okumaz.</summary>
    public class MonthlyBudgetActualPM : BudgetPMBase
    {
        const string GridName = "gridAylikBody";

        MonthlyBudgetActualPolicy _policy;
        readonly ObservableCollection<MonthlyBudgetActualEngine.Tab> _tabs = new ObservableCollection<MonthlyBudgetActualEngine.Tab>();
        readonly Dictionary<string, BudgetReportRunResult> _sheets = new Dictionary<string, BudgetReportRunResult>(StringComparer.OrdinalIgnoreCase);
        readonly List<MonthlyBudgetActualEngine.Line> _lines = new List<MonthlyBudgetActualEngine.Line>();
        bool _ready;
        bool _tabsBusy;

        public ObservableCollection<MonthlyBudgetActualEngine.Tab> Tabs => _tabs;
        public ReportBase ActivePolicy => _policy;
        public string Banner => BudgetTitle.Words(Heading(_selected == null || _selected.IsGroup, _selected?.Header));

        int _month = DateTime.Today.Month;
        public int SelectedMonth
        {
            get { return _month; }
            set
            {
                if (value < 1 || value > 12 || value == _month)
                    return;
                _month = value;
                OnPropertyChanged(nameof(SelectedMonth));
                if (_ready)
                    Present();
            }
        }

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

        string _ayNo = "Ay No = 1";
        public string AyNoText
        {
            get { return _ayNo; }
            private set { _ayNo = value; OnPropertyChanged(nameof(AyNoText)); }
        }

        string _title = "";
        public string TitleText
        {
            get { return _title; }
            private set { _title = value; OnPropertyChanged(nameof(TitleText)); }
        }

        string _period = "Ocak";
        public string PeriodCaption
        {
            get { return _period; }
            private set { _period = value; OnPropertyChanged(nameof(PeriodCaption)); }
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

        public MonthlyBudgetActualPM(IContainerExtension container) : base(container)
        {
            _month = DateTime.Today.Month;
        }

        public override void Init()
        {
            base.Init();
            Year = BudgetSettings.WorkingYear;
            PmTitle = Text(ScreenMenu);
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
            Load();
        }

        protected override void OnYearChanged()
        {
            OnPropertyChanged(nameof(Banner));
            if (ActiveViewControl != null)
                Load(true);
        }

        void EnsurePolicy()
        {
            if (_policy != null)
                return;
            _policy = CreatePolicy();
            _policy.LoadOptions();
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
            if (ActiveViewControl == null)
                return;
            if (e.PropertyName != "selectedItem" && e.PropertyName != "selindex")
                return;
            RepOps ops = sender as RepOps;
            if (ops == null || _policy == null)
                return;
            if (string.Equals(ops.Name, MonthlyBudgetActualPolicy.YearOption, StringComparison.OrdinalIgnoreCase))
            {
                int year = _policy.ReadInt(MonthlyBudgetActualPolicy.YearOption, Year);
                if (year >= 2000 && year != Year)
                    Year = year;
                return;
            }
            if (string.Equals(ops.Name, MonthlyBudgetActualPolicy.MonthOption, StringComparison.OrdinalIgnoreCase))
            {
                SelectedMonth = _policy.ReadInt(MonthlyBudgetActualPolicy.MonthOption, SelectedMonth);
                return;
            }
            if (string.Equals(ops.Name, MonthlyBudgetActualPolicy.ShapeOption, StringComparison.OrdinalIgnoreCase) && _ready)
                Present();
        }

        string Shape()
        {
            string shape = _policy == null
                ? MonthlyBudgetActualEngine.ShapeGroup
                : _policy.ReadString(MonthlyBudgetActualPolicy.ShapeOption, MonthlyBudgetActualEngine.ShapeGroup);
            return MonthlyBudgetActualEngine.NormalizeShape(shape);
        }

        static string SheetKey(string tabKey, string shape)
        {
            return (shape ?? MonthlyBudgetActualEngine.ShapeGroup) + "|" + (tabKey ?? "");
        }

        void Load(bool reload = false)
        {
            if (reload)
                ForgetSources();
            _ready = false;
            _sheets.Clear();
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                StatusText = Text("Şirket seçili değil.");
                InfoText = string.Empty;
                Bind(new List<MonthlyBudgetActualEngine.Line>());
                _ready = true;
                return;
            }
            if (!EnsureFacts())
            {
                StatusText = Text(FactsNote);
                InfoText = string.Empty;
                Bind(new List<MonthlyBudgetActualEngine.Line>());
                _ready = true;
                return;
            }

            string shape = Shape();
            BudgetReportRunResult group = DetailSheet(null, shape);
            _sheets[SheetKey("", shape)] = group;
            if (!string.IsNullOrEmpty(group.Error))
            {
                StatusText = group.Error;
                InfoText = string.Empty;
                FillTabs(new string[0], MonthlyBudgetActualEngine.ProjectNames(companyId));
                _ready = true;
                Present();
                return;
            }

            FillTabs(TabCodes(companyId), MonthlyBudgetActualEngine.ProjectNames(companyId));
            _ready = true;
            Present();
        }

        protected virtual BudgetReportRunResult DetailSheet(IReadOnlyCollection<string> projects, string shape)
        {
            BudgetReportRunResult result = new BudgetReportRunResult { ShowCostCenter = true };
            try
            {
                result.Rows.AddRange(BudgetDetailEngine.ReportRows(
                    BudgetDb.CompanyId,
                    Year,
                    true,
                    projects,
                    MonthlyBudgetActualEngine.DetailShape(shape)));
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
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
            int month = _month;
            MonthlyBudgetActualEngine.Tab tab = _selected;
            bool group = tab == null || tab.IsGroup;
            AyNoText = "Ay No = " + month.ToString(CultureInfo.InvariantCulture);
            TitleText = Heading(group, tab?.Header);
            OnPropertyChanged(nameof(Banner));
            PeriodCaption = MonthlyBudgetActualEngine.PeriodCaption(month);
            string shape = Shape();
            BudgetReportRunResult sheet = Sheet(tab, shape);
            _lines.Clear();
            if (sheet != null && string.IsNullOrEmpty(sheet.Error))
                _lines.AddRange(MonthlyBudgetActualEngine.Compose(sheet, month, shape, group, _policy == null || _policy.HideQuietRows, RateOnCurrent));
            Bind(_lines);
            if (sheet != null && !string.IsNullOrEmpty(sheet.Error))
            {
                StatusText = sheet.Error;
                InfoText = string.Empty;
                return;
            }

            string monthName = BudgetManagementConsts.MonthName(month);
            string lead = TitleText + ". Ay toplamı " + monthName + ". Dönem toplamı " + PeriodCaption
                + ". " + CompareSentence + " Satır " + shape + " düzenindedir. Grup kodu her bütçe grubunun satırında durur.";
            if (!group && tab != null)
                lead += " Yıkama KG, gelirler ve gider grupları yalnız Grup sekmesindedir. Bu sayfa " + tab.Header + " projesinin gider çeşidi satırlarıdır.";
            InfoText = lead;
            StatusText = _lines.Count + " satır";
        }

        BudgetReportRunResult Sheet(MonthlyBudgetActualEngine.Tab tab, string shape)
        {
            string key = SheetKey(tab?.Key ?? "", shape);
            if (_sheets.TryGetValue(key, out BudgetReportRunResult found))
                return found;
            // Grup sekmesinin proje kodu yoktur. Satır düzeni değişince önbellekte yoksa şirket sayfası burada kurulur.
            BudgetReportRunResult built = DetailSheet(tab?.Codes, shape);
            _sheets[key] = built;
            return built;
        }

        void Bind(IReadOnlyList<MonthlyBudgetActualEngine.Line> lines)
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null)
                return;
            string shape = Shape();
            DataTable table = Table(lines, shape);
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
                AddText(grid, "GroupCode", "Grup Kodu", 110, false, null, false);
                if (shape == MonthlyBudgetActualEngine.ShapeCost)
                    AddText(grid, "DetailCode", "Masraf Yeri", 120, false, null, false);
                else if (shape == MonthlyBudgetActualEngine.ShapeAccount)
                    AddText(grid, "DetailCode", "Hesap Kodu", 140, false, null, false);
                AddText(grid, "Label", "Tanımlar", 280, false, null, false);
                if (LeadWithActual)
                {
                    AddText(grid, "MonthActual", RightMonthCaption, 110, true, "MonthActualDown", false);
                    AddText(grid, "MonthBudget", LeftMonthCaption, 110, true, "MonthBudgetDown", false);
                }
                else
                {
                    AddText(grid, "MonthBudget", LeftMonthCaption, 110, true, "MonthBudgetDown", false);
                    AddText(grid, "MonthActual", RightMonthCaption, 110, true, "MonthActualDown", false);
                }
                AddText(grid, "MonthVariance", "Ay Sapma", 110, true, "MonthVarianceDown", true);
                AddText(grid, "MonthRate", "Ay %", 90, true, "MonthRateDown", true);
                if (LeadWithActual)
                {
                    AddText(grid, "PeriodActual", RightPeriodCaption, 120, true, "PeriodActualDown", false);
                    AddText(grid, "PeriodBudget", LeftPeriodCaption, 120, true, "PeriodBudgetDown", false);
                }
                else
                {
                    AddText(grid, "PeriodBudget", LeftPeriodCaption, 120, true, "PeriodBudgetDown", false);
                    AddText(grid, "PeriodActual", RightPeriodCaption, 120, true, "PeriodActualDown", false);
                }
                AddText(grid, "PeriodVariance", "Dönem Sapma", 120, true, "PeriodVarianceDown", true);
                AddText(grid, "PeriodRate", "Dönem %", 90, true, "PeriodRateDown", true);
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static DataTable Table(IReadOnlyList<MonthlyBudgetActualEngine.Line> lines, string shape)
        {
            DataTable table = new DataTable();
            table.Columns.Add("GroupCode");
            if (shape != MonthlyBudgetActualEngine.ShapeGroup)
                table.Columns.Add("DetailCode");
            table.Columns.Add("Label");
            table.Columns.Add("Look");
            table.Columns.Add("Fill");
            table.Columns.Add("Bold", typeof(bool));
            string[] amounts = { "MonthBudget", "MonthActual", "MonthVariance", "MonthRate", "PeriodBudget", "PeriodActual", "PeriodVariance", "PeriodRate" };
            foreach (string name in amounts)
                table.Columns.Add(name);
            foreach (string name in new[] { "MonthBudgetDown", "MonthActualDown", "MonthVarianceDown", "MonthRateDown", "PeriodBudgetDown", "PeriodActualDown", "PeriodVarianceDown", "PeriodRateDown" })
                table.Columns.Add(name, typeof(bool));
            if (lines == null)
                return table;
            foreach (MonthlyBudgetActualEngine.Line line in lines)
            {
                DataRow row = table.NewRow();
                row["GroupCode"] = line.GroupCode ?? "";
                if (table.Columns.Contains("DetailCode"))
                    row["DetailCode"] = line.DetailCode ?? "";
                row["Label"] = line.Label;
                row["Look"] = line.Look;
                row["Fill"] = line.Fill;
                row["Bold"] = line.Bold;
                row["MonthBudget"] = line.MonthBudget;
                row["MonthActual"] = line.MonthActual;
                row["MonthVariance"] = line.MonthVariance;
                row["MonthRate"] = line.MonthRate;
                row["PeriodBudget"] = line.PeriodBudget;
                row["PeriodActual"] = line.PeriodActual;
                row["PeriodVariance"] = line.PeriodVariance;
                row["PeriodRate"] = line.PeriodRate;
                row["MonthBudgetDown"] = line.MonthBudgetDown;
                row["MonthActualDown"] = line.MonthActualDown;
                row["MonthVarianceDown"] = line.MonthVarianceDown;
                row["MonthRateDown"] = line.MonthRateDown;
                row["PeriodBudgetDown"] = line.PeriodBudgetDown;
                row["PeriodActualDown"] = line.PeriodActualDown;
                row["PeriodVarianceDown"] = line.PeriodVarianceDown;
                row["PeriodRateDown"] = line.PeriodRateDown;
                table.Rows.Add(row);
            }
            return table;
        }

        static void AddText(GridControl grid, string field, string caption, double width, bool right, string downField, bool emphasize)
        {
            GridColumn column = new GridColumn
            {
                FieldName = field,
                Header = caption,
                Width = new GridColumnWidth(width),
                AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                AllowColumnFiltering = DevExpress.Utils.DefaultBoolean.False,
                ReadOnly = true
            };
            if (right)
                column.HorizontalHeaderContentAlignment = HorizontalAlignment.Right;
            if (!string.IsNullOrEmpty(downField))
                column.CellStyle = AmountStyle(downField, emphasize);
            grid.Columns.Add(column);
        }

        static Style AmountStyle(string downField, bool emphasize)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Right));
            DataTrigger trigger = new DataTrigger
            {
                Binding = new Binding("RowData.Row." + downField),
                Value = true
            };
            trigger.Setters.Add(new Setter(Control.ForegroundProperty, BrushOf("#DC2626")));
            if (emphasize)
                trigger.Setters.Add(new Setter(TextElement.FontWeightProperty, FontWeights.SemiBold));
            style.Triggers.Add(trigger);
            return style;
        }

        static SolidColorBrush BrushOf(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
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

        void Export()
        {
            if (_lines.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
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
                    string shape = Shape();
                    List<string> headers = new List<string> { "Grup Kodu" };
                    if (shape == MonthlyBudgetActualEngine.ShapeCost)
                        headers.Add("Masraf Yeri");
                    else if (shape == MonthlyBudgetActualEngine.ShapeAccount)
                        headers.Add("Hesap Kodu");
                    headers.Add("Tanımlar");
                    if (LeadWithActual)
                    {
                        headers.Add(RightMonthCaption);
                        headers.Add(LeftMonthCaption);
                    }
                    else
                    {
                        headers.Add(LeftMonthCaption);
                        headers.Add(RightMonthCaption);
                    }
                    headers.Add("Ay Sapma");
                    headers.Add("Ay %");
                    if (LeadWithActual)
                    {
                        headers.Add(RightPeriodCaption);
                        headers.Add(LeftPeriodCaption);
                    }
                    else
                    {
                        headers.Add(LeftPeriodCaption);
                        headers.Add(RightPeriodCaption);
                    }
                    headers.Add("Dönem Sapma");
                    headers.Add("Dönem %");
                    ws.Range(1, 1, 1, headers.Count).Merge();
                    for (int c = 0; c < headers.Count; c++)
                    {
                        IXLCell cell = ws.Cell(2, c + 1);
                        cell.Value = headers[c];
                        cell.Style.Font.Bold = true;
                    }
                    int rowNo = 3;
                    foreach (MonthlyBudgetActualEngine.Line line in _lines)
                    {
                        List<string> texts = new List<string> { line.GroupCode ?? "" };
                        List<decimal?> numbers = new List<decimal?> { null };
                        List<bool> rate = new List<bool> { false };
                        List<bool> down = new List<bool> { false };
                        if (shape != MonthlyBudgetActualEngine.ShapeGroup)
                        {
                            texts.Add(line.DetailCode ?? "");
                            numbers.Add(null);
                            rate.Add(false);
                            down.Add(false);
                        }
                        texts.Add(line.Label);
                        numbers.Add(null);
                        rate.Add(false);
                        down.Add(false);
                        if (LeadWithActual)
                        {
                            texts.AddRange(new[] { line.MonthActual, line.MonthBudget, line.MonthVariance, line.MonthRate, line.PeriodActual, line.PeriodBudget, line.PeriodVariance, line.PeriodRate });
                            numbers.AddRange(new decimal?[] { line.MonthActualValue, line.MonthBudgetValue, line.MonthVarianceValue, line.MonthRateValue, line.PeriodActualValue, line.PeriodBudgetValue, line.PeriodVarianceValue, line.PeriodRateValue });
                            down.AddRange(new[] { line.MonthActualDown, line.MonthBudgetDown, line.MonthVarianceDown, line.MonthRateDown, line.PeriodActualDown, line.PeriodBudgetDown, line.PeriodVarianceDown, line.PeriodRateDown });
                        }
                        else
                        {
                            texts.AddRange(new[] { line.MonthBudget, line.MonthActual, line.MonthVariance, line.MonthRate, line.PeriodBudget, line.PeriodActual, line.PeriodVariance, line.PeriodRate });
                            numbers.AddRange(new decimal?[] { line.MonthBudgetValue, line.MonthActualValue, line.MonthVarianceValue, line.MonthRateValue, line.PeriodBudgetValue, line.PeriodActualValue, line.PeriodVarianceValue, line.PeriodRateValue });
                            down.AddRange(new[] { line.MonthBudgetDown, line.MonthActualDown, line.MonthVarianceDown, line.MonthRateDown, line.PeriodBudgetDown, line.PeriodActualDown, line.PeriodVarianceDown, line.PeriodRateDown });
                        }
                        rate.AddRange(new[] { false, false, false, true, false, false, false, true });
                        int textColumns = shape == MonthlyBudgetActualEngine.ShapeGroup ? 2 : 3;
                        for (int c = 0; c < textColumns; c++)
                        {
                            IXLCell textCell = ws.Cell(rowNo, c + 1);
                            textCell.DataType = XLDataType.Text;
                            textCell.SetValue(texts[c] ?? string.Empty);
                        }
                        for (int c = textColumns; c < numbers.Count; c++)
                        {
                            IXLCell cell = ws.Cell(rowNo, c + 1);
                            if (numbers[c] == null)
                            {
                                if (texts[c] == "—")
                                {
                                    cell.DataType = XLDataType.Text;
                                    cell.SetValue("—");
                                }
                            }
                            else
                                WriteNumber(cell, numbers[c].Value, line.Kind, rate[c]);
                            if (down[c])
                            {
                                cell.Style.Font.FontColor = XLColor.FromHtml("#DC2626");
                                int amountIndex = c - textColumns;
                                if (amountIndex == 2 || amountIndex == 3 || amountIndex == 6 || amountIndex == 7)
                                    cell.Style.Font.Bold = true;
                            }
                        }
                        IXLRange range = ws.Range(rowNo, 1, rowNo, numbers.Count);
                        if (!string.IsNullOrEmpty(line.Fill))
                            range.Style.Fill.BackgroundColor = XLColor.FromHtml(line.Fill);
                        if (line.Bold)
                            range.Style.Font.Bold = true;
                        rowNo++;
                    }
                    ws.SheetView.FreezeRows(2);
                    ws.Columns().AdjustToContents();
                    ExcelWrite.Open(book, name.Trim() + ".xlsx");
                }
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        static void WriteNumber(IXLCell cell, decimal value, string kind, bool rate)
        {
            cell.DataType = XLDataType.Number;
            cell.SetValue((double)value);
            if (rate)
                cell.Style.NumberFormat.Format = "0.0%";
            else if (string.Equals(kind, BudgetReportValueKinds.Quantity, StringComparison.OrdinalIgnoreCase))
                cell.Style.NumberFormat.Format = "#,##0";
            else if (string.Equals(kind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase))
                cell.Style.NumberFormat.Format = "#,##0.000";
            else
                cell.Style.NumberFormat.Format = "#,##0.00";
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
                Title = ScreenMenu,
                Width = 720,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer { Content = text }
            };
            window.ShowDialog();
        }

        new void Warn(string message)
        {
            MessageBox.Show(message ?? string.Empty, ScreenMenu, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        protected virtual string ScreenMenu => MonthlyBudgetActualEngine.Menu;

        protected virtual string LeftMonthCaption => "Ay Bütçe";

        protected virtual string RightMonthCaption => "Ay Fiili";

        protected virtual string LeftPeriodCaption => "Dönem Bütçe";

        protected virtual string RightPeriodCaption => "Dönem Fiili";

        protected virtual string CompareSentence => "Sapma, fiili eksi bütçedir. Yüzde, sapmanın bütçeye bölümüdür.";

        /// <summary>Geçmiş yıl raporunda ilk kolon seçilen yılın fiilisidir. Yüzde bu kolona bölünür.</summary>
        protected virtual bool LeadWithActual => false;

        protected virtual bool RateOnCurrent => false;

        protected string FactsNote = ActualSnapshot.EmptyText;

        protected virtual string Heading(bool group, string tabHeader)
        {
            return MonthlyBudgetActualEngine.Title(Year, _month, tabHeader, group);
        }

        protected virtual MonthlyBudgetActualPolicy CreatePolicy()
        {
            return new MonthlyBudgetActualPolicy(_container);
        }

        protected virtual void ForgetSources()
        {
            ActualSnapshot.Forget(BudgetDb.CompanyId, Year);
        }

        protected virtual bool EnsureFacts()
        {
            bool ok = PrepareActuals();
            FactsNote = ok ? ActualSnapshot.EmptyText : ActualSnapshot.GateText;
            return ok;
        }

        protected virtual IEnumerable<string> TabCodes(int companyId)
        {
            return BudgetDetailEngine.ExpenseProjectCodes(companyId, Year);
        }

        protected virtual string HelpBody()
        {
            return (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                "Ay ve dönem toplamında bütçe ile fiili\r\n\r\n" +
                "Giriş\r\n\r\n" +
                "Bu tablo, seçili ayın bütçesini ve fiiliyi yan yana koyar. Sağdaki dönem toplamı Ocak’tan seçili aya kadardır. Satır listesi Bütçe Detay iskeletidir. Ocak seçilince ay toplamı ile dönem toplamı aynıdır. Üstte sekmeler durur. Grup, şirket raporudur. Aylık Yıkama KG, gelirler ve gider grupları yalnız bu sekmededir. Ardından Yönetim, Üretim ve Satış Pazarlama gelir. Projeler onların ardından 6100, 6200 sırasında durur. Bu sayfalarda yıkama KG, gelir ve gider grubu yazılmaz. Görünen satırlar o sayfanın projelerine ait gider çeşitleridir.\r\n\r\n" +
                "Satır\r\n\r\n" +
                "Seçeneklerde Satır, satırın tanımını seçer. Grup Kodu, her bütçe grubunu tek satırda toplar ve Grup Kodu kolonuna GL, GD veya GÇ kodunu yazar. Masraf yeri, gider grubunun altına masraf yerlerini açar. Muhasebe Hesap, grubun altına hesapları açar. İki ayrıntıda da Grup Kodu kolonu o satırın bütçe grubunu gösterir. Toplam satırları ayrıntıyı ikinci kez toplamaz.\r\n\r\n" +
                "Kolon\r\n\r\n" +
                "Her iki grup dört kolondur: Bütçe, Fiili, Sapma ve yüzde. Sapma, fiili eksi bütçedir. Yüzde, sapmanın bütçeye bölümüdür. Bütçe sıfırsa yüzde çizgi olur. Kg satırı, dönemin gelirini Aylık Yıkama KG’ye böler. E Bitda kg, amortisman, finansman ve kur farkı düşülmüş giderin Aylık Yıkama KG’ye bölümüdür.\r\n\r\n" +
                "Ay\r\n\r\n" +
                "Ay listesinden ay seçilir. Yenile, bütçe ve fiiliyi yeniden okur.\r\n\r\n" +
                "Excel\r\n\r\n" +
                "Excel Aktar, ekrandaki tabloyu dosyaya yazar ve açar.";
        }
    }
}
