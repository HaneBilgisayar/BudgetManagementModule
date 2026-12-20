using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class YearComparePM : BudgetPMBase
    {
        void Present()
        {
            if (UsesCoverShape() && _source != null && _source.Columns.Contains("BudgetThis"))
                _lines = ShapeResult(_source);
            else if (Kind == PriorActualService.Sales && _source != null)
                _lines = ShapeSales(_source);
            else if (_source != null)
                _lines = ShapeStacked(_source);
            else
                _lines = new DataTable();
            if (_policy != null && _policy.HideQuietRows)
                QuietRowFilter.Drop(_lines);
            OnPropertyChanged(nameof(LineView));
            StatusText = ResultStatus();
            ApplyResultColumns();
            DressGrid("gridYearCompare");
            PlainHeaders();
            ScheduleColumns();
        }

        /// <summary>Izgara kolon tanımlarını veri bağlandıktan sonra kurar. İlk açılışta XAML kolonları tutarı boş bırakır.</summary>
        void ScheduleColumns()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>("gridYearCompare");
            if (grid == null)
                return;
            Action paint = () =>
            {
                ApplyResultColumns();
                DressGrid("gridYearCompare");
                PlainHeaders();
            };
            grid.Dispatcher.BeginInvoke(paint, DispatcherPriority.ApplicationIdle);
        }

        void PlainHeaders()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>("gridYearCompare");
            if (grid == null)
                return;
            foreach (GridColumn column in grid.Columns)
            {
                column.HeaderTemplate = null;
                if (BudgetGridTone.IsChromeColumn(column.FieldName)
                    || string.Equals(column.FieldName, "LineKind", StringComparison.Ordinal))
                    column.Visible = false;
            }
            if (grid.View is TableView view && !ShowResultOptions)
                view.RowStyle = null;
        }

        string ResultStatus()
        {
            int compare = CompareYear > 0 ? CompareYear : Year - 1;
            string mark = _policy == null
                ? Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Reel, " + compare.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Reel"
                : _policy.Describe(_choice, Year, compare);
            if (Kind == YearCompareService.ExpensePlace || Kind == YearCompareService.CostCenter || Kind == YearCompareService.BudgetGroup || Kind == YearCompareService.Project)
            {
                string face = Kind == YearCompareService.CostCenter ? "masraf yeri" : Kind == YearCompareService.BudgetGroup ? "bütçe grup" : Kind == YearCompareService.Project ? "proje" : "gider yeri";
                return Text(mark + " · " + face);
            }
            if (Kind == YearCompareService.Income)
                return Text(mark + " · satış gelir");
            if (Kind == YearCompareService.SalesTonnage)
                return Text(mark + " · satış tonaj");
            if (!ShowResultOptions)
                return Kind >= YearCompareService.ExpensePlace
                    ? Text(mark + " · bütçe kayıtları")
                    : Text(mark + " · fiili küme. Küme yoksa hücre boştur.");
            string span = _period == "Yıllık" ? "yıllık" : _period == "Dönemsel" ? "dönemsel" : "aylık";
            string sheet = Kind == YearCompareService.CoverReport ? "kapak raporu" : "bütçe / fiili";
            return Text(mark + " · " + span + " · " + sheet);
        }

        DataTable ShapeResult(DataTable source)
        {
            _pivotColumns.Clear();
            if (_period != "Yıllık")
                return ShapePivot(source);
            DataTable view = new DataTable("YearCompareResult");
            view.Columns.Add("Sira", typeof(int));
            view.Columns.Add("Month", typeof(int));
            view.Columns.Add("MonthName", typeof(string));
            view.Columns.Add("Code", typeof(string));
            view.Columns.Add("Name", typeof(string));
            view.Columns.Add("Detail", typeof(string));
            if (source.Columns.Contains(BudgetGridTone.ToneColumn))
                view.Columns.Add(BudgetGridTone.ToneColumn, typeof(string));
            if (source.Columns.Contains("LineKind"))
                view.Columns.Add("LineKind", typeof(string));
            foreach (string name in new[] { "SelBudget", "SelActual", "SelDiff", "SelRate", "CmpBudget", "CmpActual", "CmpDiff", "CmpRate", "Diff", "Rate" })
                view.Columns.Add(name, typeof(decimal));
            bool yearly = _period == "Yıllık";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in source.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                if (!yearly && (month < 1 || month > 12))
                    continue;
                string key = yearly
                    ? BudgetDb.Str(row["Code"]) + "|" + BudgetDb.Str(row["Detail"])
                    : month.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + BudgetDb.Str(row["Code"]) + "|" + BudgetDb.Str(row["Detail"]);
                if (!seen.Add(key))
                    continue;
                decimal selBudget = BudgetDb.Dec(row[yearly ? "YearBudget" : "BudgetThis"]);
                decimal selActual = BudgetDb.Dec(row[yearly ? "YearActual" : "ActualThis"]);
                decimal cmpBudget = BudgetDb.Dec(row[yearly ? "YearBudgetPrior" : "BudgetPrior"]);
                decimal cmpActual = BudgetDb.Dec(row[yearly ? "YearPrior" : "ActualPrior"]);
                DataRow target = view.NewRow();
                target["Sira"] = BudgetDb.Int(row["Sira"]);
                target["Month"] = yearly ? 0 : month;
                target["MonthName"] = yearly ? "" : row["MonthName"];
                target["Code"] = ShownCode(row);
                target["Name"] = row["Name"];
                target["Detail"] = row["Detail"];
                CopyTone(row, target);
                CopyLineKind(row, target);
                target["SelBudget"] = selBudget;
                target["SelActual"] = selActual;
                target["CmpBudget"] = cmpBudget;
                target["CmpActual"] = cmpActual;
                WriteChosen(target, string.Empty, string.Empty, selBudget, selActual, cmpBudget, cmpActual);
                view.Rows.Add(target);
            }
            view.DefaultView.Sort = "Sira, Code";
            return view;
        }

        static string ShownCode(DataRow row)
        {
            if (row.Table.Columns.Contains("DisplayCode"))
                return BudgetDb.Str(row["DisplayCode"]);
            return BudgetDb.Str(row["Code"]);
        }

        DataTable ShapePivot(DataTable source)
        {
            int[] months = ColumnMonths();
            DataTable view = new DataTable("YearCompareResult");
            view.Columns.Add("Sira", typeof(int));
            view.Columns.Add("Code", typeof(string));
            view.Columns.Add("Name", typeof(string));
            view.Columns.Add("Detail", typeof(string));
            if (source.Columns.Contains(BudgetGridTone.ToneColumn))
                view.Columns.Add(BudgetGridTone.ToneColumn, typeof(string));
            if (source.Columns.Contains("LineKind"))
                view.Columns.Add("LineKind", typeof(string));
            bool seasonal = _period == "Dönemsel";
            foreach (int month in months)
                AddMeasureFields(view, "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'), BudgetManagementConsts.MonthName(month), false);
            AddMeasureFields(view, "Pv", seasonal ? "Yıl Toplamı" : "Toplam", true);
            var lines = new Dictionary<string, PivotLine>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in source.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                string code = BudgetDb.Str(row["Code"]);
                string detail = BudgetDb.Str(row["Detail"]);
                string key = code + "|" + detail;
                PivotLine line;
                if (!lines.TryGetValue(key, out line))
                {
                    line = new PivotLine { Code = code, Name = BudgetDb.Str(row["Name"]), Detail = detail };
                    lines[key] = line;
                }
                int sira = BudgetDb.Int(row["Sira"]);
                if (line.Sira == 0 && sira > 0)
                    line.Sira = sira;
                string shown = ShownCode(row);
                if (line.Display.Length == 0 && shown.Length > 0)
                    line.Display = shown;
                if (line.Name.Length == 0)
                    line.Name = BudgetDb.Str(row["Name"]);
                if (line.Tone.Length == 0 && row.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                    line.Tone = BudgetDb.Str(row[BudgetGridTone.ToneColumn]);
                if (line.LineKind.Length == 0 && row.Table.Columns.Contains("LineKind"))
                    line.LineKind = BudgetDb.Str(row["LineKind"]);
                line.YearSelBudget = BudgetDb.Dec(row["YearBudget"]);
                line.YearSelActual = BudgetDb.Dec(row["YearActual"]);
                line.YearCmpBudget = BudgetDb.Dec(row["YearBudgetPrior"]);
                line.YearCmpActual = BudgetDb.Dec(row["YearPrior"]);
                if (month < 1 || month > 12)
                    continue;
                line.SelBudget[month] += BudgetDb.Dec(row["BudgetThis"]);
                line.SelActual[month] += BudgetDb.Dec(row["ActualThis"]);
                line.CmpBudget[month] += BudgetDb.Dec(row["BudgetPrior"]);
                line.CmpActual[month] += BudgetDb.Dec(row["ActualPrior"]);
            }
            foreach (PivotLine line in lines.Values)
            {
                decimal selBudget = line.YearSelBudget;
                decimal selActual = line.YearSelActual;
                decimal cmpBudget = line.YearCmpBudget;
                decimal cmpActual = line.YearCmpActual;
                DataRow target = view.NewRow();
                target["Sira"] = line.Sira;
                target["Code"] = line.Display;
                target["Name"] = line.Name;
                target["Detail"] = line.Detail;
                if (view.Columns.Contains(BudgetGridTone.ToneColumn))
                    target[BudgetGridTone.ToneColumn] = line.Tone ?? "";
                if (view.Columns.Contains("LineKind"))
                    target["LineKind"] = line.LineKind ?? "";
                foreach (int month in months)
                    WriteChosen(target, "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'), "", line.SelBudget[month], line.SelActual[month], line.CmpBudget[month], line.CmpActual[month]);
                WriteChosen(target, "Pv", "Total", selBudget, selActual, cmpBudget, cmpActual);
                view.Rows.Add(target);
            }
            view.DefaultView.Sort = "Sira, Code";
            return view;
        }

        /// <summary>Satış: hizmet ve cari bir satırdır. Aylık ve dönemsel ay kolonlarına döner, yıllık tek satırda toplanır.</summary>
        DataTable ShapeSales(DataTable source)
        {
            _pivotColumns.Clear();
            bool yearly = _period == "Yıllık";
            int[] months = yearly ? Array.Empty<int>() : ColumnMonths();
            HashSet<int> monthSet = new HashSet<int>(months);
            DataTable view = new DataTable("YearCompareSales");
            view.Columns.Add("Code", typeof(string));
            view.Columns.Add("Name", typeof(string));
            view.Columns.Add("Detail", typeof(string));
            view.Columns.Add("AccountName", typeof(string));
            if (yearly)
            {
                foreach (string name in new[] { "ThisAmount", "LastAmount", "ThisQuantity", "LastQuantity", "Diff", "Rate" })
                    view.Columns.Add(name, typeof(decimal));
            }
            else
            {
                foreach (int month in months)
                    AddSalesFields(view, "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'), BudgetManagementConsts.MonthName(month), false);
                AddSalesFields(view, "Pv", "Toplam", true);
            }
            var lines = new Dictionary<string, SalesLine>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in source.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                if (month < 1 || month > 12)
                    continue;
                if (!yearly && !monthSet.Contains(month))
                    continue;
                string code = BudgetDb.Str(row["Code"]);
                string detail = BudgetDb.Str(row["Detail"]);
                string key = code + "|" + detail;
                SalesLine line;
                if (!lines.TryGetValue(key, out line))
                {
                    line = new SalesLine
                    {
                        Code = code,
                        Name = BudgetDb.Str(row["Name"]),
                        Detail = detail,
                        AccountName = source.Columns.Contains("AccountName") ? BudgetDb.Str(row["AccountName"]) : string.Empty
                    };
                    lines[key] = line;
                }
                if (line.Name.Length == 0)
                    line.Name = BudgetDb.Str(row["Name"]);
                if (line.AccountName.Length == 0 && source.Columns.Contains("AccountName"))
                    line.AccountName = BudgetDb.Str(row["AccountName"]);
                line.ThisAmount[month] += BudgetDb.Dec(row["ThisAmount"]);
                line.LastAmount[month] += BudgetDb.Dec(row["LastAmount"]);
                line.ThisQuantity[month] += BudgetDb.Dec(row["ThisQuantity"]);
                line.LastQuantity[month] += BudgetDb.Dec(row["LastQuantity"]);
                line.Has[month] = true;
            }
            int[] yearMonths = Enumerable.Range(1, 12).ToArray();
            foreach (SalesLine line in lines.Values)
            {
                DataRow target = view.NewRow();
                target["Code"] = line.Code;
                target["Name"] = line.Name;
                target["Detail"] = line.Detail;
                target["AccountName"] = line.AccountName;
                if (yearly)
                    WriteSalesBundle(target, line, yearMonths, "ThisAmount", "LastAmount", "ThisQuantity", "LastQuantity", "Diff", "Rate");
                else
                {
                    foreach (int month in months)
                    {
                        string prefix = "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0');
                        WriteSalesBundle(target, line, new[] { month }, prefix + "ThisAmount", prefix + "LastAmount", prefix + "ThisQuantity", prefix + "LastQuantity", prefix + "Diff", prefix + "Pct");
                    }
                    WriteSalesBundle(target, line, months, "PvThisAmountTotal", "PvLastAmountTotal", "PvThisQuantityTotal", "PvLastQuantityTotal", "PvDiffTotal", "PvPctTotal");
                }
                view.Rows.Add(target);
            }
            view.DefaultView.Sort = "Code, Detail";
            return view;
        }

        /// <summary>Gider, gelir, kur ve bütçe kırılımları. Aylık ve dönemsel ay kolonlarına döner, yıllık tek satırda toplanır.</summary>
        DataTable ShapeStacked(DataTable source)
        {
            _pivotColumns.Clear();
            bool yearly = _period == "Yıllık";
            bool rateMeasure = ShowsForex();
            bool quantity = ShowsQuantity();
            string thisField = rateMeasure ? "ThisRate" : quantity ? "ThisQuantity" : "ThisAmount";
            string lastField = rateMeasure ? "LastRate" : quantity ? "LastQuantity" : "LastAmount";
            int[] months = yearly ? Enumerable.Range(1, 12).ToArray() : ColumnMonths();
            HashSet<int> monthSet = new HashSet<int>(months);
            string[] identity = { "Code", "Name", "Detail", "AccountName", "GroupCode", "GroupName", "AccountCode", "ProjectCode", "ProjectName", "CostCode", "CostName" };
            DataTable view = new DataTable("YearCompareStacked");
            if (source.Columns.Contains("Sira"))
                view.Columns.Add("Sira", typeof(int));
            foreach (string column in identity)
            {
                if (source.Columns.Contains(column))
                    view.Columns.Add(column, typeof(string));
            }
            if (yearly)
            {
                view.Columns.Add(thisField, typeof(decimal));
                view.Columns.Add(lastField, typeof(decimal));
                view.Columns.Add("Diff", typeof(decimal));
                view.Columns.Add("Rate", typeof(decimal));
            }
            else
            {
                foreach (int month in months)
                    AddStackFields(view, "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'), BudgetManagementConsts.MonthName(month), thisField, lastField, false, rateMeasure);
                AddStackFields(view, "Pv", rateMeasure ? "Ortalama" : "Toplam", thisField, lastField, true, rateMeasure);
            }
            var lines = new Dictionary<string, StackLine>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in source.Rows)
            {
                int month = source.Columns.Contains("Month") ? BudgetDb.Int(row["Month"]) : 0;
                if (month < 1 || month > 12)
                    continue;
                if (!yearly && !monthSet.Contains(month))
                    continue;
                string key = StackKey(row, Kind != PriorActualService.Expense);
                StackLine line;
                if (!lines.TryGetValue(key, out line))
                {
                    line = new StackLine();
                    lines[key] = line;
                }
                foreach (string column in identity)
                {
                    if (!source.Columns.Contains(column))
                        continue;
                    string text = BudgetDb.Str(row[column]);
                    if (text.Length == 0)
                        continue;
                    string current;
                    if (!line.Text.TryGetValue(column, out current) || current.Length == 0)
                        line.Text[column] = text;
                }
                if (source.Columns.Contains("Sira"))
                {
                    int sira = BudgetDb.Int(row["Sira"]);
                    if (line.Sira == 0 && sira > 0)
                        line.Sira = sira;
                }
                if (HasMeasure(row, thisField))
                {
                    line.This[month] += BudgetDb.Dec(row[thisField]);
                    line.HasThis[month] = true;
                }
                if (HasMeasure(row, lastField))
                {
                    line.Last[month] += BudgetDb.Dec(row[lastField]);
                    line.HasLast[month] = true;
                }
            }
            foreach (StackLine line in lines.Values)
            {
                DataRow target = view.NewRow();
                if (view.Columns.Contains("Sira"))
                    target["Sira"] = line.Sira;
                foreach (string column in identity)
                {
                    string text;
                    if (view.Columns.Contains(column) && line.Text.TryGetValue(column, out text))
                        target[column] = text;
                }
                if (yearly)
                    WriteStack(target, line, months, thisField, lastField, "Diff", "Rate", rateMeasure);
                else
                {
                    foreach (int month in months)
                    {
                        string prefix = "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0');
                        WriteStack(target, line, new[] { month }, prefix + thisField, prefix + lastField, prefix + "Diff", prefix + "Pct", rateMeasure);
                    }
                    WriteStack(target, line, months, "Pv" + thisField + "Total", "Pv" + lastField + "Total", "PvDiffTotal", "PvPctTotal", rateMeasure);
                }
                view.Rows.Add(target);
            }
            view.DefaultView.Sort = view.Columns.Contains("Sira") ? "Sira, Code" : "Code, Detail";
            return view;
        }

        void AddStackFields(DataTable view, string prefix, string caption, string thisField, string lastField, bool total, bool rateMeasure)
        {
            string year = Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string compare = (CompareYear > 0 ? CompareYear : Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string tail = total ? "Total" : string.Empty;
            bool showThis = ShowStackYear(true, rateMeasure);
            bool showLast = ShowStackYear(false, rateMeasure);
            string unit = StackWord(rateMeasure);
            if (showThis)
                AddField(view, prefix + thisField + tail, ValueHeader(total, year, caption, unit));
            if (showLast)
                AddField(view, prefix + lastField + tail, ValueHeader(total, compare, caption, unit));
            if (showThis && showLast)
            {
                AddField(view, prefix + "Diff" + tail, GapHeader(total, caption, CompareColumnCaption.Diff), ShowDiff);
                AddField(view, prefix + "Pct" + tail, GapHeader(total, caption, CompareColumnCaption.Rate), ShowRate);
            }
        }

        /// <summary>Bütçe serisi yalnız bütçe kaynağı olan sekmelerde vardır. Kur daima reel kurdur.</summary>
        bool ShowStackYear(bool current, bool rateMeasure)
        {
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            if (rateMeasure)
                return current ? choice.SelReel : choice.CmpReel;
            if (HasBudgetSeries() && choice.AnyBudget && !choice.AnyReel)
                return current ? choice.SelBudget : choice.CmpBudget;
            return current ? choice.SelReel : choice.CmpReel;
        }

        string StackWord(bool rateMeasure)
        {
            if (rateMeasure)
                return "Kur";
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            if (HasBudgetSeries() && choice.AnyBudget && !choice.AnyReel)
                return "Bütçe";
            return CompareColumnCaption.Fiili;
        }

        bool HasBudgetSeries()
        {
            return Kind >= YearCompareService.ExpensePlace;
        }

        static void WriteStack(DataRow target, StackLine line, int[] months, string thisColumn, string lastColumn, string diffColumn, string percentColumn, bool average)
        {
            decimal thisSum = 0m;
            decimal lastSum = 0m;
            int thisCount = 0;
            int lastCount = 0;
            foreach (int month in months)
            {
                if (month < 1 || month > 12)
                    continue;
                if (line.HasThis[month])
                {
                    thisSum += line.This[month];
                    thisCount++;
                }
                if (line.HasLast[month])
                {
                    lastSum += line.Last[month];
                    lastCount++;
                }
            }
            if (thisCount == 0 && lastCount == 0)
                return;
            if (thisCount > 0 && target.Table.Columns.Contains(thisColumn))
                target[thisColumn] = average ? thisSum / thisCount : thisSum;
            if (lastCount > 0 && target.Table.Columns.Contains(lastColumn))
                target[lastColumn] = average ? lastSum / lastCount : lastSum;
            if (thisCount == 0 || lastCount == 0)
                return;
            decimal left = average ? lastSum / lastCount : lastSum;
            decimal right = average ? thisSum / thisCount : thisSum;
            if (target.Table.Columns.Contains(diffColumn))
                target[diffColumn] = right - left;
            if (left != 0m && target.Table.Columns.Contains(percentColumn))
                target[percentColumn] = (right - left) / left;
        }

        static bool HasMeasure(DataRow row, string field)
        {
            return row.Table.Columns.Contains(field) && row[field] != DBNull.Value && BudgetDb.Dec(row[field]) != 0m;
        }

        static string StackKey(DataRow row, bool keepDetail)
        {
            string text = string.Empty;
            foreach (string column in new[] { "Code", "Detail", "AccountName", "GroupCode", "AccountCode", "ProjectCode", "CostCode" })
            {
                if (!keepDetail && column == "Detail")
                    continue;
                if (row.Table.Columns.Contains(column))
                    text += "|" + BudgetDb.Str(row[column]);
            }
            return text;
        }

        void AddSalesFields(DataTable view, string prefix, string caption, bool total)
        {
            string year = Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string compare = (CompareYear > 0 ? CompareYear : Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string tail = total ? "Total" : string.Empty;
            AddField(view, prefix + "ThisAmount" + tail, ValueHeader(total, year, caption, "Tutar"));
            AddField(view, prefix + "LastAmount" + tail, ValueHeader(total, compare, caption, "Tutar"));
            AddField(view, prefix + "ThisQuantity" + tail, ValueHeader(total, year, caption, "Miktar"));
            AddField(view, prefix + "LastQuantity" + tail, ValueHeader(total, compare, caption, "Miktar"));
            AddField(view, prefix + "Diff" + tail, GapHeader(total, caption, CompareColumnCaption.Diff), ShowDiff);
            AddField(view, prefix + "Pct" + tail, GapHeader(total, caption, CompareColumnCaption.Rate), ShowRate);
        }

        static void WriteSalesBundle(DataRow target, SalesLine line, int[] months, string thisAmount, string lastAmount, string thisQuantity, string lastQuantity, string diff, string percent)
        {
            decimal thisAmt = 0m;
            decimal lastAmt = 0m;
            decimal thisQty = 0m;
            decimal lastQty = 0m;
            bool any = false;
            foreach (int month in months)
            {
                if (month < 1 || month > 12 || !line.Has[month])
                    continue;
                any = true;
                thisAmt += line.ThisAmount[month];
                lastAmt += line.LastAmount[month];
                thisQty += line.ThisQuantity[month];
                lastQty += line.LastQuantity[month];
            }
            if (!any)
                return;
            target[thisAmount] = thisAmt;
            target[lastAmount] = lastAmt;
            target[thisQuantity] = thisQty;
            target[lastQuantity] = lastQty;
            bool hasThis = thisAmt != 0m || thisQty != 0m;
            bool hasLast = lastAmt != 0m || lastQty != 0m;
            if (!hasThis || !hasLast)
                return;
            decimal left = lastQty != 0m ? lastQty : lastAmt;
            decimal right = thisQty != 0m ? thisQty : thisAmt;
            if (target.Table.Columns.Contains(diff))
                target[diff] = right - left;
            if (left != 0m && target.Table.Columns.Contains(percent))
                target[percent] = (right - left) / left;
        }

        int[] ColumnMonths()
        {
            if (_period != "Dönemsel")
                return Enumerable.Range(1, 12).ToArray();
            int[] months = _policy?.ReadMonths();
            if (months == null || months.Length == 0)
                return Array.Empty<int>();
            return months;
        }
    }
}
