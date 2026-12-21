using System;
using System.Globalization;
using ClosedXML.Excel;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// ClosedXML 0.96 hücre okuma.
    /// Yedek politika: boş hücre, #...! hata hücresi ve çözülemeyen değer içe aktarmayı durdurmaz; metin boş, sayı 0, ay yok sayılır.
    /// Beklenmeyen okuma hatası aynı yedeğe düşer ve BudgetError.Log dosyasına yazılır.
    /// Günlük yazılamazsa hücre yedeği yine uygulanır.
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
            catch (Exception ex)
            {
                LogReadFailure("Text", ex);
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
            catch (Exception ex)
            {
                LogReadFailure("Code", ex);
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
            catch (Exception ex)
            {
                LogReadFailure("Number", ex);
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
            catch (Exception ex)
            {
                LogReadFailure("TryMonth", ex);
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

        public static bool DiffField(string field)
        {
            return field == "TD" || DigitField(field, 'D');
        }

        public static bool RateField(string field)
        {
            return field == "TO" || DigitField(field, 'P');
        }

        static void LogReadFailure(string method, Exception error)
        {
            BudgetErrorLog.TryWrite("ExcelCells." + method, error);
        }

        static bool DigitField(string field, char prefix)
        {
            if (string.IsNullOrEmpty(field) || field[0] != prefix || field.Length < 2)
                return false;
            for (int i = 1; i < field.Length; i++)
            {
                if (!char.IsDigit(field[i]))
                    return false;
            }
            return true;
        }

        public static void WriteMoney(IXLCell cell, object value)
        {
            string text = value == null || value == DBNull.Value ? string.Empty : Convert.ToString(value) ?? string.Empty;
            decimal number;
            if (decimal.TryParse(text, NumberStyles.Number, BudgetManagementConsts.Turkish, out number))
            {
                cell.Style.NumberFormat.Format = "#,##0.00";
                cell.Value = number;
                return;
            }
            if (text.Length > 0)
                cell.Value = text;
        }

        public static void WritePercent(IXLCell cell, object value)
        {
            string text = value == null || value == DBNull.Value ? string.Empty : (Convert.ToString(value) ?? string.Empty).Trim();
            if (text.Length == 0)
                return;
            if (text == "—")
            {
                cell.Style.NumberFormat.Format = "0.0%";
                cell.Value = 0m;
                return;
            }
            string clean = text.Replace("%", string.Empty).Replace("\u00A0", string.Empty).Trim();
            decimal points;
            if (!decimal.TryParse(clean, NumberStyles.Number, BudgetManagementConsts.Turkish, out points))
            {
                cell.Value = text;
                return;
            }
            cell.Style.NumberFormat.Format = "0.0%";
            cell.Value = points / 100m;
        }
    }
}
