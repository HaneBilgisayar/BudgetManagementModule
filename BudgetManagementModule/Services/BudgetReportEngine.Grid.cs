using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetReportEngine
    {
        public static DataTable ToGridTable(BudgetReportRunResult result)
        {
            DataTable t = new DataTable("BudgetReportResult");
            t.Columns.Add("Sira", typeof(int));
            t.Columns.Add("Marker", typeof(string));
            t.Columns.Add("LineCode", typeof(string));
            t.Columns.Add("Label", typeof(string));
            t.Columns.Add("Account", typeof(string));
            t.Columns.Add("CostCenter", typeof(string));
            for (int m = 1; m <= 12; m++)
            {
                t.Columns.Add("M" + m, typeof(decimal));
                t.Columns.Add("A" + m, typeof(decimal));
            }
            t.Columns.Add("Total", typeof(decimal));
            t.Columns.Add("ActualTotal", typeof(decimal));
            t.Columns.Add("SharePct", typeof(decimal));
            BudgetGridTone.Ensure(t);
            if (result?.Rows == null)
                return t;
            foreach (BudgetReportResultRow r in result.Rows)
            {
                if (!ShowsOnGrid(r, result.ShowCostCenter))
                    continue;
                DataRow row = t.NewRow();
                row["Sira"] = r.Sira;
                row["Marker"] = r.Sira > 0 ? r.Sira.ToString(CultureInfo.InvariantCulture) : (object)DBNull.Value;
                row["LineCode"] = r.LineCode;
                row["Label"] = r.Label;
                row["Account"] = r.Account ?? (object)DBNull.Value;
                row["CostCenter"] = r.CostCenter ?? (object)DBNull.Value;
                for (int m = 1; m <= 12; m++)
                {
                    row["M" + m] = r.Months[m];
                    row["A" + m] = r.ActualMonths[m];
                }
                row["Total"] = r.YearValue;
                row["ActualTotal"] = r.ActualYear;
                row["SharePct"] = r.SharePct.HasValue ? (object)r.SharePct.Value : DBNull.Value;
                BudgetGridTone.Paint(row, ToneOf(r), BudgetGridTone.FormatOfValueKind(r.ValueKind));
                t.Rows.Add(row);
            }
            return t;
        }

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
