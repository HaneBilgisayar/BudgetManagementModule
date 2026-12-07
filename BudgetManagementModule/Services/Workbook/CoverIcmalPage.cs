using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Services;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>Kapak İcmal — şablon ReportCode=ICMAL. Fiili yok; yalnız bütçe ayları.</summary>
    public sealed class CoverIcmalPage : IWorkbookPage
    {
        public const string BudgetCacheKey = "cover.icmal.budget";

        public string Key => WorkbookPages.CoverIcmalKey;
        public string Title => WorkbookMath.T("Kapak İcmal");
        public WorkbookSpan DefaultSpan => WorkbookSpan.Monthly;
        public WorkbookFeatures Features => WorkbookFeatures.Layout | WorkbookFeatures.RowFilters;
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
                case "EBITDA_EUR":
                    return WorkbookFormats.Fx;
                case "EBITDA_PCT":
                    return WorkbookFormats.P1;
            }
            return line.Kind == CoverKinds.Ratio ? WorkbookFormats.PerKg : WorkbookFormats.Money;
        }

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            bool seasonal = state.Span == WorkbookSpan.Seasonal;
            CoverBuildResult built = context.Cached(BudgetCacheKey, () =>
                BudgetCoverService.BuildReport(CoverReportCodes.Icmal, context.CompanyId, context.Year, use, seasonal, false));
            if (!string.IsNullOrEmpty(built.Error))
            {
                WorkbookTable err = new WorkbookTable(this);
                err.Text("Label", "Kalem", 400).Bold = true;
                err.Result.Note = built.Error;
                DataRow row = err.Add(WorkbookKinds.Header, null, null, "ERR");
                row["Label"] = built.Error;
                return err.Result;
            }

            List<CoverLine> budget = built.Lines;
            WorkbookTable t = new WorkbookTable(this);
            t.Result.ExcelName = "kapak-icmal-" + context.Year.ToString(CultureInfo.InvariantCulture) + ".xlsx";
            t.Text("Label", "Kalem", 230).Bold = true;
            List<int> months = state.ColumnMonths.ToList();
            foreach (int m in months)
                t.Number("B" + WorkbookMath.Mm(m), WorkbookMath.MonthName(m));
            t.Number("BT", WorkbookMath.T("Toplam"), null, 120).Bold = true;

            foreach (CoverLine line in budget)
            {
                if (line.Kind == CoverKinds.Header)
                {
                    t.Add(WorkbookKinds.Header, null, ReportSectionPaint.Classify(line.Code, line.Kind, line.Label, null, line.GroupCodes), line.Code)["Label"] = line.Label;
                    continue;
                }
                if (line.Kind == CoverKinds.Detail && state.HideIdle && line.Total == 0m)
                    continue;
                if (line.Kind == CoverKinds.Detail && state.HideZeroBudget && line.Total == 0m)
                    continue;

                DataRow row = t.Add(line.Kind, Format(line), ReportSectionPaint.Classify(line.Code, line.Kind, line.Label, Format(line), line.GroupCodes), line.Code);
                row["Label"] = line.Label;
                foreach (int m in months)
                    row["B" + WorkbookMath.Mm(m)] = line.Months[m];
                row["BT"] = line.Total;
            }

            if (!string.IsNullOrEmpty(built.StatusNote))
                t.Result.Note = built.StatusNote;
            return t.Result;
        }
    }
}
