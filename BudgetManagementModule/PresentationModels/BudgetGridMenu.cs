using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using BudgetManagementModule.Services;
using DevExpress.Utils;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Kolon başlığı sağ tık menüsü Bütçe Kapak ile aynı Live menüsüdür.
    /// Sayısal ve finansal hücreler sağa dayalıdır.
    /// </summary>
    internal static class BudgetGridMenu
    {
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static readonly HashSet<string> TextFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Sira", "GroupCode", "Code", "Kod", "Name", "Ad", "Label", "Account", "Item", "Field", "Formula", "Look",
            "Kalem", "Detail", "AccountCode", "AccountName", "CostCenter", "CostCenterCode", "CostCenterName",
            "Project", "ProjectCode", "ProjectName", "Group", "GroupCode", "GroupName", "Caption", "Note",
            "Status", "Explanation", "Description", "ServiceCode", "ServiceName", "Customer", "Path",
            "MonthName", "Key", "Fill", "LineCode", "Bold"
        };

        public static void Bind(GridControl grid, object data)
        {
            if (grid == null)
                return;
            if (HideQuiet(grid))
            {
                DataTable quiet = (data as DataView)?.Table ?? data as DataTable;
                if (quiet != null)
                    QuietRowFilter.Drop(quiet);
            }
            LiveGridControl live = grid as LiveGridControl;
            if (live == null)
            {
                grid.ItemsSource = data;
                return;
            }
            if (live.View is TableView view)
                OpenMenu(view);
            DataView rows = data as DataView;
            if (rows == null && data is DataTable table)
                rows = table.DefaultView;
            foreach (GridColumn column in live.Columns)
            {
                if (column == null)
                    continue;
                column.AllowSorting = DefaultBoolean.True;
                column.AllowColumnFiltering = DefaultBoolean.True;
                column.ReadOnly = true;
                if (IsAmount(column, rows))
                    AlignRight(column);
            }
            if (data == null)
            {
                grid.ItemsSource = null;
                return;
            }
            if (live.ContextStrategy != null && live.ContextStrategy.IsInitialize)
                grid.ItemsSource = data;
            else
                live.ItemsSource = data;
        }

        static bool HideQuiet(GridControl grid)
        {
            DependencyObject current = grid;
            while (current != null)
            {
                if (current is FrameworkElement element && element.DataContext != null)
                {
                    var property = element.DataContext.GetType().GetProperty("ActivePolicy");
                    if (property != null && property.GetValue(element.DataContext) is BudgetOptionPolicy policy)
                        return policy.HideQuietRows;
                }
                DependencyObject next = current is Visual ? VisualTreeHelper.GetParent(current) : null;
                if (next == null)
                    next = LogicalTreeHelper.GetParent(current);
                if (next == current)
                    break;
                current = next;
            }
            return false;
        }

        static void OpenMenu(TableView view)
        {
            view.AllowSorting = true;
            view.AllowColumnFiltering = true;
            view.AllowGrouping = true;
            view.AllowColumnMoving = true;
            view.AllowResizing = true;
            view.AllowBestFit = true;
            view.IsColumnMenuEnabled = true;
            view.AllowConditionalFormattingMenu = true;
            view.UseLightweightTemplates = UseLightweightTemplates.Row | UseLightweightTemplates.GroupRow;
        }

        static void AlignRight(GridColumn column)
        {
            TextEditSettings settings = column.EditSettings as TextEditSettings;
            if (settings == null)
            {
                settings = new TextEditSettings();
                column.EditSettings = settings;
            }
            settings.HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right;
        }

        static bool IsAmount(GridColumn column, DataView rows)
        {
            string field = column.FieldName ?? "";
            if (field.Length == 0 || TextFields.Contains(field))
                return false;
            if (rows != null && rows.Table.Columns.Contains(field))
            {
                Type type = rows.Table.Columns[field].DataType;
                if (type == typeof(decimal) || type == typeof(double) || type == typeof(float))
                    return true;
                if (type == typeof(string) && ValuesAreNumeric(rows, field))
                    return true;
            }
            return false;
        }

        static bool ValuesAreNumeric(DataView rows, string field)
        {
            int seen = 0;
            foreach (DataRowView row in rows)
            {
                string text = Convert.ToString(row[field], Tr);
                if (string.IsNullOrWhiteSpace(text) || text == "—" || text == "-")
                    continue;
                seen++;
                if (!LooksNumeric(text))
                    return false;
                if (seen >= 12)
                    return true;
            }
            return seen > 0;
        }

        static bool LooksNumeric(string text)
        {
            text = text.Replace("₺", "").Replace("%", "").Replace(" ", "").Trim();
            if (text.StartsWith("+", StringComparison.Ordinal))
                text = text.Substring(1);
            decimal value;
            return decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowLeadingSign, Tr, out value);
        }
    }
}
