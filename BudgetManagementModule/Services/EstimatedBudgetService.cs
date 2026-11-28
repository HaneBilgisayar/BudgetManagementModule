using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Tahmini bütçe katman 2'dir. Genel raporda katalog kodu yoksa tanım yazılmaz.
    /// Fiş tablosuna yazmaz.
    /// </summary>
    public static class EstimatedBudgetService
    {
        public const string Code = "tahminibutce";
        public const string CoverCode = "tahminibutcekapak";

        public static readonly string[] GelirGiderLines =
        {
            "TONAJ", "KUR", "GELIR", "DIGER_FAAL", "FAIZ", "GELIR_TOP", "BRUT_KG", "SATIS_KG", "NET_KG", "FX_GELIR",
            "GIDER_GELIR", "HESAP_740", "HESAP_760", "HESAP_770", "HESAP_780", "IADE", "ISKONTO", "GD_HESAP",
            "GIDER_TOP", "GIDER_GRUP", "MASRAF", "DEMIRBAS", "FINANS", "KUR_FARK", "AMORTISMAN", "GIDER_TOP_ALT",
            "GIDER_KG", "AMORT_HARIC_KG", "EBITDA_KG", "KAR", "KAR_AMORT", "EBITDA"
        };

        public static string Ensure(int companyId, int userId)
        {
            if (companyId <= 0)
                return null;
            if (!BudgetReportSeed.TableExists())
                return BudgetReportSeed.MissingTableMessage();
            if (Exists(companyId, Code))
                return EnsureLines(companyId, userId);

            List<string> missing = Missing(companyId);
            if (missing.Count > 0)
                return "Tahmini bütçe yazılmadı. Genel raporda olmayan satır kodu: " + string.Join(", ", missing);

            return Write(companyId, userId);
        }

        static string EnsureLines(int companyId, int userId)
        {
            int raporId = ReportId(companyId, Code);
            if (raporId <= 0)
                return null;
            int sourceId = SourceReportId(companyId, raporId);
            if (sourceId <= 0)
            {
                sourceId = FirstReportId(companyId, 1);
                if (sourceId <= 0 || sourceId == raporId)
                    return "Tahmini bütçenin kaynak raporu yok.";
                string linkErr = BudgetDb.Execute(
                    "UPDATE Erp_BudgetReport SET SourceReportId=@S, UpdatedAt=GETDATE(), UpdatedBy=@U WHERE RecId=@Id AND CompanyId=@C",
                    BudgetDb.Args("S", sourceId, "U", userId, "Id", raporId, "C", companyId));
                if (linkErr != null)
                    return linkErr;
            }

            string err = null;
            if (LineCount(companyId, raporId) == 0)
            {
                if (LineCount(companyId, sourceId) == 0)
                    return "Tahmini bütçe açılamadı. Kaynak raporda satır yok.";
                err = CopyLines(companyId, userId, raporId, sourceId);
            }
            if (err != null)
                return err;

            int kapakId = ReportId(companyId, CoverCode);
            if (kapakId > 0 && LineCount(companyId, kapakId) == 0 && LineCount(companyId, raporId) > 0)
            {
                string linkErr = BudgetDb.Execute(
                    "UPDATE Erp_BudgetReport SET SourceReportId=@S, UpdatedAt=GETDATE(), UpdatedBy=@U WHERE RecId=@Id AND CompanyId=@C AND (SourceReportId IS NULL OR SourceReportId=0)",
                    BudgetDb.Args("S", raporId, "U", userId, "Id", kapakId, "C", companyId));
                if (linkErr != null)
                    return linkErr;
                err = CopyLines(companyId, userId, kapakId, raporId);
            }
            return err;
        }

        static int ReportId(int companyId, string code)
        {
            object id = BudgetDb.Scalar(
                "SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId=@C AND ReportCode=@Code AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Code", code));
            return BudgetDb.Int(id);
        }

        static int SourceReportId(int companyId, int reportId)
        {
            object id = BudgetDb.Scalar(
                "SELECT ISNULL(SourceReportId,0) FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId=@C AND RecId=@Id AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Id", reportId));
            return BudgetDb.Int(id);
        }

        static int FirstReportId(int companyId, int level)
        {
            object id = BudgetDb.Scalar(
                "SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId=@C AND ReportLevel=@L AND ISNULL(IsDeleted,0)=0 AND ISNULL(InUse,1)=1 ORDER BY SortOrder, RecId",
                BudgetDb.Args("C", companyId, "L", level));
            return BudgetDb.Int(id);
        }

        static int LineCount(int companyId, int reportId)
        {
            object n = BudgetDb.Scalar(
                "SELECT COUNT(1) FROM Erp_BudgetReportLine WITH (NOLOCK) WHERE CompanyId=@C AND ReportId=@R AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "R", reportId));
            return BudgetDb.Int(n);
        }

        static string CopyLines(int companyId, int userId, int targetId, int sourceId)
        {
            var lines = BudgetDb.Query("TbCopy", @"
SELECT LineCode, ISNULL(Label, LineCode) Label, ISNULL(SortOrder,0) SortOrder, ISNULL(Section, N'') Section
FROM Erp_BudgetReportLine WITH (NOLOCK)
WHERE CompanyId=@C AND ReportId=@R AND ISNULL(IsDeleted,0)=0 AND ISNULL(InUse,1)=1
ORDER BY SortOrder, RecId", BudgetDb.Args("C", companyId, "R", sourceId));
            if (lines.Rows.Count == 0)
                return "Tahmini bütçe açılamadı. Kaynak raporda satır yok.";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Now DATETIME = GETDATE();");
            sb.AppendLine("DECLARE @LineId INT;");
            foreach (System.Data.DataRow row in lines.Rows)
            {
                string code = Sql(BudgetDb.Str(row["LineCode"]));
                if (code.Length == 0)
                    continue;
                string label = Sql(BudgetDb.Str(row["Label"]));
                string section = Sql(BudgetDb.Str(row["Section"]));
                int sort = BudgetDb.Int(row["SortOrder"]);
                if (sort <= 0)
                    sort = 10;
                sb.AppendLine("INSERT INTO Erp_BudgetReportLine (CompanyId, ReportId, LineCode, Label, SortOrder, Section, LineKind, ExpandMode, ValueKind, YearRule, Role, IncludeInTotal, InUse, InsertedAt, InsertedBy, IsDeleted)");
                sb.Append("VALUES (@CompanyId, ").Append(targetId).Append(", N'").Append(code).Append("', N'").Append(label).Append("', ").Append(sort);
                sb.Append(", N'").Append(section).AppendLine("', N'Detail', N'None', N'Amount', N'Sum', N'Yok', 1, 1, @Now, @UserId, 0);");
                sb.AppendLine("SET @LineId = SCOPE_IDENTITY();");
                sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, RefReportId, RefLineCode, InsertedAt, InsertedBy, IsDeleted)");
                sb.Append("VALUES (@CompanyId, @LineId, 10, 1, N'ReportLine', ").Append(sourceId).Append(", N'").Append(code).AppendLine("', @Now, @UserId, 0);");
            }
            if (sb.Length < 80)
                return "Tahmini bütçe açılamadı. Kaynak satır kodu yok.";
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", companyId, "UserId", userId));
        }

        static string Sql(string value)
        {
            return (value ?? string.Empty).Replace("'", "''");
        }

        public static bool Exists(int companyId, string code)
        {
            object id = BudgetDb.Scalar(
                "SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId=@C AND ReportCode=@Code AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Code", code));
            return id != null && BudgetDb.Int(id) > 0;
        }

        static List<string> Missing(int companyId)
        {
            HashSet<string> present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var table = BudgetDb.Query("TbCodes", @"
SELECT l.LineCode
FROM Erp_BudgetReportLine l WITH (NOLOCK)
INNER JOIN Erp_BudgetReport r WITH (NOLOCK) ON r.RecId = l.ReportId
WHERE r.CompanyId=@C AND r.ReportCode=@Code AND ISNULL(r.IsDeleted,0)=0 AND ISNULL(l.IsDeleted,0)=0 AND ISNULL(l.InUse,1)=1",
                BudgetDb.Args("C", companyId, "Code", BudgetReportCodes.Genel));
            foreach (System.Data.DataRow row in table.Rows)
                present.Add(BudgetDb.Str(row["LineCode"]));
            return GelirGiderLines.Where(code => !present.Contains(code)).ToList();
        }

        static string Write(int companyId, int userId)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Now DATETIME = GETDATE();");
            sb.AppendLine("DECLARE @GenelId INT, @RaporId INT, @KapakId INT, @LineId INT;");
            sb.AppendLine("SELECT @GenelId = RecId FROM Erp_BudgetReport WHERE CompanyId=@CompanyId AND ReportCode=N'GENEL' AND ISNULL(IsDeleted,0)=0;");
            sb.AppendLine("INSERT INTO Erp_BudgetReport (CompanyId, ReportCode, ReportName, ReportLevel, SourceReportId, ShowAccount, ShowCostCenter, GroupByReportCard, SortOrder, InUse, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, N'").Append(Code).Append("', N'Tahmini Bütçe Raporu', 2, @GenelId, 0, 0, 0, 40, 1, @Now, @UserId, 0);");
            sb.AppendLine();
            sb.AppendLine("SET @RaporId = SCOPE_IDENTITY();");
            int sort = 10;
            foreach (string code in GelirGiderLines)
            {
                bool finance = code == "FINANS" || code == "KUR_FARK";
                bool amort = code == "AMORTISMAN";
                sb.AppendLine("INSERT INTO Erp_BudgetReportLine (CompanyId, ReportId, LineCode, Label, SortOrder, Section, LineKind, ExpandMode, ValueKind, YearRule, Role, IncludeInTotal, InUse, InsertedAt, InsertedBy, IsDeleted)");
                sb.Append("VALUES (@CompanyId, @RaporId, N'").Append(code).Append("', N'").Append(code).Append("', ").Append(sort);
                sb.Append(", N'Gider', N'Detail', N'None', N'Amount', N'Sum', N'").Append(finance ? "Finansman" : amort ? "Amortisman" : "Yok");
                sb.AppendLine("', 0, 1, @Now, @UserId, 0);");
                sb.AppendLine("SET @LineId = SCOPE_IDENTITY();");
                sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, RefReportId, RefLineCode, InsertedAt, InsertedBy, IsDeleted)");
                sb.Append("VALUES (@CompanyId, @LineId, 10, 1, N'ReportLine', @GenelId, N'").Append(code).AppendLine("', @Now, @UserId, 0);");
                sort += 10;
            }

            sb.AppendLine("INSERT INTO Erp_BudgetReport (CompanyId, ReportCode, ReportName, ReportLevel, SourceReportId, ShowAccount, ShowCostCenter, GroupByReportCard, SortOrder, InUse, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, N'").Append(CoverCode).AppendLine("', N'Tahmini Bütçe Kapak', 3, @RaporId, 0, 0, 0, 50, 1, @Now, @UserId, 0);");
            sb.AppendLine("SET @KapakId = SCOPE_IDENTITY();");
            CoverLine(sb, "GELIR", "Gelir", 10, "GELIR");
            CoverLine(sb, "GIDER", "Gider", 20, "GIDER_TOP");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", companyId, "UserId", userId));
        }

        static void CoverLine(StringBuilder sb, string code, string label, int sort, string sourceCode)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportLine (CompanyId, ReportId, LineCode, Label, SortOrder, Section, LineKind, ExpandMode, ValueKind, YearRule, Role, IncludeInTotal, InUse, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @KapakId, N'").Append(code).Append("', N'").Append(label).Append("', ").Append(sort);
            sb.AppendLine(", N'Gelir', N'Detail', N'None', N'Amount', N'Sum', N'Yok', 1, 1, @Now, @UserId, 0);");
            sb.AppendLine("SET @LineId = SCOPE_IDENTITY();");
            sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, RefReportId, RefLineCode, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @LineId, 10, 1, N'ReportLine', @RaporId, N'").Append(sourceCode).AppendLine("', @Now, @UserId, 0);");
        }
    }
}
