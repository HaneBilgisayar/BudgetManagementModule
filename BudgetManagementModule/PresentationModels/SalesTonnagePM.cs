using System;
using System.Collections.Generic;
using System.ComponentModel;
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
using DevExpress.Utils;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Satış tonaj. Dönem ve kutular fişi yeniden okumaz. Rapor kutusu okur. Yıl kutusu tek başına okumaz.</summary>
    public class SalesTonnagePM : BudgetPMBase
    {
        const string GridName = "gridSalesTonnage";

        protected SalesTonnagePolicy _policy;
        List<SalesTonnageEngine.Fact> _facts = new List<SalesTonnageEngine.Fact>();
        SalesTonnageEngine.Page _page = new SalesTonnageEngine.Page();
        bool _optionGuard;
        bool _ready;
        bool _statusGuard;
        int _readYear;

        public ReportBase ActivePolicy => _policy;

        string _info = "";
        public string InfoText
        {
            get { return _info; }
            private set { _info = value ?? ""; OnPropertyChanged(nameof(InfoText)); }
        }

        string _status = "";
        public string StatusText
        {
            get { return _status; }
            set { _status = value ?? ""; OnPropertyChanged(nameof(StatusText)); }
        }

        public virtual string Banner => StandardReportName();

        protected virtual string ReportTitle => SalesTonnageEngine.Menu;

        protected virtual string ExcelSheet => "Satış tonaj";

        protected virtual string DialogTitle => SalesTonnageEngine.Menu;

        protected virtual string BudgetQtyNote => "Satış bütçesi miktarı";

        protected virtual string ActualQtyNote => "Onaylı fiili kayıttaki yıkama kilosu";

        protected virtual string BudgetAmtNote => "Satış bütçesi tutarı";

        protected virtual string ActualAmtNote => "Onaylı fiili kayıttaki tutar";

        public SalesTonnagePM(IContainerExtension container) : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            Year = BudgetSettings.WorkingYear;
            PmTitle = Text(ReportTitle);
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3871, "SalesTonnageRefreshCommand", Text("Yenile"), p => Load(), null);
            CmdList.AddCmd(3872, "SalesTonnagePreviewCommand", Text("Önizleme"), p => Preview(), null);
            CmdList.AddCmd(3873, "SalesTonnageCalcCommand", Text("Hesaplama Tablosu"), p => ShowCalculation(), null);
            CmdList.AddCmd(3874, "SalesTonnageHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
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
            ApplyAllMonths();
        }

        protected override void OnYearChanged()
        {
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
            if (_optionGuard || ActiveViewControl == null)
                return;
            if (e.PropertyName != "selectedItem" && e.PropertyName != "IsChecked" && e.PropertyName != "selindex")
                return;
            RepOps ops = sender as RepOps;
            if (ops != null && string.Equals(ops.Name, SalesTonnagePolicy.YearOption, StringComparison.OrdinalIgnoreCase))
            {
                int year = _policy.ReadInt(SalesTonnagePolicy.YearOption, Year);
                if (year >= 2000 && year != Year)
                    Year = year;
                OnYearPicked();
                return;
            }
            if (ops != null && ReloadsFacts(ops.Name))
            {
                OnPropertyChanged(nameof(Banner));
                Load();
                return;
            }
            if (ops != null && string.Equals(ops.Name, SalesTonnagePolicy.ShapeOption, StringComparison.OrdinalIgnoreCase))
            {
                OnPropertyChanged(nameof(Banner));
                Load();
                return;
            }
            OnPropertyChanged(nameof(Banner));
            Present();
        }

        protected virtual SalesTonnagePolicy CreatePolicy()
        {
            return new SalesTonnagePolicy(_container);
        }

        protected virtual string ShapeDetail => SalesTonnageEngine.ShapeCari;

        protected virtual string ShapeRollup => SalesTonnageEngine.ShapeSales;

        protected virtual void OnYearPicked()
        {
        }

        protected virtual bool ReloadsFacts(string optionName)
        {
            return false;
        }

        protected virtual List<SalesTonnageEngine.Fact> ReadFacts(int companyId, int year)
        {
            return SalesTonnageEngine.Load(companyId, year);
        }

        protected string ShapeCaption()
        {
            return _policy != null && _policy.ReadInt(SalesTonnagePolicy.ShapeOption, 1) == 0
                ? ShapeRollup
                : ShapeDetail;
        }

        protected string ShapeBanner()
        {
            return BudgetTitle.Words((_readYear > 0 ? _readYear : Year).ToString(CultureInfo.InvariantCulture) + " " + ReportTitle + " — " + ShapeCaption());
        }

        protected void Load()
        {
            _ready = false;
            int companyId = BudgetDb.CompanyId;
            _readYear = Year;
            OnPropertyChanged(nameof(Banner));
            if (companyId <= 0)
            {
                _facts = new List<SalesTonnageEngine.Fact>();
                InfoText = Text("Şirket seçili değil.");
                StatusText = InfoText;
                _page = new SalesTonnageEngine.Page();
                Bind();
                _ready = true;
                return;
            }
            if (Year < 2000 || Year > 2100)
            {
                _facts = new List<SalesTonnageEngine.Fact>();
                InfoText = "Bütçe yılı geçersiz.";
                StatusText = InfoText;
                _page = new SalesTonnageEngine.Page();
                Bind();
                _ready = true;
                return;
            }
            if (!PrepareActuals())
            {
                _facts = new List<SalesTonnageEngine.Fact>();
                InfoText = Text(ActualSnapshot.EmptyText);
                StatusText = InfoText;
                _page = new SalesTonnageEngine.Page();
                Bind();
                _ready = true;
                return;
            }
            try
            {
                _facts = ReadFacts(companyId, Year);
            }
            catch (Exception ex)
            {
                _facts = new List<SalesTonnageEngine.Fact>();
                InfoText = ex.Message;
                StatusText = InfoText;
                _page = new SalesTonnageEngine.Page();
                Bind();
                _ready = true;
                return;
            }
            _ready = true;
            Present();
        }

        void Present()
        {
            if (!_ready)
                return;
            _page = SalesTonnageEngine.Build(_facts, CurrentOptions(), _readYear > 0 ? _readYear : Year);
            InfoText = _page.Info;
            StatusText = _page.Lines.Count.ToString(CultureInfo.InvariantCulture) + " satır";
            Bind();
        }

        SalesTonnageEngine.Options CurrentOptions()
        {
            if (_policy == null)
                return new SalesTonnageEngine.Options();
            return FinishOptions(new SalesTonnageEngine.Options
            {
                ByAccount = _policy.ReadInt(SalesTonnagePolicy.ShapeOption, 1) != 0,
                Period = _policy.ReadString(SalesTonnagePolicy.PeriodOption, "Aylık"),
                Beside = _policy.ReadInt(SalesTonnagePolicy.BesideOption, 1) != 0,
                HideZeroBudget = _policy.ReadInt(SalesTonnagePolicy.HideBudgetOption, 0) == 1,
                HideZeroActual = _policy.ReadInt(SalesTonnagePolicy.HideActualOption, 0) == 1,
                HideIdle = _policy.ReadInt(SalesTonnagePolicy.HideIdleOption, 0) == 1,
                ShowTutar = _policy.ReadChecked(SalesTonnagePolicy.ShowTutarOption, true),
                ShowTonaj = _policy.ReadChecked(SalesTonnagePolicy.ShowTonajOption, true),
                ShowFiyat = _policy.ReadChecked(SalesTonnagePolicy.ShowFiyatOption, true),
                ShowContractDates = _policy.ReadInt(SalesTonnagePolicy.ShapeOption, 1) != 0,
                ReportStatus = _policy.ReadInt(SalesTonnagePolicy.ReportStatusOption, SalesTonnagePolicy.ReportStatusAll),
                Months = _policy.ReadMonths()
            });
        }

        protected virtual SalesTonnageEngine.Options FinishOptions(SalesTonnageEngine.Options options)
        {
            return options;
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null)
                return;
            DataTable table = Table(_page);
            bool cari = CurrentOptions().ByAccount;
            _statusGuard = true;
            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                if (grid.View is TableView view)
                {
                    view.AllowEditing = cari;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = cari ? GridViewNavigationStyle.Cell : GridViewNavigationStyle.Row;
                    view.AutoWidth = false;
                    view.RowStyle = RowLook();
                    view.ShowingEditor -= OnStatusShowingEditor;
                    view.ShowingEditor += OnStatusShowingEditor;
                    view.CellValueChanged -= OnStatusChanged;
                    view.CellValueChanged += OnStatusChanged;
                }
                foreach (SalesTonnageEngine.Column column in _page.Columns)
                {
                    GridColumn gridColumn = new GridColumn
                    {
                        FieldName = column.Field,
                        Header = (column.Caption ?? "").Replace("\n", " "),
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DefaultBoolean.False,
                        AllowColumnFiltering = DefaultBoolean.False,
                        ReadOnly = true,
                        CellStyle = CellStyle(column.CellBack, column.Amount)
                    };
                    if (cari && column.Field == "ReportStatus")
                        ContractStatusGrid.Open(gridColumn);
                    grid.Columns.Add(gridColumn);
                }
                BudgetGridMenu.Bind(grid, table.DefaultView);
                if (cari)
                    ContractStatusGrid.KeepOpen(grid, "ReportStatus");
                grid.SelectionMode = cari ? MultiSelectMode.MultipleRow : MultiSelectMode.Row;
                if (grid.View is TableView selector)
                    selector.ShowCheckBoxSelectorColumn = cari;
            }
            finally
            {
                grid.EndDataUpdate();
                _statusGuard = false;
            }
        }

        void OnStatusShowingEditor(object sender, ShowingEditorEventArgs e)
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            DataRow row = ContractStatusGrid.Row(grid, e.RowHandle);
            string look = ContractStatusGrid.Cell(row, "Look");
            string account = ContractStatusGrid.Cell(row, "AccountCode");
            if (account.Length == 0)
                account = ContractStatusGrid.Cell(row, "Code");
            e.Cancel = e.Column == null
                || e.Column.FieldName != "ReportStatus"
                || look == "Section"
                || look == "Total"
                || !AccountReportStatus.CanEdit(account);
        }

        void OnStatusChanged(object sender, CellValueChangedEventArgs e)
        {
            if (_statusGuard || e.Column == null || e.Column.FieldName != "ReportStatus")
                return;
            GridControl grid = FCtrl<GridControl>(GridName);
            DataRow row = ContractStatusGrid.Row(grid, e.RowHandle);
            string account = ContractStatusGrid.Cell(row, "AccountCode");
            if (account.Length == 0)
                account = ContractStatusGrid.Cell(row, "Code");
            string status = Convert.ToString(e.Value);
            string error = AccountReportStatus.Save(BudgetDb.CompanyId, account, status);
            if (error != null)
            {
                Warn(error);
                Present();
                return;
            }
            int code = AccountReportStatus.Code(status);
            SalesTonnageEngine.Labels labels = CurrentOptions().Labels ?? SalesTonnageEngine.Labels.Account;
            bool byAccount = labels.ShowAccount;
            foreach (SalesTonnageEngine.Fact fact in _facts)
            {
                if (fact == null)
                    continue;
                string key = byAccount ? (fact.AccountCode ?? "") : (fact.Code ?? "");
                if (string.Equals(key.Trim(), account, StringComparison.OrdinalIgnoreCase))
                    fact.ContractStatus = code;
            }
            Present();
        }

        static DataTable Table(SalesTonnageEngine.Page page)
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sira");
            table.Columns.Add("Code");
            table.Columns.Add("Name");
            table.Columns.Add("AccountCode");
            table.Columns.Add("AccountName");
            table.Columns.Add("ContractStart");
            table.Columns.Add("ContractEnd");
            table.Columns.Add("ReportStatus");
            table.Columns.Add("Kalem");
            table.Columns.Add("Look");
            if (page?.Columns != null)
            {
                foreach (SalesTonnageEngine.Column column in page.Columns)
                {
                    if (column.ValueIndex >= 0 && !table.Columns.Contains(column.Field))
                        table.Columns.Add(column.Field);
                }
            }
            if (page?.Lines == null)
                return table;
            foreach (SalesTonnageEngine.Line line in page.Lines)
            {
                DataRow row = table.NewRow();
                row["Sira"] = line.Sira.ToString(CultureInfo.InvariantCulture);
                row["Code"] = line.Code;
                row["Name"] = line.Name;
                row["AccountCode"] = line.AccountCode;
                row["AccountName"] = line.AccountName;
                row["ContractStart"] = line.ContractStart;
                row["ContractEnd"] = line.ContractEnd;
                row["ReportStatus"] = line.ReportStatus;
                row["Kalem"] = line.Kalem;
                row["Look"] = line.Look;
                if (page.Columns != null)
                {
                    foreach (SalesTonnageEngine.Column column in page.Columns)
                    {
                        if (column.ValueIndex < 0 || !table.Columns.Contains(column.Field))
                            continue;
                        row[column.Field] = line.Values != null && column.ValueIndex < line.Values.Length
                            ? (object)(line.Values[column.ValueIndex] ?? "")
                            : "";
                    }
                }
                table.Rows.Add(row);
            }
            return table;
        }

        static Style CellStyle(string back, bool amount)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.Black));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, amount ? HorizontalAlignment.Right : HorizontalAlignment.Left));
            Look(style, "Paired", string.IsNullOrEmpty(back) ? "#FFFFFF" : back, "#111827", FontWeights.Normal, FontStyles.Normal);
            Look(style, "BudgetOnly", "#E0E7FF", "#111827", FontWeights.Normal, FontStyles.Normal);
            Look(style, "Unbudgeted", "#FFEDD5", "#111827", FontWeights.Normal, FontStyles.Normal);
            Look(style, "Section", "#9A3412", "#FFFFFF", FontWeights.Bold, FontStyles.Normal);
            Look(style, "Total", "#BFDBFE", "#111827", FontWeights.Bold, FontStyles.Normal);
            Look(style, "Reel", "#ECFDF5", "#111827", FontWeights.Normal, FontStyles.Italic);
            return style;
        }

        static Style RowLook()
        {
            Style style = new Style(typeof(RowControl));
            Paint(style, "Row.Look", "BudgetOnly", "#E0E7FF", "#111827", FontWeights.Normal, FontStyles.Normal);
            Paint(style, "Row.Look", "Unbudgeted", "#FFEDD5", "#111827", FontWeights.Normal, FontStyles.Normal);
            Paint(style, "Row.Look", "Section", "#9A3412", "#FFFFFF", FontWeights.Bold, FontStyles.Normal);
            Paint(style, "Row.Look", "Total", "#BFDBFE", "#111827", FontWeights.Bold, FontStyles.Normal);
            Paint(style, "Row.Look", "Reel", "#ECFDF5", "#111827", FontWeights.Normal, FontStyles.Italic);
            return style;
        }

        static void Look(Style style, string key, string back, string fore, FontWeight weight, FontStyle fontStyle)
        {
            Paint(style, "RowData.Row.Look", key, back, fore, weight, fontStyle);
        }

        static void Paint(Style style, string path, string key, string back, string fore, FontWeight weight, FontStyle fontStyle)
        {
            DataTrigger trigger = new DataTrigger
            {
                Binding = new Binding(path),
                Value = key
            };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, BrushOf(back)));
            trigger.Setters.Add(new Setter(Control.ForegroundProperty, BrushOf(fore)));
            trigger.Setters.Add(new Setter(Control.FontWeightProperty, weight));
            trigger.Setters.Add(new Setter(Control.FontStyleProperty, fontStyle));
            style.Triggers.Add(trigger);
        }

        static SolidColorBrush BrushOf(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        void ApplyAllMonths()
        {
            if (_policy == null)
                return;
            _optionGuard = true;
            _policy.SelectAllMonths();
            _optionGuard = false;
            DependencyObject root = ActiveViewControl as DependencyObject;
            if (root == null)
                return;
            MonthOptionMark.Later(root, () => PushMonthChecks(root));
        }

        void PushMonthChecks(DependencyObject root)
        {
            RepOps months = null;
            _policy.VisitAllOptions(ops =>
            {
                if (ops != null && string.Equals(ops.Name, SalesTonnagePolicy.MonthGroup, StringComparison.OrdinalIgnoreCase))
                    months = ops;
            });
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            _optionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            _optionGuard = false;
            MonthOptionMark.Push(root, months, all);
        }

        void Preview()
        {
            if (_page == null || _page.Lines == null || _page.Lines.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            string name = Banner;
            foreach (char bad in Path.GetInvalidFileNameChars())
                name = name.Replace(bad, ' ');
            string path = ExcelWrite.Prepare(name.Trim());
            try
            {
                using (XLWorkbook book = new XLWorkbook())
                {
                    IXLWorksheet ws = book.Worksheets.Add(ExcelSheet);
                    ws.Cell(1, 1).Value = Banner;
                    ws.Cell(1, 1).Style.Font.Bold = true;
                    for (int c = 0; c < _page.Columns.Count; c++)
                    {
                        SalesTonnageEngine.Column column = _page.Columns[c];
                        IXLCell cell = ws.Cell(3, c + 1);
                        cell.Value = (column.Caption ?? "").Replace("\n", " ");
                        cell.Style.Font.Bold = true;
                    }
                    int rowNo = 4;
                    foreach (SalesTonnageEngine.Line line in _page.Lines)
                    {
                        for (int c = 0; c < _page.Columns.Count; c++)
                        {
                            SalesTonnageEngine.Column column = _page.Columns[c];
                            IXLCell cell = ws.Cell(rowNo, c + 1);
                            WriteCell(cell, line, column);
                            string fill = line.Look == "Paired" ? column.CellBack : FillOf(line.Look);
                            if (!string.IsNullOrEmpty(fill))
                                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
                            if (line.Look == "Section")
                            {
                                cell.Style.Font.FontColor = XLColor.White;
                                cell.Style.Font.Bold = true;
                            }
                            else if (line.Look == "Total")
                                cell.Style.Font.Bold = true;
                            else if (line.Look == "Reel")
                                cell.Style.Font.Italic = true;
                        }
                        rowNo++;
                    }
                    ws.SheetView.FreezeRows(3);
                    ws.Columns().AdjustToContents();
                    ReportStamp.Save(book, path);
                }
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        static void WriteCell(IXLCell cell, SalesTonnageEngine.Line line, SalesTonnageEngine.Column column)
        {
            if (column.Field == "Sira")
            {
                if (line.Sira == 0)
                    return;
                cell.DataType = XLDataType.Number;
                cell.SetValue(line.Sira);
                cell.Style.NumberFormat.Format = "0";
                return;
            }
            if (column.ValueIndex >= 0)
            {
                decimal? number = line.Numbers != null && column.ValueIndex < line.Numbers.Length
                    ? line.Numbers[column.ValueIndex]
                    : null;
                if (number == null)
                {
                    string text = CellText(line, column);
                    if (string.IsNullOrEmpty(text))
                        return;
                    cell.DataType = XLDataType.Text;
                    cell.SetValue(text);
                    return;
                }
                cell.DataType = XLDataType.Number;
                cell.SetValue((double)number.Value);
                bool percent = column.ValueIndex % 4 == 3;
                if (percent)
                    cell.Style.NumberFormat.Format = "0.00%";
                else if (string.Equals(line.Format, "Qty", StringComparison.Ordinal))
                    cell.Style.NumberFormat.Format = "#,##0.000";
                else if (string.Equals(line.Format, "Price", StringComparison.Ordinal))
                    cell.Style.NumberFormat.Format = "#,##0.0000";
                else
                    cell.Style.NumberFormat.Format = "#,##0.00";
                return;
            }
            string label = CellText(line, column);
            if (string.IsNullOrEmpty(label))
                return;
            cell.DataType = XLDataType.Text;
            cell.SetValue(label);
        }

        static string CellText(SalesTonnageEngine.Line line, SalesTonnageEngine.Column column)
        {
            if (column.Field == "Sira")
                return line.Sira.ToString(CultureInfo.InvariantCulture);
            if (column.Field == "Code")
                return line.Code ?? "";
            if (column.Field == "Name")
                return line.Name ?? "";
            if (column.Field == "AccountCode")
                return line.AccountCode ?? "";
            if (column.Field == "AccountName")
                return line.AccountName ?? "";
            if (column.Field == "ContractStart")
                return line.ContractStart ?? "";
            if (column.Field == "ContractEnd")
                return line.ContractEnd ?? "";
            if (column.Field == "ReportStatus")
                return line.ReportStatus ?? "";
            if (column.Field == "Kalem")
                return line.Kalem ?? "";
            if (column.ValueIndex >= 0 && line.Values != null && column.ValueIndex < line.Values.Length)
                return line.Values[column.ValueIndex] ?? "";
            return "";
        }

        static string FillOf(string look)
        {
            switch (look)
            {
                case "BudgetOnly": return "#E0E7FF";
                case "Unbudgeted": return "#FFEDD5";
                case "Section": return "#9A3412";
                case "Total": return "#BFDBFE";
                case "Reel": return "#ECFDF5";
                default: return "#FFFFFF";
            }
        }

        void ShowCalculation()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sıra");
            table.Columns.Add("Kalem");
            table.Columns.Add("Bütçe");
            table.Columns.Add("Fiili");
            if (_page?.Lines != null)
            {
                foreach (SalesTonnageEngine.Line line in _page.Lines)
                {
                    DataRow row = table.NewRow();
                    row["Sıra"] = line.Sira.ToString(CultureInfo.InvariantCulture);
                    if (line.Section)
                    {
                        row["Kalem"] = line.Name;
                        row["Bütçe"] = "Başlık";
                        row["Fiili"] = "Başlık";
                    }
                    else if (line.Total)
                    {
                        row["Kalem"] = CalcLabel(line);
                        row["Bütçe"] = "Görünen satırların toplamı";
                        row["Fiili"] = "Görünen satırların toplamı";
                    }
                    else
                    {
                        row["Kalem"] = CalcLabel(line);
                        switch (line.Kalem)
                        {
                            case "Yıkama KG":
                                row["Bütçe"] = BudgetQtyNote;
                                row["Fiili"] = ActualQtyNote;
                                break;
                            case "Fiyat":
                                row["Bütçe"] = "Bütçe tutarı / Yıkama KG";
                                row["Fiili"] = "Fiili tutar / Yıkama KG";
                                break;
                            default:
                                row["Bütçe"] = BudgetAmtNote;
                                row["Fiili"] = ActualAmtNote;
                                break;
                        }
                    }
                    table.Rows.Add(row);
                }
            }
            DataGrid grid = new DataGrid
            {
                ItemsSource = table.DefaultView,
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };
            grid.LoadingRow += (sender, args) =>
            {
                DataRowView view = args.Row.Item as DataRowView;
                if (view != null && Convert.ToString(view["Bütçe"]) == "Başlık")
                    args.Row.Background = BrushOf("#FDE047");
            };
            Window window = new Window
            {
                Title = "Hesaplama Tablosu",
                Width = 860,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = grid
            };
            window.ShowDialog();
        }

        protected string StandardReportName()
        {
            string code = (BudgetDb.Session?.ActiveCompany?.CompanyCode ?? string.Empty).Trim();
            string company = (BudgetDb.Session?.ActiveCompany?.CompanyName ?? string.Empty).Trim();
            string report = ReportTitle ?? string.Empty;
            return string.Join(" ", new[] { code, company, report }.Where(part => part.Length > 0));
        }

        static string CalcLabel(SalesTonnageEngine.Line line)
        {
            string code = (line.Code ?? "").Trim();
            string name = (line.Name ?? "").Trim();
            string who = code.Length == 0 ? name : name.Length == 0 ? code : code + " " + name;
            string measure = line.Kalem ?? "";
            return who.Length == 0 ? measure : who + " · " + measure;
        }

        protected virtual string HelpText =>
            "Cari bazında tonaj\r\n\r\n" +
            "Giriş\r\n\r\n" +
            "Bu rapor ana sayfadaki Satış Pazarlama Bütçeleri menüsünden açılır. Satış bütçesini cari hesaba göre döker. Satır bir müşteridir. Cari hesap kodunun solunda Sözleşme durumu durur. Kartta yazılı durum yoksa ilk değer, sözleşme tarihlerine ve seçilen döneme göre Sözleşmesi Devam Eden, Bu Dönem Aralığında Biten, Sözleşmesi Sona Eren veya Sözleşmesiz olur. Satırdaki kutu bu dört durumdan birini seçer. Seçimde sözleşme başlangıç ve bitiş tarihine bakılmaz. Seçilen değer cari karta yazılır ve sonraki açılışta aynı kalır. Liste seçeneklerindeki Sözleşme durumu kutusu bu dört durumdan birini seçer. Tümü bütün carileri bırakır. Cari hesap adının sağında sözleşme başlangıç ve bitiş tarihi durur. Yıkama KG ve tutar, onaylı fiili kaydından okunur. Kayıt yoksa rapor açılmaz. Fiili kayıt yazılırken yıkama kilosu, özel kodu Laundry olan onaylı faturanın kilosudur. Tutar, aynı faturanın ara toplamıdır.\r\n\r\n" +
            "Dönem\r\n\r\n" +
            "Ekran aylık açılır. On iki ay kolon olarak durur. Her ayda Bütçe, Fiili, Fark ve yüzde yan yanadır. Yıllık görünüm cari toplamını verir. Dönemselde işaretli aylar kolon olur. Dönemsel raporda sözleşme bitiş tarihi seçilen dönemin ilk gününden önceyse satır, karttaki duruma bakılmadan Sözleşmesi Sona Eren grubuna gelir. Satırlar Sözleşme durumuna göre gruplanır: Sözleşmesi Devam Eden, Bu Dönem Aralığında Biten, Sözleşmesi Sona Eren, Sözleşmesiz. Her grubun altında grup toplamı durur. Satırdaki durum değişince cari yeni grubuna geçer. Fişin kendisi Satış Bütçe Tanımları listesindedir.";

        void ShowHelp()
        {
            TextBlock text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16),
                FontSize = 14,
                Text =
                    (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                    HelpText
            };
            Window window = new Window
            {
                Title = ShapeDetail,
                Width = 720,
                Height = 480,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer { Content = text }
            };
            window.ShowDialog();
        }

        new void Warn(string message)
        {
            MessageBox.Show(message ?? "", DialogTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
