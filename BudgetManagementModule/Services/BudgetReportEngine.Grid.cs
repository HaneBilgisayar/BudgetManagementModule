using System;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetReportEngine
    {
        public static string RowTone(BudgetReportResultRow row)
        {
            return ToneOf(row);
        }

        static string ToneOf(BudgetReportResultRow row)
        {
            if (row == null)
                return BudgetGridTone.Detail;
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase))
                return BudgetGridTone.Section;
            bool empty = row.YearValue == 0m;
            if (empty)
            {
                for (int month = 1; month <= 12; month++)
                {
                    if (row.Months[month] != 0m)
                    {
                        empty = false;
                        break;
                    }
                }
            }
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Total, StringComparison.OrdinalIgnoreCase))
                return empty ? BudgetGridTone.Empty : BudgetGridTone.Total;
            bool ratio = string.Equals(row.ValueKind, BudgetReportValueKinds.Rate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ValueKind, BudgetReportValueKinds.PerKg, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ValueKind, BudgetReportValueKinds.Share, StringComparison.OrdinalIgnoreCase);
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Formula, StringComparison.OrdinalIgnoreCase))
                return empty ? BudgetGridTone.Empty : (ratio ? BudgetGridTone.Ratio : BudgetGridTone.Result);
            if (string.Equals(row.Section, BudgetReportSections.Tonaj, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.Section, BudgetReportSections.Kur, StringComparison.OrdinalIgnoreCase))
                return empty ? BudgetGridTone.Empty : BudgetGridTone.Meta;
            if (string.Equals(row.Section, BudgetReportSections.Sonuc, StringComparison.OrdinalIgnoreCase))
                return empty ? BudgetGridTone.Empty : BudgetGridTone.Result;
            bool account = string.Equals(row.ExpandMode, BudgetReportExpandModes.ByAccount, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ExpandMode, BudgetReportExpandModes.ByAccountAndCost, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.Section, BudgetReportSections.Gelir, StringComparison.OrdinalIgnoreCase)
                || (string.Equals(row.Section, BudgetReportSections.Gider, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(row.Account));
            if (account)
                return empty ? BudgetGridTone.Empty : BudgetGridTone.Account;
            if (ratio)
                return empty ? BudgetGridTone.Empty : BudgetGridTone.Ratio;
            return empty ? BudgetGridTone.Empty : BudgetGridTone.Detail;
        }

        public static bool ShowsOnGrid(BudgetReportResultRow row, bool showCostCenter)
        {
            if (row == null)
                return false;
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Internal, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!showCostCenter && string.Equals(row.ExpandMode, BudgetReportExpandModes.ByCostCenter, StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }
    }
}
