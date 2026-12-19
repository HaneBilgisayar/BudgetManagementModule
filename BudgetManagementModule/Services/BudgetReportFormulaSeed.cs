using System.Globalization;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Şirketin formül tablosu boşsa yazılan varsayılan hesap satırları.
    /// Tabloyu şema betiği kurar. Bu sınıf tablo açmaz.
    /// </summary>
    public static class BudgetReportFormulaSeed
    {
        public sealed class Row
        {
            public readonly string Code;
            public readonly string Name;
            public readonly string Description;
            public readonly string Formula;
            public readonly string YearRule;
            public readonly string LineCode;
            public readonly string Section;
            public readonly int SortOrder;

            public Row(string code, string name, string description, string formula, string yearRule, string lineCode, string section, int sortOrder)
            {
                Code = code;
                Name = name;
                Description = description;
                Formula = formula;
                YearRule = yearRule;
                LineCode = lineCode;
                Section = section;
                SortOrder = sortOrder;
            }
        }

        public static readonly Row[] Defaults =
        {
            new Row("GGTOP", "Gelirler Toplamı", "", "GLXX", "Sum", "GELIR_TOP", "Formulas", 10),
            new Row("BRUT_KG", "Brüt Kg", "", "GGTOP/TONAJ", "Recompute", "BRUT_KG", "Formulas", 20),
            new Row("SATIS_KG", "Satış Kg", "", "(GGTOP-GL13-GL14-GL15)/TONAJ", "Recompute", "SATIS_KG", "Formulas", 30),
            new Row("NETGELIR", "Net Gelir", "", "GELIR_TOP-GD01-GD02-GD09", "Sum", "NET_GELIR", "Formulas", 35),
            new Row("NET_KG", "Net Kg", "", "(GGTOP-(GL13+GL14+GL15+GD01+GD02))/TONAJ", "Recompute", "NET_KG", "Formulas", 40),
            new Row("FX_GELIR", "Döviz Gelir", "", "SATIS_KG/KUR", "AverageNonZero", "FX_GELIR", "Formulas", 50),
            new Row("GDTOP", "GD Giderler Toplamı", "", "GDXX", "Sum", "GIDER_TOP", "Formulas", 60),
            new Row("GÇTOP", "Giderler Toplamı", "", "GÇXX+GD01+GD02+GD09", "Sum", "GIDER_TOP_ALT", "Formulas", 70),
            new Row("GÇKG", "Gider Kg", "", "GÇTOP/TONAJ", "Recompute", "GIDER_KG", "Formulas", 80),
            new Row("AHKG", "Amortisman Hariç Kg", "", "(GÇTOP-GÇ32)/TONAJ", "Recompute", "AMORT_HARIC_KG", "Formulas", 90),
            new Row("EBKG", "E Bitda Kg", "", "(GÇTOP-GÇ32-GÇ33)/TONAJ", "Recompute", "EBITDA_KG", "Formulas", 100),
            new Row("DGKG", "Döviz Gider/Kg Başına", "", "EBKG/KUR", "AverageNonZero", "FX_GIDER_KG", "Formulas", 105),
            new Row("KAR", "Kar", "", "GGTOP-GÇTOP", "Sum", "KAR", "Formulas", 110),
            new Row("AHKAR", "Amortisman Hariç Kar-Zarar", "Gelirler toplamı eksi (Giderler toplamı eksi GÇ32)", "GGTOP-(GÇTOP-GÇ32)", "Sum", "KAR_AMORT", "Sonuç", 120),
            new Row("EBITDA", "E Bitda", "", "AHKAR+GÇ33+GÇ34+GD03+GD09-GL13-GL14-GL15", "Sum", "EBITDA", "Formulas", 130),
            new Row("EBDVZ", "E Bitda Döviz", "", "EBITDA/KUR", "AverageNonZero", "EBITDA_EUR", "Formulas", 140),
            new Row("EBORAN", "E Bitda Oran", "", "EBITDA/NETGELIR*100", "Recompute", "EBITDA_PCT", "Formulas", 150)
        };

        static readonly string InsertSql = BuildInsert(false);
        static readonly string MissingSql = BuildInsert(true);

        /// <summary>Kayıt varsa dokunmaz. Yazılacak satır yoksa null döner. Hata metni dönerse kayıt yazılmamıştır.</summary>
        public static string Apply(int companyId, int userId)
        {
            if (companyId <= 0 || !BudgetReportFormulas.TableExists())
                return null;
            if (BudgetReportFormulas.Count(companyId) > 0)
                return null;
            return BudgetDb.Execute(InsertSql, BudgetDb.Args("C", companyId, "User", userId));
        }

        /// <summary>Tabloda olmayan varsayılan satırı ekler. Var olan formüle dokunmaz.</summary>
        public static string EnsureMissing(int companyId, int userId)
        {
            if (companyId <= 0 || !BudgetReportFormulas.TableExists())
                return null;
            return BudgetDb.Execute(MissingSql, BudgetDb.Args("C", companyId, "User", userId));
        }

        /// <summary>Eski E Bitda oranı, gelir toplamı yerine net gelire bölünür.</summary>
        public static string RefreshEboran(int companyId, int userId)
        {
            if (companyId <= 0 || !BudgetReportFormulas.TableExists())
                return null;
            return BudgetDb.Execute(@"
UPDATE Erp_BudgetReportTotalFormula
SET Formula = N'EBITDA/NETGELIR*100', UpdatedAt = GETDATE(), UpdatedBy = @User
WHERE CompanyId = @C AND Code = N'EBORAN' AND ISNULL(IsDeleted, 0) = 0
  AND REPLACE(REPLACE(REPLACE(REPLACE(Formula, N' ', N''), N'−', N'-'), N'–', N'-'), N'—', N'-') = N'EBITDA/GGTOP*100';
IF OBJECT_ID(N'Erp_BudgetReportTotal', N'U') IS NOT NULL
UPDATE Erp_BudgetReportTotal
SET Formula = N'EBITDA/NETGELIR*100', UpdatedAt = GETDATE(), UpdatedBy = @User
WHERE CompanyId = @C AND Code = N'EBORAN' AND ISNULL(IsDeleted, 0) = 0
  AND REPLACE(REPLACE(REPLACE(REPLACE(Formula, N' ', N''), N'−', N'-'), N'–', N'-'), N'—', N'-') = N'EBITDA/GGTOP*100';",
                BudgetDb.Args("C", companyId, "User", userId));
        }

        static string BuildInsert(bool onlyMissing)
        {
            StringBuilder values = new StringBuilder();
            for (int i = 0; i < Defaults.Length; i++)
            {
                Row row = Defaults[i];
                if (i > 0)
                    values.AppendLine(",");
                values.Append("    (");
                values.Append(Text(row.Code));
                values.Append(", ");
                values.Append(Text(row.Name));
                values.Append(", ");
                values.Append(Text(row.Description));
                values.Append(", ");
                values.Append(Text(row.Formula));
                values.Append(", ");
                values.Append(Text(row.YearRule));
                values.Append(", ");
                values.Append(Text(row.LineCode));
                values.Append(", ");
                values.Append(Text(row.Section));
                values.Append(", ");
                values.Append(row.SortOrder.ToString(CultureInfo.InvariantCulture));
                values.Append(")");
            }
            string guard = onlyMissing
                ? ""
                : @"
IF EXISTS (
    SELECT 1 FROM Erp_BudgetReportTotalFormula WITH (UPDLOCK, HOLDLOCK)
    WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0)
    RETURN;
";
            string missing = onlyMissing
                ? @"
WHERE NOT EXISTS (
    SELECT 1 FROM Erp_BudgetReportTotalFormula f
    WHERE f.CompanyId = @C AND f.Code = v.Code AND ISNULL(f.IsDeleted, 0) = 0)"
                : "";
            return guard + @"
INSERT INTO Erp_BudgetReportTotalFormula (CompanyId, Code, Name, Description, Formula, YearRule, LineCode, Section, SortOrder, InUse, Locked, InsertedAt, InsertedBy, IsDeleted)
SELECT @C, v.Code, v.Name, v.Description, v.Formula, v.YearRule, v.LineCode, v.Section, v.SortOrder, 1, 0, GETDATE(), @User, 0
FROM (VALUES
" + values + @"
) v(Code, Name, Description, Formula, YearRule, LineCode, Section, SortOrder)" + missing + @";

IF OBJECT_ID(N'Erp_BudgetReportTotal', N'U') IS NOT NULL
EXEC sp_executesql N'INSERT INTO Erp_BudgetReportTotal (CompanyId, Code, Name, Description, Formula, Step, ParentCode, Section, ValueKind, SortOrder, YearRule, LineCode, InUse, InsertedAt, InsertedBy, IsDeleted)
SELECT f.CompanyId, f.Code, f.Name, f.Description, f.Formula, 4, N'''', f.Section,
    CASE
        WHEN f.Code IN (N''FX_GELIR'', N''EBDVZ'', N''DGKG'') THEN N''ForexRate''
        WHEN f.Code = N''EBORAN'' THEN N''Rate''
        WHEN f.LineCode LIKE N''%[_]KG'' THEN N''Quantity''
        ELSE N''Amount''
    END,
    f.SortOrder, f.YearRule, f.LineCode, 1, GETDATE(), @User, 0
FROM Erp_BudgetReportTotalFormula f
WHERE f.CompanyId = @C AND ISNULL(f.IsDeleted, 0) = 0
  AND NOT EXISTS (
      SELECT 1 FROM Erp_BudgetReportTotal t
      WHERE t.CompanyId = f.CompanyId AND t.Code = f.Code AND ISNULL(t.IsDeleted, 0) = 0);',
N'@C int, @User int', @C, @User;";
        }

        static string Text(string value)
        {
            return "N'" + (value ?? "").Replace("'", "''") + "'";
        }
    }
}
