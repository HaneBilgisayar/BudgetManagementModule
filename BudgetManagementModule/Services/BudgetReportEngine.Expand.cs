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
        static IEnumerable<BudgetReportResultRow> ExpandFact(LineDef line, SourceDef src, FactBundle facts, BudgetReportRunResult ui)
        {
            string expand = ResolveExpand(line.ExpandMode, ui, src);
            MemberFilter members = MemberFilter.Create(src.Members);
            IEnumerable<FactRow> pool = SelectPool(src, facts).Where(f => members.Allows(f));
            if (src.BudgetType == BudgetManagementConsts.GLAccountBudgetType && !string.IsNullOrEmpty(src.AccountPrefix))
                pool = pool.Where(f => (f.AccountDigits ?? BudgetCdTypeRules.Digits(f.AccountCode)).StartsWith(src.AccountPrefix, StringComparison.Ordinal));
            if (src.AccountSide.HasValue)
                pool = pool.Where(f => f.AccountSide == src.AccountSide.Value);

            Dictionary<string, BudgetReportResultRow> map = new Dictionary<string, BudgetReportResultRow>(StringComparer.OrdinalIgnoreCase);
            foreach (FactRow f in pool)
            {
                string key;
                string label;
                string account = null;
                string cost = null;
                string groupCode = null;
                string groupName = null;
                switch (expand)
                {
                    case BudgetReportExpandModes.ByService:
                        key = "S:" + f.ServiceCode;
                        label = string.IsNullOrEmpty(f.ServiceName) ? f.ServiceCode : f.ServiceName;
                        break;
                    case BudgetReportExpandModes.ByReportCard:
                        if (src.BudgetType == BudgetManagementConsts.SalesBudgetType)
                        {
                            if (string.IsNullOrEmpty(f.ServiceReportCardCode))
                            {
                                key = "S:" + f.ServiceCode;
                                label = string.IsNullOrEmpty(f.ServiceName) ? f.ServiceCode : f.ServiceName;
                            }
                            else
                            {
                                key = "RC:" + f.ServiceReportCardCode;
                                label = f.ServiceReportCardName;
                            }
                        }
                        else if (src.CdType == BudgetManagementConsts.CDTypeIncome)
                        {
                            if (string.IsNullOrEmpty(f.AccountGroupCode))
                            {
                                key = "A:" + f.AccountCode;
                                label = string.IsNullOrEmpty(f.AccountName) ? f.AccountCode : f.AccountName;
                                account = f.AccountCode;
                            }
                            else
                            {
                                key = "RC:" + f.AccountGroupCode;
                                label = f.AccountGroupName;
                            }
                        }
                        else
                        {
                            if (string.IsNullOrEmpty(f.CostReportCardCode))
                            {
                                key = "C:" + f.CostCenterCode + "|A:" + f.AccountCode;
                                label = string.IsNullOrEmpty(f.CostCenterName) ? f.CostCenterCode : f.CostCenterName;
                                account = f.AccountCode;
                                cost = f.CostCenterCode;
                            }
                            else
                            {
                                key = "RC:" + f.CostReportCardCode;
                                label = f.CostReportCardName;
                            }
                        }
                        break;
                    case BudgetReportExpandModes.ByAccount:
                        key = "A:" + f.AccountCode;
                        label = string.IsNullOrEmpty(f.AccountName) ? f.AccountCode : f.AccountName;
                        account = f.AccountCode;
                        break;
                    case BudgetReportExpandModes.ByMainGroup:
                        groupCode = string.IsNullOrEmpty(f.MainGroupCode) ? f.AccountGroupCode : f.MainGroupCode;
                        groupName = string.IsNullOrEmpty(f.MainGroupCode) ? f.AccountGroupName : f.MainGroupName;
                        key = "G:" + groupCode;
                        label = string.IsNullOrEmpty(groupName) ? groupCode : groupName;
                        break;
                    case BudgetReportExpandModes.ByCostCenter:
                        key = "C:" + f.CostCenterCode;
                        label = string.IsNullOrEmpty(f.CostCenterName) ? f.CostCenterCode : f.CostCenterName;
                        cost = f.CostCenterCode;
                        break;
                    case BudgetReportExpandModes.ByAccountAndCost:
                        key = "A:" + f.AccountCode + "|C:" + f.CostCenterCode;
                        label = (string.IsNullOrEmpty(f.CostCenterName) ? f.CostCenterCode : f.CostCenterName)
                            + " / " + (string.IsNullOrEmpty(f.AccountName) ? f.AccountCode : f.AccountName);
                        account = f.AccountCode;
                        cost = f.CostCenterCode;
                        break;
                    default:
                        key = "_";
                        label = line.Label;
                        break;
                }

                if (!map.TryGetValue(key, out BudgetReportResultRow row))
                {
                    row = NewRow(line, label, account, cost);
                    row.MainGroupCode = groupCode ?? f.MainGroupCode;
                    row.MainGroupName = groupName ?? f.MainGroupName;
                    map[key] = row;
                }
                if (f.Month >= 1 && f.Month <= 12)
                    row.Months[f.Month] += f.Value * src.Sign;
            }

            if (map.Count == 0)
            {
                BudgetReportResultRow empty = NewRow(line, line.Label, null, null);
                map["_"] = empty;
            }
            return map.Values;
        }

        static bool SameMode(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        static bool ExpenseOpens(string expand)
        {
            return SameMode(expand, BudgetReportExpandModes.ByAccount)
                || SameMode(expand, BudgetReportExpandModes.ByAccountAndCost)
                || SameMode(expand, BudgetReportExpandModes.ByCostCenter);
        }

        static string ResolveExpand(string defined, BudgetReportRunResult ui, SourceDef src)
        {
            string expand = string.IsNullOrEmpty(defined) ? BudgetReportExpandModes.None : defined;
            if (SameMode(expand, BudgetReportExpandModes.None))
                return BudgetReportExpandModes.None;
            if (ui == null)
                return expand;

            bool isExpense = src.BudgetType == BudgetManagementConsts.GLAccountBudgetType && src.CdType == BudgetManagementConsts.CDTypeExpense;
            bool isIncome = src.BudgetType == BudgetManagementConsts.GLAccountBudgetType && src.CdType == BudgetManagementConsts.CDTypeIncome;
            bool isSales = src.BudgetType == BudgetManagementConsts.SalesBudgetType;

            if (!ui.ShowCostCenter && isExpense && ExpenseOpens(expand))
                return BudgetReportExpandModes.ByMainGroup;

            if (ui.GroupByReportCard && ui.ShowAccount)
            {
                if (isSales && SameMode(expand, BudgetReportExpandModes.ByService))
                    return BudgetReportExpandModes.ByReportCard;
                if (isIncome && SameMode(expand, BudgetReportExpandModes.ByAccount))
                    return BudgetReportExpandModes.ByReportCard;
                if (isExpense && ExpenseOpens(expand))
                    return BudgetReportExpandModes.ByReportCard;
            }

            if (ui.GroupByReportCard && !ui.ShowAccount)
            {
                if (isExpense && ExpenseOpens(expand))
                    return BudgetReportExpandModes.ByCostCenter;
                if (isIncome && SameMode(expand, BudgetReportExpandModes.ByAccount))
                    return BudgetReportExpandModes.None;
            }

            if (!ui.ShowAccount && isIncome && SameMode(expand, BudgetReportExpandModes.ByAccount))
                return BudgetReportExpandModes.None;

            if (!ui.ShowAccount && isExpense
                && (SameMode(expand, BudgetReportExpandModes.ByAccount) || SameMode(expand, BudgetReportExpandModes.ByAccountAndCost)))
                return BudgetReportExpandModes.ByCostCenter;

            return expand;
        }

        static IEnumerable<FactRow> SelectPool(SourceDef src, FactBundle facts)
        {
            if (src.BudgetType == BudgetManagementConsts.SalesBudgetType)
                return facts.Sales;
            if (src.BudgetType == BudgetManagementConsts.ForexBudgetType)
                return facts.Forex;
            if (src.BudgetType == BudgetManagementConsts.GLAccountBudgetType)
            {
                if (src.CdType == BudgetManagementConsts.CDTypeExpense)
                    return facts.Expense;
                return facts.Income;
            }
            return Enumerable.Empty<FactRow>();
        }

        sealed class MemberFilter
        {
            bool _open = true;
            HashSet<string> _mainGroup;
            HashSet<string> _costCenter;
            HashSet<string> _service;
            HashSet<string> _reportCard;
            HashSet<string> _forex;
            List<string> _accountDigits;

            public bool HasCostCenter => _costCenter != null;
            public bool HasMainGroup => _mainGroup != null;

            public static MemberFilter Create(List<MemberDef> members)
            {
                MemberFilter filter = new MemberFilter();
                if (members == null || members.Count == 0)
                    return filter;
                filter._open = false;
                foreach (MemberDef member in members)
                {
                    if (string.Equals(member.MemberKind, BudgetReportMemberKinds.MainGroup, StringComparison.OrdinalIgnoreCase))
                        (filter._mainGroup ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(member.MemberCode);
                    else if (string.Equals(member.MemberKind, BudgetReportMemberKinds.CostCenter, StringComparison.OrdinalIgnoreCase))
                        (filter._costCenter ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(member.MemberCode);
                    else if (string.Equals(member.MemberKind, BudgetReportMemberKinds.Service, StringComparison.OrdinalIgnoreCase))
                        (filter._service ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(member.MemberCode);
                    else if (string.Equals(member.MemberKind, BudgetReportMemberKinds.Account, StringComparison.OrdinalIgnoreCase))
                        (filter._accountDigits ??= new List<string>()).Add(BudgetCdTypeRules.Digits(member.MemberCode));
                    else if (string.Equals(member.MemberKind, BudgetReportMemberKinds.ReportCard, StringComparison.OrdinalIgnoreCase))
                        (filter._reportCard ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(member.MemberCode);
                    else if (string.Equals(member.MemberKind, BudgetReportMemberKinds.Forex, StringComparison.OrdinalIgnoreCase))
                        (filter._forex ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(member.MemberCode);
                }
                return filter;
            }

            public bool Allows(FactRow row)
            {
                if (_open)
                    return true;
                if (_mainGroup != null && !_mainGroup.Contains(row.MainGroupCode) && !_mainGroup.Contains(row.AccountGroupCode))
                    return false;
                if (_costCenter != null && !_costCenter.Contains(row.CostCenterCode))
                    return false;
                if (_service != null && !_service.Contains(row.ServiceCode))
                    return false;
                if (_accountDigits != null && !StartsWithAny(row.AccountDigits ?? BudgetCdTypeRules.Digits(row.AccountCode), _accountDigits))
                    return false;
                if (_reportCard != null && !_reportCard.Contains(row.ServiceReportCardCode) && !_reportCard.Contains(row.CostReportCardCode) && !_reportCard.Contains(row.AccountGroupCode))
                    return false;
                if (_forex != null && !_forex.Contains(row.ForexCode))
                    return false;
                return true;
            }

            public bool Allows(BudgetReportResultRow row)
            {
                if (_open)
                    return true;
                if (_costCenter != null && !_costCenter.Contains(row.CostCenter ?? string.Empty))
                    return false;
                if (_accountDigits != null && !StartsWithAny(BudgetCdTypeRules.Digits(row.Account), _accountDigits))
                    return false;
                if (_mainGroup != null && !_mainGroup.Contains(row.LineCode) && !_mainGroup.Contains(row.Label))
                    return false;
                return true;
            }

            public bool ContainsCostCenter(string code)
            {
                return _costCenter != null && _costCenter.Contains(code ?? string.Empty);
            }

            public bool ContainsMainGroup(string code)
            {
                return _mainGroup != null && _mainGroup.Contains(code ?? string.Empty);
            }

            static bool StartsWithAny(string digits, List<string> prefixes)
            {
                string value = digits ?? string.Empty;
                for (int i = 0; i < prefixes.Count; i++)
                {
                    if (value.StartsWith(prefixes[i], StringComparison.Ordinal))
                        return true;
                }
                return false;
            }
        }

        static IEnumerable<BudgetReportResultRow> ExpandReportLine(
            LineDef line, SourceDef src, ReportDef report,
            Dictionary<string, ReportDef> reports, FactBundle facts,
            Dictionary<string, List<BudgetReportResultRow>> cache, BudgetReportRunResult ui)
        {
            ReportDef refReport = null;
            if (src.RefReportId.HasValue)
                refReport = reports.Values.FirstOrDefault(r => r.RecId == src.RefReportId.Value);
            if (refReport == null && report.SourceReportId > 0)
                refReport = reports.Values.FirstOrDefault(r => r.RecId == report.SourceReportId);
            if (refReport == null)
                throw new InvalidOperationException(SLanguage.GetString("Referans rapor bulunamadı: ") + line.LineCode);

            bool defined = refReport.Lines.Any(l => string.Equals(l.LineCode, src.RefLineCode, StringComparison.OrdinalIgnoreCase));
            if (!defined)
                throw new InvalidOperationException(SLanguage.GetString("Satır kodu bulunamadı: ") + src.RefLineCode);

            string cacheKey = refReport.ReportCode + "|BASE|x";
            if (!cache.TryGetValue(cacheKey, out List<BudgetReportResultRow> all))
            {
                // ensure base layer built without UI keys
                all = EvaluateReport(refReport, reports, facts, cache, ui, false);
                cache[cacheKey] = all;
            }

            MemberFilter members = MemberFilter.Create(src.Members);
            List<BudgetReportResultRow> matched = all
                .Where(r => string.Equals(r.LineCode, src.RefLineCode, StringComparison.OrdinalIgnoreCase))
                .Where(r => members.Allows(r))
                .ToList();

            if (members.HasCostCenter)
            {
                matched = all
                    .Where(r => string.Equals(r.LineCode, src.RefLineCode, StringComparison.OrdinalIgnoreCase))
                    .Where(r => members.ContainsCostCenter(r.CostCenter))
                    .ToList();
            }
            else if (members.HasMainGroup)
            {
                matched = all
                    .Where(r => string.Equals(r.LineCode, src.RefLineCode, StringComparison.OrdinalIgnoreCase))
                    .Where(r => members.ContainsMainGroup(r.MainGroupCode))
                    .ToList();
            }

            string expand = line.ExpandMode ?? BudgetReportExpandModes.None;
            if (string.Equals(expand, BudgetReportExpandModes.None, StringComparison.OrdinalIgnoreCase))
            {
                BudgetReportResultRow row = NewRow(line, line.Label, null, null);
                foreach (BudgetReportResultRow m in matched)
                {
                    for (int i = 1; i <= 12; i++)
                        row.Months[i] += m.Months[i] * src.Sign;
                    AddGroupCode(row, m.MainGroupCode);
                }
                return new[] { row };
            }

            Dictionary<string, BudgetReportResultRow> map = new Dictionary<string, BudgetReportResultRow>(StringComparer.OrdinalIgnoreCase);
            foreach (BudgetReportResultRow m in matched)
            {
                string key;
                string label;
                switch (expand)
                {
                    case BudgetReportExpandModes.ByReportCard:
                        key = "L:" + m.Label;
                        label = m.Label;
                        break;
                    case BudgetReportExpandModes.ByAccount:
                        key = "A:" + m.Account;
                        label = string.IsNullOrEmpty(m.Account) ? m.Label : m.Account;
                        break;
                    case BudgetReportExpandModes.ByMainGroup:
                        key = "G:" + (m.MainGroupCode ?? m.Label);
                        label = string.IsNullOrEmpty(m.MainGroupName) ? (m.MainGroupCode ?? m.Label) : m.MainGroupName;
                        break;
                    case BudgetReportExpandModes.ByCostCenter:
                        key = "C:" + m.CostCenter;
                        label = string.IsNullOrEmpty(m.CostCenter) ? m.Label : m.CostCenter;
                        break;
                    default:
                        key = "L:" + m.Label + "|" + m.Account + "|" + m.CostCenter;
                        label = m.Label;
                        break;
                }
                if (!map.TryGetValue(key, out BudgetReportResultRow row))
                {
                    row = NewRow(line, label, m.Account, m.CostCenter);
                    row.MainGroupCode = m.MainGroupCode;
                    row.MainGroupName = m.MainGroupName;
                    map[key] = row;
                }
                for (int i = 1; i <= 12; i++)
                    row.Months[i] += m.Months[i] * src.Sign;
            }
            if (map.Count == 0)
                return new[] { NewRow(line, line.Label, null, null) };
            return map.Values;
        }

        static void NumberRows(BudgetReportRunResult result)
        {
            int sira = 0;
            foreach (BudgetReportResultRow row in result.Rows)
            {
                if (!ShowsOnGrid(row, result.ShowCostCenter))
                    continue;
                sira++;
                row.Sira = sira;
                row.Marker = sira.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
