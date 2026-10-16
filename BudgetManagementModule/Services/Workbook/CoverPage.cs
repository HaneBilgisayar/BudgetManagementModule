using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>
    /// Bütçe Kapak. Fiili yalnız "Veri alma (Fiili)" ile yüklenir; "Yenile" fiiliyi temizler.
    /// Filtreler: hareketsiz ve bütçe 0 yalnız detay satırında; fiili 0 yalnız fiili eşini siler. Toplam ve oran satırları filtreyle yeniden hesaplanmaz.
    /// </summary>
    public sealed class CoverPage : IWorkbookPage
    {
        public const string BudgetCacheKey = "cover.budget";
        public const string ActualCacheKey = "cover.actual";

        public string Key => WorkbookPages.CoverKey;
        public string Title => WorkbookMath.T("Bütçe Kapak");
        public WorkbookSpan DefaultSpan => WorkbookSpan.Monthly;
        public WorkbookFeatures Features => WorkbookFeatures.ActualButton | WorkbookFeatures.Layout | WorkbookFeatures.RowFilters;
        public WorkbookTheme Theme => WorkbookTheme.Cover;

        static string Format(CoverLine line)
        {
            switch (line.Code)
            {
                case "TONAJ":
                    return WorkbookFormats.Qty;
                case "KUR":
                    return WorkbookFormats.Rate;
                case "FX_GELIR":
                    return WorkbookFormats.Fx;
            }
            return line.Kind == CoverKinds.Ratio ? WorkbookFormats.PerKg : WorkbookFormats.Money;
        }

        public             WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            bool seasonal = state.Span == WorkbookSpan.Seasonal;
            CoverBuildResult budgetBuilt = context.Cached(BudgetCacheKey, () =>
                BudgetCoverService.BuildReport(CoverReportCodes.Kapak, context.CompanyId, context.Year, use, seasonal, false));
            if (!string.IsNullOrEmpty(budgetBuilt.Error))
            {
                WorkbookTable err = new WorkbookTable(this);
                err.Text("Label", "Kalem", 400).Bold = true;
                err.Result.Note = budgetBuilt.Error;
                DataRow row = err.Add(WorkbookKinds.Header, null, null, "ERR");
                row["Label"] = budgetBuilt.Error;
                return err.Result;
            }
            List<CoverLine> budget = budgetBuilt.Lines;
            Dictionary<string, CoverLine> actual = null;
            if (state.ActualLoaded)
            {
                CoverBuildResult actualBuilt = context.Cached(ActualCacheKey, () =>
                    BudgetCoverService.BuildReport(CoverReportCodes.Kapak, context.CompanyId, context.Year, use, seasonal, true));
                if (string.IsNullOrEmpty(actualBuilt.Error))
                {
                    actual = actualBuilt.Lines.ToDictionary(l => l.Code, StringComparer.OrdinalIgnoreCase);
                    BudgetCoverService.MergeActualOnlyDetails(budget, actual);
                }
            }

            WorkbookTable t = new WorkbookTable(this);
            t.Result.ExcelName = "butce-kapak-" + context.Year.ToString(CultureInfo.InvariantCulture) + ".xlsx";
            t.Text("Label", "Kalem", 230).Bold = true;
            bool beside = state.Beside;
            List<int> months = state.ColumnMonths.ToList();
            bool diff = state.ActualLoaded;
            foreach (int m in months)
            {
                if (beside)
                {
                    t.Number("B" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m) + " " + WorkbookMath.T("Bütçe"));
                    t.Number("A" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m) + " " + WorkbookMath.T("Fiili")).IsActual = true;
                    if (diff)
                    {
                        t.Number("D" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m) + " " + WorkbookMath.T("Fark"));
                        t.Number("S" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m) + " %", WorkbookFormats.P1, 80).NullText = WorkbookFormats.Dash;
                    }
                }
                else
                    t.Number("B" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m));
            }
            if (beside)
            {
                t.Number("BT", WorkbookMath.T("Toplam Bütçe"), null, 120).Bold = true;
                WorkbookColumn total = t.Number("AT", WorkbookMath.T("Toplam Fiili"), null, 120);
                total.Bold = true;
                total.IsActual = true;
                if (diff)
                {
                    t.Number("DT", WorkbookMath.T("Fark"), null, 110).Bold = true;
                    t.Number("ST", "%", WorkbookFormats.P1, 80).NullText = WorkbookFormats.Dash;
                }
            }
            else
            {
                t.Number("BT", WorkbookMath.T("Toplam"), null, 120).Bold = true;
                if (diff)
                {
                    t.Number("DT", WorkbookMath.T("Fark"), null, 110).Bold = true;
                    t.Number("ST", "%", WorkbookFormats.P1, 80).NullText = WorkbookFormats.Dash;
                }
            }

            foreach (CoverLine line in budget)
            {
                if (line.Kind == CoverKinds.Header)
                {
                    t.Add(WorkbookKinds.Header, null, null, line.Code)["Label"] = line.Label;
                    continue;
                }

                CoverLine reel = null;
                actual?.TryGetValue(line.Code, out reel);
                decimal actualTotal = reel?.Total ?? 0m;
                bool detail = line.Kind == CoverKinds.Detail;
                if (detail && state.HideIdle && line.Total == 0m && actualTotal == 0m)
                    continue;
                bool hideBudget = detail && state.HideZeroBudget && line.Total == 0m;
                bool showActual = reel != null && !(state.HideZeroActual && actualTotal == 0m);
                if (hideBudget && !showActual)
                    continue;

                string format = Format(line);
                if (beside)
                {
                    DataRow row = t.Add(line.Kind, format, null, line.Code);
                    row["Label"] = line.Label;
                    foreach (int m in months)
                    {
                        row["B" + WorkbookMath.Mm(m)] = hideBudget ? 0m : line.Months[m];
                        if (showActual)
                            row["A" + WorkbookMath.Mm(m)] = reel.Months[m];
                    }
                    row["BT"] = hideBudget ? 0m : line.Total;
                    if (showActual)
                        row["AT"] = reel.Total;
                    if (diff)
                        WriteDiff(row, months, hideBudget ? null : line, showActual ? reel : null, true);
                    continue;
                }

                if (!hideBudget)
                {
                    DataRow budgetRow = t.Add(line.Kind, format, null, line.Code);
                    Fill(budgetRow, line.Label, line.Months, line.Total, months);
                    if (diff)
                        WriteDiff(budgetRow, months, line, showActual ? reel : null, false);
                }
                if (showActual)
                    Fill(t.Add(WorkbookKinds.Reel, format, null, line.Code + ":R"), hideBudget ? line.Label + " · " + WorkbookMath.T("Fiili") : WorkbookMath.T("Fiili"), reel.Months, reel.Total, months);
            }

            if (state.ActualLoaded)
                t.Result.Note = WorkbookMath.T("Yıkama geliri satış bütçesi toplamıdır, fiili tutarlar fiştendir.");
            if (!string.IsNullOrEmpty(budgetBuilt.StatusNote))
                t.Result.Note = string.IsNullOrEmpty(t.Result.Note) ? budgetBuilt.StatusNote : t.Result.Note + " " + budgetBuilt.StatusNote;
            return t.Result;
        }

        static void Fill(DataRow row, string label, decimal[] values, decimal total, IEnumerable<int> months)
        {
            row["Label"] = label;
            foreach (int m in months)
                row["B" + WorkbookMath.Mm(m)] = values[m];
            row["BT"] = total;
        }

        static void WriteDiff(DataRow row, IEnumerable<int> months, CoverLine budget, CoverLine actual, bool monthColumns)
        {
            if (monthColumns)
            {
                foreach (int m in months)
                {
                    decimal b = budget?.Months[m] ?? 0m;
                    decimal a = actual?.Months[m] ?? 0m;
                    row["D" + WorkbookMath.Mm(m)] = a - b;
                    row["S" + WorkbookMath.Mm(m)] = WorkbookMath.Deviation(b, a);
                }
            }
            decimal budgetTotal = budget?.Total ?? 0m;
            decimal actualTotal = actual?.Total ?? 0m;
            row["DT"] = actualTotal - budgetTotal;
            row["ST"] = WorkbookMath.Deviation(budgetTotal, actualTotal);
        }
    }
}
