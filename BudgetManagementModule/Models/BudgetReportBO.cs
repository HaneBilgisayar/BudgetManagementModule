using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.ModuleBase;
using Sentez.Common.Security;
using Sentez.Data.BusinessObjects;
using Sentez.Data.Query;
using Sentez.Localization;

namespace BudgetManagementModule.Models
{
    [BusinessObjectExplanation("Bütçe Rapor Tanımı")]
    [SecurityModuleId((short)Modules.ExternalModule37)]
    [SecurityItemId((short)BudgetManagementModuleSecurityItems.BudgetReport)]
    public class BudgetReportBO : BusinessObjectBase
    {
        public const string TableName = "Erp_BudgetReport";
        public const string LineTable = "Erp_BudgetReportLine";
        public const string SourceTable = "Erp_BudgetReportSource";
        public const string MemberTable = "Erp_BudgetReportSourceMember";

        public BudgetReportBO(IContainerExtension container)
            : base(container, 0, "ReportCode", string.Empty, new[] { TableName })
        {
            // Tanım ekranı kapalı. Rapor motoru satırı SQL ile okur.
            KeyFields.Add(new WhereField(TableName, "CompanyId", _companyId, WhereCondition.Equal));
            KeyFields.Add(WhereField.GetIsDeletedRule(TableName));

            ValueFiller.AddRule(TableName, "IsDeleted", 0);

            Lookups.AddLookUp(TableName, "SourceReportId", true, TableName, "ReportCode", "ReportCode", "ReportName", "ReportName");

            SecurityChecker.LogicalModuleID = (short)Modules.ExternalModule37;
        }

        protected override void OnBeforePost(object sender, CancelEventArgs e)
        {
            base.OnBeforePost(sender, e);
            if (e.Cancel || Data == null || !Data.Tables.Contains(TableName))
                return;

            DataTable reports = Data.Tables[TableName];
            foreach (DataRow row in reports.Rows)
            {
                if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached)
                    continue;

                string code = BudgetDb.Str(row["ReportCode"]);
                if (string.IsNullOrWhiteSpace(code))
                {
                    ErrorMessage = SLanguage.GetString("Rapor kodu boş olamaz.");
                    e.Cancel = true;
                    return;
                }

                object exists = BudgetDb.Scalar(@"
SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK)
WHERE CompanyId=@C AND ReportCode=@Code AND ISNULL(IsDeleted,0)=0 AND RecId<>@Id",
                    BudgetDb.Args("C", _companyId, "Code", code.Trim(), "Id", row.IsNull("RecId") ? 0 : Convert.ToInt32(row["RecId"])));
                if (exists != null)
                {
                    ErrorMessage = SLanguage.GetString("Aynı şirkette bu rapor kodu zaten var: ") + code;
                    e.Cancel = true;
                    return;
                }

                int? sourceReportId = row.IsNull("SourceReportId") ? (int?)null : Convert.ToInt32(row["SourceReportId"]);
                byte level = row.IsNull("ReportLevel") ? (byte)1 : Convert.ToByte(row["ReportLevel"]);
                if (!sourceReportId.HasValue || sourceReportId.Value <= 0)
                {
                    if (level != BudgetReportLevels.Genel)
                        row["ReportLevel"] = BudgetReportLevels.Genel;
                }
                else
                {
                    DataTable src = BudgetDb.Query("SrcLvl",
                        "SELECT ReportLevel FROM Erp_BudgetReport WITH (NOLOCK) WHERE RecId=@Id AND ISNULL(IsDeleted,0)=0",
                        BudgetDb.Args("Id", sourceReportId.Value));
                    if (src.Rows.Count == 0)
                    {
                        ErrorMessage = SLanguage.GetString("Kaynak rapor bulunamadı.");
                        e.Cancel = true;
                        return;
                    }
                    byte srcLevel = Convert.ToByte(src.Rows[0]["ReportLevel"]);
                    row["ReportLevel"] = (byte)(srcLevel + 1);
                }
            }

            if (Data.Tables.Contains(LineTable))
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (DataRow line in Data.Tables[LineTable].Rows)
                {
                    if (line.RowState == DataRowState.Deleted || line.RowState == DataRowState.Detached)
                        continue;
                    string lineCode = BudgetDb.Str(line["LineCode"]);
                    int reportId = line.IsNull("ReportId") ? 0 : Convert.ToInt32(line["ReportId"]);
                    string key = reportId + "|" + lineCode;
                    if (!seen.Add(key))
                    {
                        ErrorMessage = SLanguage.GetString("Aynı raporda satır kodu tek olmalıdır: ") + lineCode;
                        e.Cancel = true;
                        return;
                    }
                }
            }

            if (Data.Tables.Contains(SourceTable))
            {
                byte reportLevel = BudgetReportLevels.Genel;
                if (reports.Rows.Count > 0 && !reports.Rows[0].IsNull("ReportLevel"))
                    reportLevel = Convert.ToByte(reports.Rows[0]["ReportLevel"]);

                foreach (DataRow src in Data.Tables[SourceTable].Rows)
                {
                    if (src.RowState == DataRowState.Deleted || src.RowState == DataRowState.Detached)
                        continue;
                    short sign = src.IsNull("Sign") ? (short)1 : Convert.ToInt16(src["Sign"]);
                    if (sign != 1 && sign != -1)
                    {
                        ErrorMessage = SLanguage.GetString("Kaynak işareti yalnız +1 veya -1 olabilir.");
                        e.Cancel = true;
                        return;
                    }
                    string kind = BudgetDb.Str(src["SourceKind"]);
                    if (reportLevel > BudgetReportLevels.Genel
                        && string.Equals(kind, BudgetReportSourceKinds.Fact, StringComparison.OrdinalIgnoreCase))
                    {
                        ErrorMessage = SLanguage.GetString("Üst katmanda Fact kaynağı kullanılamaz.");
                        e.Cancel = true;
                        return;
                    }
                }
            }
        }
    }
}
