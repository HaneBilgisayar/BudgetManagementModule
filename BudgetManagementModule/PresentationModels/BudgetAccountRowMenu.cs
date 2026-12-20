using System;
using System.Data;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.SystemServices;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Rapor satırında hesap kartı, ekstre, öndeğer ve ay hareketi.</summary>
    static class BudgetAccountRowMenu
    {
        public const int SideNone = 0;
        public const int SideBudget = 1;
        public const int SideActual = 2;
        public const int SideBoth = 3;

        static readonly ConditionalWeakTable<GridControl, Host> Hosts = new ConditionalWeakTable<GridControl, Host>();
        static readonly ConditionalWeakTable<GridControl, object> Hooked = new ConditionalWeakTable<GridControl, object>();

        public sealed class Host
        {
            public Func<int> Year;
            public Func<string> Period;
            public Func<DataRow, string> AccountCode;
            public Func<DataRow, string> AccountName;
            public Func<string, int> SideOf;
            public Action<string> Warn;
            public Action<string> Status;
        }

        public static void Attach(GridControl grid, Host host)
        {
            if (grid == null || host == null)
                return;
            Hosts.Remove(grid);
            Hosts.Add(grid, host);
            object unused;
            if (Hooked.TryGetValue(grid, out unused))
                return;
            Hooked.Add(grid, host);
            grid.ContextMenu = BuildMenu(grid);
            grid.MouseDoubleClick += OnMonthDoubleClick;
            grid.PreviewKeyDown += OnGridKey;
            grid.MouseRightButtonDown += OnRightClick;
        }

        public static int MonthOf(string field)
        {
            if (string.IsNullOrEmpty(field))
                return 0;
            string name = field;
            if (name.EndsWith("Pct", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 3);
            int month;
            if (BudgetReportOptionGrid.TryMonth(name, 'M', out month)
                || BudgetReportOptionGrid.TryMonth(name, 'A', out month)
                || BudgetReportOptionGrid.TryMonth(name, 'D', out month)
                || BudgetReportOptionGrid.TryMonth(name, 'S', out month))
                return month;
            return 0;
        }

        static ContextMenu BuildMenu(GridControl grid)
        {
            ContextMenu menu = new ContextMenu();
            MenuItem card = new MenuItem { Header = SLanguage.GetString("Hesap Kartı") + " (Shift+F9)" };
            card.Click += (s, e) => OpenAccount(grid, false);
            MenuItem extre = new MenuItem { Header = SLanguage.GetString("Hesap Kartı Ekstresi") + " (Ctrl+E)" };
            extre.Click += (s, e) => OpenAccount(grid, true);
            MenuItem defaults = new MenuItem { Header = SLanguage.GetString("Ön değer") + " (F5)" };
            defaults.Click += (s, e) => RestoreDefaults(grid);
            menu.Items.Add(card);
            menu.Items.Add(extre);
            menu.Items.Add(new Separator());
            menu.Items.Add(defaults);
            menu.Opened += (s, e) =>
            {
                bool enabled = FocusedAccountId(grid) > 0;
                card.IsEnabled = enabled;
                extre.IsEnabled = enabled;
            };
            return menu;
        }

        static void OnRightClick(object sender, MouseButtonEventArgs e)
        {
            GridControl grid = sender as GridControl;
            TableView view = grid?.View as TableView;
            if (view == null)
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit != null && hit.InRow)
                view.FocusedRowHandle = hit.RowHandle;
        }

        static void OnGridKey(object sender, KeyEventArgs e)
        {
            GridControl grid = sender as GridControl;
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
                return;
            }
            if (e.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                RestoreDefaults(grid);
            }
        }

        static void OnMonthDoubleClick(object sender, MouseButtonEventArgs e)
        {
            GridControl grid = sender as GridControl;
            Host host = HostOf(grid);
            if (host == null)
                return;
            string period = host.Period == null ? "Aylık" : host.Period();
            if (string.Equals(period, "Yıllık", StringComparison.CurrentCultureIgnoreCase))
                return;
            TableView view = grid?.View as TableView;
            if (view == null)
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit == null || !hit.InRow || hit.Column == null)
                return;
            int month = MonthOf(hit.Column.FieldName);
            if (month == 0)
                return;
            int side = host.SideOf == null ? SideNone : host.SideOf(hit.Column.FieldName);
            if (side == SideNone)
                return;
            DataRow row = (grid.GetRow(hit.RowHandle) as DataRowView)?.Row;
            int accountId = AccountIdOf(host, row);
            if (accountId <= 0)
                return;
            int year = host.Year == null ? 0 : host.Year();
            string code = CodeOf(host, row);
            string name = NameOf(host, row, accountId);
            try
            {
                if (side == SideBudget)
                    BudgetAccountMovesWindow.ShowBudget(year, month, code, name, BudgetAccountMoves.Budget(BudgetDb.CompanyId, year, accountId, month));
                else if (side == SideActual)
                    BudgetAccountMovesWindow.ShowActual(year, month, code, name, BudgetAccountMoves.Actual(BudgetDb.CompanyId, year, accountId, month));
                else
                    BudgetAccountMovesWindow.ShowBoth(year, month, code, name,
                        BudgetAccountMoves.Budget(BudgetDb.CompanyId, year, accountId, month),
                        BudgetAccountMoves.Actual(BudgetDb.CompanyId, year, accountId, month));
            }
            catch (Exception ex)
            {
                host.Warn?.Invoke(ex.Message);
            }
        }

        static void OpenAccount(GridControl grid, bool extract)
        {
            Host host = HostOf(grid);
            int accountId = FocusedAccountId(grid);
            if (accountId <= 0)
            {
                host?.Status?.Invoke(SLanguage.GetString("Hesap kartı ve ekstre için hesap satırı seçin."));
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
                host?.Warn?.Invoke(ex.Message);
            }
        }

        static void RestoreDefaults(GridControl grid)
        {
            LiveGridControl live = grid as LiveGridControl;
            if (live == null)
                return;
            try
            {
                live.OnRestoreDefaultColumns();
            }
            catch (Exception ex)
            {
                HostOf(grid)?.Warn?.Invoke(ex.Message);
            }
        }

        static int FocusedAccountId(GridControl grid)
        {
            Host host = HostOf(grid);
            return AccountIdOf(host, (grid?.CurrentItem as DataRowView)?.Row);
        }

        static int AccountIdOf(Host host, DataRow row)
        {
            return BudgetAccountMoves.FindAccountId(BudgetDb.CompanyId, CodeOf(host, row));
        }

        static string CodeOf(Host host, DataRow row)
        {
            if (host?.AccountCode == null || row == null)
                return "";
            return (host.AccountCode(row) ?? "").Trim();
        }

        static string NameOf(Host host, DataRow row, int accountId)
        {
            string name = host?.AccountName == null || row == null ? "" : (host.AccountName(row) ?? "").Trim();
            if (name.Length > 0)
                return name;
            return BudgetAccountMoves.AccountName(BudgetDb.CompanyId, accountId);
        }

        static Host HostOf(GridControl grid)
        {
            Host host;
            return grid != null && Hosts.TryGetValue(grid, out host) ? host : null;
        }

        public static string Cell(DataRow row, string field)
        {
            if (row == null || !row.Table.Columns.Contains(field))
                return "";
            return BudgetDb.Str(row[field]);
        }
    }
}
