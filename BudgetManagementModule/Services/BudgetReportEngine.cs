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
    public sealed class BudgetReportRunOptions
    {
        public int CompanyId { get; set; }
        public int Year { get; set; }
        public string ReportCode { get; set; }
        public bool? ShowAccount { get; set; }
        public bool? ShowCostCenter { get; set; }
        public bool? GroupByReportCard { get; set; }

        /// <summary>Yanlışsa aynı şirket ve yıl için bellekteki tanım ve fiş kümesi kullanılır.</summary>
        public bool Reload { get; set; } = true;

        /// <summary>Aynı rapor tanımı güncel fiili kaynakla da çalışır; sonuç satırına aylık fiili yazılır.</summary>
        public bool IncludeActual { get; set; }
    }

    public sealed class BudgetReportResultRow
    {
        public string Marker { get; set; }
        /// <summary>Izgaradaki sıra. Tanım işareti (MasrafYeri, Gelir, Hizmet) burada durmaz.</summary>
        public int Sira { get; set; }
        public string LineCode { get; set; }
        public string Label { get; set; }
        public string Account { get; set; }
        public string CostCenter { get; set; }
        public string MainGroupCode { get; set; }
        public string MainGroupName { get; set; }
        public string Section { get; set; }
        public bool IncludeInTotal { get; set; }
        public string ValueKind { get; set; }
        public string YearRule { get; set; }
        public string Formula { get; set; }
        public string LineKind { get; set; }
        public string ExpandMode { get; set; }
        public decimal[] Months { get; } = new decimal[13]; // 1..12
        public decimal[] ActualMonths { get; } = new decimal[13];
        public decimal YearValue { get; set; }
        public decimal ActualYear { get; set; }
        public decimal? SharePct { get; set; }
        /// <summary>Satır Renklendirme anahtarı. Boşsa satır boyanmaz.</summary>
        public string Tone { get; set; }
    }

    public sealed class BudgetReportRunResult
    {
        public string Error { get; set; }
        public List<BudgetReportResultRow> Rows { get; } = new List<BudgetReportResultRow>();
        public bool ShowAccount { get; set; }
        public bool ShowCostCenter { get; set; }
        public bool GroupByReportCard { get; set; }
    }

    /// <summary>GENEL → ICMAL → KAPAK katman motoru. Sonuç bellekte; DB yazılmaz.</summary>
    public static class BudgetReportEngine
    {
        static readonly HashSet<string> CreditChars = new HashSet<string>(StringComparer.Ordinal) { "60", "64", "67" };
        static readonly HashSet<string> DebitChars = new HashSet<string>(StringComparer.Ordinal) { "61", "62", "63", "65", "66", "68", "69" };

        sealed class PreparedFacts
        {
            public int CompanyId;
            public int Year;
            public Dictionary<string, ReportDef> Reports;
            public FactBundle Budget;
            public FactBundle Actual;
        }

        static readonly object LiveGate = new object();
        static readonly Dictionary<string, PreparedFacts> PreparedCache = new Dictionary<string, PreparedFacts>(StringComparer.Ordinal);
        static readonly Dictionary<string, FactBundle> LiveActualCache = new Dictionary<string, FactBundle>(StringComparer.Ordinal);
        static readonly Dictionary<int, Dictionary<string, string>> CostGroupsByCompany = new Dictionary<int, Dictionary<string, string>>();
        static int LiveEpoch;

        static string LiveKey(int companyId, int year)
        {
            return companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Bu şirket ve yılın tanım ve fiili kümesini düşürür.</summary>
        public static void Forget(int companyId, int year)
        {
            lock (LiveGate)
            {
                LiveEpoch++;
                PreparedCache.Remove(LiveKey(companyId, year));
                LiveActualCache.Remove(LiveKey(companyId, year));
                CostGroupsByCompany.Remove(companyId);
            }
        }

        static FactBundle CachedLiveActual(int companyId, int year)
        {
            string key = LiveKey(companyId, year);
            int epoch;
            lock (LiveGate)
            {
                if (LiveActualCache.TryGetValue(key, out FactBundle cached))
                    return cached;
                epoch = LiveEpoch;
            }
            FactBundle loaded = LoadLiveActual(companyId, year);
            lock (LiveGate)
            {
                if (epoch != LiveEpoch)
                    return loaded;
                if (LiveActualCache.TryGetValue(key, out FactBundle raced))
                    return raced;
                LiveActualCache[key] = loaded;
                return loaded;
            }
        }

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

        #region Definition load

        sealed class ReportDef
        {
            public int RecId;
            public string ReportCode;
            public string ReportName;
            public byte ReportLevel;
            public int SourceReportId;
            public bool ShowAccount;
            public bool ShowCostCenter;
            public bool GroupByReportCard;
            public bool InUse;
            public List<LineDef> Lines = new List<LineDef>();
        }

        sealed class LineDef
        {
            public int RecId;
            public string LineCode;
            public string Label;
            public string Section;
            public int SortOrder;
            public string LineKind;
            public string ExpandMode;
            public string ValueKind;
            public string YearRule;
            public string Marker;
            public string Role;
            public bool IncludeInTotal;
            public List<SourceDef> Sources = new List<SourceDef>();
        }

        sealed class SourceDef
        {
            public int RecId;
            public short Sign;
            public string SourceKind;
            public short? BudgetType;
            public byte? CdType;
            public string Measure;
            public string AccountPrefix;
            public byte? AccountSide;
            public int? RefReportId;
            public string RefLineCode;
            public string Formula;
            public List<MemberDef> Members = new List<MemberDef>();
        }

        sealed class MemberDef
        {
            public string MemberKind;
            public string MemberCode;
        }

        static Dictionary<string, ReportDef> LoadDefinitions(int companyId)
        {
            DataTable reports = BudgetDb.Query("Rpt", @"
SELECT RecId, ReportCode, ReportName, ReportLevel, ISNULL(SourceReportId,0) SourceReportId,
  ISNULL(ShowAccount,1) ShowAccount, ISNULL(ShowCostCenter,1) ShowCostCenter, ISNULL(GroupByReportCard,0) GroupByReportCard, ISNULL(InUse,1) InUse
FROM Erp_BudgetReport WITH (NOLOCK)
WHERE CompanyId=@C AND ISNULL(IsDeleted,0)=0
ORDER BY SortOrder, RecId", BudgetDb.Args("C", companyId));

            Dictionary<int, ReportDef> byId = new Dictionary<int, ReportDef>();
            Dictionary<string, ReportDef> byCode = new Dictionary<string, ReportDef>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow r in reports.Rows)
            {
                ReportDef d = new ReportDef
                {
                    RecId = BudgetDb.Int(r["RecId"]),
                    ReportCode = BudgetDb.Str(r["ReportCode"]),
                    ReportName = BudgetDb.Str(r["ReportName"]),
                    ReportLevel = Convert.ToByte(r["ReportLevel"]),
                    SourceReportId = BudgetDb.Int(r["SourceReportId"]),
                    ShowAccount = Convert.ToBoolean(r["ShowAccount"]),
                    ShowCostCenter = Convert.ToBoolean(r["ShowCostCenter"]),
                    GroupByReportCard = Convert.ToBoolean(r["GroupByReportCard"]),
                    InUse = Convert.ToBoolean(r["InUse"])
                };
                byId[d.RecId] = d;
                byCode[d.ReportCode] = d;
            }

            if (byId.Count == 0)
                return byCode;

            DataTable lines = BudgetDb.Query("Ln", @"
SELECT RecId, ReportId, LineCode, Label, ISNULL(Section,'') Section, ISNULL(SortOrder,0) SortOrder,
  ISNULL(LineKind,'Detail') LineKind, ISNULL(ExpandMode,'None') ExpandMode, ISNULL(ValueKind,'Amount') ValueKind,
  ISNULL(YearRule,'Sum') YearRule, Marker, ISNULL(Role,N'Yok') Role, ISNULL(IncludeInTotal,1) IncludeInTotal
FROM Erp_BudgetReportLine WITH (NOLOCK)
WHERE CompanyId=@C AND ISNULL(IsDeleted,0)=0 AND ISNULL(InUse,1)=1
ORDER BY SortOrder, RecId", BudgetDb.Args("C", companyId));

            Dictionary<int, LineDef> lineById = new Dictionary<int, LineDef>();
            foreach (DataRow r in lines.Rows)
            {
                int reportId = BudgetDb.Int(r["ReportId"]);
                if (!byId.TryGetValue(reportId, out ReportDef report))
                    continue;
                LineDef line = new LineDef
                {
                    RecId = BudgetDb.Int(r["RecId"]),
                    LineCode = BudgetDb.Str(r["LineCode"]),
                    Label = BudgetDb.Str(r["Label"]),
                    Section = BudgetDb.Str(r["Section"]),
                    SortOrder = BudgetDb.Int(r["SortOrder"]),
                    LineKind = BudgetDb.Str(r["LineKind"]),
                    ExpandMode = BudgetDb.Str(r["ExpandMode"]),
                    ValueKind = BudgetDb.Str(r["ValueKind"]),
                    YearRule = BudgetDb.Str(r["YearRule"]),
                    Marker = r.IsNull("Marker") ? null : BudgetDb.Str(r["Marker"]),
                    Role = BudgetDb.Str(r["Role"]),
                    IncludeInTotal = Convert.ToBoolean(r["IncludeInTotal"])
                };
                report.Lines.Add(line);
                lineById[line.RecId] = line;
            }

            DataTable sources = BudgetDb.Query("Src", @"
SELECT RecId, LineId, ISNULL(Sign,1) Sign, ISNULL(SourceKind,'Fact') SourceKind, BudgetType, CdType, Measure,
  AccountPrefix, AccountSide, RefReportId, RefLineCode, Formula
FROM Erp_BudgetReportSource WITH (NOLOCK)
WHERE CompanyId=@C AND ISNULL(IsDeleted,0)=0
ORDER BY SortOrder, RecId", BudgetDb.Args("C", companyId));

            Dictionary<int, SourceDef> srcById = new Dictionary<int, SourceDef>();
            foreach (DataRow r in sources.Rows)
            {
                int lineId = BudgetDb.Int(r["LineId"]);
                if (!lineById.TryGetValue(lineId, out LineDef line))
                    continue;
                SourceDef s = new SourceDef
                {
                    RecId = BudgetDb.Int(r["RecId"]),
                    Sign = Convert.ToInt16(r["Sign"]),
                    SourceKind = BudgetDb.Str(r["SourceKind"]),
                    BudgetType = r.IsNull("BudgetType") ? (short?)null : Convert.ToInt16(r["BudgetType"]),
                    CdType = r.IsNull("CdType") ? (byte?)null : Convert.ToByte(r["CdType"]),
                    Measure = r.IsNull("Measure") ? null : BudgetDb.Str(r["Measure"]),
                    AccountPrefix = r.IsNull("AccountPrefix") ? null : BudgetDb.Str(r["AccountPrefix"]),
                    AccountSide = r.IsNull("AccountSide") ? (byte?)null : Convert.ToByte(r["AccountSide"]),
                    RefReportId = r.IsNull("RefReportId") ? (int?)null : BudgetDb.Int(r["RefReportId"]),
                    RefLineCode = r.IsNull("RefLineCode") ? null : BudgetDb.Str(r["RefLineCode"]),
                    Formula = r.IsNull("Formula") ? null : BudgetDb.Str(r["Formula"])
                };
                line.Sources.Add(s);
                srcById[s.RecId] = s;
            }

            DataTable members = BudgetDb.Query("Mem", @"
SELECT SourceId, MemberKind, MemberCode
FROM Erp_BudgetReportSourceMember WITH (NOLOCK)
WHERE CompanyId=@C AND ISNULL(IsDeleted,0)=0
ORDER BY SortOrder, RecId", BudgetDb.Args("C", companyId));
            foreach (DataRow r in members.Rows)
            {
                int sourceId = BudgetDb.Int(r["SourceId"]);
                if (!srcById.TryGetValue(sourceId, out SourceDef s))
                    continue;
                s.Members.Add(new MemberDef { MemberKind = BudgetDb.Str(r["MemberKind"]), MemberCode = BudgetDb.Str(r["MemberCode"]) });
            }

            return byCode;
        }

        #endregion

        #region Facts

        sealed class FactRow
        {
            public short BudgetType;
            public byte? CdType;
            public string Measure;
            public int Month;
            public decimal Value;
            public string ServiceCode;
            public string ServiceName;
            public string ServiceReportCardCode;
            public string ServiceReportCardName;
            public string AccountCode;
            public string AccountName;
            public string AccountGroupCode;
            public string AccountGroupName;
            public byte? AccountSide;
            public string CostCenterCode;
            public string CostCenterName;
            public string MainGroupCode;
            public string MainGroupName;
            public string ProjectCode;
            public string AccountBudgetGroup;
            public string CostReportCardCode;
            public string CostReportCardName;
            public string ForexCode;
            public string AccountDigits;
            public long RecId;
        }

        sealed class FactBundle
        {
            public List<FactRow> Sales = new List<FactRow>();
            public List<FactRow> Income = new List<FactRow>();
            public List<FactRow> Expense = new List<FactRow>();
            public List<FactRow> Forex = new List<FactRow>();
        }

        static FactBundle LoadFacts(int companyId, int year, bool actual)
        {
            if (actual)
                return CachedLiveActual(companyId, year);

            FactBundle b = new FactBundle();
            string filter = BudgetWriter.ActiveBudgetFilter;
            string acct = BudgetManagementConsts.BudgetAccountExpr;
            short salesType = actual ? BudgetManagementConsts.SalesActualBudgetType : BudgetManagementConsts.SalesBudgetType;
            short glType = actual ? BudgetManagementConsts.ActualBudgetType : BudgetManagementConsts.GLAccountBudgetType;
            short forexType = actual ? BudgetManagementConsts.ForexActualBudgetType : BudgetManagementConsts.ForexBudgetType;
            string incomeSide = actual ? "ISNULL(i.CDType, 0) = 0" : LedgerBudgetSide.IncomeSql("b");
            string expenseSide = actual ? "ISNULL(i.CDType, 1) = 1" : LedgerBudgetSide.ExpenseSql("b");

            DataTable sales = BudgetDb.Query(actual ? "SalesActual" : "Sales", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Quantity,0)) Qty,
  ISNULL(s.ServiceCode,N'') ServiceCode, ISNULL(s.ServiceName,N'') ServiceName,
  ISNULL(rc.BudgetGroupCode,N'') ReportCardCode, ISNULL(rc.BudgetGroupName,N'') ReportCardName
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ItemId
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = s.BudgetReportId AND ISNULL(rc.IsDeleted,0)=0
WHERE b.CompanyId=@C AND b.BudgetType={salesType}
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(s.ServiceCode,N''), ISNULL(s.ServiceName,N''), ISNULL(rc.BudgetGroupCode,N''), ISNULL(rc.BudgetGroupName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow r in sales.Rows)
            {
                b.Sales.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.SalesBudgetType,
                    Measure = BudgetReportMeasures.Quantity,
                    Month = BudgetDb.Int(r["Mon"]),
                    Value = BudgetDb.Dec(r["Qty"]),
                    ServiceCode = BudgetDb.Str(r["ServiceCode"]),
                    ServiceName = BudgetDb.Str(r["ServiceName"]),
                    ServiceReportCardCode = BudgetDb.Str(r["ReportCardCode"]),
                    ServiceReportCardName = BudgetDb.Str(r["ReportCardName"])
                });
            }

            DataTable income = BudgetDb.Query(actual ? "IncomeActual" : "Income", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Amount,0)) Amt,
  ISNULL(a.AccountCode,N'') AccountCode, ISNULL(a.AccountName,N'') AccountName,
  ISNULL(mg.BudgetGroupCode,N'') GroupCode, ISNULL(mg.BudgetGroupName,N'') GroupName
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = {acct}
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = a.BudgetGroupId AND ISNULL(mg.IsDeleted,0)=0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId,0)
WHERE b.CompanyId=@C AND b.BudgetType={glType}
  AND {incomeSide}
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(p.ProjectCode,N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(a.AccountCode,N''), ISNULL(a.AccountName,N''), ISNULL(mg.BudgetGroupCode,N''), ISNULL(mg.BudgetGroupName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow r in income.Rows)
            {
                string code = BudgetDb.Str(r["AccountCode"]);
                byte? side = ResolveAccountSide(code);
                if (side == null)
                    continue;
                b.Income.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                    CdType = BudgetManagementConsts.CDTypeIncome,
                    Measure = BudgetReportMeasures.Amount,
                    Month = BudgetDb.Int(r["Mon"]),
                    Value = BudgetDb.Dec(r["Amt"]),
                    AccountCode = code,
                    AccountDigits = BudgetCdTypeRules.Digits(code),
                    AccountName = BudgetDb.Str(r["AccountName"]),
                    AccountGroupCode = BudgetDb.Str(r["GroupCode"]),
                    AccountGroupName = BudgetDb.Str(r["GroupName"]),
                    AccountSide = side
                });
            }

            DataTable expense = BudgetDb.Query(actual ? "ExpenseActual" : "Expense", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Amount,0)) Amt,
  ISNULL(a.AccountCode,N'') AccountCode, ISNULL(a.AccountName,N'') AccountName,
  ISNULL(cc.CostCenterCode,N'') CostCenterCode, ISNULL(cc.CostCenterName,N'') CostCenterName,
  ISNULL(p.ProjectCode,N'') ProjectCode,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(mg.BudgetGroupCode, N'') END GroupCode,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupName, N'') ELSE ISNULL(mg.BudgetGroupName, N'') END GroupName,
  ISNULL(ag.BudgetGroupCode,N'') AccountBudgetGroup,
  ISNULL(rc.BudgetGroupCode,N'') ReportCardCode, ISNULL(rc.BudgetGroupName,N'') ReportCardName
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = {acct}
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId,0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(cc.BudgetGroupId,0), NULLIF(a.BudgetGroupId,0)) AND ISNULL(mg.IsDeleted,0)=0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId,0) AND ISNULL(ag.IsDeleted,0)=0
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = cc.BudgetReportId AND ISNULL(rc.IsDeleted,0)=0
WHERE b.CompanyId=@C AND b.BudgetType={glType}
  AND {expenseSide}
  AND a.AccountCode LIKE N'7%'
  AND ISNULL(p.ProjectCode,N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(a.AccountCode,N''), ISNULL(a.AccountName,N''),
  ISNULL(cc.CostCenterCode,N''), ISNULL(cc.CostCenterName,N''), ISNULL(p.ProjectCode,N''),
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(mg.BudgetGroupCode, N'') END,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupName, N'') ELSE ISNULL(mg.BudgetGroupName, N'') END,
  ISNULL(ag.BudgetGroupCode,N''),
  ISNULL(rc.BudgetGroupCode,N''), ISNULL(rc.BudgetGroupName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow r in expense.Rows)
            {
                string code = BudgetDb.Str(r["AccountCode"]);
                b.Expense.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                    CdType = BudgetManagementConsts.CDTypeExpense,
                    Measure = BudgetReportMeasures.Amount,
                    Month = BudgetDb.Int(r["Mon"]),
                    Value = BudgetDb.Dec(r["Amt"]),
                    AccountCode = code,
                    AccountDigits = BudgetCdTypeRules.Digits(code),
                    AccountName = BudgetDb.Str(r["AccountName"]),
                    CostCenterCode = BudgetDb.Str(r["CostCenterCode"]),
                    CostCenterName = BudgetDb.Str(r["CostCenterName"]),
                    ProjectCode = BudgetDb.Str(r["ProjectCode"]),
                    MainGroupCode = BudgetDb.Str(r["GroupCode"]),
                    MainGroupName = BudgetDb.Str(r["GroupName"]),
                    AccountBudgetGroup = BudgetDb.Str(r["AccountBudgetGroup"]),
                    CostReportCardCode = BudgetDb.Str(r["ReportCardCode"]),
                    CostReportCardName = BudgetDb.Str(r["ReportCardName"])
                });
            }

            DataTable forex = BudgetDb.Query(actual ? "ForexActual" : "Forex", $@"
SELECT MONTH(i.StartDate) Mon, i.RecId, ISNULL(i.ForexRate,0) Rate, ISNULL(f.ForexCode,N'') ForexCode
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId=@C AND b.BudgetType={forexType}
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
ORDER BY MONTH(i.StartDate), i.RecId",
                BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, FactRow> lastFx = new Dictionary<string, FactRow>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow r in forex.Rows)
            {
                string code = BudgetDb.Str(r["ForexCode"]);
                int mon = BudgetDb.Int(r["Mon"]);
                string key = code + "|" + mon;
                lastFx[key] = new FactRow
                {
                    BudgetType = BudgetManagementConsts.ForexBudgetType,
                    Measure = BudgetReportMeasures.ForexRate,
                    Month = mon,
                    Value = BudgetDb.Dec(r["Rate"]),
                    ForexCode = code,
                    RecId = Convert.ToInt64(r["RecId"])
                };
            }
            b.Forex.AddRange(lastFx.Values);
            return b;
        }

        /// <summary>
        /// Fiili, hazır kümeden okunur. Tonaj ItemType 1, gelir 2, gider 3, kur 4.
        /// </summary>
        static FactBundle LoadLiveActual(int companyId, int year)
        {
            FactBundle bundle = new FactBundle();
            Dictionary<string, object> yearArgs = BudgetDb.Args("C", companyId, "Y", year);
            LoadLiveSales(bundle, yearArgs);
            LoadLiveLedger(bundle, yearArgs, true);
            LoadLiveLedger(bundle, yearArgs, false);
            LoadLiveForex(bundle, yearArgs);
            return bundle;
        }

        static void LoadLiveSales(FactBundle bundle, Dictionary<string, object> yearArgs)
        {
            Dictionary<string, object> args = new Dictionary<string, object>(yearArgs)
            {
                ["TradingGroup"] = BudgetSettings.InvoiceTonnageTradingGroupId
            };
            DataTable sales = BudgetDb.Query("SalesLive", @"
SELECT i.FiscalMonth Mon, SUM(ISNULL(i.Quantity, 0)) Qty,
  ISNULL(i.ServiceCode, N'') ServiceCode, ISNULL(i.ServiceName, N'') ServiceName,
  ISNULL(rc.BudgetGroupCode, N'') ReportCardCode, ISNULL(rc.BudgetGroupName, N'') ReportCardName
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = i.BudgetReportId AND ISNULL(rc.IsDeleted, 0) = 0
WHERE a.CompanyId = @C AND a.FiscalYear = @Y AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(c.TradingGroupId, 0) = @TradingGroup
GROUP BY i.FiscalMonth, ISNULL(i.ServiceCode, N''), ISNULL(i.ServiceName, N''), ISNULL(rc.BudgetGroupCode, N''), ISNULL(rc.BudgetGroupName, N'')", args);
            foreach (DataRow row in sales.Rows)
            {
                bundle.Sales.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.SalesBudgetType,
                    Measure = BudgetReportMeasures.Quantity,
                    Month = BudgetDb.Int(row["Mon"]),
                    Value = BudgetDb.Dec(row["Qty"]),
                    ServiceCode = BudgetDb.Str(row["ServiceCode"]),
                    ServiceName = BudgetDb.Str(row["ServiceName"]),
                    ServiceReportCardCode = BudgetDb.Str(row["ReportCardCode"]),
                    ServiceReportCardName = BudgetDb.Str(row["ReportCardName"])
                });
            }
        }

        static void LoadLiveLedger(FactBundle bundle, Dictionary<string, object> yearArgs, bool income)
        {
            string amount = income
                ? "SUM(ISNULL(gi.Credit, 0) - ISNULL(gi.Debit, 0))"
                : "SUM(ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0))";
            string accountFilter = income ? BudgetActualService.IncomeAccountFilter : BudgetActualService.ExpenseAccountFilter;
            string dimensions = income
                ? @"CAST(N'' AS NVARCHAR(50)) CostCenterCode, CAST(N'' AS NVARCHAR(200)) CostCenterName, CAST(N'' AS NVARCHAR(50)) ProjectCode,
  CAST(N'' AS NVARCHAR(50)) AccountBudgetGroup, CAST(N'' AS NVARCHAR(50)) ReportCardCode, CAST(N'' AS NVARCHAR(200)) ReportCardName"
                : @"ISNULL(cc.CostCenterCode, N'') CostCenterCode, ISNULL(cc.CostCenterName, N'') CostCenterName,
  ISNULL(p.ProjectCode, N'') ProjectCode, ISNULL(ag.BudgetGroupCode, N'') AccountBudgetGroup,
  ISNULL(rc.BudgetGroupCode, N'') ReportCardCode, ISNULL(rc.BudgetGroupName, N'') ReportCardName";
            string joins = income
                ? @"LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(gi.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = a.BudgetGroupId AND ISNULL(mg.IsDeleted, 0) = 0"
                : @"LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(gi.CostCenterId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(gi.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(cc.BudgetGroupId, 0), NULLIF(a.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = cc.BudgetReportId AND ISNULL(rc.IsDeleted, 0) = 0";
            string group = income
                ? "MONTH(gi.ReceiptDate), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N'')"
                : @"MONTH(gi.ReceiptDate), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),
  ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), ISNULL(p.ProjectCode, N''),
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(mg.BudgetGroupCode, N'') END,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupName, N'') ELSE ISNULL(mg.BudgetGroupName, N'') END,
  ISNULL(ag.BudgetGroupCode, N''),
  ISNULL(rc.BudgetGroupCode, N''), ISNULL(rc.BudgetGroupName, N'')";
            string groupCode = income
                ? "ISNULL(mg.BudgetGroupCode, N'') GroupCode, ISNULL(mg.BudgetGroupName, N'') GroupName,"
                : @"CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(mg.BudgetGroupCode, N'') END GroupCode,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupName, N'') ELSE ISNULL(mg.BudgetGroupName, N'') END GroupName,";
            DataTable table = BudgetDb.Query(income ? "IncomeLive" : "ExpenseLive", @"
SELECT MONTH(gi.ReceiptDate) Mon, " + amount + @" Amt,
  ISNULL(a.AccountCode, N'') AccountCode, ISNULL(a.AccountName, N'') AccountName,
  " + groupCode + @"
  " + dimensions + @"
FROM " + BudgetSql.ApprovedActual + @" gi
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) g ON g.RecId = gi.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
" + joins + @"
WHERE g.CompanyId = @C
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND gi.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)"
                + BudgetActualService.ReceiptFilter + accountFilter + @"
