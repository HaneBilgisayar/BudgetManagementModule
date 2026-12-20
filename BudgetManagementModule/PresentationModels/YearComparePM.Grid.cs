using System;
using System.Collections.Generic;
using System.Data;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class YearComparePM : BudgetPMBase
    {
        void ExportExcel()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>("gridYearCompare");
            if (grid == null || _lines == null || _lines.Rows.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok."));
                return;
            }
            List<GridColumn> columns = new List<GridColumn>();
            foreach (GridColumn column in grid.Columns)
            {
                string field = column.FieldName ?? string.Empty;
                if (column.Visible && field.Length > 0 && _lines.Columns.Contains(field))
                    columns.Add(column);
            }
            columns.Sort((left, right) => left.VisibleIndex.CompareTo(right.VisibleIndex));
            if (columns.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok."));
                return;
            }
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet sheet = book.Worksheets.Add(ExcelSheetName());
                for (int col = 0; col < columns.Count; col++)
                {
                    string header = columns[col].Header as string;
                    if (string.IsNullOrWhiteSpace(header))
                        header = columns[col].FieldName;
                    IXLCell title = sheet.Cell(1, col + 1);
                    title.Value = header;
                    title.Style.Font.Bold = true;
                }
                int excelRow = 2;
                foreach (DataRowView item in _lines.DefaultView)
                {
                    for (int col = 0; col < columns.Count; col++)
                    {
                        object value = item.Row[columns[col].FieldName];
                        if (value == null || value == DBNull.Value)
                            continue;
                        IXLCell cell = sheet.Cell(excelRow, col + 1);
                        if (value is decimal number)
                        {
                            cell.Value = number;
                            cell.Style.NumberFormat.Format = "#,##0.00";
                        }
                        else if (value is int whole)
                            cell.Value = whole;
                        else
                            cell.Value = Convert.ToString(value);
                    }
                    if (ShowResultOptions && item.Row.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                        BudgetScreenGrid.PaintExcelRow(sheet.Range(excelRow, 1, excelRow, columns.Count), BudgetDb.Str(item.Row[BudgetGridTone.ToneColumn]));
                    excelRow++;
                }
                sheet.SheetView.FreezeRows(1);
                sheet.Columns().AdjustToContents();
                int compare = CompareYear > 0 ? CompareYear : Year - 1;
                ExcelWrite.Open(book, KindTitle() + " " + Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + compare.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        void AddMeasureFields(DataTable view, string prefix, string caption, bool total)
        {
            string year = Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string compare = (CompareYear > 0 ? CompareYear : Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string tail = total ? "Total" : string.Empty;
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            if (choice.SelBudget)
                AddField(view, prefix + "SelBudget" + tail, ValueHeader(total, year, caption, CompareColumnCaption.Budget));
            if (choice.SelReel)
                AddField(view, prefix + "SelActual" + tail, ValueHeader(total, year, caption, CompareColumnCaption.Fiili));
            if (choice.SelBudget && choice.SelReel)
            {
                AddField(view, prefix + "SelDiff" + tail, YearGapHeader(total, year, caption, CompareColumnCaption.Diff), ShowDiff);
                AddField(view, prefix + "SelRate" + tail, YearGapHeader(total, year, caption, CompareColumnCaption.Rate), ShowRate);
            }
            if (choice.CmpBudget)
                AddField(view, prefix + "CmpBudget" + tail, ValueHeader(total, compare, caption, CompareColumnCaption.Budget));
            if (choice.CmpReel)
                AddField(view, prefix + "CmpActual" + tail, ValueHeader(total, compare, caption, CompareColumnCaption.Fiili));
            if (choice.CmpBudget && choice.CmpReel)
            {
                AddField(view, prefix + "CmpDiff" + tail, YearGapHeader(total, compare, caption, CompareColumnCaption.Diff), ShowDiff);
                AddField(view, prefix + "CmpRate" + tail, YearGapHeader(total, compare, caption, CompareColumnCaption.Rate), ShowRate);
            }
            if (choice.CrossYear)
            {
                AddField(view, prefix + "Diff" + tail, GapHeader(total, caption, CompareColumnCaption.Diff), ShowDiff);
                AddField(view, prefix + "Rate" + tail, GapHeader(total, caption, CompareColumnCaption.Rate), ShowRate);
            }
        }

        void WriteChosen(DataRow target, string prefix, string tail, decimal selBudget, decimal selActual, decimal cmpBudget, decimal cmpActual)
        {
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            Put(target, prefix + "SelBudget" + tail, selBudget);
            Put(target, prefix + "SelActual" + tail, selActual);
            Put(target, prefix + "CmpBudget" + tail, cmpBudget);
            Put(target, prefix + "CmpActual" + tail, cmpActual);
            if (choice.SelBudget && choice.SelReel)
                YearCompareService.WriteGap(target, prefix + "SelDiff" + tail, prefix + "SelRate" + tail, selActual, selBudget);
            if (choice.CmpBudget && choice.CmpReel)
                YearCompareService.WriteGap(target, prefix + "CmpDiff" + tail, prefix + "CmpRate" + tail, cmpActual, cmpBudget);
            if (!choice.CrossYear)
                return;
            decimal left = choice.SelBudget ? selBudget : selActual;
            decimal right = choice.CmpBudget ? cmpBudget : cmpActual;
            YearCompareService.WriteGap(target, prefix + "Diff" + tail, prefix + "Rate" + tail, left, right);
        }

        static void Put(DataRow target, string column, decimal value)
        {
            if (target.Table.Columns.Contains(column))
                target[column] = value;
        }

        int CompareYearOrPrior()
        {
            return CompareYear > 0 ? CompareYear : Year - 1;
        }

        static string ValueHeader(bool total, string year, string caption, string value)
        {
            int.TryParse(year, out int number);
            return total ? CompareColumnCaption.Total(number, value) : CompareColumnCaption.Month(number, caption, value);
        }

        static string YearGapHeader(bool total, string year, string caption, string word)
        {
            int.TryParse(year, out int number);
            return total ? CompareColumnCaption.YearGap(number, word) : CompareColumnCaption.Month(number, caption, word);
        }

        static string GapHeader(bool total, string caption, string word)
        {
            return total ? word : CompareColumnCaption.MonthGap(caption, word);
        }

        void AddField(DataTable view, string field, string header, bool show = true)
        {
            if (!view.Columns.Contains(field))
                view.Columns.Add(field, typeof(decimal));
            if (show)
                _pivotColumns.Add(new KeyValuePair<string, string>(field, header));
        }

        static decimal Sum(decimal[] values, int last)
        {
            decimal total = 0m;
            for (int month = 1; month <= last && month < values.Length; month++)
                total += values[month];
            return total;
        }

        void ApplyResultColumns()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>("gridYearCompare");
            if (grid == null)
                return;
            RemovePivotColumns(grid);
            bool result = UsesCoverShape();
            bool sales = Kind == PriorActualService.Sales;
            bool salesPivot = sales && _period != "Yıllık";
            bool stackPivot = !result && !sales && _period != "Yıllık";
            bool pivot = (result && _period != "Yıllık") || salesPivot || stackPivot;
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            bool showThis = ShowStackYear(true, false);
            bool showLast = ShowStackYear(false, false);
            bool showThisRate = ShowStackYear(true, true);
            bool showLastRate = ShowStackYear(false, true);
            string year = Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string compare = (CompareYear > 0 ? CompareYear : Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (GridColumn column in grid.Columns)
            {
                string field = column.FieldName ?? string.Empty;
                if (field == "Sira")
                {
                    column.Visible = ShowResultOptions;
                    column.VisibleIndex = 0;
                    column.Header = "Sıra";
                }
                else if (field == "Code")
                {
                    column.Header = CodeHeader(result);
                    column.Visible = Kind != YearCompareService.MainGroup;
                    if (result)
                        column.VisibleIndex = 1;
                }
                else if (field == "Name")
                {
                    column.Header = NameHeader(result);
                    column.Visible = Kind != YearCompareService.MainGroup;
                    if (result)
                        column.VisibleIndex = 2;
                }
                else if (field == "Detail")
                {
                    column.Visible = ShowsDetail() && !SplitsLine() && (!result || ReadsVariance() || Kind == YearCompareService.Workbook || Kind == YearCompareService.Cover);
                    column.Header = DetailHeader(sales);
                }
                else if (field == "GroupCode" || field == "GroupName")
                {
                    column.Visible = SplitsLine();
                    column.Header = field == "GroupCode" ? "Grup Kodu" : "Grup Adı";
                }
                else if (field == "AccountCode" || field == "AccountName")
                {
                    bool accountLine = Kind == YearCompareService.ExpensePlace || Kind == YearCompareService.MainGroup;
                    column.Visible = field == "AccountName" ? sales || accountLine : accountLine;
                    column.Header = sales && field == "AccountName" ? "Cari Adı" : (field == "AccountCode" ? "Hesap Kodu" : "Hesap Adı");
                }
                else if (field == "ProjectCode" || field == "ProjectName")
                {
                    column.Visible = Kind == YearCompareService.ExpenseAccount || Kind == YearCompareService.MainGroup;
                    column.Header = field == "ProjectCode" ? "Proje Kodu" : "Proje Adı";
                }
                else if (field == "CostCode" || field == "CostName")
                {
                    column.Visible = SplitsLine();
                    bool kindName = Kind == YearCompareService.MainGroup;
                    column.Header = field == "CostCode"
                        ? (kindName ? "Gider Çeşidi Kodu" : "Masraf Kodu")
                        : (kindName ? "Gider Çeşidi" : "Masraf Adı");
                }
                else if (field == "MonthName")
                    column.Visible = false;
                else if (field == "Amount")
                    column.Visible = false;
                else if (field == "ThisAmount" || field == "LastAmount")
                {
                    bool current = field == "ThisAmount";
                    column.Visible = !pivot && !result && ShowsAmount() && (current ? showThis : showLast);
                    column.Header = CompareColumnCaption.Total(current ? Year : CompareYearOrPrior(), StackWord(false));
                }
                else if (field == "ThisQuantity" || field == "LastQuantity")
                {
                    bool current = field == "ThisQuantity";
                    column.Visible = !pivot && ShowsQuantity() && (current ? showThis : showLast);
                    column.Header = CompareColumnCaption.Total(current ? Year : CompareYearOrPrior(), StackWord(false));
                }
                else if (field == "ThisRate" || field == "LastRate")
                {
                    bool current = field == "ThisRate";
                    column.Visible = !pivot && !result && ShowsForex() && (current ? showThisRate : showLastRate);
                    column.Header = CompareColumnCaption.Total(current ? Year : CompareYearOrPrior(), "Kur");
                }
                else if (field == "SelBudget")
                    Show(column, result && !pivot && choice.SelBudget, CompareColumnCaption.Total(Year, CompareColumnCaption.Budget));
                else if (field == "SelActual")
                    Show(column, result && !pivot && choice.SelReel, CompareColumnCaption.Total(Year, CompareColumnCaption.Fiili));
                else if (field == "CmpBudget")
                    Show(column, result && !pivot && choice.CmpBudget, CompareColumnCaption.Total(CompareYearOrPrior(), CompareColumnCaption.Budget));
                else if (field == "CmpActual")
                    Show(column, result && !pivot && choice.CmpReel, CompareColumnCaption.Total(CompareYearOrPrior(), CompareColumnCaption.Fiili));
                else if (field == "SelDiff")
                    Show(column, ShowDiff && result && !pivot && choice.SelBudget && choice.SelReel, CompareColumnCaption.YearGap(Year, CompareColumnCaption.Diff));
                else if (field == "SelRate")
                    Show(column, ShowRate && result && !pivot && choice.SelBudget && choice.SelReel, CompareColumnCaption.YearGap(Year, CompareColumnCaption.Rate));
                else if (field == "CmpDiff")
                    Show(column, ShowDiff && result && !pivot && choice.CmpBudget && choice.CmpReel, CompareColumnCaption.YearGap(CompareYearOrPrior(), CompareColumnCaption.Diff));
                else if (field == "CmpRate")
                    Show(column, ShowRate && result && !pivot && choice.CmpBudget && choice.CmpReel, CompareColumnCaption.YearGap(CompareYearOrPrior(), CompareColumnCaption.Rate));
                else if (field == "Diff")
                {
                    bool bothYears = result ? choice.CrossYear : showThis && showLast;
                    column.Visible = ShowDiff && !pivot && bothYears;
                    column.Header = CompareColumnCaption.Diff;
                }
                else if (field == "Rate")
                {
                    bool bothYears = result ? choice.CrossYear : showThis && showLast;
                    column.Visible = ShowRate && !pivot && bothYears;
                    column.Header = CompareColumnCaption.Rate;
                }
            }
            if (pivot)
                AddPivotColumns(grid);
            PinIdentity(grid);
        }

        static readonly string[] PinnedFields =
        {
            "Sira", "Code", "Name", "Detail",
            "GroupCode", "GroupName", "AccountCode", "AccountName",
            "ProjectCode", "ProjectName", "CostCode", "CostName"
        };

        /// <summary>Satır kimliği solda kalır. Ay tutarları yatay kaydırmayla gider.</summary>
        static void PinIdentity(LiveGridControl grid)
        {
            var pinned = new List<GridColumn>();
            var rest = new List<GridColumn>();
            foreach (GridColumn column in grid.Columns)
            {
                string field = column.FieldName ?? string.Empty;
                bool identity = false;
                foreach (string name in PinnedFields)
                {
                    if (string.Equals(field, name, StringComparison.Ordinal))
                    {
                        identity = true;
                        break;
                    }
                }
                if (identity && column.Visible)
                    pinned.Add(column);
                else
                {
                    column.Fixed = FixedStyle.None;
                    if (column.Visible)
                        rest.Add(column);
                }
            }
            pinned.Sort((left, right) => Array.IndexOf(PinnedFields, left.FieldName).CompareTo(Array.IndexOf(PinnedFields, right.FieldName)));
            rest.Sort((left, right) => left.VisibleIndex.CompareTo(right.VisibleIndex));
            grid.Columns.BeginUpdate();
            try
            {
                int index = 0;
                foreach (GridColumn column in pinned)
                {
                    column.Fixed = FixedStyle.Left;
                    column.VisibleIndex = index++;
                }
                foreach (GridColumn column in rest)
                    column.VisibleIndex = index++;
            }
            finally
            {
                grid.Columns.EndUpdate();
            }
        }

        bool UsesCoverShape()
        {
            if (ShowResultOptions)
                return true;
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            if (!choice.BothSides || Kind == YearCompareService.CustomerTonnage)
                return false;
            return Kind == YearCompareService.Income || ReadsChoice();
        }

        bool ReadsChoice()
        {
            return ReadsVariance()
                || Kind == YearCompareService.Workbook
                || Kind == YearCompareService.Cover
                || Kind == YearCompareService.CustomerTonnage
                || Kind == YearCompareService.SalesTonnage;
        }

        bool SplitsLine()
        {
            return Kind == YearCompareService.ExpensePlace
                || Kind == YearCompareService.ExpenseAccount
                || Kind == YearCompareService.MainGroup;
        }

        bool ReadsVariance()
        {
            return Kind == YearCompareService.ExpensePlace
                || Kind == YearCompareService.CostCenter
                || Kind == YearCompareService.BudgetGroup
                || Kind == YearCompareService.Project
                || Kind == YearCompareService.ExpenseAccount
                || Kind == YearCompareService.MainGroup;
        }

        string CodeHeader(bool result)
        {
            if (result && !ReadsVariance())
                return "Kod";
            if (Kind == YearCompareService.ExpensePlace || Kind == YearCompareService.Project)
                return "Proje Kodu";
            if (Kind == YearCompareService.CostCenter)
                return "Masraf Kodu";
            if (Kind == YearCompareService.BudgetGroup)
                return "Grup Kodu";
            if (Kind == YearCompareService.Income || Kind == YearCompareService.SalesTonnage)
                return "Cari Kodu";
            if (Kind == YearCompareService.ExpenseAccount || Kind == PriorActualService.Expense || Kind == PriorActualService.Income)
                return "Hesap Kodu";
            if (Kind == YearCompareService.MainGroup)
                return "Grup Kodu";
            if (Kind == PriorActualService.Sales || Kind == YearCompareService.SalesTonnage)
                return Kind == PriorActualService.Sales ? "Hizmet Kodu" : "Cari Kodu";
            if (Kind == YearCompareService.CustomerTonnage)
                return "Cari Kodu";
            if (Kind == PriorActualService.Forex)
                return "Döviz Kodu";
            return "Kod";
        }

        string NameHeader(bool result)
        {
            if (result && !ReadsVariance())
                return "Kalem";
            if (Kind == YearCompareService.ExpensePlace || Kind == YearCompareService.Project)
                return "Proje Adı";
            if (Kind == YearCompareService.CostCenter)
                return "Masraf Adı";
            if (Kind == YearCompareService.BudgetGroup)
                return "Grup Adı";
            if (Kind == YearCompareService.Income || Kind == YearCompareService.SalesTonnage || Kind == YearCompareService.CustomerTonnage)
                return "Cari Adı";
            if (Kind == YearCompareService.ExpenseAccount || Kind == PriorActualService.Expense || Kind == PriorActualService.Income)
                return "Hesap Adı";
            if (Kind == YearCompareService.MainGroup)
                return "Grup Adı";
            if (Kind == PriorActualService.Sales)
                return "Hizmet Adı";
            if (Kind == PriorActualService.Forex)
                return "Döviz Adı";
            return "Ad";
        }

        string DetailHeader(bool sales)
        {
            if (sales)
                return "Cari Kodu";
            if (Kind == YearCompareService.CustomerTonnage)
                return "Hizmet";
            return "Ayrıntı";
        }

        /// <summary>Tutar: gider, gelir ve bütçe kırılımları. Satış hem tutar hem miktar taşır.</summary>
        bool ShowsAmount()
        {
            return Kind != PriorActualService.Forex
                && Kind != YearCompareService.CustomerTonnage
                && Kind != YearCompareService.SalesTonnage;
        }

        /// <summary>Miktar: satış ve tonaj. Gider ve kurda yoktur.</summary>
        bool ShowsQuantity()
        {
            return Kind == PriorActualService.Sales
                || Kind == YearCompareService.CustomerTonnage
                || Kind == YearCompareService.SalesTonnage;
        }

        /// <summary>Kur yalnız döviz sekmesindedir.</summary>
        bool ShowsForex()
        {
            return Kind == PriorActualService.Forex;
        }

        /// <summary>Ayrıntı: satışta cari, rapor satırında hesap.</summary>
        bool ShowsDetail()
        {
            return Kind == PriorActualService.Sales
                || Kind == YearCompareService.Workbook
                || Kind == YearCompareService.Cover
                || Kind == YearCompareService.CustomerTonnage;
        }

        void RemovePivotColumns(LiveGridControl grid)
        {
            for (int i = grid.Columns.Count - 1; i >= 0; i--)
            {
                string field = grid.Columns[i].FieldName ?? string.Empty;
                if (field.StartsWith("Pv", StringComparison.Ordinal))
                    grid.Columns.RemoveAt(i);
            }
        }

        void AddPivotColumns(LiveGridControl grid)
        {
            int index = 0;
            foreach (GridColumn column in grid.Columns)
            {
                string field = column.FieldName ?? string.Empty;
                if (!column.Visible)
                    continue;
                if (field == "Sira" || field == "Code" || field == "Name" || field == "Detail" || field == "AccountName"
                    || field == "GroupCode" || field == "GroupName" || field == "AccountCode"
                    || field == "ProjectCode" || field == "ProjectName" || field == "CostCode" || field == "CostName")
                    index = Math.Max(index, column.VisibleIndex + 1);
            }
            foreach (KeyValuePair<string, string> item in _pivotColumns)
            {
                bool forex = item.Key.IndexOf("ThisRate", StringComparison.Ordinal) >= 0
                    || item.Key.IndexOf("LastRate", StringComparison.Ordinal) >= 0;
                bool rate = !forex && (item.Key.IndexOf("Rate", StringComparison.Ordinal) >= 0
                    || item.Key.IndexOf("Pct", StringComparison.Ordinal) >= 0);
                GridColumn column = new GridColumn
                {
                    FieldName = item.Key,
                    Header = item.Value,
                    Width = new GridColumnWidth(rate ? 90 : 124),
                    Visible = true,
                    ReadOnly = true
                };
                column.VisibleIndex = index++;
                grid.Columns.Add(column);
            }
        }

        sealed class SalesLine
        {
            public string Code;
            public string Name = "";
            public string Detail;
            public string AccountName = "";
            public readonly decimal[] ThisAmount = new decimal[13];
            public readonly decimal[] LastAmount = new decimal[13];
            public readonly decimal[] ThisQuantity = new decimal[13];
            public readonly decimal[] LastQuantity = new decimal[13];
            public readonly bool[] Has = new bool[13];
        }

        sealed class StackLine
        {
            public readonly Dictionary<string, string> Text = new Dictionary<string, string>(StringComparer.Ordinal);
            public int Sira;
            public readonly decimal[] This = new decimal[13];
            public readonly decimal[] Last = new decimal[13];
            public readonly bool[] HasThis = new bool[13];
            public readonly bool[] HasLast = new bool[13];
        }

        sealed class PivotLine
        {
            public int Sira;
            public string Code;
            public string Name = "";
            public string Display = "";
            public string Detail;
            public readonly decimal[] SelBudget = new decimal[13];
            public readonly decimal[] SelActual = new decimal[13];
            public readonly decimal[] CmpBudget = new decimal[13];
            public readonly decimal[] CmpActual = new decimal[13];
            public decimal YearSelBudget;
            public decimal YearSelActual;
            public decimal YearCmpBudget;
            public decimal YearCmpActual;
            public string Tone = "";
            public string LineKind = "";
        }

        static void CopyLineKind(DataRow source, DataRow target)
        {
            if (source == null || target == null || !target.Table.Columns.Contains("LineKind"))
                return;
            if (!source.Table.Columns.Contains("LineKind"))
                return;
            target["LineKind"] = BudgetDb.Str(source["LineKind"]);
        }

        string KindTitle()
        {
            foreach (YearCompareKind item in KindList)
            {
                if (item.Kind == Kind)
                    return item.Title;
            }
            return Text("Karşılaştırma");
        }

        string ExcelSheetName()
        {
            if (Kind == YearCompareService.CoverReport)
                return "Kapak";
            if (Kind == YearCompareService.CompareResult)
                return "Bütçe Fiili";
            return "Kapak";
        }

        static void CopyTone(DataRow source, DataRow target)
        {
            if (source == null || target == null || !target.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                return;
            if (!source.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                return;
            target[BudgetGridTone.ToneColumn] = BudgetDb.Str(source[BudgetGridTone.ToneColumn]);
        }

        static void Show(DevExpress.Xpf.Grid.GridColumn column, bool visible, string header)
        {
            column.Visible = visible;
            column.Header = header;
        }
    }
}
