using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetDetailEngine
    {
        static List<Column> ColumnsOf(string shape, Options options, int[] columns)
        {
            List<Column> list = new List<Column>();
            if (shape != ShapeGroup)
                list.Add(new Column { Field = "Marker", Caption = "Satır", Width = 120, Frozen = true });
            list.Add(new Column { Field = "Code", Caption = "Kod", Width = 120, Frozen = true });
            list.Add(new Column { Field = "Name", Caption = "Kalem", Width = 240, Frozen = true });
            if (shape == ShapeAccount)
                list.Add(new Column { Field = "Account", Caption = "Hesap", Width = 120, Frozen = true });
            bool both = options.ValueMode == ViewBoth;
            string side = options.ValueMode == ViewBudget ? "Bütçe" : "Fiili";
            if (columns.Length == 0)
            {
                AddValueColumns(list, "Total", "Toplam", both, side);
                return list;
            }
            foreach (int month in columns)
            {
                string name = MonthNames[month];
                if (both)
                    AddValueColumns(list, "M" + month.ToString(CultureInfo.InvariantCulture), name, true, side);
                else
                    list.Add(new Column
                    {
                        Field = "M" + month.ToString(CultureInfo.InvariantCulture),
                        Caption = name + "\n" + side,
                        Width = 110,
                        Amount = true
                    });
            }
            AddValueColumns(list, "Total", "Toplam", both, side);
            return list;
        }

        static void AddValueColumns(List<Column> list, string field, string caption, bool both, string side)
        {
            if (!both)
            {
                list.Add(new Column { Field = field, Caption = caption + "\n" + side, Width = 120, Amount = true });
                return;
            }
            string suffix = field == "Total" ? "" : field.Substring(1);
            string budgetField = field == "Total" ? "Total" : "M" + suffix;
            string actualField = field == "Total" ? "ActualTotal" : "A" + suffix;
            string diffField = field == "Total" ? "DiffTotal" : "D" + suffix;
            string rateField = field == "Total" ? "SapmaPct" : "S" + suffix + "Pct";
            list.Add(new Column { Field = budgetField, Caption = caption + "\nBütçe", Width = 120, Amount = true });
            list.Add(new Column { Field = actualField, Caption = caption + "\nFiili", Width = 120, Amount = true });
            list.Add(new Column { Field = diffField, Caption = caption + "\nFark", Width = 110, Amount = true });
            list.Add(new Column { Field = rateField, Caption = caption + "\nSapma", Width = 90, Amount = true, Sapma = true });
        }

        static DataTable Grid(List<Line> lines, List<Column> columns, Options options, int[] months, int[] window)
        {
            DataTable table = new DataTable("BudgetDetail");
            foreach (Column column in columns)
            {
                Type type = column.Amount ? typeof(decimal) : typeof(string);
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field, type);
            }
            BudgetGridTone.Ensure(table);
            bool both = options.ValueMode == ViewBoth;
            bool actualSide = options.ValueMode != ViewBudget;
            LineMath math = new LineMath(lines);
            foreach (Line line in lines)
            {
                DataRow row = table.NewRow();
                if (table.Columns.Contains("Marker"))
                    row["Marker"] = line.Marker;
                if (table.Columns.Contains("Code"))
                    row["Code"] = line.Code.Length > 0 ? line.Code : Short(line);
                if (table.Columns.Contains("Name"))
                    row["Name"] = line.Label;
                if (table.Columns.Contains("Account"))
                    row["Account"] = line.Account;
                if (line.Kind != "Header")
                {
                    foreach (int month in months)
                        WriteMonth(row, line, lines, month, both, actualSide, math);
                    WriteTotal(row, line, lines, window, both, actualSide, math);
                }
                string tone = ReportSectionPaint.Classify(line.LineCode, line.Kind, line.Label, line.Format);
                if (string.IsNullOrEmpty(tone))
                    tone = HasAmount(line.Budget) || HasAmount(line.Actual) ? BudgetGridTone.Detail : BudgetGridTone.Empty;
                BudgetGridTone.Paint(row, tone, FormatOf(line.Format));
                table.Rows.Add(row);
            }
            return table;
        }

        static void WriteMonth(DataRow row, Line line, List<Line> lines, int month, bool both, bool actualSide, LineMath math)
        {
            int[] one = { month };
            if (!both)
            {
                row["M" + month.ToString(CultureInfo.InvariantCulture)] = Cell(lines, line, one, actualSide, math);
                return;
            }
            string suffix = month.ToString(CultureInfo.InvariantCulture);
            decimal budget = Cell(lines, line, one, false, math);
            decimal actual = Cell(lines, line, one, true, math);
            row["M" + suffix] = budget;
            row["A" + suffix] = actual;
            row["D" + suffix] = actual - budget;
            if (budget == 0m)
                row["S" + suffix + "Pct"] = DBNull.Value;
            else
                row["S" + suffix + "Pct"] = (actual - budget) / budget * 100m;
        }

        static void WriteTotal(DataRow row, Line line, List<Line> lines, int[] window, bool both, bool actualSide, LineMath math)
        {
            if (!both)
            {
                row["Total"] = Cell(lines, line, window, actualSide, math);
                return;
            }
            decimal budget = Cell(lines, line, window, false, math);
            decimal actual = Cell(lines, line, window, true, math);
            row["Total"] = budget;
            row["ActualTotal"] = actual;
            row["DiffTotal"] = actual - budget;
            if (budget == 0m)
                row["SapmaPct"] = DBNull.Value;
            else
                row["SapmaPct"] = (actual - budget) / budget * 100m;
        }

        sealed class LineMath
        {
            public readonly Dictionary<string, Line> ByCode;
            public readonly List<BudgetReportFormulas.Slot> Slots;

            public LineMath(List<Line> lines)
            {
                ByCode = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
                Slots = new List<BudgetReportFormulas.Slot>();
                if (lines == null)
                    return;
                foreach (Line item in lines)
                {
                    if (!string.IsNullOrEmpty(item.LineCode) && !ByCode.ContainsKey(item.LineCode))
                        ByCode[item.LineCode] = item;
                    Slots.Add(new BudgetReportFormulas.Slot
                    {
                        LineCode = item.LineCode,
                        Code = FormulaToken(item),
                        Kind = item.Kind,
                        Format = item.Format,
                        Budget = item.Budget,
                        Actual = item.Actual
                    });
                }
            }

            public Line Find(string lineCode)
            {
                if (string.IsNullOrEmpty(lineCode))
                    return null;
                Line line;
                return ByCode.TryGetValue(lineCode, out line) ? line : null;
            }
        }

        static decimal Cell(List<Line> lines, Line line, int[] window, bool actual, LineMath math)
        {
            if (BudgetReportFormulas.Text(line.LineCode).Length > 0)
            {
                if (window != null && window.Length == 1)
                {
                    decimal[] source = actual ? line.Actual : line.Budget;
                    int month = window[0];
                    if (source != null && month >= 1 && month < source.Length)
                        return source[month];
                }
                decimal year;
                if (math != null && BudgetReportFormulas.TryYear(math.Slots, line.LineCode, window, actual, out year))
                    return year;
            }
            switch (line.LineCode)
            {
                case "KUR":
                    return Average(line, window, actual);
                case "BRUT_KG":
                    return Div(Sum(math.Find("GELIR_TOP"), window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "SATIS_KG":
                    return Div(Sum(math.Find("GELIR_TOP"), window, actual) - SumCode(lines, BudgetManagementConsts.GroupGl13, window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "NET_KG":
                    return Div(Sum(math.Find("GELIR_TOP"), window, actual) - SumCode(lines, BudgetManagementConsts.GroupGl13, window, actual) - SumCode(lines, BudgetManagementConsts.GroupGd01, window, actual) - SumCode(lines, BudgetManagementConsts.GroupGd02, window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "FX_GELIR":
                    return Div(Cell(lines, math.Find("SATIS_KG") ?? line, window, actual, math), Average(math.Find("KUR"), window, actual));
                case "GIDER_KG":
                    return Div(Sum(math.Find("GIDER_TOP_ALT"), window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "AMORT_HARIC_KG":
                    return Div(Sum(math.Find("GIDER_TOP_ALT"), window, actual) - SumCode(lines, BudgetManagementConsts.AmortizationGroupCode, window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "EBITDA_KG":
                    return Div(Sum(math.Find("GIDER_TOP_ALT"), window, actual) - SumCode(lines, BudgetManagementConsts.AmortizationGroupCode, window, actual) - SumCode(lines, BudgetManagementConsts.FinanceGroupCode, window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "FX_GIDER_KG":
                    return Div(Cell(lines, math.Find("EBITDA_KG") ?? line, window, actual, math), Average(math.Find("KUR"), window, actual));
                case "EBITDA_EUR":
                    return Div(Sum(math.Find("EBITDA"), window, actual), Average(math.Find("KUR"), window, actual));
                case "EBITDA_PCT":
                    if (window != null && window.Length >= 12)
                    {
                        decimal[] year = actual ? line.Actual : line.Budget;
                        if (year != null && year.Length > 0)
                            return year[0];
                    }
                    return PercentOf(Sum(math.Find("EBITDA"), window, actual), Sum(math.Find("GELIR_TOP"), window, actual));
                default:
                    return Sum(line, window, actual);
            }
        }
    }
}
