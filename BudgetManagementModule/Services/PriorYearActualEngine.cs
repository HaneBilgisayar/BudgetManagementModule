using System;
using System.Collections.Generic;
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
            string years = priorYear > 0
                ? year.ToString(CultureInfo.InvariantCulture) + " / " + priorYear.ToString(CultureInfo.InvariantCulture)
                : year.ToString(CultureInfo.InvariantCulture);
            string title = years + " " + Menu + " — " + BudgetManagementConsts.MonthName(month);
            if (!group && !string.IsNullOrWhiteSpace(tabHeader))
                title += " · " + tabHeader.Trim();
            return title;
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
