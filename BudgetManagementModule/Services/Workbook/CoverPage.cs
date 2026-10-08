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

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            bool seasonal = state.Span == WorkbookSpan.Seasonal;
            CoverData budgetData = context.Cached(BudgetCacheKey, () => BudgetCoverService.ReadBudget(context.CompanyId, context.Year));
            List<CoverLine> budget = BudgetCoverService.BuildForm(budgetData, use, seasonal);
            Dictionary<string, CoverLine> actual = null;
            if (state.ActualLoaded)
            {
                CoverData actualData = context.Cached(ActualCacheKey, () => BudgetCoverService.ReadActual(context.CompanyId, context.Year));
                actual = BudgetCoverService.BuildForm(actualData, use, seasonal).ToDictionary(l => l.Code, StringComparer.OrdinalIgnoreCase);
            }

            WorkbookTable t = new WorkbookTable(this);
            t.Result.ExcelName = "butce-kapak-" + context.Year.ToString(CultureInfo.InvariantCulture) + ".xlsx";
            t.Text("Label", "Kalem", 230).Bold = true;
            bool beside = state.Beside;
            List<int> months = state.ColumnMonths.ToList();
            foreach (int m in months)
            {
                if (beside)
                {
                    t.Number("B" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m) + " " + WorkbookMath.T("Bütçe"));
                    t.Number("A" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m) + " " + WorkbookMath.T("Fiili")).IsActual = true;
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
            }
            else
                t.Number("BT", WorkbookMath.T("Toplam"), null, 120).Bold = true;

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
                    continue;
                }

                if (!hideBudget)
                    Fill(t.Add(line.Kind, format, null, line.Code), line.Label, line.Months, line.Total, months);
                if (showActual)
                    Fill(t.Add(WorkbookKinds.Reel, format, null, line.Code + ":R"), hideBudget ? line.Label + " · " + WorkbookMath.T("Fiili") : WorkbookMath.T("Fiili"), reel.Months, reel.Total, months);
            }

            if (state.ActualLoaded)
                t.Result.Note = WorkbookMath.T("Yıkama geliri satış bütçesi toplamıdır, fiili tutarlar fiştendir.");
            return t.Result;
        }

        static void Fill(DataRow row, string label, decimal[] values, decimal total, IEnumerable<int> months)
        {
            row["Label"] = label;
            foreach (int m in months)
                row["B" + WorkbookMath.Mm(m)] = values[m];
            row["BT"] = total;
        }
    }
}
