using System;
using System.Data;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// ManagementBudget satır tonları ve sayı biçimleri. Tone / NumFormat ızgarada kolon olarak açılmaz.
    /// </summary>
    public static class BudgetGridTone
    {
        public const string ToneColumn = "Tone";
        public const string FormatColumn = "NumFormat";

        public const string Empty = "Empty";
        public const string Meta = "Meta";
        public const string Section = "Section";
        public const string Account = "Account";
        public const string Group = "Group";
        public const string Total = "Total";
        public const string Ratio = "Ratio";
        public const string Result = "Result";
        public const string Detail = "Detail";
        public const string Over = "Over";
        public const string Under = "Under";
        public const string Unbudgeted = "Unbudgeted";
        public const string Zero = "Zero";
        /// <summary>Zemin yok. Eksi tutarın yazısı kırmızıdır.</summary>
        public const string Plain = "Plain";
        /// <summary>Sıra 24 olan satırın rengi. Kapak toplam satırları bunu ister.</summary>
        public const string SameAs24 = "SameAs24";

        public const string Money = "N2";
        public const string Qty = "N3";
        public const string Rate = "N4";
        public const string Fx = "N3";
        public const string Percent = "#,##0.00'%'";

        public static bool IsChromeColumn(string name)
        {
            return string.Equals(name, ToneColumn, StringComparison.Ordinal)
                || string.Equals(name, FormatColumn, StringComparison.Ordinal);
        }

        public static void Ensure(DataTable table)
        {
            if (table == null)
                return;
            if (!table.Columns.Contains(ToneColumn))
                table.Columns.Add(ToneColumn, typeof(string));
            if (!table.Columns.Contains(FormatColumn))
                table.Columns.Add(FormatColumn, typeof(string));
        }

        public static void Paint(DataRow row, string tone, string format)
        {
            if (row == null)
                return;
            Ensure(row.Table);
            row[ToneColumn] = string.IsNullOrEmpty(tone) ? Detail : tone;
            row[FormatColumn] = string.IsNullOrEmpty(format) ? Money : format;
        }

        /// <summary>Tutar satırları: verisi olmayan kırmızı, olanı düz. Biçim N2.</summary>
        public static void PaintAmounts(DataTable table)
        {
            if (table == null)
                return;
            Ensure(table);
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted)
                    continue;
                Paint(row, IsZero(row) ? Empty : Detail, Money);
            }
        }

        public static bool IsZero(DataRow row)
        {
            if (row == null)
                return true;
            bool saw = false;
            foreach (DataColumn column in row.Table.Columns)
            {
                if (column.DataType != typeof(decimal))
                    continue;
                if (string.Equals(column.ColumnName, "SharePct", StringComparison.Ordinal))
                    continue;
                saw = true;
                if (BudgetDb.Dec(row[column]) != 0m)
                    return false;
            }
            return saw;
        }

        public static string FormatOfValueKind(string valueKind)
        {
            if (string.Equals(valueKind, BudgetReportValueKinds.Quantity, StringComparison.OrdinalIgnoreCase))
                return Qty;
            if (string.Equals(valueKind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(valueKind, BudgetReportValueKinds.Rate, StringComparison.OrdinalIgnoreCase))
                return Rate;
            if (string.Equals(valueKind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase))
                return Fx;
            return Money;
        }

        public static string Compare(decimal budget, decimal actual)
        {
            if (budget == 0m && actual == 0m)
                return Zero;
            if (budget == 0m)
                return Unbudgeted;
            if (actual > budget)
                return Over;
            if (actual < budget)
                return Under;
            return Detail;
        }
    }
}