GROUP BY " + group, yearArgs);
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["AccountCode"]);
                if (income)
                {
                    byte? side = ResolveAccountSide(code);
                    if (side == null)
                        continue;
                    bundle.Income.Add(new FactRow
                    {
                        BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                        CdType = BudgetManagementConsts.CDTypeIncome,
                        Measure = BudgetReportMeasures.Amount,
                        Month = BudgetDb.Int(row["Mon"]),
                        Value = BudgetDb.Dec(row["Amt"]),
                        AccountCode = code,
                        AccountDigits = BudgetCdTypeRules.Digits(code),
                        AccountName = BudgetDb.Str(row["AccountName"]),
                        AccountGroupCode = BudgetDb.Str(row["GroupCode"]),
                        AccountGroupName = BudgetDb.Str(row["GroupName"]),
                        AccountSide = side
                    });
                    continue;
                }
                bundle.Expense.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                    CdType = BudgetManagementConsts.CDTypeExpense,
                    Measure = BudgetReportMeasures.Amount,
                    Month = BudgetDb.Int(row["Mon"]),
                    Value = BudgetDb.Dec(row["Amt"]),
                    AccountCode = code,
                    AccountDigits = BudgetCdTypeRules.Digits(code),
                    AccountName = BudgetDb.Str(row["AccountName"]),
                    CostCenterCode = BudgetDb.Str(row["CostCenterCode"]),
                    CostCenterName = BudgetDb.Str(row["CostCenterName"]),
                    ProjectCode = BudgetDb.Str(row["ProjectCode"]),
                    MainGroupCode = BudgetDb.Str(row["GroupCode"]),
                    MainGroupName = BudgetDb.Str(row["GroupName"]),
                    AccountBudgetGroup = BudgetDb.Str(row["AccountBudgetGroup"]),
                    CostReportCardCode = BudgetDb.Str(row["ReportCardCode"]),
                    CostReportCardName = BudgetDb.Str(row["ReportCardName"])
                });
            }
        }

        static void LoadLiveForex(FactBundle bundle, Dictionary<string, object> yearArgs)
        {
            DataTable forex = BudgetDb.Query("ForexLive", @"
SELECT MONTH(r.RateDate) Mon, AVG(CAST(r.Price AS DECIMAL(28, 8))) Rate, ISNULL(f.ForexCode, N'') ForexCode
FROM " + BudgetSql.ForexRates + @" r
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId AND ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.InUse, 0) = 1
WHERE r.RateDate >= DATEFROMPARTS(@Y, 1, 1) AND r.RateDate < DATEFROMPARTS(@Y + 1, 1, 1) AND ISNULL(r.Price, 0) <> 0
GROUP BY MONTH(r.RateDate), ISNULL(f.ForexCode, N'')", yearArgs);
            foreach (DataRow row in forex.Rows)
            {
                bundle.Forex.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.ForexBudgetType,
                    Measure = BudgetReportMeasures.ForexRate,
                    Month = BudgetDb.Int(row["Mon"]),
                    Value = decimal.Round(BudgetDb.Dec(row["Rate"]), 8, MidpointRounding.AwayFromZero),
                    ForexCode = BudgetDb.Str(row["ForexCode"])
                });
            }
        }

        static byte? ResolveAccountSide(string accountCode)
        {
            string digits = BudgetCdTypeRules.Digits(accountCode);
            if (digits.Length < 2 || digits[0] != '6')
                return null;
            string two = digits.Substring(0, 2);
            if (CreditChars.Contains(two))
                return BudgetReportAccountSides.Credit;
            if (DebitChars.Contains(two))
                return BudgetReportAccountSides.Debit;
            return null;
        }

        #endregion

        #region Evaluate

        static List<BudgetReportResultRow> EvaluateReport(
            ReportDef report,
            Dictionary<string, ReportDef> reports,
            FactBundle facts,
            Dictionary<string, List<BudgetReportResultRow>> cache,
            BudgetReportRunResult ui,
            bool applyUiKeys)
        {
            List<BudgetReportResultRow> rows = new List<BudgetReportResultRow>();
            Dictionary<string, List<BudgetReportResultRow>> byCode = new Dictionary<string, List<BudgetReportResultRow>>(StringComparer.OrdinalIgnoreCase);
            SheetKeySheet ggSheet = null;

            foreach (LineDef line in report.Lines.OrderBy(l => l.SortOrder).ThenBy(l => l.RecId))
            {
                if (string.Equals(line.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase))
                {
                    BudgetReportResultRow hdr = NewRow(line, line.Label, null, null);
                    rows.Add(hdr);
                    byCode[line.LineCode] = new List<BudgetReportResultRow> { hdr };
                    continue;
                }

                List<BudgetReportResultRow> produced = new List<BudgetReportResultRow>();
                BudgetReportResultRow formulaRow = null;
                foreach (SourceDef src in line.Sources)
                {
                    if (src.Sign != 1 && src.Sign != -1)
                        throw new InvalidOperationException(SLanguage.GetString("Kaynak işareti yalnız +1 veya -1 olabilir: ") + line.LineCode);

                    if (string.Equals(src.SourceKind, BudgetReportSourceKinds.Fact, StringComparison.OrdinalIgnoreCase))
                    {
                        if (report.ReportLevel > BudgetReportLevels.Genel)
                            throw new InvalidOperationException(SLanguage.GetString("Üst katmanda Fact kaynağı yasaktır: ") + line.LineCode);
                        produced.AddRange(ExpandFact(line, src, facts, applyUiKeys ? ui : null));
                    }
                    else if (string.Equals(src.SourceKind, BudgetReportSourceKinds.ReportLine, StringComparison.OrdinalIgnoreCase))
                    {
                        produced.AddRange(ExpandReportLine(line, src, report, reports, facts, cache, ui));
                    }
                    else if (string.Equals(src.SourceKind, BudgetReportSourceKinds.Formula, StringComparison.OrdinalIgnoreCase))
                    {
                        BudgetReportResultRow part = EvalFormula(line, src, report, reports, facts, cache, byCode, ref ggSheet);
                        if (formulaRow == null)
                            formulaRow = part;
                        else
                        {
                            for (int m = 1; m <= 12; m++)
                                formulaRow.Months[m] += part.Months[m];
                        }
                    }
                }

                if (formulaRow != null)
                    produced.Add(formulaRow);

                if (formulaRow == null && ClosesSources(line) && produced.Count > 1)
                    produced = new List<BudgetReportResultRow> { SumSources(line, produced) };

                if (produced.Count == 0 && !string.Equals(line.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase))
                {
                    BudgetReportResultRow empty = NewRow(line, line.Label, null, null);
                    ApplyYear(empty);
                    produced.Add(empty);
                }

                if (produced.Count == 1)
                {
                    string defined = DefinedGroupCode(line);
                    if (!string.IsNullOrWhiteSpace(defined))
                        produced[0].MainGroupCode = defined;
                }

                foreach (BudgetReportResultRow r in produced)
                {
                    ApplyYear(r);
                    rows.Add(r);
                }
                byCode[line.LineCode] = produced;
            }
            return rows;
        }

        static bool ClosesSources(LineDef line)
        {
            string expand = (line.ExpandMode ?? string.Empty).Trim();
            return expand.Length == 0
                || string.Equals(expand, BudgetReportExpandModes.None, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Kapak kalemi birden fazla Bütçe Raporu satırını okur. ExpandMode None iken hepsi tek satırda toplanır.
        /// DETERJAN, YIKAMA_DET ile KURU_DET toplamıdır ve adı Deterjan Giderleri kalır.
        /// </summary>
        static BudgetReportResultRow SumSources(LineDef line, List<BudgetReportResultRow> parts)
        {
            BudgetReportResultRow row = NewRow(line, line.Label, null, null);
            foreach (BudgetReportResultRow part in parts)
            {
                for (int month = 1; month <= 12; month++)
                    row.Months[month] += part.Months[month];
                AddGroupCode(row, part.MainGroupCode);
            }
            return row;
        }

        static string DefinedGroupCode(LineDef line)
        {
            if (line == null)
                return string.Empty;
            List<string> codes = new List<string>();
            foreach (SourceDef source in line.Sources)
            {
                foreach (MemberDef member in source.Members)
                {
                    if (string.Equals(member.MemberKind, BudgetReportMemberKinds.MainGroup, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(member.MemberKind, BudgetReportMemberKinds.ReportCard, StringComparison.OrdinalIgnoreCase))
                        AddCode(codes, member.MemberCode);
                    else if (string.Equals(member.MemberKind, BudgetReportMemberKinds.CostCenter, StringComparison.OrdinalIgnoreCase))
                        AddCode(codes, CostGroup(member.MemberCode));
                }
                AddFormulaGroups(codes, source.Formula);
            }
            return string.Join(", ", codes);
        }

        static void AddGroupCode(BudgetReportResultRow row, string code)
        {
            if (row == null || string.IsNullOrWhiteSpace(code))
                return;
            if (string.IsNullOrWhiteSpace(row.MainGroupCode))
            {
                row.MainGroupCode = code.Trim();
                return;
            }
            List<string> codes = new List<string>();
            foreach (string part in row.MainGroupCode.Split(','))
                AddCode(codes, part);
            foreach (string part in code.Split(','))
                AddCode(codes, part);
            row.MainGroupCode = string.Join(", ", codes);
        }

        static void AddFormulaGroups(List<string> codes, string formula)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return;
            int index = 0;
            while (index < formula.Length)
            {
                int at = formula.IndexOf("GG.", index, StringComparison.OrdinalIgnoreCase);
                if (at < 0)
                    return;
                int start = at + 3;
                int end = start;
                while (end < formula.Length && IsGroupChar(formula[end]))
                    end++;
                AddGroupToken(codes, formula.Substring(start, end - start));
                index = end;
            }
        }

        static void AddGroupToken(List<string> codes, string token)
        {
            string text = (token ?? string.Empty).Trim();
            if (text.Length == 0 || text == "*" || text.StartsWith("T:", StringComparison.OrdinalIgnoreCase))
                return;
            if (text.StartsWith("HESAP", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("IADE", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("ISKONTO", StringComparison.OrdinalIgnoreCase)
                || text.Equals("TONAJ", StringComparison.OrdinalIgnoreCase)
                || text.Equals("KUR", StringComparison.OrdinalIgnoreCase))
                return;
            if (text.StartsWith("D:", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                text = text.Substring(2);
            int bar = text.IndexOf('|');
            if (bar >= 0)
                text = text.Substring(0, bar);
            int colon = text.IndexOf(':');
            if (colon >= 0)
                text = text.Substring(0, colon);
            AddCode(codes, text);
        }

        static bool IsGroupChar(char value)
        {
            return char.IsLetterOrDigit(value) || value == '_' || value == ':' || value == '|' || value == '*';
        }

        static void AddCode(List<string> codes, string code)
        {
            string text = (code ?? string.Empty).Trim();
            if (text.Length == 0 || text == "*")
                return;
            for (int i = 0; i < codes.Count; i++)
            {
                if (string.Equals(codes[i], text, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            codes.Add(text);
        }

        static string CostGroup(string costCenterCode)
        {
            string code = (costCenterCode ?? string.Empty).Trim();
            if (code.Length == 0)
                return string.Empty;
            Dictionary<string, string> map = CostGroups();
            string group;
            return map.TryGetValue(code, out group) ? group : string.Empty;
        }

        static Dictionary<string, string> CostGroups()
        {
            int companyId = BudgetDb.CompanyId;
            lock (LiveGate)
            {
                Dictionary<string, string> cached;
                if (companyId > 0 && CostGroupsByCompany.TryGetValue(companyId, out cached))
                    return cached;
            }
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (companyId > 0)
            {
                DataTable table = BudgetDb.Query("ButceAnaGrupMasraf", @"
SELECT ISNULL(c.CostCenterCode, N'') Code, ISNULL(g.BudgetGroupCode, N'') GroupCode
FROM Erp_CostCenter c WITH (NOLOCK)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
  ON g.RecId = NULLIF(c.BudgetGroupId, 0) AND ISNULL(g.IsDeleted, 0) = 0
WHERE c.CompanyId = @C AND ISNULL(c.IsDeleted, 0) = 0", BudgetDb.Args("C", companyId));
                foreach (DataRow row in table.Rows)
                {
                    string code = BudgetDb.Str(row["Code"]).Trim();
                    string group = BudgetDb.Str(row["GroupCode"]).Trim();
                    if (code.Length > 0 && group.Length > 0 && !map.ContainsKey(code))
                        map[code] = group;
                }
            }
            if (companyId > 0)
            {
                lock (LiveGate)
                    CostGroupsByCompany[companyId] = map;
            }
            return map;
        }

        static BudgetReportResultRow NewRow(LineDef line, string label, string account, string costCenter)
        {
            return new BudgetReportResultRow
            {
                Marker = line.Marker,
                LineCode = line.LineCode,
                Label = label ?? line.Label,
                Account = account,
                CostCenter = costCenter,
                Section = line.Section,
                IncludeInTotal = line.IncludeInTotal,
                ValueKind = line.ValueKind,
                YearRule = line.YearRule,
                LineKind = line.LineKind,
                ExpandMode = line.ExpandMode
            };
        }

        static void ApplyYear(BudgetReportResultRow row)
        {
            if (string.Equals(row.YearRule, BudgetReportYearRules.AverageNonZero, StringComparison.OrdinalIgnoreCase))
            {
                int n = 0;
                decimal sum = 0m;
                for (int m = 1; m <= 12; m++)
                {
                    if (row.Months[m] != 0m)
                    {
                        sum += row.Months[m];
                        n++;
                    }
                }
                row.YearValue = n == 0 ? 0m : Math.Round(sum / n, 6, MidpointRounding.AwayFromZero);
            }
            else if (string.Equals(row.YearRule, BudgetReportYearRules.Recompute, StringComparison.OrdinalIgnoreCase)
                     && !string.IsNullOrWhiteSpace(row.Formula))
            {
                // Year already set by formula evaluator for Recompute
            }
            else
            {
                decimal sum = 0m;
                for (int m = 1; m <= 12; m++)
                    sum += row.Months[m];
                row.YearValue = sum;
            }
        }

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

        static BudgetReportResultRow EvalFormula(
            LineDef line, SourceDef src, ReportDef report,
            Dictionary<string, ReportDef> reports, FactBundle facts,
            Dictionary<string, List<BudgetReportResultRow>> cache,
            Dictionary<string, List<BudgetReportResultRow>> byCode,
            ref SheetKeySheet ggSheet)
        {
            BudgetReportResultRow row = NewRow(line, line.Label, null, null);
            row.Formula = src.Formula;
            string formula = src.Formula ?? string.Empty;
            if (SheetFormula.IsSheet(formula))
            {
                try
                {
                    if (ggSheet == null)
                        ggSheet = BuildGelirGiderSheet(facts, reports, cache);
                    SheetKeySheet tb = SourceSheet(report, reports, cache);
                    SheetKeySheet self = LineSheet(byCode);
                    for (int m = 1; m <= 12; m++)
                        row.Months[m] = SheetFormula.Eval(formula, m, ggSheet, tb, self) * src.Sign;
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(SLanguage.GetString("Formül hatası (") + line.LineCode + "): " + ex.Message);
                }
                decimal year = 0m;
                for (int m = 1; m <= 12; m++)
                    year += row.Months[m];
                row.YearValue = year;
                return row;
            }

            Dictionary<string, CoverLine> values = ToCoverValues(byCode);
            string unknown;
            try
            {
                unknown = UnknownFormulaCode(formula, values);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(SLanguage.GetString("Formül hatası (") + line.LineCode + "): " + ex.Message);
            }
            if (unknown != null)
                throw new InvalidOperationException(SLanguage.GetString("Bilinmeyen satır kodu: ") + unknown + " (" + line.LineCode + ")");

            decimal RoleSum(string token, int month) => RoleMonth(report.Lines, byCode, token, month);
            decimal SectionSum(string token, int month) => SectionMonth(report.Lines, byCode, token, month);

            for (int m = 1; m <= 12; m++)
            {
                try
                {
                    row.Months[m] = CoverFormulaEngine.EvalMonth(formula, m, values, RoleSum, SectionSum) * src.Sign;
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(SLanguage.GetString("Formül hatası (") + line.LineCode + "): " + ex.Message);
                }
            }

            if (string.Equals(line.YearRule, BudgetReportYearRules.Recompute, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    row.YearValue = CoverFormulaEngine.EvalYear(
                        formula, values, RoleSum, SectionSum,
                        id => YearOf(id, report.Lines, byCode, values)) * src.Sign;
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(SLanguage.GetString("Yıl formül hatası (") + line.LineCode + "): " + ex.Message);
                }
            }
            return row;
        }

        static readonly HashSet<string> FormulaTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "GELIR", "GIDER", "DIGER", "IADE", "ISKONTO", "AMORT", "FINANS",
            "ABS", "DIV", "PCT", "SUM", "AVG", "Y"
        };

        static string UnknownFormulaCode(string formula, Dictionary<string, CoverLine> values)
        {
            foreach (string token in CoverFormulaEngine.Tokenize(formula))
            {
                if (token.Length == 0 || !char.IsLetter(token[0]))
                    continue;
                if (FormulaTokens.Contains(token))
                    continue;
                if (!values.ContainsKey(token))
                    return token;
            }
            return null;
        }

        static Dictionary<string, CoverLine> ToCoverValues(Dictionary<string, List<BudgetReportResultRow>> byCode)
        {
            Dictionary<string, CoverLine> values = new Dictionary<string, CoverLine>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, List<BudgetReportResultRow>> kv in byCode)
            {
                CoverLine cl = new CoverLine { Code = kv.Key, Label = kv.Key, Months = new decimal[13] };
                foreach (BudgetReportResultRow r in kv.Value)
                {
                    for (int m = 1; m <= 12; m++)
                        cl.Months[m] += r.Months[m];
                }
                decimal total = 0m;
                for (int m = 1; m <= 12; m++)
                    total += cl.Months[m];
                cl.Total = total;
                values[kv.Key] = cl;
            }
            return values;
        }

        static decimal SectionMonth(List<LineDef> lines, Dictionary<string, List<BudgetReportResultRow>> byCode, string token, int month)
        {
            string section = string.Equals(token, "GIDER", StringComparison.OrdinalIgnoreCase)
                ? BudgetReportSections.Gider : BudgetReportSections.Gelir;
            string headerCode = section == BudgetReportSections.Gider ? "GIDER_HDR" : "GELIR_HDR";
            string totalCode = section == BudgetReportSections.Gider ? "GIDER_TOP" : "GELIR_TOP";
            int headerOrder = lines.FirstOrDefault(t => string.Equals(t.LineCode, headerCode, StringComparison.OrdinalIgnoreCase))?.SortOrder ?? int.MinValue;
            int totalOrder = lines.FirstOrDefault(t => string.Equals(t.LineCode, totalCode, StringComparison.OrdinalIgnoreCase))?.SortOrder ?? int.MaxValue;
            decimal sum = 0m;
            foreach (LineDef def in lines)
            {
                if (def.SortOrder <= headerOrder || def.SortOrder >= totalOrder)
                    continue;
                if (!string.Equals(def.Section, section, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.Equals(def.LineKind, BudgetReportLineKinds.Detail, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!def.IncludeInTotal)
                    continue;
                if (!byCode.TryGetValue(def.LineCode, out List<BudgetReportResultRow> list))
                    continue;
                foreach (BudgetReportResultRow r in list)
                    sum += r.Months[month];
            }
            return sum;
        }

        static decimal RoleMonth(List<LineDef> lines, Dictionary<string, List<BudgetReportResultRow>> byCode, string token, int month)
        {
            string role = (token ?? string.Empty).ToUpperInvariant() switch
            {
                "DIGER" => CoverRoles.DigerFaaliyet,
                "IADE" => CoverRoles.Iade,
                "ISKONTO" => CoverRoles.Iskonto,
                "AMORT" => CoverRoles.Amortisman,
                "FINANS" => CoverRoles.Finansman,
                _ => CoverRoles.Yok
            };
            if (role == CoverRoles.Yok)
                return 0m;
            decimal sum = 0m;
            foreach (LineDef def in lines.Where(t => string.Equals(t.Role, role, StringComparison.OrdinalIgnoreCase)))
            {
                if (!byCode.TryGetValue(def.LineCode, out List<BudgetReportResultRow> list))
                    continue;
                foreach (BudgetReportResultRow r in list)
                    sum += r.Months[month];
            }
            return sum;
        }

        static decimal YearOf(
            string id, List<LineDef> lines, Dictionary<string, List<BudgetReportResultRow>> byCode, Dictionary<string, CoverLine> values)
        {
            if (string.Equals(id, "GELIR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "GIDER", StringComparison.OrdinalIgnoreCase))
            {
                decimal total = 0m;
                for (int m = 1; m <= 12; m++)
                    total += SectionMonth(lines, byCode, id, m);
                return total;
            }
            if (string.Equals(id, "DIGER", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "IADE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "ISKONTO", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "AMORT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "FINANS", StringComparison.OrdinalIgnoreCase))
            {
                decimal total = 0m;
                for (int m = 1; m <= 12; m++)
                    total += RoleMonth(lines, byCode, id, m);
                return total;
            }
            return values.TryGetValue(id, out CoverLine line) ? line.Total : 0m;
        }

        #endregion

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

    public sealed class BudgetReportMemoryReport
    {
        public string ReportCode;
        public byte ReportLevel = BudgetReportLevels.Genel;
        public string SourceReportCode;
        public bool InUse = true;
        public List<BudgetReportMemoryLine> Lines = new List<BudgetReportMemoryLine>();
    }

    public sealed class BudgetReportMemoryLine
    {
        public string LineCode;
        public string Label;
        public string Section;
        public int SortOrder;
        public string LineKind = BudgetReportLineKinds.Detail;
        public string ExpandMode = BudgetReportExpandModes.None;
        public string ValueKind = BudgetReportValueKinds.Amount;
        public string YearRule = BudgetReportYearRules.Sum;
        public string Marker;
        public string Role;
        public bool IncludeInTotal = true;
        public bool InUse = true;
        public List<BudgetReportMemorySource> Sources = new List<BudgetReportMemorySource>();
    }

    public sealed class BudgetReportMemorySource
    {
        public short Sign = 1;
        public string SourceKind;
        public short? BudgetType;
        public byte? CdType;
        public string AccountPrefix;
        public byte? AccountSide;
        public string RefLineCode;
        public string Formula;
        public List<KeyValuePair<string, string>> Members = new List<KeyValuePair<string, string>>();
    }

    public sealed class BudgetReportMemoryFact
    {
        public short BudgetType;
        public byte? CdType;
        public int Month;
        public decimal Value;
        public string ServiceCode;
        public string ServiceName;
        public string ServiceReportCardCode;
        public string ServiceReportCardName;
        public string AccountCode;
        public string AccountName;
        public string AccountGroupCode;
        public string AccountGroupName;
        public byte? AccountSide;
        public string CostCenterCode;
        public string CostCenterName;
        public string MainGroupCode;
        public string MainGroupName;
        public string CostReportCardCode;
        public string CostReportCardName;
        public string ForexCode;
    }
}
