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
    /// <summary>GENEL → ICMAL → KAPAK katman motoru. Sonuç bellekte; DB yazılmaz.</summary>
    public static partial class BudgetReportEngine
    {
        static readonly HashSet<string> CreditChars = new HashSet<string>(StringComparer.Ordinal) { "60", "64", "67" };
        static readonly HashSet<string> DebitChars = new HashSet<string>(StringComparer.Ordinal) { "61", "62", "63", "65", "66", "68", "69" };

        public static BudgetReportRunResult Run(BudgetReportRunOptions options)
        {
            BudgetReportRunResult result = new BudgetReportRunResult();
            if (options == null || options.CompanyId <= 0 || options.Year <= 0 || string.IsNullOrWhiteSpace(options.ReportCode))
            {
                result.Error = SLanguage.GetString("Rapor parametreleri eksik.");
                return result;
            }

            try
            {
                PreparedFacts prepared = Prepare(options);
                if (prepared == null)
                {
                    result.Error = BudgetReportSeed.MissingTableMessage();
                    return result;
                }
                if (!prepared.Reports.TryGetValue(options.ReportCode.Trim().ToUpperInvariant(), out ReportDef target) || !target.InUse)
                {
                    result.Error = SLanguage.GetString("Rapor tanımı bulunamadı veya kullanım dışı: ") + options.ReportCode;
                    return result;
                }

                result.ShowAccount = options.ShowAccount ?? target.ShowAccount;
                result.ShowCostCenter = options.ShowCostCenter ?? target.ShowCostCenter;
                result.GroupByReportCard = options.GroupByReportCard ?? target.GroupByReportCard;

                bool uiKeys = string.Equals(target.ReportCode, BudgetReportCodes.Genel, StringComparison.OrdinalIgnoreCase);
                Fill(result, target, prepared.Reports, prepared.Budget, uiKeys);
                if (options.IncludeActual && prepared.Actual != null)
                    CopyActual(result.Rows, BuildLoaded(target, prepared.Reports, prepared.Actual, result, uiKeys, null));
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        static PreparedFacts Prepare(BudgetReportRunOptions options)
        {
            if (options.Reload)
                Forget(options.CompanyId, options.Year);
            ActualStamp.Refresh(options.CompanyId, options.Year);

            string key = LiveKey(options.CompanyId, options.Year);
            PreparedFacts current = null;
            lock (LiveGate)
                PreparedCache.TryGetValue(key, out current);
            if (!options.Reload && current != null)
            {
                if (options.IncludeActual && current.Actual == null)
                    current.Actual = LoadFacts(options.CompanyId, options.Year, true);
                return current;
            }
            if (!BudgetReportSeed.TableExists())
                return null;

            PreparedFacts next = new PreparedFacts
            {
                CompanyId = options.CompanyId,
                Year = options.Year,
                Reports = LoadDefinitions(options.CompanyId),
                Budget = LoadFacts(options.CompanyId, options.Year, false)
            };
            if (options.IncludeActual)
                next.Actual = LoadFacts(options.CompanyId, options.Year, true);
            lock (LiveGate)
                PreparedCache[key] = next;
            return next;
        }

        static void Fill(BudgetReportRunResult result, ReportDef target, Dictionary<string, ReportDef> reports, FactBundle facts, bool uiKeys)
        {
            result.Rows.AddRange(BuildLoaded(target, reports, facts, result, uiKeys, null));
            ApplyShare(result.Rows);
            NumberRows(result);
        }

        static void CopyActual(List<BudgetReportResultRow> budget, List<BudgetReportResultRow> actual)
        {
            Dictionary<string, Queue<BudgetReportResultRow>> queues = new Dictionary<string, Queue<BudgetReportResultRow>>(StringComparer.OrdinalIgnoreCase);
            foreach (BudgetReportResultRow row in actual)
            {
                string key = RowKey(row);
                if (!queues.TryGetValue(key, out Queue<BudgetReportResultRow> queue))
                {
                    queue = new Queue<BudgetReportResultRow>();
                    queues[key] = queue;
                }
                queue.Enqueue(row);
            }
            foreach (BudgetReportResultRow row in budget)
            {
                if (!queues.TryGetValue(RowKey(row), out Queue<BudgetReportResultRow> queue) || queue.Count == 0)
                    continue;
                BudgetReportResultRow source = queue.Dequeue();
                for (int month = 1; month <= 12; month++)
                    row.ActualMonths[month] = source.Months[month];
                row.ActualYear = source.YearValue;
            }
        }

        static string RowKey(BudgetReportResultRow row)
        {
            return (row.LineCode ?? "") + "|" + (row.Account ?? "") + "|" + (row.CostCenter ?? "") + "|" + (row.Label ?? "");
        }

        static List<BudgetReportResultRow> BuildLoaded(
            ReportDef report,
            Dictionary<string, ReportDef> reports,
            FactBundle facts,
            BudgetReportRunResult ui,
            bool applyUiKeys,
            Dictionary<string, List<BudgetReportResultRow>> cache)
        {
            cache ??= new Dictionary<string, List<BudgetReportResultRow>>(StringComparer.OrdinalIgnoreCase);
            string key = report.ReportCode + "|" + (applyUiKeys ? "UI" : "BASE")
                + "|" + (applyUiKeys ? (ui.ShowAccount + "/" + ui.ShowCostCenter + "/" + ui.GroupByReportCard) : "x");
            if (cache.TryGetValue(key, out List<BudgetReportResultRow> hit))
                return hit;

            if (report.ReportLevel != BudgetReportLevels.Genel && report.SourceReportId > 0)
            {
                ReportDef src = reports.Values.FirstOrDefault(r => r.RecId == report.SourceReportId);
                if (src != null)
                    BuildLoaded(src, reports, facts, ui, false, cache);
            }

            List<BudgetReportResultRow> rows = EvaluateReport(report, reports, facts, cache, ui, applyUiKeys);
            cache[key] = rows;
            return rows;
        }

        static void ApplyShare(List<BudgetReportResultRow> rows)
        {
            BudgetReportResultRow giderTop = rows.LastOrDefault(r => string.Equals(r.LineCode, "GIDER_TOP", StringComparison.OrdinalIgnoreCase));
            decimal baseYear = giderTop?.YearValue ?? 0m;
            if (baseYear == 0m)
                return;

            foreach (BudgetReportResultRow row in rows)
            {
                if (!string.Equals(row.Section, BudgetReportSections.Gider, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.Equals(row.LineCode, "GIDER_TOP", StringComparison.OrdinalIgnoreCase))
                    continue;
                row.SharePct = Math.Round(row.YearValue / baseYear * 100m, 2, MidpointRounding.AwayFromZero);
            }
        }
    }
}
