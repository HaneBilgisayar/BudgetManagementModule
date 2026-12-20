using System;
using System.Data;
using BudgetManagementModule.Services;
using DevExpress.Utils;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Sözleşme durumu kolonunu satır içi ComboBox yapar.</summary>
    static class ContractStatusGrid
    {
        public static void Open(GridColumn column)
        {
            if (column == null)
                return;
            column.ReadOnly = false;
            column.AllowEditing = DefaultBoolean.True;
            column.EditSettings = new ComboBoxEditSettings
            {
                IsTextEditable = false,
                ImmediatePopup = true,
                ItemsSource = AccountReportStatus.Choices
            };
        }

        public static void KeepOpen(GridControl grid, string field)
        {
            if (grid == null || string.IsNullOrEmpty(field))
                return;
            if (grid.View is TableView view)
            {
                view.AllowEditing = true;
                view.NavigationStyle = GridViewNavigationStyle.Cell;
            }
            foreach (GridColumn column in grid.Columns)
            {
                if (column != null && string.Equals(column.FieldName, field, StringComparison.Ordinal))
                    Open(column);
            }
        }

        public static DataRow Row(GridControl grid, int rowHandle)
        {
            DataRowView view = grid == null ? null : grid.GetRow(rowHandle) as DataRowView;
            return view == null ? null : view.Row;
        }

        public static string Cell(DataRow row, string field)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(field) || row.IsNull(field))
                return "";
            return (row[field] ?? "").ToString().Trim();
        }
    }
}
