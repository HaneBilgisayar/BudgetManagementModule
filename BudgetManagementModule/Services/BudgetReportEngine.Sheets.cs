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
        static SheetKeySheet BuildGelirGiderSheet(
            FactBundle facts,
            Dictionary<string, ReportDef> reports,
            Dictionary<string, List<BudgetReportResultRow>> cache)
        {
            SheetKeySheet sheet = new SheetKeySheet();
            if (facts != null)
            {
                foreach (FactRow fact in facts.Sales)
                {
                    string code = string.IsNullOrWhiteSpace(fact.ServiceCode) ? fact.ServiceName : fact.ServiceCode;
                    if (string.IsNullOrWhiteSpace(code))
                        code = "TONAJ";
                    sheet.Add("T:" + code.Trim(), fact.Month, fact.Value);
                }
                foreach (FactRow fact in facts.Forex)
                {
                    if (!string.Equals(fact.ForexCode, "EUR", StringComparison.OrdinalIgnoreCase))
                        continue;
                    sheet.Set("KUR", fact.Month, fact.Value);
                }
                foreach (FactRow fact in facts.Income)
                    AddAccountKey(sheet, fact);
                foreach (FactRow fact in facts.Expense)
                    AddAccountKey(sheet, fact);
            }

            if (reports != null && cache != null)
            {
                foreach (ReportDef report in reports.Values)
                {
                    if (report.ReportLevel != BudgetReportLevels.Genel)
                        continue;
                    string key = report.ReportCode + "|BASE|x";
                    if (!cache.TryGetValue(key, out List<BudgetReportResultRow> rows))
                        continue;
                    bool skipTonaj = sheet.HasPrefix("T:");
                    Dictionary<string, decimal[]> totals = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
                    foreach (BudgetReportResultRow row in rows)
                    {
                        if (string.IsNullOrWhiteSpace(row.LineCode))
                            continue;
                        if (skipTonaj && string.Equals(row.LineCode, "TONAJ", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (!totals.TryGetValue(row.LineCode, out decimal[] months))
                        {
                            months = new decimal[13];
                            totals[row.LineCode] = months;
                        }
                        for (int m = 1; m <= 12; m++)
                            months[m] += row.Months[m];
                    }
                    foreach (KeyValuePair<string, decimal[]> pair in totals)
                        sheet.AddLineIfAbsent(pair.Key, pair.Value);
                }
            }
            return sheet;
        }

        static void AddAccountKey(SheetKeySheet sheet, FactRow fact)
        {
            if (fact == null || fact.Month < 1 || fact.Month > 12)
                return;
            string digits = BudgetCdTypeRules.Digits(fact.AccountCode);
            if (digits.Length > 0)
                sheet.Add(digits, fact.Month, fact.Value);
            if (digits.StartsWith("610", StringComparison.Ordinal))
                sheet.Add("IADE:" + digits, fact.Month, fact.Value);
            if (digits.StartsWith("611", StringComparison.Ordinal))
                sheet.Add("ISKONTO:" + digits, fact.Month, fact.Value);
            if (!string.IsNullOrWhiteSpace(fact.AccountGroupCode))
                sheet.Add(fact.AccountGroupCode.Trim(), fact.Month, fact.Value);
            if (digits.Length >= 3)
            {
                string accountClass = digits.Substring(0, 3);
                if (accountClass == "740" || accountClass == "760" || accountClass == "770" || accountClass == "780")
                    sheet.Add("HESAP_" + accountClass, fact.Month, fact.Value);
                string six = SixGroupKey(digits, fact);
                if (six != null)
                    sheet.Add(six, fact.Month, Math.Abs(fact.Value));
            }
            if (!string.IsNullOrWhiteSpace(fact.MainGroupCode))
            {
                string group = fact.MainGroupCode.Trim();
                sheet.Add(group, fact.Month, fact.Value);
                sheet.Add("G:" + group, fact.Month, fact.Value);
                if (!string.IsNullOrWhiteSpace(fact.CostCenterCode))
                {
                    string cost = fact.CostCenterCode.Trim();
                    sheet.Add("C:" + group + "|" + cost, fact.Month, fact.Value);
                    if (digits.Length > 0)
                        sheet.Add("D:" + group + "|" + cost + "|" + digits, fact.Month, fact.Value);
                }
            }
            if (!string.IsNullOrWhiteSpace(fact.AccountBudgetGroup))
            {
                string accountGroup = fact.AccountBudgetGroup.Trim();
                if (!string.Equals(accountGroup, (fact.MainGroupCode ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    sheet.Add(accountGroup, fact.Month, fact.Value);
                    sheet.Add("G:" + accountGroup, fact.Month, fact.Value);
                }
            }
            if (!string.IsNullOrWhiteSpace(fact.CostCenterCode))
                sheet.Add(fact.CostCenterCode.Trim(), fact.Month, fact.Value);
        }

        /// <summary>
        /// Kapak 24–27: ana grup kartı dolu 6’lı hesap. 622 hizmet, 631 pazarlama, 632 yönetim, 66 finansman.
        /// Grubu boş hesap bu anahtarlara girmez.
        /// </summary>
        static string SixGroupKey(string digits, FactRow fact)
        {
            if (string.IsNullOrEmpty(digits) || digits[0] != '6')
                return null;
            if (string.IsNullOrWhiteSpace(fact.AccountGroupCode)
                && string.IsNullOrWhiteSpace(fact.MainGroupCode)
                && string.IsNullOrWhiteSpace(fact.AccountBudgetGroup))
                return null;
            if (digits.StartsWith("622", StringComparison.Ordinal))
                return "HESAP_622";
            if (digits.StartsWith("631", StringComparison.Ordinal))
                return "HESAP_631";
            if (digits.StartsWith("632", StringComparison.Ordinal))
                return "HESAP_632";
            if (digits.StartsWith("66", StringComparison.Ordinal))
                return "HESAP_66";
            return null;
        }

        static SheetKeySheet SourceSheet(
            ReportDef report,
            Dictionary<string, ReportDef> reports,
            Dictionary<string, List<BudgetReportResultRow>> cache)
        {
            SheetKeySheet sheet = new SheetKeySheet();
            if (report == null || reports == null || cache == null || report.SourceReportId <= 0)
                return sheet;
            ReportDef source = null;
            foreach (ReportDef item in reports.Values)
            {
                if (item.RecId == report.SourceReportId)
                {
                    source = item;
                    break;
                }
            }
            if (source == null)
                return sheet;
            string key = source.ReportCode + "|BASE|x";
            if (!cache.TryGetValue(key, out List<BudgetReportResultRow> rows))
                return sheet;
            Dictionary<string, decimal[]> totals = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            foreach (BudgetReportResultRow row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.LineCode))
                    continue;
                if (!totals.TryGetValue(row.LineCode, out decimal[] months))
                {
                    months = new decimal[13];
                    totals[row.LineCode] = months;
                }
                for (int m = 1; m <= 12; m++)
                    months[m] += row.Months[m];
            }
            foreach (KeyValuePair<string, decimal[]> pair in totals)
                sheet.AddLineIfAbsent(pair.Key, pair.Value);
            return sheet;
        }

        static SheetKeySheet LineSheet(Dictionary<string, List<BudgetReportResultRow>> byCode)
        {
            SheetKeySheet sheet = new SheetKeySheet();
            if (byCode == null)
                return sheet;
            foreach (KeyValuePair<string, List<BudgetReportResultRow>> pair in byCode)
            {
                decimal[] months = new decimal[13];
                foreach (BudgetReportResultRow row in pair.Value)
                {
                    for (int m = 1; m <= 12; m++)
                        months[m] += row.Months[m];
                }
                sheet.AddLineIfAbsent(pair.Key, months);
            }
            return sheet;
        }
    }
}
