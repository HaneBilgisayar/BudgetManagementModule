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
    }
}
