using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.SystemServices;
using Sentez.Common.Utilities;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gider, gelir ve masraf yeri bütçe hesap alan kontrol listeleri.</summary>
    public class ExpenseAccountControlPM : BudgetPMBase
    {
        const string ExpenseGrid = "gridExpenseAccountControl";
        const string ExpenseCostGrid = "gridExpenseCostCenterControl";
        const string ExpenseProjectGrid = "gridExpenseProjectControl";
        const string ExpenseReflectGrid = "gridExpenseReflectControl";
        const string IncomeGrid = "gridIncomeAccountControl";
        const string CostGrid = "gridCostCenterAccountControl";
        const string CostCenterList = "ExpenseControlCostCenterList";
        const string ProjectList = "ExpenseControlProjectList";
        const string GroupList = "ExpenseControlBudgetGroupList";
        const string ReportList = "ExpenseControlReportCardList";

        DataTable _expense;
        DataTable _expenseCost;
        DataTable _expenseProject;
        DataTable _expenseReflect;
        DataTable _income;
        DataTable _cost;
        readonly Dictionary<int, string> _groupCodes = new Dictionary<int, string>();
        readonly Dictionary<int, string> _groupNames = new Dictionary<int, string>();
        readonly Dictionary<int, string> _reportCodes = new Dictionary<int, string>();
        readonly Dictionary<int, string> _reportNames = new Dictionary<int, string>();
        readonly HashSet<string> _boundGrids = new HashSet<string>();
        bool _wired;
        bool _filling;
        bool _loading;
        bool _openReInitPending;
        bool _lookupsReady;
        bool _detailLayout;

        public DataView ExpenseView => _expense?.DefaultView;
        public DataView ExpenseCostView => _expenseCost?.DefaultView;
        public DataView ExpenseProjectView => _expenseProject?.DefaultView;
        public DataView ExpenseReflectView => _expenseReflect?.DefaultView;
        public DataView IncomeView => _income?.DefaultView;
        public DataView CostView => _cost?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        string _selectedAccountText;
        public string SelectedAccountText
        {
            get { return _selectedAccountText; }
            set { _selectedAccountText = value; OnPropertyChanged(nameof(SelectedAccountText)); }
        }

        string _selectedBudgetGroupCode;
        public string SelectedBudgetGroupCode
        {
            get { return _selectedBudgetGroupCode; }
            set { _selectedBudgetGroupCode = value; OnPropertyChanged(nameof(SelectedBudgetGroupCode)); }
        }

        string _selectedBudgetGroupName;
        public string SelectedBudgetGroupName
        {
            get { return _selectedBudgetGroupName; }
            set { _selectedBudgetGroupName = value; OnPropertyChanged(nameof(SelectedBudgetGroupName)); }
        }

        public ExpenseAccountControlPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3994, "ExpenseAccountControlRefreshCommand", Text("Yenile"), p => LoadRows(true), null);
            CmdList.AddCmd(3995, "ExpenseAccountControlExcelCommand", Text("Excel Aktar"), p => ExportExcel(), null);
            CmdList.AddCmd(3996, "ExpenseAccountControlSaveCommand", Text("Kaydet"), p => SaveRows(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text(ExpenseAccountControlEngine.Menu);
            RestoreLayouts();
            WireGrids();
            if (_expense == null)
                LoadRows(true);
            else
                BindLoadedGrids();
            _openReInitPending = true;
            ClearOpenReInitLater();
        }

        public override void ReInit()
        {
            base.ReInit();
            if (_openReInitPending)
            {
                _openReInitPending = false;
                return;
            }
            LoadRows(true);
        }

        void ClearOpenReInitLater()
        {
            DispatcherObject view = ActiveViewControl as DispatcherObject;
            Dispatcher dispatcher = view != null ? view.Dispatcher : Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                _openReInitPending = false;
                return;
            }
            dispatcher.BeginInvoke(new Action(() => _openReInitPending = false), DispatcherPriority.Background);
        }

        void RestoreLayouts()
        {
            FCtrl<LiveGridControl>(ExpenseGrid)?.Restore_Layout();
            FCtrl<LiveGridControl>(IncomeGrid)?.Restore_Layout();
            FCtrl<LiveGridControl>(CostGrid)?.Restore_Layout();
        }

        void RestoreDetailLayouts()
        {
            if (_detailLayout)
                return;
            FCtrl<LiveGridControl>(ExpenseCostGrid)?.Restore_Layout();
            FCtrl<LiveGridControl>(ExpenseProjectGrid)?.Restore_Layout();
            FCtrl<LiveGridControl>(ExpenseReflectGrid)?.Restore_Layout();
            _detailLayout = true;
        }

        void WireGrids()
        {
            if (_wired)
                return;
            LiveGridControl expense = FCtrl<LiveGridControl>(ExpenseGrid);
            LiveGridControl income = FCtrl<LiveGridControl>(IncomeGrid);
            LiveGridControl cost = FCtrl<LiveGridControl>(CostGrid);
            if (expense == null || income == null || cost == null)
                return;
            WireAccountGrid(expense);
            WireAccountGrid(income);
            cost.ContextMenuOpening += OnCostMenu;
            PaintMissing(cost);
            expense.CurrentItemChanged += (s, args) => ShowSelectedExpense();
            _wired = true;
        }

        void WireAccountGrid(LiveGridControl grid)
        {
            grid.PreviewKeyDown += OnAccountKey;
            grid.MouseRightButtonDown += OnRightClick;
            grid.ContextMenuOpening += OnAccountMenu;
            PaintMissing(grid);
        }

        static void PaintMissing(LiveGridControl grid)
        {
            TableView view = grid.View as TableView;
            if (view == null)
                return;
            view.AllowEditing = true;
            view.FormatConditions.Clear();
            view.FormatConditions.Add(new FormatCondition
            {
                ApplyToRow = true,
                FieldName = "Missing",
                ValueRule = ConditionRule.Equal,
                Value1 = 1,
                Format = new Format
                {
                    Background = new SolidColorBrush(Color.FromRgb(254, 243, 199)),
                    Foreground = new SolidColorBrush(Color.FromRgb(120, 53, 15))
                }
            });
        }

        void OnAccountMenu(object sender, ContextMenuEventArgs e)
        {
            LiveGridControl grid = sender as LiveGridControl;
            if (grid == null)
                return;
            ContextMenu menu = EnsureContextMenu(grid);
            EnsureMenuItem(menu, Text("Öndeğer"), () => RestoreDefault(grid));
            EnsureMenuItem(menu, Text("Hesap Kartı") + " (Shift+F9)", () => OpenAccount(grid, false));
            EnsureMenuItem(menu, Text("Hesap Kartı Ekstresi") + " (Ctrl+E)", () => OpenAccount(grid, true));
        }

        void OnCostMenu(object sender, ContextMenuEventArgs e)
        {
            LiveGridControl grid = sender as LiveGridControl;
            if (grid == null)
                return;
            ContextMenu menu = EnsureContextMenu(grid);
            EnsureMenuItem(menu, Text("Öndeğer"), () => RestoreDefault(grid));
        }

        static ContextMenu EnsureContextMenu(LiveGridControl grid)
        {
            if (grid.ContextMenu != null)
                return grid.ContextMenu;
            ContextMenu menu = new ContextMenu();
            grid.ContextMenu = menu;
            return menu;
        }

        static void EnsureMenuItem(ContextMenu menu, string header, Action action)
        {
            foreach (object item in menu.Items)
            {
                MenuItem existing = item as MenuItem;
                if (existing != null && string.Equals(Convert.ToString(existing.Header), header, StringComparison.CurrentCulture))
                    return;
            }
            MenuItem added = new MenuItem { Header = header };
            added.Click += (s, e) => action();
            menu.Items.Add(added);
        }

        static void RestoreDefault(LiveGridControl grid)
        {
            PropertyInfo command = grid.GetType().GetProperty("DefaultRestoreLayoutCommand");
            ICommand restore = command == null ? null : command.GetValue(grid, null) as ICommand;
            if (restore != null && restore.CanExecute(null))
            {
                restore.Execute(null);
                return;
            }
            MethodInfo method = grid.GetType().GetMethod("ClearSavedLayoutFromSettings");
            method?.Invoke(grid, null);
            grid.Restore_Layout();
        }

        void OnRightClick(object sender, MouseButtonEventArgs e)
        {
            GridControl grid = sender as GridControl;
            TableView view = grid?.View as TableView;
            if (view == null)
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit != null && hit.InRow)
                view.FocusedRowHandle = hit.RowHandle;
        }

        void OnAccountKey(object sender, KeyEventArgs e)
        {
            LiveGridControl grid = sender as LiveGridControl;
            if (e.Key == Key.F9 && Keyboard.Modifiers == ModifierKeys.Shift)
            {
                e.Handled = true;
                OpenAccount(grid, false);
                return;
            }
            if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                OpenAccount(grid, true);
            }
        }

        void OpenAccount(LiveGridControl grid, bool extract)
        {
            DataRow row = (grid?.CurrentItem as DataRowView)?.Row;
            int accountId = row != null && row.Table.Columns.Contains("AccountId") ? BudgetDb.Int(row["AccountId"]) : 0;
            if (accountId <= 0)
            {
                StatusText = Text("Hesap kartı ve ekstre için hesap satırı seçin.");
                return;
            }
            try
            {
                if (extract)
                {
                    SysMng.Instance.SysCmdList["GLAccountExtreDetailCommand"].Execute(new SysCommandParam { itemID = accountId });
                    return;
                }
                short module = (short)Modules.GLModule;
                SysCommandParam param = new SysCommandParam("GLAccount", "GLAccountPM",
                    new PmParam("GLAccountPM", "BOCardContext") { Name = "GLAccountPM", Tag = accountId, Tag2 = accountId },
                    "GLAccountBO", new BoParam { ActiveRecordId = accountId, LogicalModuleId = module }, "", "")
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

        void LoadRows(bool refreshLookups)
        {
            if (_loading)
                return;
            _loading = true;
            try
            {
                LoadRowsCore(refreshLookups);
            }
            finally
            {
                _loading = false;
            }
        }

        void LoadRowsCore(bool refreshLookups)
        {
            try
            {
                bool lookups = refreshLookups || !_lookupsReady;
                ExpenseAccountControlEngine.ScreenLoad screen = ExpenseAccountControlEngine.LoadScreen(BudgetDb.CompanyId, lookups);
                _cost = screen.CostCenters;
                if (lookups)
                    FillLookups(screen);
                _expense = screen.Accounts;
                _expenseCost = screen.CostCenterLinks;
                _expenseProject = screen.ProjectLinks;
                _expenseReflect = screen.Reflections;
                _income = screen.Income;
                _expense.AcceptChanges();
                _income.AcceptChanges();
                _cost.AcceptChanges();
                Watch(_expense);
                Watch(_income);
                Watch(_cost);
                StatusText = CountText(_expense) + " gider, " + CountText(_income) + " gelir, " + CountText(_cost) + " masraf yeri satırı";
            }
            catch (Exception ex)
            {
                _expense = new DataTable("ExpenseAccountControl");
                _expenseCost = new DataTable("ExpenseCostCenterControl");
                _expenseProject = new DataTable("ExpenseProjectControl");
                _expenseReflect = new DataTable("ExpenseReflectControl");
                _income = new DataTable("IncomeAccountControl");
                _cost = new DataTable("CostCenterAccountControl");
                StatusText = ex.Message;
                Warn(ex.Message);
            }
            OnPropertyChanged(nameof(ExpenseView));
            OnPropertyChanged(nameof(ExpenseCostView));
            OnPropertyChanged(nameof(ExpenseProjectView));
            OnPropertyChanged(nameof(ExpenseReflectView));
            OnPropertyChanged(nameof(IncomeView));
            OnPropertyChanged(nameof(CostView));
            WireGrids();
            BindLoadedGrids();
        }

        void BindLoadedGrids()
        {
            BindLookups(ExpenseGrid);
            BindLookups(IncomeGrid);
            BindLookups(CostGrid);
            ShowSelectedExpense();
        }

        void Watch(DataTable table)
        {
            if (table == null)
                return;
            table.ColumnChanged -= OnFieldChanged;
            table.ColumnChanged += OnFieldChanged;
        }

        void OnFieldChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_filling || e.Row == null)
                return;
            _filling = true;
            try
            {
                if (e.Column.ColumnName == "BudgetGroupId")
                {
                    int id = BudgetDb.Int(e.Row["BudgetGroupId"]);
                    e.Row["BudgetGroupCode"] = NameOf(_groupCodes, id);
                    e.Row["BudgetGroupName"] = NameOf(_groupNames, id);
                }
                else if (e.Column.ColumnName == "BudgetReportId")
                {
                    int id = BudgetDb.Int(e.Row["BudgetReportId"]);
                    e.Row["ReportCardCode"] = NameOf(_reportCodes, id);
                    e.Row["ReportCardName"] = NameOf(_reportNames, id);
                }
                if (e.Column.ColumnName == "BudgetGroupId" || e.Column.ColumnName == "BudgetReportId" || e.Column.ColumnName == "CostCenterId" || e.Column.ColumnName == "ProjectId")
                    ExpenseAccountControlEngine.RefreshStatus(e.Row);
            }
            finally
            {
                _filling = false;
            }
            if (e.Row.Table == _expense)
                ShowSelectedExpense();
        }

        static string NameOf(Dictionary<int, string> names, int id)
        {
            string text;
            return id > 0 && names.TryGetValue(id, out text) ? text : string.Empty;
        }

        void FillLookups(ExpenseAccountControlEngine.ScreenLoad screen)
        {
            ReplaceLookup(CostCenterList, CostCenterLookup(_cost));
            ReplaceLookup(ProjectList, screen.ProjectLookup ?? EmptyLookup());
            ReplaceLookup(GroupList, GroupLookup(screen.BudgetGroups, _groupCodes, _groupNames));
            ReplaceLookup(ReportList, GroupLookup(screen.ReportCards, _reportCodes, _reportNames));
            _lookupsReady = true;
            _boundGrids.Clear();
        }

        static DataTable GroupLookup(DataTable groups, Dictionary<int, string> codes, Dictionary<int, string> names)
        {
            codes.Clear();
            names.Clear();
            DataTable table = EmptyLookup();
            if (groups == null)
                return table;
            foreach (DataRow row in groups.Rows)
            {
                int id = BudgetDb.Int(row["RecId"]);
                string code = BudgetDb.Str(row["BudgetGroupCode"]);
                string name = BudgetDb.Str(row["BudgetGroupName"]);
                codes[id] = code;
                names[id] = name;
                table.Rows.Add(id, code + " - " + name);
            }
            return table;
        }

        static DataTable EmptyLookup()
        {
            DataTable table = new DataTable("Lookup");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("Display", typeof(string));
            table.Rows.Add(0, "");
            return table;
        }

        static DataTable CostCenterLookup(DataTable centers)
        {
            DataTable table = EmptyLookup();
            if (centers == null || !centers.Columns.Contains("CostCenterId"))
                return table;
            foreach (DataRow row in centers.Rows)
            {
                string code = BudgetDb.Str(row["CostCenterCode"]);
                string name = BudgetDb.Str(row["CostCenterName"]);
                table.Rows.Add(BudgetDb.Int(row["CostCenterId"]), code + " - " + name);
            }
            return table;
        }

        void ReplaceLookup(string name, DataTable table)
        {
            if (Lists != null && Lists.Contains(name))
                Lists.ClearValues(name);
            BudgetLookupData.SetStatic(Lists, name, table);
        }

        void BindLookups(string gridName)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(gridName);
            if (grid == null)
                return;
            grid.ItemsSource = gridName == ExpenseGrid ? ExpenseView : gridName == IncomeGrid ? IncomeView : CostView;
            bool bound = _boundGrids.Contains(gridName);
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                if (!bound && HiddenColumn(column.FieldName, gridName))
                    column.Visible = false;
                string lookup = LookupName(column.FieldName, gridName);
                if (lookup == null)
                    continue;
                if (!bound)
                    column.ReadOnly = false;
                ComboBoxEditSettings combo = column.EditSettings as ComboBoxEditSettings ?? new ComboBoxEditSettings();
                combo.IsTextEditable = false;
                combo.DisplayMember = "Display";
                combo.ValueMember = "Value";
                combo.ItemsSource = Lists != null && Lists.Contains(lookup) ? Lists[lookup] : null;
                column.EditSettings = combo;
            }
            if (grid.View is TableView view)
                view.AllowEditing = true;
            if (!bound && grid.Columns.Count > 0)
                _boundGrids.Add(gridName);
        }

        static bool HiddenColumn(string fieldName, string gridName)
        {
            return fieldName == "Missing" || fieldName == "AccountId" || fieldName == "CostCenterCount" || fieldName == "ProjectCount" || fieldName == "CostDimensionId" || fieldName == "ProjectDimensionId" || fieldName == "Reflected" || fieldName == "CostCenterId" && gridName == CostGrid;
        }

        static string LookupName(string fieldName, string gridName)
        {
            if (fieldName == "CostCenterId" && gridName == ExpenseGrid)
                return CostCenterList;
            if (fieldName == "ProjectId")
                return ProjectList;
            if (fieldName == "BudgetGroupId")
                return GroupList;
            if (fieldName == "BudgetReportId")
                return ReportList;
            return null;
        }

        void SaveRows()
        {
            FCtrl<LiveGridControl>(ExpenseGrid)?.View?.CommitEditing();
            FCtrl<LiveGridControl>(IncomeGrid)?.View?.CommitEditing();
            FCtrl<LiveGridControl>(CostGrid)?.View?.CommitEditing();
            if (!ExpenseAccountControlEngine.HasSaveableChanges(_expense, _income, _cost))
            {
                StatusText = Text("Kaydedilecek satır yok.");
                return;
            }
            try
            {
                bool wrote;
                string error = ExpenseAccountControlEngine.Save(BudgetDb.CompanyId, BudgetDb.UserId, _expense, _income, _cost, out wrote);
                if (error != null)
                {
                    Warn(error);
                    return;
                }
                if (!wrote)
                {
                    StatusText = Text("Kaydedilecek satır yok.");
                    return;
                }
                LoadRows(false);
                StatusText = Text("Seçilen tanımlar kaydedildi.");
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        void ShowSelectedExpense()
        {
            RestoreDetailLayouts();
            int accountId = 0;
            string code = string.Empty;
            string name = string.Empty;
            string groupCode = string.Empty;
            string groupName = string.Empty;
            LiveGridControl grid = FCtrl<LiveGridControl>(ExpenseGrid);
            DataRowView view = grid == null ? null : grid.CurrentItem as DataRowView;
            if (view == null && _expense != null && _expense.DefaultView.Count > 0)
                view = _expense.DefaultView[0];
            if (view?.Row != null && view.Row.Table.Columns.Contains("AccountId"))
            {
                accountId = BudgetDb.Int(view.Row["AccountId"]);
                code = BudgetDb.Str(view.Row["AccountCode"]);
                name = BudgetDb.Str(view.Row["AccountName"]);
                groupCode = BudgetDb.Str(view.Row["BudgetGroupCode"]);
                groupName = BudgetDb.Str(view.Row["BudgetGroupName"]);
            }
            FilterDetail(_expenseCost, accountId);
            FilterDetail(_expenseProject, accountId);
            FilterDetail(_expenseReflect, accountId);
            SelectedAccountText = string.IsNullOrEmpty(code) ? string.Empty : code + "  " + name;
            SelectedBudgetGroupCode = groupCode;
            SelectedBudgetGroupName = groupName;
        }

        static void FilterDetail(DataTable table, int accountId)
        {
            if (table == null || !table.Columns.Contains("AccountId"))
                return;
            table.DefaultView.RowFilter = "AccountId = " + accountId.ToString(CultureInfo.InvariantCulture);
        }

        static string CountText(DataTable table)
        {
            return (table == null ? 0 : table.Rows.Count).ToString(CultureInfo.InvariantCulture);
        }

        void ExportExcel()
        {
            HashSet<int> accountIds = VisibleExpenseIds();
            DataTable accounts = ExportExpenseAccounts(accountIds);
            DataTable costs = ExportExpenseDetail(_expenseCost, accountIds, "cost");
            DataTable projects = ExportExpenseDetail(_expenseProject, accountIds, "project");
            DataTable reflects = ExportExpenseDetail(_expenseReflect, accountIds, "reflect");
            DataTable income = ExportSheet(IncomeGrid, _income, "income");
            DataTable cost = ExportSheet(CostGrid, _cost, "cost");
            if (accounts.Rows.Count == 0 && income.Rows.Count == 0 && cost.Rows.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            using (XLWorkbook book = new XLWorkbook())
            {
                ExcelWrite.WriteGrid(book.Worksheets.Add("Gider Hesap"), accounts, (row, column) => ExcelNumberKind.Text);
                ExcelWrite.WriteGrid(book.Worksheets.Add("Gider Masraf Yeri"), costs, (row, column) => ExcelNumberKind.Text);
                ExcelWrite.WriteGrid(book.Worksheets.Add("Gider Proje"), projects, (row, column) => ExcelNumberKind.Text);
                ExcelWrite.WriteGrid(book.Worksheets.Add("Gider Yansıtma"), reflects, (row, column) => ExcelNumberKind.Text);
                ExcelWrite.WriteGrid(book.Worksheets.Add("Gelir"), income, (row, column) => ExcelNumberKind.Text);
                ExcelWrite.WriteGrid(book.Worksheets.Add("Masraf Yeri"), cost, (row, column) => ExcelNumberKind.Text);
                ExcelWrite.Open(book, Text(ExpenseAccountControlEngine.Menu));
            }
        }

        HashSet<int> VisibleExpenseIds()
        {
            HashSet<int> ids = new HashSet<int>();
            LiveGridControl grid = FCtrl<LiveGridControl>(ExpenseGrid);
            if (grid != null && grid.VisibleRowCount > 0)
            {
                for (int i = 0; i < grid.VisibleRowCount; i++)
                {
                    DataRowView view = grid.GetRow(grid.GetRowHandleByVisibleIndex(i)) as DataRowView;
                    if (view?.Row == null || !view.Row.Table.Columns.Contains("AccountId"))
                        continue;
                    ids.Add(BudgetDb.Int(view.Row["AccountId"]));
                }
                return ids;
            }
            if (_expense != null && _expense.Columns.Contains("AccountId"))
            {
                foreach (DataRow row in _expense.Rows)
                    ids.Add(BudgetDb.Int(row["AccountId"]));
            }
            return ids;
        }

        DataTable ExportExpenseAccounts(HashSet<int> accountIds)
        {
            DataTable sheet = new DataTable();
            sheet.Columns.Add("Hesap Kodu", typeof(string));
            sheet.Columns.Add("Hesap Adı", typeof(string));
            sheet.Columns.Add("Açıklama", typeof(string));
            sheet.Columns.Add("Bütçe Grup Kodu", typeof(string));
            sheet.Columns.Add("Bütçe Grup Adı", typeof(string));
            if (_expense == null || !_expense.Columns.Contains("AccountId"))
                return sheet;
            foreach (DataRow row in _expense.Rows)
            {
                if (!accountIds.Contains(BudgetDb.Int(row["AccountId"])))
                    continue;
                sheet.Rows.Add(
                    BudgetDb.Str(row["AccountCode"]),
                    BudgetDb.Str(row["AccountName"]),
                    BudgetDb.Str(row["Explanation"]),
                    BudgetDb.Str(row["BudgetGroupCode"]),
                    BudgetDb.Str(row["BudgetGroupName"]));
            }
            return sheet;
        }

        static DataTable ExportExpenseDetail(DataTable source, HashSet<int> accountIds, string kind)
        {
            DataTable sheet = new DataTable();
            sheet.Columns.Add("Hesap Kodu", typeof(string));
            if (kind == "reflect")
            {
                sheet.Columns.Add("Proje Kodu", typeof(string));
                sheet.Columns.Add("Proje Adı", typeof(string));
                sheet.Columns.Add("Bakiye Hesabı", typeof(string));
                sheet.Columns.Add("Bakiye Hesap Adı", typeof(string));
                sheet.Columns.Add("Yansıtılacak Hesap", typeof(string));
                sheet.Columns.Add("Yansıtılacak Hesap Adı", typeof(string));
                sheet.Columns.Add("Bakiye Tipi", typeof(string));
                sheet.Columns.Add("Yansıtma Açıklama", typeof(string));
            }
            else if (kind == "project")
            {
                sheet.Columns.Add("Proje Kodu", typeof(string));
                sheet.Columns.Add("Proje Adı", typeof(string));
            }
            else
            {
                sheet.Columns.Add("Masraf Yeri Kodu", typeof(string));
                sheet.Columns.Add("Masraf Yeri Adı", typeof(string));
            }
            if (source == null)
                return sheet;
            foreach (DataRow row in source.Rows)
            {
                if (!accountIds.Contains(BudgetDb.Int(row["AccountId"])))
                    continue;
                if (kind == "reflect")
                {
                    sheet.Rows.Add(
                        BudgetDb.Str(row["AccountCode"]),
                        BudgetDb.Str(row["ProjectCode"]),
                        BudgetDb.Str(row["ProjectName"]),
                        BudgetDb.Str(row["BalanceAccountCode"]),
                        BudgetDb.Str(row["BalanceAccountName"]),
                        BudgetDb.Str(row["ReflectAccountCode"]),
                        BudgetDb.Str(row["ReflectAccountName"]),
                        BudgetDb.Str(row["BalanceKind"]),
                        BudgetDb.Str(row["ReflectExplanation"]));
                }
                else
                {
                    sheet.Rows.Add(
                        BudgetDb.Str(row["AccountCode"]),
                        BudgetDb.Str(row["Code"]),
                        BudgetDb.Str(row["Name"]));
                }
            }
            return sheet;
        }

        DataTable ExportSheet(string gridName, DataTable source, string kind)
        {
            DataTable sheet = EmptyExport(kind);
            LiveGridControl grid = FCtrl<LiveGridControl>(gridName);
            if (grid != null && grid.VisibleRowCount > 0)
            {
                for (int i = 0; i < grid.VisibleRowCount; i++)
                {
                    DataRowView view = grid.GetRow(grid.GetRowHandleByVisibleIndex(i)) as DataRowView;
                    if (view?.Row == null)
                        continue;
                    AddExportRow(sheet, view.Row, kind);
                }
            }
            else if (source != null)
            {
                foreach (DataRow row in source.Rows)
                    AddExportRow(sheet, row, kind);
            }
            return sheet;
        }

        static DataTable EmptyExport(string kind)
        {
            DataTable sheet = new DataTable();
            if (kind == "income")
            {
                sheet.Columns.Add("Hesap Kodu", typeof(string));
                sheet.Columns.Add("Hesap Adı", typeof(string));
                sheet.Columns.Add("Açıklama", typeof(string));
                sheet.Columns.Add("Bütçe Grup Kodu", typeof(string));
                sheet.Columns.Add("Bütçe Grup Adı", typeof(string));
                return sheet;
            }
            sheet.Columns.Add("Masraf Yeri Kodu", typeof(string));
            sheet.Columns.Add("Masraf Yeri Adı", typeof(string));
            sheet.Columns.Add("Açıklama", typeof(string));
            sheet.Columns.Add("Bütçe Grup Kodu", typeof(string));
            sheet.Columns.Add("Bütçe Grup Adı", typeof(string));
            sheet.Columns.Add("Bütçe Rapor Kartı Kodu", typeof(string));
            sheet.Columns.Add("Bütçe Rapor Kartı Adı", typeof(string));
            return sheet;
        }

        static void AddExportRow(DataTable sheet, DataRow row, string kind)
        {
            if (kind == "income")
            {
                sheet.Rows.Add(
                    BudgetDb.Str(row["AccountCode"]),
                    BudgetDb.Str(row["AccountName"]),
                    row.Table.Columns.Contains("Explanation") ? BudgetDb.Str(row["Explanation"]) : string.Empty,
                    BudgetDb.Str(row["BudgetGroupCode"]),
                    BudgetDb.Str(row["BudgetGroupName"]));
                return;
            }
            sheet.Rows.Add(
                BudgetDb.Str(row["CostCenterCode"]),
                BudgetDb.Str(row["CostCenterName"]),
                row.Table.Columns.Contains("Explanation") ? BudgetDb.Str(row["Explanation"]) : string.Empty,
                BudgetDb.Str(row["BudgetGroupCode"]),
                BudgetDb.Str(row["BudgetGroupName"]),
                BudgetDb.Str(row["ReportCardCode"]),
                BudgetDb.Str(row["ReportCardName"]));
        }
    }
}
