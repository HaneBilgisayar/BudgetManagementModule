using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Aylık bütçe-fiili iskeleti. Sol kolon geçmiş yılın fiili, sağ kolon seçilen yılın fiilidir.
    /// </summary>
    public static class PriorYearActualEngine
    {
        public const string Menu = "Aylık Karşılaştırma Fiili (Geçmiş Yıl) Raporu";

        public static int PriorYear(int year)
        {
            return year > 0 ? year - 1 : 0;
        }

        public static string Title(int year, int priorYear, int month, string tabHeader, bool group)
        {
            return Title(year, priorYear, BudgetManagementConsts.MonthName(month), tabHeader, group);
        }

        public static string Title(int year, int priorYear, string period, string tabHeader, bool group)
        {
            string years = priorYear > 0
                ? year.ToString(CultureInfo.InvariantCulture) + " / " + priorYear.ToString(CultureInfo.InvariantCulture)
                : year.ToString(CultureInfo.InvariantCulture);
            string title = years + " " + Menu;
            if (!string.IsNullOrWhiteSpace(period))
                title += " — " + period.Trim();
            if (!group && !string.IsNullOrWhiteSpace(tabHeader))
                title += " · " + tabHeader.Trim();
            return title;
        }

        public sealed class Column
        {
            public string Field;
            public string Header;
            public bool Rate;
        }

        public sealed class Sheet
        {
            public DataTable Table = new DataTable();
            public readonly List<Column> Columns = new List<Column>();
            public string Error;
        }

        /// <summary>Ay kolonları ve yıl toplamı. Fark, seçilen yıl eksi karşılaştırma yılıdır.</summary>
        public static Sheet Build(BudgetReportRunResult current, BudgetReportRunResult compare, string shape, bool companySheet, string period, int[] picked, int year, int compareYear, ValueSelection choice, bool showDiff, bool showRate, bool hideQuiet)
        {
            Sheet sheet = new Sheet();
            if (current != null && !string.IsNullOrEmpty(current.Error))
                sheet.Error = current.Error;
            else if (compare != null && !string.IsNullOrEmpty(compare.Error))
                sheet.Error = compare.Error;

            choice = choice ?? ValueSelection.Reels();
            int[] columns = BudgetMonthWindow.Columns(period, picked);
            int[] window = BudgetMonthWindow.Total(period, picked);
            int end = window.Length == 0 ? 0 : window[window.Length - 1];

            DataTable table = new DataTable();
            table.Columns.Add("GroupCode");
            table.Columns.Add("DetailCode");
            table.Columns.Add("Label");
            table.Columns.Add("Look");
            table.Columns.Add("Fill");
            table.Columns.Add("Bold", typeof(bool));
            table.Columns.Add("Kind");
            sheet.Columns.Add(new Column { Field = "GroupCode", Header = "Grup Kodu" });
            string shapeName = MonthlyBudgetActualEngine.NormalizeShape(shape);
            if (shapeName == MonthlyBudgetActualEngine.ShapeCost)
                sheet.Columns.Add(new Column { Field = "DetailCode", Header = "Masraf Yeri" });
            else if (shapeName == MonthlyBudgetActualEngine.ShapeAccount)
                sheet.Columns.Add(new Column { Field = "DetailCode", Header = "Hesap Kodu" });
            sheet.Columns.Add(new Column { Field = "Label", Header = "Tanımlar" });

            foreach (int month in columns)
                AddBundle(table, sheet.Columns, "M" + month.ToString("00", CultureInfo.InvariantCulture), BudgetManagementConsts.MonthName(month), false, year, compareYear, choice, showDiff, showRate);
            AddBundle(table, sheet.Columns, "T", null, true, year, compareYear, choice, showDiff, showRate);

            List<string> leftOrder = new List<string>();
            List<string> rightOrder = new List<string>();
            Dictionary<string, MonthlyBudgetActualEngine.Line[]> left = LinesByMonth(current, shapeName, companySheet, end, leftOrder);
            Dictionary<string, MonthlyBudgetActualEngine.Line[]> right = LinesByMonth(compare, shapeName, companySheet, end, rightOrder);
            List<string> order = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Collect(order, seen, leftOrder);
            Collect(order, seen, rightOrder);

            foreach (string key in order)
            {
                left.TryGetValue(key, out MonthlyBudgetActualEngine.Line[] leftLine);
                right.TryGetValue(key, out MonthlyBudgetActualEngine.Line[] rightLine);
                MonthlyBudgetActualEngine.Line face = First(leftLine) ?? First(rightLine);
                if (face == null)
                    continue;
                DataRow row = table.NewRow();
                row["GroupCode"] = face.GroupCode ?? "";
                row["DetailCode"] = face.DetailCode ?? "";
                row["Label"] = face.Label ?? "";
                row["Look"] = face.Look ?? "";
                row["Fill"] = face.Fill ?? "";
                row["Bold"] = face.Bold;
                row["Kind"] = face.Kind ?? "";
                foreach (int month in columns)
                    WriteBundle(row, "M" + month.ToString("00", CultureInfo.InvariantCulture), At(leftLine, month), At(rightLine, month), false, choice, showDiff, showRate);
                WriteBundle(row, "T", At(leftLine, end), At(rightLine, end), true, choice, showDiff, showRate);
                table.Rows.Add(row);
            }

            if (hideQuiet)
                QuietRowFilter.Drop(table);
            sheet.Table = table;
            return sheet;
        }

        static void AddBundle(DataTable table, List<Column> columns, string prefix, string month, bool total, int year, int compareYear, ValueSelection choice, bool showDiff, bool showRate)
        {
            if (choice.SelBudget)
                AddAmount(table, columns, prefix + "SelBudget", ValueHeader(total, year, month, CompareColumnCaption.Budget), false);
            if (choice.SelReel)
                AddAmount(table, columns, prefix + "SelActual", ValueHeader(total, year, month, CompareColumnCaption.Fiili), false);
            if (choice.SelBudget && choice.SelReel)
            {
                if (showDiff)
                    AddAmount(table, columns, prefix + "SelDiff", GapHeader(total, year, month, CompareColumnCaption.Diff), false);
                if (showRate)
                    AddAmount(table, columns, prefix + "SelRate", GapHeader(total, year, month, CompareColumnCaption.Rate), true);
            }
            if (choice.CmpBudget)
                AddAmount(table, columns, prefix + "CmpBudget", ValueHeader(total, compareYear, month, CompareColumnCaption.Budget), false);
            if (choice.CmpReel)
                AddAmount(table, columns, prefix + "CmpActual", ValueHeader(total, compareYear, month, CompareColumnCaption.Fiili), false);
            if (choice.CmpBudget && choice.CmpReel)
            {
                if (showDiff)
                    AddAmount(table, columns, prefix + "CmpDiff", GapHeader(total, compareYear, month, CompareColumnCaption.Diff), false);
                if (showRate)
                    AddAmount(table, columns, prefix + "CmpRate", GapHeader(total, compareYear, month, CompareColumnCaption.Rate), true);
            }
            if (choice.CrossYear)
            {
                if (showDiff)
                    AddAmount(table, columns, prefix + "Diff", total ? CompareColumnCaption.Diff : CompareColumnCaption.MonthGap(month, CompareColumnCaption.Diff), false);
                if (showRate)
                    AddAmount(table, columns, prefix + "Rate", total ? CompareColumnCaption.Rate : CompareColumnCaption.MonthGap(month, CompareColumnCaption.Rate), true);
            }
        }

        static void AddAmount(DataTable table, List<Column> columns, string field, string header, bool rate)
        {
            table.Columns.Add(field, typeof(decimal));
            columns.Add(new Column { Field = field, Header = header, Rate = rate });
        }

        static string ValueHeader(bool total, int year, string month, string value)
        {
            return total ? CompareColumnCaption.Total(year, value) : CompareColumnCaption.Month(year, month, value);
        }

        static string GapHeader(bool total, int year, string month, string word)
        {
            return total ? CompareColumnCaption.YearGap(year, word) : CompareColumnCaption.Month(year, month, word);
        }

        static Dictionary<string, MonthlyBudgetActualEngine.Line[]> LinesByMonth(BudgetReportRunResult source, string shape, bool companySheet, int end, List<string> order)
        {
            Dictionary<string, MonthlyBudgetActualEngine.Line[]> map = new Dictionary<string, MonthlyBudgetActualEngine.Line[]>(StringComparer.OrdinalIgnoreCase);
            int last = end < 1 ? 12 : end;
            for (int month = 1; month <= last; month++)
            {
                IReadOnlyList<MonthlyBudgetActualEngine.Line> lines = MonthlyBudgetActualEngine.Compose(source, month, shape, companySheet, false);
                Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (MonthlyBudgetActualEngine.Line line in lines)
                {
                    string key = Key(line, seen);
                    if (!map.TryGetValue(key, out MonthlyBudgetActualEngine.Line[] slots))
                    {
                        slots = new MonthlyBudgetActualEngine.Line[13];
                        map[key] = slots;
                        order.Add(key);
                    }
                    slots[month] = line;
                }
            }
            return map;
        }

        static void Collect(List<string> order, HashSet<string> seen, List<string> keys)
        {
            foreach (string key in keys)
            {
                if (seen.Add(key))
                    order.Add(key);
            }
        }

        static string Key(MonthlyBudgetActualEngine.Line line, Dictionary<string, int> seen)
        {
            string key = (line.GroupCode ?? "") + "|" + (line.DetailCode ?? "") + "|" + (line.Label ?? "");
            seen.TryGetValue(key, out int count);
            seen[key] = count + 1;
            return count == 0 ? key : key + "|" + count.ToString(CultureInfo.InvariantCulture);
        }

        static MonthlyBudgetActualEngine.Line First(MonthlyBudgetActualEngine.Line[] slots)
        {
            if (slots == null)
                return null;
            for (int month = 1; month <= 12; month++)
            {
                if (slots[month] != null)
                    return slots[month];
            }
            return null;
        }

        static MonthlyBudgetActualEngine.Line At(MonthlyBudgetActualEngine.Line[] slots, int month)
        {
            if (slots == null || month < 1 || month > 12)
                return null;
            return slots[month];
        }

        static void WriteBundle(DataRow row, string prefix, MonthlyBudgetActualEngine.Line left, MonthlyBudgetActualEngine.Line right, bool total, ValueSelection choice, bool showDiff, bool showRate)
        {
            string kind = left?.Kind ?? right?.Kind ?? "";
            decimal selBudget = Round(Amount(left, total, false), kind);
            decimal selActual = Round(Amount(left, total, true), kind);
            decimal cmpBudget = Round(Amount(right, total, false), kind);
            decimal cmpActual = Round(Amount(right, total, true), kind);
            Put(row, prefix + "SelBudget", selBudget);
            Put(row, prefix + "SelActual", selActual);
            Put(row, prefix + "CmpBudget", cmpBudget);
            Put(row, prefix + "CmpActual", cmpActual);
            if (choice.SelBudget && choice.SelReel)
                WriteGap(row, prefix + "SelDiff", prefix + "SelRate", selActual, selBudget, showDiff, showRate);
            if (choice.CmpBudget && choice.CmpReel)
                WriteGap(row, prefix + "CmpDiff", prefix + "CmpRate", cmpActual, cmpBudget, showDiff, showRate);
            if (!choice.CrossYear)
                return;
            decimal basisLeft = choice.SelBudget ? selBudget : selActual;
            decimal basisRight = choice.CmpBudget ? cmpBudget : cmpActual;
            WriteGap(row, prefix + "Diff", prefix + "Rate", basisLeft, basisRight, showDiff, showRate);
        }

        static decimal Amount(MonthlyBudgetActualEngine.Line line, bool total, bool actual)
        {
            if (line == null)
                return 0m;
            decimal? value = total
                ? (actual ? line.PeriodActualValue : line.PeriodBudgetValue)
                : (actual ? line.MonthActualValue : line.MonthBudgetValue);
            return value ?? 0m;
        }

        static decimal Round(decimal value, string kind)
        {
            if (string.Equals(kind, BudgetReportValueKinds.Quantity, StringComparison.OrdinalIgnoreCase))
                return Math.Round(value, 0, MidpointRounding.AwayFromZero);
            if (string.Equals(kind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase))
                return Math.Round(value, 3, MidpointRounding.AwayFromZero);
            return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        static void Put(DataRow row, string field, decimal value)
        {
            if (row.Table.Columns.Contains(field))
                row[field] = value;
        }

        static void WriteGap(DataRow row, string diffField, string rateField, decimal current, decimal basis, bool showDiff, bool showRate)
        {
            if (showDiff)
                Put(row, diffField, Math.Round(current - basis, 2, MidpointRounding.AwayFromZero));
            if (showRate && row.Table.Columns.Contains(rateField))
                row[rateField] = basis == 0m ? (object)DBNull.Value : (current - basis) / basis;
        }

        /// <summary>
        /// Seçilen yıl satırının bütçe aylarını geçmiş yılın fiili aylarıyla değiştirir.
        /// Geçmiş yılda olup seçilen yılda olmayan satır, fiili sıfır olarak eklenir.
        /// </summary>
        public static void Overlay(BudgetReportRunResult current, IReadOnlyList<BudgetReportResultRow> priorRows)
        {
            if (current == null)
                return;
            Dictionary<string, Queue<BudgetReportResultRow>> waiting = new Dictionary<string, Queue<BudgetReportResultRow>>(StringComparer.OrdinalIgnoreCase);
            if (priorRows != null)
            {
                foreach (BudgetReportResultRow row in priorRows)
                {
                    string key = row.LineCode ?? "";
                    if (!waiting.TryGetValue(key, out Queue<BudgetReportResultRow> queue))
                    {
                        queue = new Queue<BudgetReportResultRow>();
                        waiting[key] = queue;
                    }
                    queue.Enqueue(row);
                }
            }

            HashSet<BudgetReportResultRow> used = new HashSet<BudgetReportResultRow>();
            foreach (BudgetReportResultRow row in current.Rows)
            {
                string key = row.LineCode ?? "";
                if (waiting.TryGetValue(key, out Queue<BudgetReportResultRow> queue) && queue.Count > 0)
                {
                    BudgetReportResultRow prior = queue.Dequeue();
                    used.Add(prior);
                    CopyActualOntoBudget(row, prior);
                }
                else
                    ClearBudget(row);
            }

            if (priorRows == null)
                return;
            foreach (BudgetReportResultRow prior in priorRows)
            {
                if (used.Contains(prior))
                    continue;
                BudgetReportResultRow extra = PriorOnly(prior);
                int at = LastSameGroup(current.Rows, extra);
                if (at < 0)
                    current.Rows.Add(extra);
                else
                    current.Rows.Insert(at + 1, extra);
            }
        }

        static void CopyActualOntoBudget(BudgetReportResultRow target, BudgetReportResultRow prior)
        {
            for (int month = 1; month <= 12; month++)
                target.Months[month] = prior.ActualMonths[month];
            target.YearValue = prior.ActualYear;
        }

        static void ClearBudget(BudgetReportResultRow row)
        {
            for (int month = 1; month <= 12; month++)
                row.Months[month] = 0m;
            row.YearValue = 0m;
        }

        static BudgetReportResultRow PriorOnly(BudgetReportResultRow source)
        {
            BudgetReportResultRow row = new BudgetReportResultRow
            {
                Marker = source.Marker,
                Sira = source.Sira,
                LineCode = source.LineCode,
                Label = source.Label,
                Account = source.Account,
                CostCenter = source.CostCenter,
                MainGroupCode = source.MainGroupCode,
                MainGroupName = source.MainGroupName,
                Section = source.Section,
                IncludeInTotal = source.IncludeInTotal,
                ValueKind = source.ValueKind,
                YearRule = source.YearRule,
                Formula = source.Formula,
                LineKind = source.LineKind,
                ExpandMode = source.ExpandMode,
                SharePct = source.SharePct,
                Tone = source.Tone,
                YearValue = source.ActualYear,
                ActualYear = 0m
            };
            for (int month = 1; month <= 12; month++)
            {
                row.Months[month] = source.ActualMonths[month];
                row.ActualMonths[month] = 0m;
            }
            return row;
        }

        static int LastSameGroup(IReadOnlyList<BudgetReportResultRow> rows, BudgetReportResultRow extra)
        {
            string group = extra.MainGroupCode ?? "";
            string section = extra.Section ?? "";
            int last = -1;
            for (int index = 0; index < rows.Count; index++)
            {
                BudgetReportResultRow row = rows[index];
                if (string.Equals(row.MainGroupCode ?? "", group, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(row.Section ?? "", section, StringComparison.OrdinalIgnoreCase))
                    last = index;
            }
            return last;
        }
    }
}
