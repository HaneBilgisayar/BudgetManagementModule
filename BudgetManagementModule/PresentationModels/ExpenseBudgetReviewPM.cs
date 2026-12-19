using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using ClosedXML.Excel;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.SystemServices;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gider bütçesi. Dört alt rapor aynı okumayı kullanır.</summary>
    public sealed class ExpenseBudgetReviewPM : BudgetPMBase
    {
        const string BodyName = "gridGiderBody";
        const string FootName = "gridGiderFoot";

        readonly ObservableCollection<ExpenseBudgetReviewEngine.Tab> _tabs = new ObservableCollection<ExpenseBudgetReviewEngine.Tab>();
        List<ExpenseBudgetReviewEngine.Fact> _facts = new List<ExpenseBudgetReviewEngine.Fact>();
        int _dataYear = -1;
        bool _presenting;
        bool _monthGuard;
        bool _scrollHooked;
        List<Col> _columns = new List<Col>();
        ExpenseBudgetReviewEngine.Page _page;

        public ObservableCollection<ExpenseBudgetReviewEngine.Tab> Tabs => _tabs;
        public ObservableCollection<LaundryMonth> Months { get; } = new ObservableCollection<LaundryMonth>();
        public string[] PeriodList { get; } = { "Yıllık", "Aylık", "Dönemsel" };
        public string[] ShapeList { get; } =
        {
            ExpenseBudgetReviewEngine.ShapeGroup,
            ExpenseBudgetReviewEngine.ShapeCost,
            ExpenseBudgetReviewEngine.ShapeProject,
            ExpenseBudgetReviewEngine.ShapeAccount
        };

        ExpenseBudgetReviewEngine.Tab _selected;
        public ExpenseBudgetReviewEngine.Tab SelectedTab
        {
            get { return _selected; }
            set
            {
                if (_selected == value)
                    return;
                _selected = value;
                OnPropertyChanged(nameof(SelectedTab));
                if (!_presenting && ActiveViewControl != null)
                    Present();
            }
        }

        string _period = "Yıllık";
        public string Period
        {
            get { return _period; }
            set
            {
                string next = string.IsNullOrWhiteSpace(value) ? "Yıllık" : value.Trim();
                if (string.Equals(_period, next, StringComparison.CurrentCultureIgnoreCase))
                    return;
                _period = next;
                OnPropertyChanged(nameof(Period));
                OnPropertyChanged(nameof(ShowMonthList));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        public bool ShowMonthList => string.Equals(_period, "Dönemsel", StringComparison.CurrentCultureIgnoreCase);

        bool _allMonths = true;
        public bool AllMonths
        {
            get { return _allMonths; }
            set
            {
                if (_allMonths == value || _monthGuard)
                    return;
                _allMonths = value;
                OnPropertyChanged(nameof(AllMonths));
                _monthGuard = true;
                try
                {
                    foreach (LaundryMonth month in Months)
                        month.SetSelected(value);
                }
                finally
                {
                    _monthGuard = false;
                }
                if (ActiveViewControl != null)
                    Present();
            }
        }

        string _shape = ExpenseBudgetReviewEngine.ShapeGroup;
        public string Shape
        {
            get { return _shape; }
            set
            {
                string next = ShapeList.Contains(value) ? value : ExpenseBudgetReviewEngine.ShapeGroup;
                if (_shape == next)
                    return;
                _shape = next;
                OnPropertyChanged(nameof(Shape));
                OnPropertyChanged(nameof(Banner));
                OnPropertyChanged(nameof(ShowAccountOptions));
                OnPropertyChanged(nameof(ShowEntry));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        public bool ShowAccountOptions => _shape == ExpenseBudgetReviewEngine.ShapeAccount;
        public bool ShowEntry => ShowAccountOptions;

        const bool BesideColumns = true;

        bool _hideZeroBudget;
        public bool HideZeroBudget
        {
            get { return _hideZeroBudget; }
            set { SetFlag(ref _hideZeroBudget, value, nameof(HideZeroBudget)); }
        }

        bool _hideZeroActual;
        public bool HideZeroActual
        {
            get { return _hideZeroActual; }
            set { SetFlag(ref _hideZeroActual, value, nameof(HideZeroActual)); }
        }

        bool _hideIdle;
        public bool HideIdle
        {
            get { return _hideIdle; }
            set { SetFlag(ref _hideIdle, value, nameof(HideIdle)); }
        }

        bool _hideZeroBalance;
        public bool HideZeroBalance
        {
            get { return _hideZeroBalance; }
            set { SetFlag(ref _hideZeroBalance, value, nameof(HideZeroBalance)); }
        }

        bool _anaGrup = true;
        public bool AnaGrupActive
        {
            get { return _anaGrup; }
            set
            {
                if (!value || _anaGrup)
                    return;
                _anaGrup = true;
                OnPropertyChanged(nameof(AnaGrupActive));
                OnPropertyChanged(nameof(AnaGrupPassive));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        public bool AnaGrupPassive
        {
            get { return !_anaGrup; }
            set
            {
                if (!value || !_anaGrup)
                    return;
                _anaGrup = false;
                OnPropertyChanged(nameof(AnaGrupActive));
                OnPropertyChanged(nameof(AnaGrupPassive));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        bool _masraf = true;
        public bool MasrafActive
        {
            get { return _masraf; }
            set
            {
                if (!value || _masraf)
                    return;
                _masraf = true;
                OnPropertyChanged(nameof(MasrafActive));
                OnPropertyChanged(nameof(MasrafPassive));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        public bool MasrafPassive
        {
            get { return !_masraf; }
            set
            {
                if (!value || !_masraf)
                    return;
                _masraf = false;
                OnPropertyChanged(nameof(MasrafActive));
                OnPropertyChanged(nameof(MasrafPassive));
                if (ActiveViewControl != null)
                    Present();
            }
        }

        string _info = string.Empty;
        public string InfoText
        {
            get { return _info; }
            set { _info = value ?? string.Empty; OnPropertyChanged(nameof(InfoText)); }
        }

        string _status = string.Empty;
        public string StatusText
        {
            get { return _status; }
            set { _status = value ?? string.Empty; OnPropertyChanged(nameof(StatusText)); }
        }

        public string Banner => BudgetTitle.Words(Year + " " + ExpenseBudgetReviewEngine.Menu + " — " + _shape);

        public bool OptionsPanelExpanded { get; set; } = true;

        public ExpenseBudgetReviewPM(IContainerExtension container) : base(container)
        {
            for (int m = 1; m <= 12; m++)
                Months.Add(new LaundryMonth(m, ExpenseBudgetReviewEngine.MonthName(m), true, OnMonth));
        }

        public override void Init()
        {
            base.Init();
            YearList.Clear();
            int max = BudgetSettings.YearHigh(1);
            for (int y = max; y >= BudgetSettings.YearLow(2015); y--)
                YearList.Add(y);
            Year = BudgetSettings.WorkingYear;
            PmTitle = Text("Gider Bütçe Raporu");
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3851, "ExpenseBudgetReviewRefreshCommand", Text("Yenile"), p => Load(), null);
            CmdList.AddCmd(3852, "ExpenseBudgetReviewExcelCommand", Text("Excel'e aktar"), p => Export(false), null);
            CmdList.AddCmd(3853, "ExpenseBudgetReviewPreviewCommand", Text("Önizleme"), p => Export(true), null);
            CmdList.AddCmd(3854, "ExpenseBudgetReviewCalcCommand", Text("Hesaplama Tablosu"), p => ShowCalculation(), null);
            CmdList.AddCmd(3855, "ExpenseBudgetReviewHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
            CmdList.AddCmd(3856, "ExpenseBudgetReviewEntryCommand", Text("Gider bütçe girişi"), p => OpenEntry(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                options.ItemWidth = new GridLength(240);
                options.HorizontalContentAlignment = HorizontalAlignment.Left;
                options.VerticalContentAlignment = VerticalAlignment.Top;
                OptionsPanelExpanded = true;
            }
            BudgetOptionChrome.ApplyLater(ActiveViewControl);
            Load();
        }

        protected override void OnYearChanged()
        {
            OnPropertyChanged(nameof(Banner));
            if (ActiveViewControl != null)
                Load();
        }

        void SetFlag(ref bool field, bool value, string name)
        {
            if (field == value)
                return;
            field = value;
            OnPropertyChanged(name);
            if (ActiveViewControl != null)
                Present();
        }

        void OnMonth()
        {
            if (_monthGuard)
                return;
            _monthGuard = true;
            try
            {
                bool all = Months.All(month => month.IsSelected);
                if (_allMonths != all)
                {
                    _allMonths = all;
                    OnPropertyChanged(nameof(AllMonths));
                }
            }
            finally
            {
                _monthGuard = false;
            }
            if (ActiveViewControl != null && ShowMonthList)
                Present();
        }

        void Load()
        {
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                _facts = new List<ExpenseBudgetReviewEngine.Fact>();
                _dataYear = -1;
                _tabs.Clear();
                InfoText = string.Empty;
                StatusText = Text("Şirket seçili değil.");
                Bind(null);
                return;
            }
            if (!PrepareActuals())
            {
                _facts = new List<ExpenseBudgetReviewEngine.Fact>();
                _dataYear = -1;
                _tabs.Clear();
                InfoText = string.Empty;
                StatusText = Text(ActualSnapshot.EmptyText);
                Bind(null);
                return;
            }
            try
            {
                _facts = ExpenseBudgetReviewEngine.Load(companyId, Year);
                _dataYear = Year;
            }
            catch (Exception ex)
            {
                _facts = new List<ExpenseBudgetReviewEngine.Fact>();
                _dataYear = Year;
                Present();
                StatusText = ReadFailure(ex);
                return;
            }
            Present();
        }

        void Present()
        {
            if (_dataYear != Year)
            {
                Load();
                return;
            }
            ExpenseBudgetReviewEngine.Options options = CurrentOptions();
            string keep = _selected?.Key ?? string.Empty;
            List<ExpenseBudgetReviewEngine.Tab> tabs = ExpenseBudgetReviewEngine.Tabs(_facts, options);
            _presenting = true;
            try
            {
                _tabs.Clear();
                foreach (ExpenseBudgetReviewEngine.Tab tab in tabs)
                    _tabs.Add(tab);
                _selected = _tabs.FirstOrDefault(tab => string.Equals(tab.Key, keep, StringComparison.OrdinalIgnoreCase)) ?? _tabs.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedTab));
            }
            finally
            {
                _presenting = false;
            }
            _page = ExpenseBudgetReviewEngine.Build(_facts, options, _selected);
            InfoText = _page.Info;
            StatusText = _page.Status;
            OnPropertyChanged(nameof(Banner));
            Bind(_page);
        }

        ExpenseBudgetReviewEngine.Options CurrentOptions()
        {
            ExpenseBudgetReviewEngine.Options options = new ExpenseBudgetReviewEngine.Options
            {
                Level = LevelOf(_shape),
                Beside = BesideColumns,
                HideZeroBudget = _hideZeroBudget,
                HideZeroActual = _hideZeroActual,
                HideIdle = _hideIdle,
                HideZeroBalance = _hideZeroBalance,
                AnaGrup = _anaGrup,
                MasrafYeri = _masraf,
                Period = _period
            };
            foreach (LaundryMonth month in Months)
                options.MonthOn[month.Number] = month.IsSelected;
            return options;
        }

        static ExpenseBudgetReviewEngine.Level LevelOf(string shape)
        {
            if (shape == ExpenseBudgetReviewEngine.ShapeCost)
                return ExpenseBudgetReviewEngine.Level.Cost;
            if (shape == ExpenseBudgetReviewEngine.ShapeProject)
                return ExpenseBudgetReviewEngine.Level.Project;
            if (shape == ExpenseBudgetReviewEngine.ShapeAccount)
                return ExpenseBudgetReviewEngine.Level.Account;
            return ExpenseBudgetReviewEngine.Level.Group;
        }

        void Bind(ExpenseBudgetReviewEngine.Page page)
        {
            GridControl body = FCtrl<GridControl>(BodyName);
            GridControl foot = FCtrl<GridControl>(FootName);
            if (body == null)
                return;
            bool detail = _shape == ExpenseBudgetReviewEngine.ShapeProject && _selected != null && !_selected.IsTotal;
            _columns = Columns(detail);
            Fill(body, page?.Body, true);
            Fill(foot, page?.Foot, false);
            if (foot != null)
                foot.Height = Math.Max(1, page?.Foot.Rows.Count ?? 1) * 28 + 22;
            HookScroll(body, foot);
            AttachMenu(body);
        }

        void Fill(GridControl grid, DataTable table, bool headers)
        {
            if (grid == null)
                return;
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
                    view.RowStyle = RowStyle();
                    view.ShowColumnHeaders = headers;
                }
                foreach (Col column in _columns)
                {
                    GridColumn gridColumn = new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        AllowColumnFiltering = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true
                    };
                    if (column.Amount || column.Field == "TD" || column.Field == "TO" || column.Field.StartsWith("D") || column.Field.StartsWith("P"))
                        gridColumn.EditSettings = new TextEditSettings
                        {
                            DisplayFormat = column.Amount ? "n2" : null,
                            HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right
                        };
                    gridColumn.HeaderTemplate = null;
                    grid.Columns.Add(gridColumn);
                }
                grid.CustomColumnDisplayText -= Grid_CustomColumnDisplayText;
                grid.CustomColumnDisplayText += Grid_CustomColumnDisplayText;
                BudgetGridMenu.Bind(grid, table == null ? null : table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        void Grid_CustomColumnDisplayText(object sender, CustomColumnDisplayTextEventArgs e)
        {
            Col column = _columns.FirstOrDefault(item => item.Field == e.Column?.FieldName);
            if (column == null || !column.Amount)
                return;
            if (e.Value == null || e.Value == DBNull.Value)
            {
                e.DisplayText = string.Empty;
                return;
            }
            e.DisplayText = Convert.ToDecimal(e.Value).ToString("N2", CultureInfo.GetCultureInfo("tr-TR"));
        }

        List<Col> Columns(bool projectDetail)
        {
            bool yearly = string.Equals(_period, "Yıllık", StringComparison.CurrentCultureIgnoreCase);
            bool account = _shape == ExpenseBudgetReviewEngine.ShapeAccount;
            List<Col> list = new List<Col>
            {
                new Col("Seq", "Sıra", 56, false, "#E2E8F0")
            };
            if (account && _anaGrup)
                list.Add(new Col("Group", "Bütçe Ana Grup", 220, false, "#E2E8F0"));
            if (account && _masraf)
                list.Add(new Col("Cost", "Masraf Yeri", 220, false, "#E2E8F0"));
            if (account)
                list.Add(new Col("Account", "Hesap Kodu", 240, false, "#E2E8F0"));
            else if (_shape == ExpenseBudgetReviewEngine.ShapeCost)
                list.Add(new Col("Label", "Masraf Yeri", 280, false, "#E2E8F0"));
            else if (_shape == ExpenseBudgetReviewEngine.ShapeProject && projectDetail)
                list.Add(new Col("Label", "Hesap Kodu", 280, false, "#E2E8F0"));
            else if (_shape == ExpenseBudgetReviewEngine.ShapeProject)
                list.Add(new Col("Label", "Proje", 280, false, "#E2E8F0"));
            else
                list.Add(new Col("Label", "Gider Ana Grup", 280, false, "#E2E8F0"));

            if (account && (yearly || !BesideColumns))
            {
                list.Add(new Col("Fis", "Fiş No", 120, false, "#E2E8F0"));
                list.Add(new Col("Tarih", "Tarih", 110, false, "#E2E8F0"));
                list.Add(new Col("Ay", "Ay", 90, false, "#E2E8F0"));
            }
            else if (!yearly && !BesideColumns)
                list.Add(new Col("Ay", "Ay", 90, false, "#E2E8F0"));

            if (!yearly && BesideColumns)
            {
                foreach (int month in ExpenseBudgetReviewEngine.ColumnMonths(CurrentOptions()))
                {
                    string name = ExpenseBudgetReviewEngine.MonthName(month);
                    list.Add(new Col("M" + month, name + " Bütçe", 118, true, "#FDE047"));
                    list.Add(new Col("A" + month, name + " Fiili", 118, true, "#86EFAC"));
                    list.Add(new Col("D" + month, name + " Fark", 118, false, "#FDBA74"));
                    list.Add(new Col("P" + month, name + " Sapma", 90, false, "#C4B5FD"));
                }
            }
            bool namedTotal = !yearly && BesideColumns;
            list.Add(new Col("TB", namedTotal ? "Toplam Bütçe" : "Bütçe", 124, true, "#FDE047"));
            list.Add(new Col("TF", namedTotal ? "Toplam Fiili" : "Fiili", 124, true, "#86EFAC"));
            list.Add(new Col("TD", namedTotal ? "Toplam Fark" : "Fark", 124, false, "#FDBA74"));
            list.Add(new Col("TO", namedTotal ? "Toplam Sapma" : "Sapma", 100, false, "#C4B5FD"));
            return list;
        }

        void HookScroll(GridControl body, GridControl foot)
        {
            if (_scrollHooked || body == null || foot == null)
                return;
            _scrollHooked = true;
            body.LayoutUpdated += (s, e) =>
            {
                ScrollViewer main = Widest(body);
                ScrollViewer bar = Widest(foot);
                if (main != null && bar != null && Math.Abs(bar.HorizontalOffset - main.HorizontalOffset) > 0.5)
                    bar.ScrollToHorizontalOffset(main.HorizontalOffset);
            };
        }

        static ScrollViewer Widest(DependencyObject root)
        {
            ScrollViewer best = null;
            foreach (ScrollViewer viewer in Scrolls(root))
            {
                if (best == null || viewer.ExtentWidth > best.ExtentWidth)
                    best = viewer;
            }
            return best;
        }

        static IEnumerable<ScrollViewer> Scrolls(DependencyObject root)
        {
            if (root == null)
                yield break;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is ScrollViewer viewer)
                    yield return viewer;
                foreach (ScrollViewer nested in Scrolls(child))
                    yield return nested;
            }
        }

        void AttachMenu(GridControl grid)
        {
            if (grid.ContextMenu != null)
                return;
            ContextMenu menu = new ContextMenu();
            MenuItem card = new MenuItem { Header = Text("Kart tanımı") };
            card.Click += (s, e) => OpenCard(false);
            MenuItem extre = new MenuItem { Header = Text("Hesap ekstresi") };
            extre.Click += (s, e) => OpenCard(true);
            menu.Items.Add(card);
            menu.Items.Add(extre);
            grid.ContextMenu = menu;
        }

        DataRow FocusedRow(GridControl grid)
        {
            return (grid?.CurrentItem as DataRowView)?.Row;
        }

        void OpenCard(bool extract)
        {
            GridControl grid = FCtrl<GridControl>(BodyName);
            DataRow row = FocusedRow(grid);
            if (row == null)
                return;
            if (extract)
            {
                int accountId = Id(row, "AccountId");
                if (accountId <= 0)
                {
                    StatusText = Text("Hesap ekstresi için hesap satırı seçin.");
                    return;
                }
                try
                {
                    SysMng.Instance.SysCmdList["GLAccountExtreDetailCommand"].Execute(new SysCommandParam { itemID = accountId });
                }
                catch (Exception ex)
                {
                    Warn(ex.Message);
                }
                return;
            }

            string field = grid.CurrentColumn?.FieldName ?? string.Empty;
            string view;
            string pm;
            string bo;
            string moduleName;
            int id;
            if (field == "Cost")
            {
                view = "CostCenter"; pm = "CostCenterPM"; bo = "CostCenterBO"; moduleName = "GLModule"; id = Id(row, "CostId");
            }
            else if (field == "Project" || (_shape == ExpenseBudgetReviewEngine.ShapeProject && field == "Label" && (_selected == null || _selected.IsTotal)))
            {
                view = "Project"; pm = "ProjectPM"; bo = "ProjectBO"; moduleName = "ProjectModule"; id = Id(row, "ProjectId");
            }
            else if (field == "Group" || _shape == ExpenseBudgetReviewEngine.ShapeGroup)
            {
                view = "BudgetMainGroupCard"; pm = "BudgetMainGroupPM"; bo = "BudgetMainGroupBO"; moduleName = "ExternalModule37"; id = Id(row, "GroupId");
            }
            else
            {
                view = "GLAccount"; pm = "GLAccountPM"; bo = "GLAccountBO"; moduleName = "GLModule"; id = Id(row, "AccountId");
            }
            if (id <= 0)
            {
                StatusText = Text("Bu satırda açılacak kart yok.");
                return;
            }
            try
            {
                short module = Convert.ToInt16(Enum.Parse(typeof(Modules), moduleName));
                SysCommandParam param = new SysCommandParam(view, pm,
                    new PmParam(pm, "BOCardContext") { Name = pm, Tag = id, Tag2 = id },
                    bo, new BoParam { ActiveRecordId = id, LogicalModuleId = module }, "", "")
                {
                    logicalModuleID = module,
                    moduleID = module,
                    secID = 1,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        static int Id(DataRow row, string field)
        {
            if (row == null || !row.Table.Columns.Contains(field) || row[field] == DBNull.Value)
                return 0;
            return Convert.ToInt32(row[field]);
        }

        void OpenEntry()
        {
            try
            {
                short module = (short)Modules.ExternalModule37;
                SysCommandParam param = new SysCommandParam("ExpenseBudgetViewW", "ExpenseBudgetPM", "", "", "", Text("Muhasebe Gider Bütçesi"), "")
                {
                    logicalModuleID = module,
                    moduleID = module,
                    secID = (short)BudgetManagementModuleSecurityItems.ExpenseBudget,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        void Export(bool preview)
        {
            if (_facts == null || _tabs.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok. Yenile'ye basın."));
                return;
            }
            string path = ExcelWrite.Prepare(FileName());
            try
            {
                using (XLWorkbook book = new XLWorkbook())
                {
                    if (preview)
                    {
                        HashSet<string> one = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        IXLWorksheet ws = book.Worksheets.Add(SheetName(_selected?.Header, one));
                        WriteSheet(ws, _page, _columns);
                    }
                    else
                    {
                        ExpenseBudgetReviewEngine.Options options = CurrentOptions();
                        HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (ExpenseBudgetReviewEngine.Tab tab in _tabs)
                        {
                            ExpenseBudgetReviewEngine.Page page = ExpenseBudgetReviewEngine.Build(_facts, options, tab);
                            bool detail = _shape == ExpenseBudgetReviewEngine.ShapeProject && tab != null && !tab.IsTotal;
                            IXLWorksheet ws = book.Worksheets.Add(SheetName(tab.Header, used));
                            WriteSheet(ws, page, Columns(detail));
                        }
                    }
                    SaveWorkbook(book, ref path);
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

        void WriteSheet(IXLWorksheet ws, ExpenseBudgetReviewEngine.Page page, List<Col> columns)
        {
            ws.Cell(1, 1).Value = Banner;
            ws.Cell(1, 1).Style.Font.Bold = true;
            for (int c = 0; c < columns.Count; c++)
            {
                IXLCell cell = ws.Cell(3, c + 1);
                cell.Value = columns[c].Caption;
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(columns[c].Back);
            }
            int rowNo = WriteRows(ws, page?.Body, 4, columns);
            WriteRows(ws, page?.Foot, rowNo, columns);
            ws.SheetView.FreezeRows(3);
            ws.Columns().AdjustToContents();
        }

        static void SaveWorkbook(XLWorkbook book, ref string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
                ReportStamp.Save(book, path);
            }
            catch (IOException)
            {
                string folder = Path.GetDirectoryName(path) ?? Path.GetTempPath();
                string name = Path.GetFileNameWithoutExtension(path);
                path = Path.Combine(folder, name + " " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".xlsx");
                ReportStamp.Save(book, path);
            }
        }

        int WriteRows(IXLWorksheet ws, DataTable table, int rowNo, List<Col> columns)
        {
            if (table == null)
                return rowNo;
            foreach (DataRow dataRow in table.Rows)
            {
                for (int c = 0; c < columns.Count; c++)
                {
                    Col column = columns[c];
                    IXLCell cell = ws.Cell(rowNo, c + 1);
                    object value = dataRow.Table.Columns.Contains(column.Field) ? dataRow[column.Field] : null;
                    if (column.Amount)
                    {
                        cell.Style.NumberFormat.Format = "#,##0.00";
                        if (value != null && value != DBNull.Value)
                            cell.Value = Convert.ToDecimal(value);
                    }
                    else if (ExcelCells.DiffField(column.Field))
                        ExcelCells.WriteMoney(cell, value);
                    else if (ExcelCells.RateField(column.Field))
                        ExcelCells.WritePercent(cell, value);
                    else if (value != null && value != DBNull.Value)
                        cell.Value = Convert.ToString(value);
                }
                Paint(ws.Range(rowNo, 1, rowNo, columns.Count), Convert.ToString(dataRow["Look"]), SectionOf(dataRow));
                rowNo++;
            }
            return rowNo;
        }

        static string SectionOf(DataRow row)
        {
            return row != null && row.Table.Columns.Contains("Section") ? Convert.ToString(row["Section"]) : string.Empty;
        }

        static void Paint(IXLRange range, string look, string section)
        {
            string back = null;
            string fore = null;
            bool bold = false;
            bool italic = false;
            switch (look)
            {
                case "Over": back = "#FECACA"; break;
                case "Under": back = "#BBF7D0"; break;
                case "Unbudgeted": back = "#FDE68A"; break;
                case "Zero": back = "#E2E8F0"; break;
                case "Actual": back = "#ECFDF5"; italic = true; break;
            }
            if (back == null)
                Fill(ReportSectionPaint.Color(section, BudgetDb.CompanyId), ref back, ref fore, ref bold);
            if (back == null)
                return;
            range.Style.Fill.BackgroundColor = XLColor.FromHtml(back);
            if (fore != null)
                range.Style.Font.FontColor = XLColor.FromHtml(fore);
            if (bold)
                range.Style.Font.Bold = true;
            if (italic)
                range.Style.Font.Italic = true;
        }

        static void Fill(ReportSectionPaint.Section section, ref string back, ref string fore, ref bool bold)
        {
            if (section == null)
                return;
            back = section.Back;
            fore = section.Fore;
            bold = section.Bold;
        }

        string FileName()
        {
            string name = string.IsNullOrWhiteSpace(PmTitle) ? "Gider Bütçe Raporu" : PmTitle.Trim();
            foreach (char bad in Path.GetInvalidFileNameChars())
                name = name.Replace(bad, ' ');
            return name.Trim() + ".xlsx";
        }

        static string SheetName(string header, HashSet<string> used)
        {
            string raw = string.IsNullOrWhiteSpace(header) ? "Sayfa" : header.Trim();
            foreach (char bad in new[] { '\\', '/', '*', '?', ':', '[', ']' })
                raw = raw.Replace(bad, ' ');
            if (raw.Length > 31)
                raw = raw.Substring(0, 31);
            string name = raw;
            int n = 2;
            while (!used.Add(name))
            {
                string suffix = " " + n++;
                name = (raw.Length + suffix.Length > 31 ? raw.Substring(0, 31 - suffix.Length) : raw) + suffix;
            }
            return name;
        }

        void ShowCalculation()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sıra");
            table.Columns.Add("Kalem");
            table.Columns.Add("Bütçe");
            table.Columns.Add("Fiili");
            string grain = _shape == ExpenseBudgetReviewEngine.ShapeCost ? "masraf yeri"
                : _shape == ExpenseBudgetReviewEngine.ShapeProject ? "proje"
                : _shape == ExpenseBudgetReviewEngine.ShapeAccount ? "hesap"
                : "ana grup";
            int no = 1;
            if (_page?.Body != null)
            {
                foreach (DataRow row in _page.Body.Rows)
                {
                    string look = Convert.ToString(row["Look"]) ?? string.Empty;
                    if (look == "Actual")
                        continue;
                    string label = TextOf(row, "Label");
                    if (label.Length == 0)
                        label = TextOf(row, "Account");
                    if (label.Length == 0)
                        label = TextOf(row, "Group");
                    string budget;
                    string actual;
                    if (look == "Group" || label.IndexOf("toplam", StringComparison.CurrentCultureIgnoreCase) >= 0)
                    {
                        budget = "Görünen satırların toplamı";
                        actual = "Görünen satırların toplamı";
                    }
                    else
                    {
                        budget = "Onaylı gider bütçesi, " + grain + " " + label;
                        actual = "Gerçekleşen muhasebe fişi, " + grain + " " + label;
                    }
                    table.Rows.Add(no.ToString(CultureInfo.InvariantCulture), label, budget, actual);
                    no++;
                }
            }
            DataGrid grid = new DataGrid
            {
                ItemsSource = table.DefaultView,
                AutoGenerateColumns = true,
                IsReadOnly = true
            };
            grid.LoadingRow += (s, e) =>
            {
                if (e.Row.Item is DataRowView view && Convert.ToString(view["Bütçe"]) == "Görünen satırların toplamı")
                    e.Row.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE047"));
            };
            new Window
            {
                Title = "Hesaplama Tablosu",
                Width = 860,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = grid
            }.ShowDialog();
        }

        static string TextOf(DataRow row, string field)
        {
            if (!row.Table.Columns.Contains(field) || row[field] == DBNull.Value)
                return string.Empty;
            return Convert.ToString(row[field]) ?? string.Empty;
        }

        void ShowHelp()
        {
            TextBlock text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16),
                FontSize = 14,
                Text =
                    (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                    "Giderler ana grup bazında\r\n\r\n" +
                    "Bu rapor ana sayfadaki Bütçe Tabloları bölümündedir. Düzeni masraf yeri raporuyla aynıdır. Üstte proje sekmeleri durur. İlk sekme Toplamdır. Satır, bütçe ana grup kartının kodu ve adıdır. Tutar, o gruba yazılmış gider bütçe satırlarının ay toplamıdır. Alttaki Toplam; bütçe, fiili, fark ve sapmayı görünen satırlardan hesaplar.\r\n\r\n" +
                    "Dönem\r\n\r\n" +
                    "Aylık, dönemsel ve yıllık aynı kolon düzenidir. Fiili, grubun gerçekleşen giderini bütçenin yanına koyar."
            };
            new Window
            {
                Title = "a) Ana grup",
                Width = 720,
                Height = 480,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer { Content = text }
            }.ShowDialog();
        }

        static Style RowStyle()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" ");
            sb.Append("xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" ");
            sb.Append("xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" ");
            sb.Append("TargetType=\"{x:Type dxg:RowControl}\"><Style.Triggers>");
            foreach (ReportSectionPaint.Section section in ReportSectionPaint.Load(BudgetDb.CompanyId))
                Field(sb, "Section", section.Key, section.Back, section.Fore, section.Bold, false);
            Look(sb, "Over", "#FECACA", null, false, false);
            Look(sb, "Under", "#BBF7D0", null, false, false);
            Look(sb, "Unbudgeted", "#FDE68A", null, false, false);
            Look(sb, "Zero", "#E2E8F0", null, false, false);
            Look(sb, "Actual", "#ECFDF5", null, false, true);
            sb.Append("</Style.Triggers></Style>");
            return (Style)XamlReader.Parse(sb.ToString());
        }

        static void Look(StringBuilder sb, string key, string back, string fore, bool bold, bool italic)
        {
            Field(sb, "Look", key, back, fore, bold, italic);
        }

        static void Field(StringBuilder sb, string field, string key, string back, string fore, bool bold, bool italic)
        {
            sb.Append("<DataTrigger Binding=\"{Binding Row.").Append(field).Append("}\" Value=\"").Append(key).Append("\">");
            sb.Append("<Setter Property=\"Background\" Value=\"").Append(back).Append("\"/>");
            if (fore != null)
                sb.Append("<Setter Property=\"Foreground\" Value=\"").Append(fore).Append("\"/>");
            if (bold)
                sb.Append("<Setter Property=\"FontWeight\" Value=\"Bold\"/>");
            if (italic)
                sb.Append("<Setter Property=\"FontStyle\" Value=\"Italic\"/>");
            sb.Append("</DataTrigger>");
        }

        sealed class Col
        {
            public readonly string Field;
            public readonly string Caption;
            public readonly double Width;
            public readonly bool Amount;
            public readonly string Back;
            public Col(string field, string caption, double width, bool amount, string back)
            {
                Field = field;
                Caption = caption;
                Width = width;
                Amount = amount;
                Back = back;
            }
        }
    }
}
