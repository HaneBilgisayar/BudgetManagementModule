using System;
using System.Globalization;
using ClosedXML.Excel;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// ClosedXML 0.96 ile güvenli hücre okuma (Blank/Error veri tipi bu sürümde yoktur; hatalı hücre boş sayılır).
    /// </summary>
    internal static class ExcelCells
    {
        public static string Text(IXLCell cell)
        {
            try
            {
                if (cell == null || cell.IsEmpty())
                    return string.Empty;
                string value = (cell.GetString() ?? string.Empty).Trim();
                return value.StartsWith("#", StringComparison.Ordinal) && value.EndsWith("!", StringComparison.Ordinal) ? string.Empty : value;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string Code(IXLCell cell)
        {
            try
            {
                if (cell != null && !cell.IsEmpty() && cell.DataType == XLDataType.Number && cell.TryGetValue(out double number) && number >= 0)
                {
                    double rounded = Math.Round(number);
                    if (Math.Abs(number - rounded) < 0.0000001)
                        return ((long)rounded).ToString(CultureInfo.InvariantCulture);
                }
            }
            catch
            {
            }
            return Text(cell);
        }

        public static decimal Number(IXLCell cell)
        {
            try
            {
                if (cell == null || cell.IsEmpty())
                    return 0m;
                if (cell.DataType == XLDataType.Number && cell.TryGetValue(out double number))
                    return (decimal)number;
            }
            catch
            {
            }

            string text = Text(cell);
            if (text.Length == 0 || text.IndexOf("REF", StringComparison.OrdinalIgnoreCase) >= 0)
                return 0m;
            if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed)
                || decimal.TryParse(text, NumberStyles.Any, BudgetManagementConsts.Turkish, out parsed))
                return parsed;
            return 0m;
        }

        public static bool TryMonth(IXLCell cell, out DateTime date)
        {
            date = default(DateTime);
            try
            {
                if (cell == null || cell.IsEmpty())
                    return false;
                if (cell.DataType == XLDataType.DateTime)
                {
                    date = cell.GetDateTime().Date;
                    return date.Year >= 2000 && date.Year <= 2100;
                }
                if (cell.DataType == XLDataType.Number && cell.TryGetValue(out double serial) && serial > 30000 && serial < 80000)
                {
                    date = DateTime.FromOADate(serial).Date;
                    return true;
                }
            }
            catch
            {
                return false;
            }

            string text = Text(cell);
            if (text.Length == 0 || text.IndexOf("TOP", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            if (DateTime.TryParse(text, BudgetManagementConsts.Turkish, DateTimeStyles.None, out date) && date.Year >= 2000 && date.Year <= 2100)
                return true;
            return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) && date.Year >= 2000 && date.Year <= 2100;
        }

        /// <summary>Türkçe büyük harf, Türkçe harfler ASCII karşılığına çevrilir (başlık eşleme için).</summary>
        public static string Key(string value)
        {
            string upper = (value ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish);
            return upper.Replace('İ', 'I').Replace('Ş', 'S').Replace('Ğ', 'G').Replace('Ü', 'U').Replace('Ö', 'O').Replace('Ç', 'C');
        }

        /// <summary>Türkçe büyük harf ve tek boşluk (cari adı eşleme için).</summary>
        public static string Normalize(string value)
        {
            return string.Join(" ", (value ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish).Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        public static string SqlText(string value)
        {
            return "N'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }
    }
}
