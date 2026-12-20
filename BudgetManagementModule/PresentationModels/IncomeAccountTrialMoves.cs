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
    /// <summary>Mizan ay hücresinin onaylı fiili hareketlerini pencerede gösterir.</summary>
    static class IncomeAccountTrialMoves
    {
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public static void Show(int year, int month, string accountCode, string accountName, DataTable moves)
        {
            string monthName = BudgetManagementConsts.MonthName(month);
            string who = ((accountCode ?? "") + " " + (accountName ?? "")).Trim();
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

            DataGrid grid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                ItemsSource = moves == null ? null : moves.DefaultView,
                Margin = new Thickness(8)
            };
            grid.Columns.Add(TextCol("Fiş No", "ReceiptNo", 110));
            grid.Columns.Add(TextCol("Tarih", "MoveDate", 90));
            grid.Columns.Add(TextCol("Açıklama", "Explanation", 280));
            grid.Columns.Add(TextCol("Masraf Yeri", "CostCenterCode", 110));
            grid.Columns.Add(TextCol("Proje", "ProjectCode", 100));
            grid.Columns.Add(AmountCol("Borç", "Debit", 110));
            grid.Columns.Add(AmountCol("Alacak", "Credit", 110));

            DockPanel root = new DockPanel();
            TextBlock foot = new TextBlock
            {
                Margin = new Thickness(10, 4, 10, 8),
                Text = (moves == null ? 0 : moves.Rows.Count).ToString(CultureInfo.InvariantCulture) + " hareket · Borç "
                    + debit.ToString("N2", Tr) + " · Alacak " + credit.ToString("N2", Tr)
            };
            DockPanel.SetDock(foot, Dock.Bottom);
            root.Children.Add(foot);
            root.Children.Add(grid);

            Window window = new Window
            {
                Title = year.ToString(CultureInfo.InvariantCulture) + " " + monthName + " · " + who,
                Width = 920,
                Height = 520,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = root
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
