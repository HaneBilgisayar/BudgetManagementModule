using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe Raporu seçenekleri okunmuş satırı yeniden okumaz.
    /// Kolon, toplam penceresi ve sıfır detay süzmesi burada kurulur.
    /// </summary>
    public static class BudgetReportOptionGrid
    {
        static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
        public static readonly string[] MonthNames =
        {
            "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };

        public static DataTable Build(IList<BudgetReportResultRow> rows, BudgetReportOptionState state)
        {
            DataTable table = CreateTable();
            if (rows == null || state == null)
                return table;

            int[] window = Window(state);
            bool blankWindow = window.Length == 0;
            foreach (BudgetReportResultRow source in rows)
            {
                if (!BudgetReportEngine.ShowsOnGrid(source, state.ShowCostCenter))
                    continue;
                if ((state.HideQuietRows || state.HideUnbudgeted) && !IsStructural(source) && !HasShownBalance(source, state, window))
                    continue;
                if (state.OnlyDifferences && !KeepsEmptyGroup(source) && !IsStructural(source) && !SidesDiffer(source))
                    continue;

                bool structural = IsStructural(source);
                decimal budgetTotal = blankWindow ? 0m : WindowValue(source.Months, source.YearValue, source, window);
                decimal actualTotal = blankWindow ? 0m : WindowValue(source.ActualMonths, source.ActualYear, source, window);
                DataRow row = table.NewRow();
                row["Sira"] = source.Sira;
                row["GroupCode"] = string.IsNullOrEmpty(source.MainGroupCode) ? (object)DBNull.Value : source.MainGroupCode;
                row["LineCode"] = source.LineCode;
                row["Label"] = source.Label;
                row["Account"] = string.IsNullOrEmpty(source.Account) ? (object)DBNull.Value : source.Account;
                row["CostCenter"] = string.IsNullOrEmpty(source.CostCenter) ? (object)DBNull.Value : source.CostCenter;
                for (int month = 1; month <= 12; month++)
                {
                    if (structural)
                    {
                        row["M" + month] = DBNull.Value;
                        row["A" + month] = DBNull.Value;
                        row["D" + month] = DBNull.Value;
                        row["S" + month] = DBNull.Value;
                        continue;
                    }
                    row["M" + month] = source.Months[month];
                    row["A" + month] = state.HasActual ? (object)source.ActualMonths[month] : DBNull.Value;
                    row["D" + month] = Difference(source.Months[month], source.ActualMonths[month], state.HasActual);
                    row["S" + month] = (object)Sapma(source.Months[month], source.ActualMonths[month], state.HasActual) ?? DBNull.Value;
                }
                if (structural || blankWindow)
                {
                    row["Total"] = DBNull.Value;
                    row["ActualTotal"] = DBNull.Value;
                    row["DiffTotal"] = DBNull.Value;
                    row["SapmaTotal"] = DBNull.Value;
                }
                else
                {
                    row["Total"] = budgetTotal;
                    row["ActualTotal"] = state.HasActual ? (object)actualTotal : DBNull.Value;
                    row["DiffTotal"] = Difference(budgetTotal, actualTotal, state.HasActual);
                    row["SapmaTotal"] = (object)Sapma(budgetTotal, actualTotal, state.HasActual) ?? DBNull.Value;
                }

                string group = string.IsNullOrEmpty(source.Account) && string.IsNullOrEmpty(source.CostCenter)
                    ? source.MainGroupCode
                    : null;
                string tone;
                bool follow = string.Equals(source.Tone, BudgetGridTone.SameAs24, StringComparison.Ordinal);
                if (string.Equals(source.Tone, BudgetGridTone.Plain, StringComparison.Ordinal))
                    tone = BudgetGridTone.Plain;
                else if (follow && source.Sira != 24)
                    tone = BudgetGridTone.SameAs24;
                else
                {
                    tone = ReportSectionPaint.Classify(source.LineCode, source.LineKind, source.Label, source.ValueKind, group) ?? BudgetReportEngine.RowTone(source);
                    if (state.HasActual
                        && !blankWindow
                        && string.Equals(source.LineKind, BudgetReportLineKinds.Detail, StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(source.LineCode, "AMORTISMAN", StringComparison.OrdinalIgnoreCase)
                        && !ReportSectionPaint.KeepsFamilyColor(source.LineCode, group))
                    {
                        string overlay = ReportSectionPaint.Overlay(budgetTotal, actualTotal);
                        if (overlay != null)
                            tone = overlay;
                    }
                }
                BudgetGridTone.Paint(row, tone, FormatOf(source));
                row["Grup"] = GroupName(source);
                table.Rows.Add(row);
            }
            PaintLikeRow24(table);
            return table;
        }

        static void PaintLikeRow24(DataTable table)
        {
            if (table == null || !table.Columns.Contains("Sira") || !table.Columns.Contains(BudgetGridTone.ToneColumn))
                return;
            string sample = "";
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted || SiraOf(row) != 24)
                    continue;
                string tone = BudgetDb.Str(row[BudgetGridTone.ToneColumn]);
                if (tone.Length > 0 && !string.Equals(tone, BudgetGridTone.SameAs24, StringComparison.Ordinal))
                    sample = tone;
            }
            if (sample.Length == 0)
                return;
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted)
                    continue;
                if (string.Equals(BudgetDb.Str(row[BudgetGridTone.ToneColumn]), BudgetGridTone.SameAs24, StringComparison.Ordinal))
                    row[BudgetGridTone.ToneColumn] = sample;
            }
        }

        static int SiraOf(DataRow row)
        {
            return row == null || row.IsNull("Sira") ? 0 : Convert.ToInt32(row["Sira"]);
        }

        public static int[] ShownMonths(BudgetReportOptionState state)
        {
            if (state == null)
                return new int[0];
            return BudgetMonthWindow.Columns(state.Period, Picked(state));
        }

        public static int[] Window(BudgetReportOptionState state)
        {
            if (state == null)
                return Enumerable.Range(1, 12).ToArray();
            return BudgetMonthWindow.Total(state.Period, Picked(state));
        }

        public static string Caption(string field, int valueMode, string period)
        {
            return Caption(field, valueMode, period, "Bütçe", "Fiili");
        }

        public static string Caption(string field, int valueMode, string period, string budgetWord, string actualWord)
        {
            int month;
            bool paired = valueMode == 1;
            bool yearly = IsYearly(period);
            string budgetName = string.IsNullOrWhiteSpace(budgetWord) ? "Bütçe" : budgetWord;
            string actualName = string.IsNullOrWhiteSpace(actualWord) ? "Fiili" : actualWord;
            if (TryMonth(field, 'M', out month))
                return paired ? MonthNames[month] + " " + budgetName : MonthNames[month];
            if (TryMonth(field, 'A', out month))
                return MonthNames[month] + " " + actualName;
            if (TryMonth(field, 'D', out month))
                return MonthNames[month] + " Fark";
            if (TryMonth(field, 'S', out month))
                return MonthNames[month] + " Sapma";
            if (field == "Total")
                return paired ? "Toplam " + budgetName : "Toplam";
            if (field == "ActualTotal")
                return paired || yearly ? "Toplam " + actualName : "Toplam " + actualName;
            if (field == "DiffTotal")
                return "Toplam Fark";
            if (field == "SapmaTotal")
                return "Toplam Sapma";
            if (field == "Sira")
                return "Sıra";
            if (field == "GroupCode")
                return "Ana Grup";
            if (field == "Label")
                return "Kalem";
            return field ?? string.Empty;
        }

        public static string HeaderRole(string field, int valueMode)
        {
            if (valueMode == 2)
                return "plain";
            if (valueMode == 3)
                return TryMonth(field, 'A', out _) || field == "ActualTotal" ? "actual" : "plain";
            if (TryMonth(field, 'M', out _) || field == "Total")
                return "budget";
            if (TryMonth(field, 'A', out _) || field == "ActualTotal")
                return "actual";
            if (TryMonth(field, 'D', out _) || field == "DiffTotal")
                return "diff";
            if (TryMonth(field, 'S', out _) || field == "SapmaTotal")
                return "rate";
            return "plain";
        }

        public static string HeaderColor(string role)
        {
            if (role == "budget")
                return "#FDE047";
            if (role == "actual")
                return "#86EFAC";
            if (role == "diff")
                return "#FDBA74";
            if (role == "rate")
                return "#C4B5FD";
            return "#E2E8F0";
        }

        public static bool TryMonth(string field, char prefix, out int month)
        {
            month = 0;
            if (string.IsNullOrEmpty(field) || field.Length < 2 || field.Length > 3 || field[0] != prefix)
                return false;
            return int.TryParse(field.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out month)
                && month >= 1 && month <= 12;
        }

        static DataTable CreateTable()
        {
            DataTable table = new DataTable("BudgetReportResult");
            table.Columns.Add("Sira", typeof(int));
            table.Columns.Add("GroupCode", typeof(string));
            table.Columns.Add("LineCode", typeof(string));
            table.Columns.Add("Label", typeof(string));
            table.Columns.Add("Account", typeof(string));
            table.Columns.Add("CostCenter", typeof(string));
            for (int month = 1; month <= 12; month++)
            {
                table.Columns.Add("M" + month, typeof(decimal));
                table.Columns.Add("A" + month, typeof(decimal));
                table.Columns.Add("D" + month, typeof(decimal));
                table.Columns.Add("S" + month, typeof(string));
            }
            table.Columns.Add("Total", typeof(decimal));
            table.Columns.Add("ActualTotal", typeof(decimal));
            table.Columns.Add("DiffTotal", typeof(decimal));
            table.Columns.Add("SapmaTotal", typeof(string));
            table.Columns.Add("Grup", typeof(string));
            BudgetGridTone.Ensure(table);
            return table;
        }

        static int[] Picked(BudgetReportOptionState state)
        {
            if (state.MonthSelected == null)
                return Enumerable.Range(1, 12).ToArray();
            return BudgetMonthWindow.FromFlags(state.MonthSelected);
        }

        static bool IsYearly(string period)
        {
            return BudgetMonthWindow.IsYearly(period);
        }

        /// <summary>
        /// Bakiyeli süzmesi seçilen veri değerine bakar.
        /// Bütçe yalnız bütçe tutarını, fiili yalnız fiili tutarını, ikisi birlikteyse iki tarafı da sayar.
        /// </summary>
        static bool HasShownBalance(BudgetReportResultRow row, BudgetReportOptionState state, int[] window)
        {
            if (row == null)
                return false;
            int mode = state == null ? 1 : state.ValueMode;
            bool budget = mode != 3;
            bool actual = mode != 2;
            if (mode != 1 && mode != 2 && mode != 3)
            {
                budget = true;
                actual = true;
            }
            if (budget && SideHasAmount(row.Months, row.YearValue, window))
                return true;
            if (actual && SideHasAmount(row.ActualMonths, row.ActualYear, window))
                return true;
            return false;
        }

        static bool SideHasAmount(decimal[] months, decimal year, int[] window)
        {
            bool full = window == null || window.Length >= 12;
            if (full && year != 0m)
                return true;
            if (months == null)
                return false;
            if (full)
            {
                for (int month = 1; month <= 12 && month < months.Length; month++)
                {
                    if (months[month] != 0m)
                        return true;
                }
                return false;
            }
            foreach (int month in window)
            {
                if (month >= 1 && month < months.Length && months[month] != 0m)
                    return true;
            }
            return false;
        }

        static bool SidesDiffer(BudgetReportResultRow row)
        {
            if (row == null)
                return false;
            if (row.YearValue != row.ActualYear)
                return true;
            if (row.Months == null || row.ActualMonths == null)
                return false;
            int count = Math.Min(row.Months.Length, row.ActualMonths.Length);
            for (int month = 1; month < count; month++)
            {
                if (row.Months[month] != row.ActualMonths[month])
                    return true;
            }
            return false;
        }

        /// <summary>GL, GD ve GÇ grup satırı. Farklı satırlar süzmesinde kalır.</summary>
        static bool KeepsEmptyGroup(BudgetReportResultRow row)
        {
            string code = row?.LineCode ?? "";
            return code.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GD:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("G:", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsStructural(BudgetReportResultRow row)
        {
            if (row == null)
                return false;
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase))
                return true;
            return string.IsNullOrWhiteSpace(row.Label);
        }

        static decimal WindowValue(decimal[] months, decimal storedYear, BudgetReportResultRow row, int[] window)
        {
            if (window == null || window.Length >= 12)
                return storedYear;
            if (IsAverage(row))
            {
                decimal sum = 0m;
                int count = 0;
                foreach (int month in window)
                {
                    if (months[month] == 0m)
                        continue;
                    sum += months[month];
                    count++;
                }
                return count == 0 ? 0m : sum / count;
            }
            decimal total = 0m;
            foreach (int month in window)
                total += months[month];
            return total;
        }

        static bool IsAverage(BudgetReportResultRow row)
        {
            if (string.Equals(row.YearRule, BudgetReportYearRules.AverageNonZero, StringComparison.OrdinalIgnoreCase))
                return true;
            return string.Equals(row.ValueKind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ValueKind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ValueKind, BudgetReportValueKinds.PerKg, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ValueKind, BudgetReportValueKinds.Rate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ValueKind, BudgetReportValueKinds.Share, StringComparison.OrdinalIgnoreCase);
        }

        static object Difference(decimal budget, decimal actual, bool hasActual)
        {
            if (!hasActual)
                return DBNull.Value;
            return actual - budget;
        }

        public static string GroupName(BudgetReportResultRow row)
        {
            if (row == null)
                return string.Empty;
            bool header = string.Equals(row.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase);
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Total, StringComparison.OrdinalIgnoreCase))
                return "Toplam";
            if (string.Equals(row.Section, BudgetReportSections.Gelir, StringComparison.OrdinalIgnoreCase))
                return header ? "GelirBaslik" : "Gelir";
            if (string.Equals(row.Section, BudgetReportSections.Gider, StringComparison.OrdinalIgnoreCase))
                return header ? "GiderBaslik" : "Gider";
            if (string.Equals(row.Section, BudgetReportSections.Sonuc, StringComparison.OrdinalIgnoreCase))
                return "Sonuc";
            if (string.Equals(row.Section, BudgetReportSections.Tonaj, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.Section, BudgetReportSections.Kur, StringComparison.OrdinalIgnoreCase))
                return "Ust";
            return header ? "Baslik" : string.Empty;
        }

        static string Sapma(decimal budget, decimal actual, bool hasActual)
        {
            if (!hasActual)
                return null;
            if (budget == 0m)
                return "—";
            return ((actual - budget) / budget).ToString("P1", Turkish);
        }

        static string FormatOf(BudgetReportResultRow row)
        {
            if (string.Equals(row.ValueKind, BudgetReportValueKinds.Quantity, StringComparison.OrdinalIgnoreCase))
                return "N0";
            if (string.Equals(row.ValueKind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase))
                return BudgetGridTone.Fx;
            if (string.Equals(row.ValueKind, BudgetReportValueKinds.Rate, StringComparison.OrdinalIgnoreCase))
                return BudgetGridTone.Percent;
            if (string.Equals(row.ValueKind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ValueKind, BudgetReportValueKinds.PerKg, StringComparison.OrdinalIgnoreCase))
                return "N2";
            return BudgetGridTone.Money;
        }
    }

    public sealed class BudgetReportOptionState
    {
        public int ValueMode { get; set; } = 1;
        public bool HideUnbudgeted { get; set; }
        public bool HideQuietRows { get; set; }
        public string Period { get; set; } = "Aylık";
        public bool[] MonthSelected { get; set; }
        public bool HasActual { get; set; }
        public bool ShowCostCenter { get; set; }
        public bool OnlyDifferences { get; set; }
    }
}
