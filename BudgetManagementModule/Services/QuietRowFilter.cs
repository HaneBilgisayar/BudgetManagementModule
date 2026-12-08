using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe ve fiili birlikte 0 veya boş olan satırları çıkarır. Bölüm başlıkları kalır.
    /// </summary>
    public static class QuietRowFilter
    {
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static readonly HashSet<string> TextFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Sira", "Sıra", "GroupCode", "Code", "Kod", "Name", "Ad", "Label", "Account", "Item", "Field", "Formula", "Look",
            "Kalem", "Detail", "DetailCode", "AccountCode", "AccountName", "CostCenter", "CostCenterCode", "CostCenterName",
            "Project", "ProjectCode", "ProjectName", "Group", "GroupName", "Caption", "Note",
            "Status", "Explanation", "Description", "ServiceCode", "ServiceName", "Customer", "Path",
            "MonthName", "Key", "Fill", "LineCode", "Bold", "Kind", "LineKind", "Tone", "NumFormat", "Format", "Marker",
            "Month", "Year", "RecId", "CompanyId", "Sort", "SortKey", "StatusOrder"
        };

        public static void Drop(DataTable table)
        {
            if (table == null)
                return;
            List<DataRow> gone = new List<DataRow>();
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted)
                    continue;
                if (MarkedHeader(row))
                    continue;
                if (Quiet(row))
                    gone.Add(row);
            }
            foreach (DataRow row in gone)
                table.Rows.Remove(row);
        }

        static bool MarkedHeader(DataRow row)
        {
            if (LookIs(row, "Total") || LookIs(row, "Grand"))
                return true;
            if (Marker(row, "Look") || Marker(row, "LineKind") || Marker(row, "Kind") || Marker(row, "Tone"))
                return true;
            if (!row.Table.Columns.Contains("Bold"))
                return false;
            object bold = row["Bold"];
            return bold is bool flag && flag && !HasWrittenAmount(row);
        }

        static bool LookIs(DataRow row, string look)
        {
            if (!row.Table.Columns.Contains("Look") || row["Look"] == DBNull.Value)
                return false;
            string text = (Convert.ToString(row["Look"]) ?? string.Empty).Trim();
            return text.Equals(look, StringComparison.OrdinalIgnoreCase);
        }

        static bool Marker(DataRow row, string column)
        {
            if (!row.Table.Columns.Contains(column) || row[column] == DBNull.Value)
                return false;
            string text = Convert.ToString(row[column]) ?? string.Empty;
            text = text.Trim();
            if (text.Length == 0)
                return false;
            if (text.Equals("Header", StringComparison.OrdinalIgnoreCase)
                || text.Equals("Baslik", StringComparison.OrdinalIgnoreCase)
                || text.Equals("Section", StringComparison.OrdinalIgnoreCase)
                || text.Equals("Meta", StringComparison.OrdinalIgnoreCase))
                return true;
            return text.EndsWith("Baslik", StringComparison.OrdinalIgnoreCase);
        }

        static bool Quiet(DataRow row)
        {
            bool saw = false;
            foreach (DataColumn column in row.Table.Columns)
            {
                if (!IsAmount(column))
                    continue;
                saw = true;
                if (!CellQuiet(row[column]))
                    return false;
            }
            return saw && HasWrittenAmount(row);
        }

        static bool HasWrittenAmount(DataRow row)
        {
            foreach (DataColumn column in row.Table.Columns)
            {
                if (!IsAmount(column))
                    continue;
                if (!Blank(row[column]))
                    return true;
            }
            return false;
        }

        static bool IsAmount(DataColumn column)
        {
            if (column == null || TextFields.Contains(column.ColumnName))
                return false;
            if (column.ColumnName.EndsWith("Down", StringComparison.OrdinalIgnoreCase))
                return false;
            Type type = column.DataType;
            if (type == typeof(bool))
                return false;
            if (type == typeof(decimal) || type == typeof(double) || type == typeof(float))
                return !column.ColumnName.Equals("SharePct", StringComparison.OrdinalIgnoreCase);
            if (type == typeof(string) || type == typeof(object))
                return true;
            return false;
        }

        static bool CellQuiet(object value)
        {
            if (Blank(value))
                return true;
            if (value is decimal number)
                return number == 0m;
            if (value is double dbl)
                return dbl == 0d;
            if (value is float flt)
                return flt == 0f;
            string text = Convert.ToString(value).Trim().Replace("%", "").Replace(" ", "");
            if (text.Length == 0)
                return true;
            if (decimal.TryParse(text, NumberStyles.Any, Tr, out decimal parsed))
                return parsed == 0m;
            if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
                return parsed == 0m;
            return false;
        }

        static bool Blank(object value)
        {
            if (value == null || value == DBNull.Value)
                return true;
            if (value is decimal || value is double || value is float)
                return false;
            string text = Convert.ToString(value).Trim();
            return text.Length == 0 || text == "—" || text == "-" || text == "–" || text == "·";
        }
    }
}
