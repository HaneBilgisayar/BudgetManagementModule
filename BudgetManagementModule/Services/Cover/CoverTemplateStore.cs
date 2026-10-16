using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public static class CoverTemplateStore
    {
        public const string TableName = "Erp_BudgetCoverLine";
        static readonly Regex LineCodePattern = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

        public static bool TableExists()
        {
            object id = BudgetDb.Scalar("SELECT OBJECT_ID(N'Erp_BudgetCoverLine', N'U')");
            return id != null && id != DBNull.Value && Convert.ToInt32(id) != 0;
        }

        public static string MissingTableMessage()
        {
            return "Kapak satır şablonu tablosu bulunamadı (Erp_BudgetCoverLine). Veritabanı güncellemesi çalıştırılmalı.";
        }

        public static List<CoverTemplateLine> Load(int companyId, string reportCode, bool onlyInUse = false)
        {
            if (!TableExists())
                return new List<CoverTemplateLine>();
            DataTable table = BudgetDb.Query("CoverTemplate", @"
SELECT RecId, CompanyId, ReportCode, LineCode, Label, SortOrder, Section, Kind, Format, SourceKind,
       GroupCodes, BudgetSide, Role, Formula, YearFormula, YearRule, InUse
FROM Erp_BudgetCoverLine WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ReportCode = @ReportCode AND ISNULL(IsDeleted, 0) = 0
  AND (@OnlyInUse = 0 OR ISNULL(InUse, 0) = 1)
ORDER BY SortOrder, RecId",
                BudgetDb.Args("CompanyId", companyId, "ReportCode", reportCode, "OnlyInUse", onlyInUse ? 1 : 0));
            return table.Rows.Cast<DataRow>().Select(FromRow).ToList();
        }

        public static bool HasAny(int companyId, string reportCode)
        {
            if (!TableExists())
                return false;
            object count = BudgetDb.Scalar(@"
SELECT COUNT(1) FROM Erp_BudgetCoverLine WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ReportCode = @ReportCode AND ISNULL(IsDeleted, 0) = 0",
                BudgetDb.Args("CompanyId", companyId, "ReportCode", reportCode));
            return BudgetDb.Int(count) > 0;
        }

        public static string ReplaceAll(int companyId, string reportCode, IList<CoverTemplateLine> lines)
        {
            if (!TableExists())
                return MissingTableMessage();
            string validation = ValidateSet(lines);
            if (validation != null)
                return validation;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(@"
UPDATE Erp_BudgetCoverLine
SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId, UpdatedAt = GETDATE(), UpdatedBy = @UserId
WHERE CompanyId = @CompanyId AND ReportCode = @ReportCode AND ISNULL(IsDeleted, 0) = 0;");

            int order = 0;
            foreach (CoverTemplateLine line in lines.OrderBy(l => l.SortOrder).ThenBy(l => l.LineCode, StringComparer.OrdinalIgnoreCase))
            {
                order += 10;
                sb.AppendLine("INSERT INTO Erp_BudgetCoverLine (CompanyId, ReportCode, LineCode, Label, SortOrder, Section, Kind, Format, SourceKind, GroupCodes, BudgetSide, Role, Formula, YearFormula, YearRule, InUse, InsertedAt, InsertedBy, IsDeleted)");
                sb.Append("VALUES (@CompanyId, @ReportCode, ");
                sb.Append(SqlStr(line.LineCode)).Append(", ");
                sb.Append(SqlStr(line.Label)).Append(", ");
                sb.Append(order.ToString(CultureInfo.InvariantCulture)).Append(", ");
                sb.Append(SqlStr(line.Section)).Append(", ");
                sb.Append(SqlStr(line.Kind)).Append(", ");
                sb.Append(SqlStr(line.Format)).Append(", ");
                sb.Append(SqlStr(line.SourceKind)).Append(", ");
                sb.Append(SqlStr(line.GroupCodes)).Append(", ");
                sb.Append(SqlStr(line.BudgetSide)).Append(", ");
                sb.Append(SqlStr(line.Role)).Append(", ");
                sb.Append(SqlStr(line.Formula)).Append(", ");
                sb.Append(SqlStr(line.YearFormula)).Append(", ");
                sb.Append(SqlStr(line.YearRule)).Append(", ");
                sb.Append(line.InUse ? "1" : "0");
                sb.AppendLine(", GETDATE(), @UserId, 0);");
            }
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", companyId, "ReportCode", reportCode, "UserId", BudgetDb.UserId));
        }

        public static string ValidateSet(IList<CoverTemplateLine> lines)
        {
            if (lines == null || lines.Count == 0)
                return "Şablon boş olamaz.";
            Dictionary<string, CoverTemplateLine> byCode = new Dictionary<string, CoverTemplateLine>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> usedGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoverTemplateLine line in lines)
            {
                if (string.IsNullOrWhiteSpace(line.LineCode) || !LineCodePattern.IsMatch(line.LineCode))
                    return "Geçersiz satır kodu: " + line.LineCode;
                if (string.IsNullOrWhiteSpace(line.Label))
                    return "Kalem adı boş olamaz: " + line.LineCode;
                if (!byCode.TryAdd(line.LineCode, line))
                    return "Tekrarlayan satır kodu: " + line.LineCode;
                if (line.SourceKind == CoverSourceKinds.GroupList)
                {
                    List<string> codes = line.ParsedGroupCodes().ToList();
                    if (codes.Count == 0)
                        return "GroupList satırında grup kodu zorunlu: " + line.LineCode;
                    // Aynı grup kodu, aynı bölüm+rol ile ikinci satırda olamaz (gelir/indirim kovası ayrımı Role ile).
                    foreach (string code in codes)
                    {
                        string key = code + "|" + line.Section + "|" + line.Role;
                        if (!usedGroups.Add(key))
                            return "Aynı grup kodu ikinci satırda: " + code;
                    }
                    if (line.BudgetSide == CoverBudgetSides.Yok || string.IsNullOrWhiteSpace(line.BudgetSide))
                        return "GroupList satırında bütçe tarafı zorunlu: " + line.LineCode;
                }
                if (line.Section == CoverSections.Gelir && line.Kind != CoverTemplateKinds.Header
                    && line.Kind != CoverTemplateKinds.Detail && line.Kind != CoverTemplateKinds.Accent
                    && line.Kind != CoverTemplateKinds.Total && line.Kind != CoverTemplateKinds.Ratio)
                {
                    // Result allowed in Alt mainly; Gelir may have Total/Ratio
                }
                if ((line.Kind == CoverTemplateKinds.Detail || line.Kind == CoverTemplateKinds.Accent)
                    && line.Section != CoverSections.Gelir && line.Section != CoverSections.Gider
                    && line.SourceKind == CoverSourceKinds.GroupList)
                    return "Grup kalemi Gelir veya Gider bölümünde olmalı: " + line.LineCode;
            }

            foreach (CoverTemplateLine line in lines.Where(l => l.SourceKind == CoverSourceKinds.Formula && l.InUse))
            {
                string err = CoverFormulaEngine.Validate(line.Formula, byCode, line.LineCode, false);
                if (err != null)
                    return line.LineCode + ": " + err;
                if (line.YearRule == CoverYearRules.Formula || !string.IsNullOrWhiteSpace(line.YearFormula))
                {
                    err = CoverFormulaEngine.Validate(line.YearFormula, byCode, line.LineCode, true);
                    if (err != null)
                        return line.LineCode + " yıl: " + err;
                }
            }

            foreach (CoverTemplateLine line in lines.Where(l => !l.InUse))
            {
                foreach (CoverTemplateLine other in lines.Where(o => o.InUse && o.SourceKind == CoverSourceKinds.Formula))
                {
                    if (References(other.Formula, line.LineCode) || References(other.YearFormula, line.LineCode))
                        return "Kullanım dışı kod formülde çağrılıyor: " + line.LineCode + " ← " + other.LineCode;
                }
            }
            return null;
        }

        static bool References(string formula, string code)
        {
            if (string.IsNullOrWhiteSpace(formula) || string.IsNullOrWhiteSpace(code))
                return false;
            return CoverFormulaEngine.Tokenize(formula)
                .Any(t => string.Equals(t, code, StringComparison.OrdinalIgnoreCase));
        }

        static CoverTemplateLine FromRow(DataRow row)
        {
            return new CoverTemplateLine
            {
                RecId = BudgetDb.Int(row["RecId"]),
                CompanyId = BudgetDb.Int(row["CompanyId"]),
                ReportCode = BudgetDb.Str(row["ReportCode"]),
                LineCode = BudgetDb.Str(row["LineCode"]),
                Label = BudgetDb.Str(row["Label"]),
                SortOrder = BudgetDb.Int(row["SortOrder"]),
                Section = BudgetDb.Str(row["Section"]),
                Kind = BudgetDb.Str(row["Kind"]),
                Format = BudgetDb.Str(row["Format"]),
                SourceKind = BudgetDb.Str(row["SourceKind"]),
                GroupCodes = BudgetDb.Str(row["GroupCodes"]),
                BudgetSide = BudgetDb.Str(row["BudgetSide"]),
                Role = BudgetDb.Str(row["Role"]),
                Formula = BudgetDb.Str(row["Formula"]),
                YearFormula = BudgetDb.Str(row["YearFormula"]),
                YearRule = BudgetDb.Str(row["YearRule"]),
                InUse = BudgetDb.Int(row["InUse"]) != 0
            };
        }

        static string SqlStr(string value)
        {
            return "N'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }
    }
}
