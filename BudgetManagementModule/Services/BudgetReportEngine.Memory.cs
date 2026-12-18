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
        public static BudgetReportRunResult RunMemory(
            IList<BudgetReportMemoryReport> reportSpecs,
            IList<BudgetReportMemoryFact> factSpecs,
            string reportCode,
            bool showAccount,
            bool showCostCenter,
            bool groupByReportCard)
        {
            BudgetReportRunResult result = new BudgetReportRunResult
            {
                ShowAccount = showAccount,
                ShowCostCenter = showCostCenter,
                GroupByReportCard = groupByReportCard
            };
            if (reportSpecs == null || string.IsNullOrWhiteSpace(reportCode))
            {
                result.Error = SLanguage.GetString("Rapor parametreleri eksik.");
                return result;
            }

            try
            {
                Dictionary<string, ReportDef> reports = new Dictionary<string, ReportDef>(StringComparer.OrdinalIgnoreCase);
                int nextId = 1;
                foreach (BudgetReportMemoryReport spec in reportSpecs)
                {
                    if (spec == null || string.IsNullOrWhiteSpace(spec.ReportCode))
                        continue;
                    ReportDef report = new ReportDef
                    {
                        RecId = nextId++,
                        ReportCode = spec.ReportCode.Trim(),
                        ReportLevel = spec.ReportLevel,
                        InUse = spec.InUse,
                        ShowAccount = showAccount,
                        ShowCostCenter = showCostCenter,
                        GroupByReportCard = groupByReportCard
                    };
                    int lineId = 1;
                    foreach (BudgetReportMemoryLine lineSpec in spec.Lines ?? new List<BudgetReportMemoryLine>())
                    {
                        if (lineSpec == null || !lineSpec.InUse)
                            continue;
                        LineDef line = new LineDef
                        {
                            RecId = lineId++,
                            LineCode = lineSpec.LineCode,
                            Label = lineSpec.Label ?? lineSpec.LineCode,
                            Section = lineSpec.Section,
                            SortOrder = lineSpec.SortOrder,
                            LineKind = string.IsNullOrEmpty(lineSpec.LineKind) ? BudgetReportLineKinds.Detail : lineSpec.LineKind,
                            ExpandMode = string.IsNullOrEmpty(lineSpec.ExpandMode) ? BudgetReportExpandModes.None : lineSpec.ExpandMode,
                            ValueKind = string.IsNullOrEmpty(lineSpec.ValueKind) ? BudgetReportValueKinds.Amount : lineSpec.ValueKind,
                            YearRule = string.IsNullOrEmpty(lineSpec.YearRule) ? BudgetReportYearRules.Sum : lineSpec.YearRule,
                            Marker = lineSpec.Marker,
                            Role = lineSpec.Role,
                            IncludeInTotal = lineSpec.IncludeInTotal
                        };
                        int sourceId = 1;
                        foreach (BudgetReportMemorySource sourceSpec in lineSpec.Sources ?? new List<BudgetReportMemorySource>())
                        {
                            SourceDef source = new SourceDef
                            {
                                RecId = sourceId++,
                                Sign = sourceSpec.Sign == 0 ? (short)1 : sourceSpec.Sign,
                                SourceKind = sourceSpec.SourceKind,
                                BudgetType = sourceSpec.BudgetType,
                                CdType = sourceSpec.CdType,
                                AccountPrefix = sourceSpec.AccountPrefix,
                                AccountSide = sourceSpec.AccountSide,
                                RefLineCode = sourceSpec.RefLineCode,
                                Formula = sourceSpec.Formula
                            };
                            if (sourceSpec.Members != null)
                            {
                                foreach (KeyValuePair<string, string> member in sourceSpec.Members)
                                    source.Members.Add(new MemberDef { MemberKind = member.Key, MemberCode = member.Value });
                            }
                            line.Sources.Add(source);
                        }
                        report.Lines.Add(line);
                    }
                    reports[report.ReportCode] = report;
                }

                foreach (BudgetReportMemoryReport spec in reportSpecs)
                {
                    if (spec == null || string.IsNullOrWhiteSpace(spec.SourceReportCode))
                        continue;
                    if (!reports.TryGetValue(spec.ReportCode.Trim(), out ReportDef report))
                        continue;
                    if (reports.TryGetValue(spec.SourceReportCode.Trim(), out ReportDef source))
                        report.SourceReportId = source.RecId;
                }

                if (!reports.TryGetValue(reportCode.Trim(), out ReportDef target) || !target.InUse)
                {
                    result.Error = SLanguage.GetString("Rapor tanımı bulunamadı veya kullanım dışı: ") + reportCode;
                    return result;
                }

                FactBundle facts = new FactBundle();
                foreach (BudgetReportMemoryFact fact in factSpecs ?? new List<BudgetReportMemoryFact>())
                {
                    FactRow row = new FactRow
                    {
                        BudgetType = fact.BudgetType,
                        CdType = fact.CdType,
                        Month = fact.Month,
                        Value = fact.Value,
                        ServiceCode = fact.ServiceCode,
                        ServiceName = fact.ServiceName,
                        ServiceReportCardCode = fact.ServiceReportCardCode,
                        ServiceReportCardName = fact.ServiceReportCardName,
                        AccountCode = fact.AccountCode,
                        AccountDigits = BudgetCdTypeRules.Digits(fact.AccountCode),
                        AccountName = fact.AccountName,
                        AccountGroupCode = fact.AccountGroupCode,
                        AccountGroupName = fact.AccountGroupName,
                        AccountSide = fact.AccountSide ?? ResolveAccountSide(fact.AccountCode),
                        CostCenterCode = fact.CostCenterCode,
                        CostCenterName = fact.CostCenterName,
                        MainGroupCode = fact.MainGroupCode,
                        MainGroupName = fact.MainGroupName,
                        CostReportCardCode = fact.CostReportCardCode,
                        CostReportCardName = fact.CostReportCardName,
                        ForexCode = fact.ForexCode
                    };
                    if (fact.BudgetType == BudgetManagementConsts.SalesBudgetType)
                        facts.Sales.Add(row);
                    else if (fact.BudgetType == BudgetManagementConsts.ForexBudgetType)
                        facts.Forex.Add(row);
                    else if (fact.CdType == BudgetManagementConsts.CDTypeExpense)
                        facts.Expense.Add(row);
                    else
                        facts.Income.Add(row);
                }

                bool uiKeys = string.Equals(target.ReportCode, BudgetReportCodes.Genel, StringComparison.OrdinalIgnoreCase);
                result.Rows.AddRange(BuildLoaded(target, reports, facts, result, uiKeys, null));
                ApplyShare(result.Rows);
                NumberRows(result);
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }
    }
}
