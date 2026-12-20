using System;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Bütçe veya fiili ay hücresinin hareketlerini pencerede gösterir.</summary>
    static class BudgetAccountMovesWindow
    {
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public static void ShowActual(int year, int month, string accountCode, string accountName, DataTable moves)
        {
            IncomeAccountTrialMoves.Show(year, month, accountCode, accountName, moves);
        }

        public static void ShowBudget(int year, int month, string accountCode, string accountName, DataTable moves)
        {
            string monthName = BudgetManagementConsts.MonthName(month);
            string who = ((accountCode ?? "") + " " + (accountName ?? "")).Trim();
            decimal total = 0m;
            if (moves != null)
            {
                foreach (DataRow row in moves.Rows)
                    total += BudgetDb.Dec(row["Amount"]);
            }

            DataGrid grid = BaseGrid(moves);
            grid.Columns.Add(TextCol("Fiş No", "ReceiptNo", 110));
            grid.Columns.Add(TextCol("Tarih", "MoveDate", 90));
            grid.Columns.Add(TextCol("Açıklama", "Explanation", 280));
            grid.Columns.Add(TextCol("Masraf Yeri", "CostCenterCode", 110));
            grid.Columns.Add(TextCol("Proje", "ProjectCode", 100));
            grid.Columns.Add(AmountCol("Tutar", "Amount", 110));

            ShowWindow(
                year.ToString(CultureInfo.InvariantCulture) + " " + monthName + " Bütçe · " + who,
                grid,
                (moves == null ? 0 : moves.Rows.Count).ToString(CultureInfo.InvariantCulture) + " hareket · Tutar " + total.ToString("N2", Tr));
        }

        public static void ShowBoth(int year, int month, string accountCode, string accountName, DataTable budget, DataTable actual)
        {
            string monthName = BudgetManagementConsts.MonthName(month);
            string who = ((accountCode ?? "") + " " + (accountName ?? "")).Trim();
            TabControl tabs = new TabControl { Margin = new Thickness(8) };
            tabs.Items.Add(new TabItem { Header = "Bütçe", Content = BudgetPane(budget) });
            tabs.Items.Add(new TabItem { Header = "Fiili", Content = ActualPane(actual) });
            Window window = new Window
            {
                Title = year.ToString(CultureInfo.InvariantCulture) + " " + monthName + " · " + who,
                Width = 920,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = tabs
            };
            window.ShowDialog();
        }

        static DockPanel BudgetPane(DataTable moves)
        {
            decimal total = 0m;
            if (moves != null)
            {
                foreach (DataRow row in moves.Rows)
                    total += BudgetDb.Dec(row["Amount"]);
            }
            DataGrid grid = BaseGrid(moves);
            grid.Columns.Add(TextCol("Fiş No", "ReceiptNo", 110));
            grid.Columns.Add(TextCol("Tarih", "MoveDate", 90));
            grid.Columns.Add(TextCol("Açıklama", "Explanation", 280));
            grid.Columns.Add(TextCol("Masraf Yeri", "CostCenterCode", 110));
            grid.Columns.Add(TextCol("Proje", "ProjectCode", 100));
            grid.Columns.Add(AmountCol("Tutar", "Amount", 110));
            return Pane(grid, (moves == null ? 0 : moves.Rows.Count).ToString(CultureInfo.InvariantCulture) + " hareket · Tutar " + total.ToString("N2", Tr));
        }

        static DockPanel ActualPane(DataTable moves)
        {
            decimal debit = 0m;
            decimal credit = 0m;
            if (moves != null)
            {
                foreach (DataRow row in moves.Rows)
                {
                    debit += BudgetDb.Dec(row["Debit"]);
                    credit += BudgetDb.Dec(row["Credit"]);
                }
            }
            DataGrid grid = BaseGrid(moves);
            grid.Columns.Add(TextCol("Fiş No", "ReceiptNo", 110));
            grid.Columns.Add(TextCol("Tarih", "MoveDate", 90));
            grid.Columns.Add(TextCol("Açıklama", "Explanation", 280));
            grid.Columns.Add(TextCol("Masraf Yeri", "CostCenterCode", 110));
            grid.Columns.Add(TextCol("Proje", "ProjectCode", 100));
            grid.Columns.Add(AmountCol("Borç", "Debit", 110));
            grid.Columns.Add(AmountCol("Alacak", "Credit", 110));
            return Pane(grid, (moves == null ? 0 : moves.Rows.Count).ToString(CultureInfo.InvariantCulture) + " hareket · Borç "
                + debit.ToString("N2", Tr) + " · Alacak " + credit.ToString("N2", Tr));
        }

        static DataGrid BaseGrid(DataTable moves)
        {
            return new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                ItemsSource = moves == null ? null : moves.DefaultView,
                Margin = new Thickness(8)
            };
        }

        static DockPanel Pane(DataGrid grid, string footText)
        {
            DockPanel root = new DockPanel();
            TextBlock foot = new TextBlock { Margin = new Thickness(10, 4, 10, 8), Text = footText };
            DockPanel.SetDock(foot, Dock.Bottom);
            root.Children.Add(foot);
            root.Children.Add(grid);
            return root;
        }

        static void ShowWindow(string title, DataGrid grid, string footText)
        {
            Window window = new Window
            {
                Title = title,
                Width = 920,
                Height = 520,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = Pane(grid, footText)
            };
            window.ShowDialog();
        }

        static DataGridTextColumn TextCol(string header, string field, double width)
        {
            return new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(field),
                Width = width
            };
        }

        static DataGridTextColumn AmountCol(string header, string field, double width)
        {
            return new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(field) { StringFormat = "N2", ConverterCulture = Tr },
                Width = width,
                ElementStyle = RightAlign()
            };
        }

        static Style RightAlign()
        {
            Style style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4, 0, 6, 0)));
            return style;
        }
    }
}
