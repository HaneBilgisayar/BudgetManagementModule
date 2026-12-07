using System;
using System.Collections.Generic;
using System.Data;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kullanılan üç rapor tanımı: Ana Grup Detay, Bütçe Raporu, Bütçe Kapak.
    /// Şirkette yoksa açılışta yazılır. Kayıtlı satırın formülü durur; eski tonaj etiketi Aylık Yıkama KG olur.
    /// </summary>
    public static class UsedReportSeed
    {
        public const string GelirCode = "butceraporgelirgider";
        public const string GelirName = "Ana Grup Detay";
        public const string BudgetCode = "tahminibutce";
        public const string BudgetName = "Bütçe Raporu";
        public const string CoverCode = "tahminibutcekapak";
        public const string CoverName = "Bütçe Kapak";

        public static string LastNote { get; private set; }

        public static string Ensure(int companyId, int userId)
        {
            LastNote = null;
            if (companyId <= 0)
                return null;
            int ready = DefinitionReady(companyId);
            if (ready < 0)
                return BudgetReportSeed.MissingTableMessage();
            if (ready > 0)
                return null;
            string renamed = RenameTonajLabel(companyId, userId);
            if (!string.IsNullOrEmpty(renamed))
                return renamed;
            string aligned = AlignEbitda(companyId, userId);
            if (!string.IsNullOrEmpty(aligned))
                return aligned;

            int catalogGelir = ActiveId(companyId, GelirCode);
            int budget = ActiveId(companyId, BudgetCode);
            int cover = ActiveId(companyId, CoverCode);
            int linked = budget > 0 ? Level1Source(companyId, budget) : 0;
            int gelir = linked > 0 ? linked : catalogGelir;
            bool gelirBlocked = gelir <= 0 && AnyId(companyId, GelirCode) > 0;
            bool budgetBlocked = budget <= 0 && AnyId(companyId, BudgetCode) > 0;
            bool coverBlocked = cover <= 0 && AnyId(companyId, CoverCode) > 0;
            bool headersSettled = (gelir > 0 || gelirBlocked) && (budget > 0 || budgetBlocked) && (cover > 0 || coverBlocked);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Now DATETIME = GETDATE();");
            sb.AppendLine("DECLARE @GelirId INT, @BudgetId INT, @CoverId INT, @LineId INT, @SrcId INT;");

            if (!headersSettled && gelir > 0)
                sb.Append("SET @GelirId = ").Append(gelir).AppendLine(";");
            else if (!headersSettled && !gelirBlocked)
            {
                Report(sb, "@GelirId", GelirCode, GelirName, 1, null, false, true, 10);
                FactLine(sb, "@GelirId", 1, "GELIR", "GELİRLER", "Gelir", "ByMainGroup", BudgetReportMarkers.Gelir,
                    BudgetManagementConsts.CDTypeIncome, "6");
                FactLine(sb, "@GelirId", 2, "MASRAF", "GİDERLER", "Gider", "ByCostCenter", BudgetReportMarkers.MasrafYeri,
                    BudgetManagementConsts.CDTypeExpense, "7");
            }

            bool gelirReady = gelir > 0 || (!headersSettled && !gelirBlocked);
            if (!headersSettled && budget > 0)
                sb.Append("SET @BudgetId = ").Append(budget).AppendLine(";");
            else if (!headersSettled && !budgetBlocked && gelirReady)
            {
                Report(sb, "@BudgetId", BudgetCode, BudgetName, 2, "@GelirId", false, false, 20);
                AppendBudget(sb);
            }

            bool budgetReady = budget > 0 || (!headersSettled && !budgetBlocked && gelirReady);
            if (!headersSettled && cover <= 0 && !coverBlocked && budgetReady)
            {
                Report(sb, "@CoverId", CoverCode, CoverName, 3, "@BudgetId", false, false, 30);
                AppendCover(sb);
            }
            else if (cover > 0 && budget > 0 && LineCount(companyId, cover) == 0)
            {
                sb.Append("SET @CoverId = ").Append(cover).AppendLine(";");
                sb.Append("SET @BudgetId = ").Append(budget).AppendLine(";");
                AppendCover(sb);
            }

            string note = gelir > 0 ? AppendBuckets(sb, companyId, gelir) : null;
            RewriteCoverSources(sb);
            if (catalogGelir > 0 && catalogGelir != gelir && !Referenced(companyId, catalogGelir))
                DropReport(sb, catalogGelir);
            string text = sb.ToString();
            if (text.IndexOf("INSERT INTO", StringComparison.Ordinal) < 0
                && text.IndexOf("UPDATE ", StringComparison.Ordinal) < 0
                && text.IndexOf("DELETE ", StringComparison.Ordinal) < 0)
                return CoverCatalogSync.Ensure(companyId, userId);
            string error = BudgetDb.Execute(text, BudgetDb.Args("CompanyId", companyId, "UserId", userId));
            if (!string.IsNullOrEmpty(error))
                return error;
            LastNote = note;
            return CoverCatalogSync.Ensure(companyId, userId);
        }

        /// <summary>
        /// Üç rapor, seviye 1 kaynak, GELİR ve MASRAF fiş satırı, kapak sırası ve eski formül kalmamışsa 1.
        /// Tablo yoksa -1. Eksik veya eski kayıt varsa 0; yazma yolu o zaman açılır.
        /// </summary>
        static int DefinitionReady(int companyId)
        {
            object value = BudgetDb.Scalar(DefinitionReadySql(), BudgetDb.Args("C", companyId));
            return BudgetDb.Int(value);
        }

        static string DefinitionReadySql()
        {
            return @"
IF OBJECT_ID(N'Erp_BudgetReport', N'U') IS NULL
BEGIN
    SELECT -1;
END
ELSE
BEGIN
    DECLARE @BudgetId INT, @CoverId INT, @GelirId INT, @Ready INT;
    SET @Ready = 1;
    SELECT TOP 1 @BudgetId = RecId FROM Erp_BudgetReport WITH (NOLOCK)
    WHERE CompanyId = @C AND ReportCode = N'tahminibutce' AND ISNULL(IsDeleted, 0) = 0;
    SELECT TOP 1 @CoverId = RecId FROM Erp_BudgetReport WITH (NOLOCK)
    WHERE CompanyId = @C AND ReportCode = N'tahminibutcekapak' AND ISNULL(IsDeleted, 0) = 0;
    SELECT TOP 1 @GelirId = src.RecId
    FROM Erp_BudgetReport r WITH (NOLOCK)
    INNER JOIN Erp_BudgetReport src WITH (NOLOCK) ON src.RecId = r.SourceReportId
    WHERE r.CompanyId = @C AND r.RecId = @BudgetId AND ISNULL(r.IsDeleted, 0) = 0
      AND ISNULL(src.IsDeleted, 0) = 0 AND ISNULL(src.ReportLevel, 1) = 1;
    IF @BudgetId IS NULL OR @CoverId IS NULL OR @GelirId IS NULL SET @Ready = 0;
    IF @Ready = 1 AND NOT EXISTS (
        SELECT 1 FROM Erp_BudgetReport WITH (NOLOCK)
        WHERE CompanyId = @C AND RecId = @CoverId AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(SourceReportId, 0) = @BudgetId)
        SET @Ready = 0;
    IF @Ready = 1 AND (
        SELECT COUNT(*) FROM Erp_BudgetReportLine WITH (NOLOCK)
        WHERE CompanyId = @C AND ReportId = @CoverId AND ISNULL(IsDeleted, 0) = 0) <> 50
        SET @Ready = 0;
    IF @Ready = 1 AND EXISTS (
        SELECT 1
        FROM (
            SELECT LineCode, ROW_NUMBER() OVER (ORDER BY SortOrder, RecId) AS Rn
            FROM Erp_BudgetReportLine WITH (NOLOCK)
            WHERE CompanyId = @C AND ReportId = @CoverId AND ISNULL(IsDeleted, 0) = 0
        ) x
        INNER JOIN (VALUES
            (1, N'TONAJ'), (2, N'KUR'), (3, N'GELIR_HDR'), (4, N'YIKAMA'), (5, N'KURU'),
            (6, N'DIS_CAMASIR'), (7, N'TEKSTIL_KIRA'), (8, N'NAKLIYE_GEL'), (9, N'TEKSTIL_SATIS'),
            (10, N'OZEL'), (11, N'DIGER_HIZMET'), (12, N'YEMEK_SATIS'), (13, N'SOGUK_DEPO'),
            (14, N'DIGER_SATIS'), (15, N'PRIM'), (16, N'DIGER_FAAL'), (17, N'GAP17'),
            (18, N'GELIR_TOP'), (19, N'BRUT_KG'), (20, N'SATIS_KG'), (21, N'NET_KG'),
            (22, N'FX_GELIR'), (23, N'GIDER_HDR'), (24, N'HIZMET'), (25, N'PAZARLAMA'),
            (26, N'YONETIM'), (27, N'FINANS_780'), (28, N'ISKONTO_IADE'), (29, N'GIDER_ARA'),
            (30, N'DETERJAN'), (31, N'AMBALAJ'), (32, N'SU_ATIK'), (33, N'PERSONEL'),
            (34, N'ELEKTRIK'), (35, N'GAZ'), (36, N'ARAC_LOJISTIK'), (37, N'BAKIM'),
            (38, N'DIGER'), (39, N'AMORTISMAN'), (40, N'FINANS'), (41, N'KUR_FARK'),
            (42, N'GIDER_TOP'), (43, N'GIDER_KG'), (44, N'AMORT_HARIC_KG'), (45, N'EBITDA_KG'),
            (46, N'KAR'), (47, N'KAR_AMORT'), (48, N'EBITDA'), (49, N'EBITDA_EUR'), (50, N'EBITDA_PCT')
        ) v(Rn, Code) ON v.Rn = x.Rn
        WHERE x.LineCode <> v.Code)
        SET @Ready = 0;
    IF @Ready = 1 AND (
        SELECT COUNT(*) FROM (
            SELECT l.LineCode
            FROM Erp_BudgetReportLine l WITH (NOLOCK)
            WHERE l.CompanyId = @C AND l.ReportId = @GelirId
              AND l.LineCode IN (N'GELIR', N'MASRAF')
              AND ISNULL(l.IsDeleted, 0) = 0 AND ISNULL(l.InUse, 0) = 1
              AND EXISTS (
                  SELECT 1 FROM Erp_BudgetReportSource s WITH (NOLOCK)
                  WHERE s.LineId = l.RecId AND ISNULL(s.IsDeleted, 0) = 0 AND s.SourceKind = N'Fact')
            GROUP BY l.LineCode
        ) q) <> 2
        SET @Ready = 0;
    IF @Ready = 1 AND EXISTS (
        SELECT 1 FROM Erp_BudgetReport g WITH (NOLOCK)
        WHERE g.CompanyId = @C AND g.ReportCode = N'butceraporgelirgider' AND ISNULL(g.IsDeleted, 0) = 0
          AND g.RecId <> @GelirId
          AND NOT EXISTS (
              SELECT 1 FROM Erp_BudgetReport r WITH (NOLOCK)
              WHERE r.CompanyId = @C AND r.SourceReportId = g.RecId AND r.RecId <> g.RecId AND ISNULL(r.IsDeleted, 0) = 0)
          AND NOT EXISTS (
              SELECT 1 FROM Erp_BudgetReportSource s WITH (NOLOCK)
              INNER JOIN Erp_BudgetReportLine l WITH (NOLOCK) ON l.RecId = s.LineId
              WHERE s.CompanyId = @C AND s.RefReportId = g.RecId AND l.ReportId <> g.RecId AND ISNULL(s.IsDeleted, 0) = 0))
        SET @Ready = 0;
    IF @Ready = 1 AND EXISTS (
        SELECT 1 FROM Erp_BudgetReportLine WITH (NOLOCK)
        WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
          AND LineCode IN (N'TONAJ', N'AYLIK_TONAJ')
          AND Label IN (N'AYLIK TONAJ', N'Aylık Tonaj', N'Aylık tonaj', N'Tonaj'))
        SET @Ready = 0;
    IF @Ready = 1 AND EXISTS (
        SELECT 1 FROM Erp_BudgetReport WITH (NOLOCK)
        WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND ReportName = N'001 (a) Ana grup detay')
        SET @Ready = 0;
    IF @Ready = 1 AND EXISTS (
        SELECT 1 FROM Erp_BudgetReportSource s WITH (NOLOCK)
        INNER JOIN Erp_BudgetReportLine l WITH (NOLOCK) ON l.RecId = s.LineId AND l.CompanyId = s.CompanyId
        WHERE s.CompanyId = @C AND ISNULL(s.IsDeleted, 0) = 0 AND ISNULL(l.IsDeleted, 0) = 0
          AND (
            (l.LineCode = N'EBITDA' AND s.SourceKind = N'Formula'
              AND (s.Formula LIKE N'%-GL13%' OR s.Formula LIKE N'%-DIGER_FAAL%' OR s.Formula LIKE N'%AMORT - FINANS%'))
            OR (l.LineCode = N'FINANS' AND s.SourceKind = N'Formula'
              AND (s.Formula IN (" + SqlList(DeadFinance) + @") OR s.Formula LIKE N'%GD06%' OR s.Formula LIKE N'%GÇ40%' OR s.Formula LIKE N'%GC40%'))
            OR (l.LineCode = N'KUR_FARK' AND s.SourceKind = N'Formula'
              AND (s.Formula IN (" + SqlList(DeadExchange) + @") OR s.Formula LIKE N'%GD04%' OR s.Formula LIKE N'%GÇ41%' OR s.Formula LIKE N'%GC41%'))
            OR (s.SourceKind = N'Formula' AND l.LineCode IN (N'HIZMET', N'PAZARLAMA', N'YONETIM', N'FINANS_780', N'AMORTISMAN', N'FINANS', N'KUR_FARK')
              AND ISNULL(s.Formula, N'') = CASE l.LineCode
                WHEN N'HIZMET' THEN N'GG.HESAP_740'
                WHEN N'PAZARLAMA' THEN N'GG.HESAP_760'
                WHEN N'YONETIM' THEN N'GG.HESAP_770'
                WHEN N'FINANS_780' THEN N'GG.HESAP_780'
                WHEN N'AMORTISMAN' THEN N'GG.GÇ32-GG.D:GÇ32|1|FINANS'
                WHEN N'FINANS' THEN N'GG.D:GÇ32|1|FINANS'
                WHEN N'KUR_FARK' THEN N'GG.D:GÇ32|1|KUR'
                ELSE N'__none__' END)
          ))
        SET @Ready = 0;
    IF @Ready = 1 AND EXISTS (
        SELECT 1
        FROM Erp_BudgetReportLine l WITH (NOLOCK)
        INNER JOIN Erp_BudgetReportSource s WITH (NOLOCK) ON s.LineId = l.RecId AND s.CompanyId = l.CompanyId AND ISNULL(s.IsDeleted, 0) = 0
        INNER JOIN Erp_BudgetReportSourceMember m WITH (NOLOCK) ON m.SourceId = s.RecId AND ISNULL(m.IsDeleted, 0) = 0
        WHERE l.CompanyId = @C AND ISNULL(l.IsDeleted, 0) = 0
          AND m.MemberKind = N'MainGroup'
          AND REPLACE(REPLACE(UPPER(m.MemberCode), N'Ç', N'C'), N'ç', N'c') IN (N'GD04', N'GD06')
          AND NOT EXISTS (
              SELECT 1 FROM Erp_BudgetReportSourceMember o WITH (NOLOCK)
              WHERE o.SourceId = s.RecId AND ISNULL(o.IsDeleted, 0) = 0
                AND REPLACE(REPLACE(UPPER(o.MemberCode), N'Ç', N'C'), N'ç', N'c') NOT IN (N'GD04', N'GD06')))
        SET @Ready = 0;
    IF @Ready = 1 AND OBJECT_ID(N'Erp_BudgetCoverLine', N'U') IS NOT NULL
    BEGIN
        DECLARE @OldTonaj INT, @OldEbitda INT, @OldKg INT;
        EXEC sp_executesql N'
            SELECT @T = CASE WHEN EXISTS (
                SELECT 1 FROM Erp_BudgetCoverLine WITH (NOLOCK)
                WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND LineCode = N''TONAJ''
                  AND Label IN (N''AYLIK TONAJ'', N''Aylık Tonaj'', N''Aylık tonaj'', N''Tonaj'')) THEN 1 ELSE 0 END,
                   @E = CASE WHEN EXISTS (
                SELECT 1 FROM Erp_BudgetCoverLine WITH (NOLOCK)
                WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND LineCode = N''EBITDA''
                  AND Formula LIKE N''%AMORT - FINANS%'') THEN 1 ELSE 0 END,
                   @K = CASE WHEN EXISTS (
                SELECT 1 FROM Erp_BudgetCoverLine WITH (NOLOCK)
                WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND LineCode = N''EBITDA_KG''
                  AND Formula = N''DIV(GIDER - AMORT, TONAJ)'') THEN 1 ELSE 0 END',
            N'@C INT, @T INT OUTPUT, @E INT OUTPUT, @K INT OUTPUT',
            @C = @C, @T = @OldTonaj OUTPUT, @E = @OldEbitda OUTPUT, @K = @OldKg OUTPUT;
        IF ISNULL(@OldTonaj, 0) = 1 OR ISNULL(@OldEbitda, 0) = 1 OR ISNULL(@OldKg, 0) = 1
            SET @Ready = 0;
    END
    SELECT @Ready;
END";
        }

        /// <summary>
        /// Kayıtlı bütçe raporunda kapak 24–27 ve 40–41 kaynaklarını yeni anahtara çeker.
        /// 24–27, ana grup kartı dolu 6’lı hesaptır. 40 ve 41, GÇ40 ile GÇ41 kartıdır.
        /// </summary>
        static void RewriteCoverSources(StringBuilder sb)
        {
            sb.AppendLine("UPDATE s SET s.Formula = CASE l.LineCode");
            sb.AppendLine(" WHEN N'HIZMET' THEN N'GG.HESAP_622'");
            sb.AppendLine(" WHEN N'PAZARLAMA' THEN N'GG.HESAP_631'");
            sb.AppendLine(" WHEN N'YONETIM' THEN N'GG.HESAP_632'");
            sb.AppendLine(" WHEN N'FINANS_780' THEN N'GG.HESAP_66'");
            sb.AppendLine(" WHEN N'AMORTISMAN' THEN N'GG.GÇ32'");
            sb.AppendLine(" WHEN N'FINANS' THEN N'GG.GÇ40+GG.GC40'");
            sb.AppendLine(" WHEN N'KUR_FARK' THEN N'GG.GÇ41+GG.GC41'");
            sb.AppendLine(" ELSE s.Formula END, s.UpdatedAt=@Now, s.UpdatedBy=@UserId");
            sb.AppendLine("FROM Erp_BudgetReportSource s");
            sb.AppendLine("INNER JOIN Erp_BudgetReportLine l ON l.RecId = s.LineId AND l.CompanyId = s.CompanyId");
            sb.AppendLine("INNER JOIN Erp_BudgetReport r ON r.RecId = l.ReportId AND r.CompanyId = l.CompanyId");
            sb.Append("WHERE r.CompanyId=@CompanyId AND r.ReportCode=N'").Append(BudgetCode).AppendLine("'");
            sb.AppendLine(" AND ISNULL(r.IsDeleted,0)=0 AND ISNULL(l.IsDeleted,0)=0 AND ISNULL(s.IsDeleted,0)=0");
            sb.AppendLine(" AND s.SourceKind=N'Formula'");
            sb.AppendLine(" AND l.LineCode IN (N'HIZMET', N'PAZARLAMA', N'YONETIM', N'FINANS_780', N'AMORTISMAN', N'FINANS', N'KUR_FARK')");
            sb.AppendLine(" AND ISNULL(s.Formula, N'') = CASE l.LineCode");
            sb.AppendLine(" WHEN N'HIZMET' THEN N'GG.HESAP_740'");
            sb.AppendLine(" WHEN N'PAZARLAMA' THEN N'GG.HESAP_760'");
            sb.AppendLine(" WHEN N'YONETIM' THEN N'GG.HESAP_770'");
            sb.AppendLine(" WHEN N'FINANS_780' THEN N'GG.HESAP_780'");
            sb.AppendLine(" WHEN N'AMORTISMAN' THEN N'GG.GÇ32-GG.D:GÇ32|1|FINANS'");
            sb.AppendLine(" WHEN N'FINANS' THEN N'GG.D:GÇ32|1|FINANS'");
            sb.AppendLine(" WHEN N'KUR_FARK' THEN N'GG.D:GÇ32|1|KUR'");
            sb.AppendLine(" ELSE N'__none__' END;");
        }

        static string AppendBuckets(StringBuilder sb, int companyId, int reportId)
        {
            DataTable table = BudgetDb.Query("Bucket", @"
SELECT l.RecId, l.LineCode, ISNULL(l.IsDeleted,0) AS IsDeleted, ISNULL(l.InUse,0) AS InUse,
       ISNULL(l.ExpandMode,N'') AS ExpandMode,
       CASE WHEN EXISTS (
           SELECT 1 FROM Erp_BudgetReportSource s
           WHERE s.LineId = l.RecId AND ISNULL(s.IsDeleted,0)=0 AND s.SourceKind = N'Fact'
       ) THEN 1 ELSE 0 END AS HasFact
FROM Erp_BudgetReportLine l
WHERE l.CompanyId=@C AND l.ReportId=@R AND l.LineCode IN (N'GELIR', N'MASRAF')
ORDER BY l.RecId", BudgetDb.Args("C", companyId, "R", reportId));

            Dictionary<string, DataRow> rows = new Dictionary<string, DataRow>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["LineCode"]);
                if (rows.TryGetValue(code, out DataRow current) && BudgetDb.Int(current["IsDeleted"]) == 0 && BudgetDb.Int(row["IsDeleted"]) != 0)
                    continue;
                rows[code] = row;
            }

            StringBuilder notes = new StringBuilder();
            Bucket("GELIR", "GELİRLER", "Gelir", "ByMainGroup", BudgetReportMarkers.Gelir, BudgetManagementConsts.CDTypeIncome, "6", 1);
            Bucket("MASRAF", "GİDERLER", "Gider", "ByCostCenter", BudgetReportMarkers.MasrafYeri, BudgetManagementConsts.CDTypeExpense, "7", 2);
            return notes.Length == 0 ? null : notes.ToString().Trim();

            void Bucket(string code, string label, string section, string expand, string marker, byte cdType, string prefix, int sort)
            {
                rows.TryGetValue(code, out DataRow row);
                bool exists = row != null;
                bool deleted = exists && BudgetDb.Int(row["IsDeleted"]) != 0;
                bool inUse = exists && BudgetDb.Int(row["InUse"]) != 0;
                bool hasFact = exists && BudgetDb.Int(row["HasFact"]) != 0;
                string currentExpand = exists ? BudgetDb.Str(row["ExpandMode"]).Trim() : "";
                if (!exists)
                {
                    FactLine(sb, reportId.ToString(), sort, code, label, section, expand, marker, cdType, prefix);
                    return;
                }

                if (!deleted && inUse && hasFact)
                    return;

                bool blank = currentExpand.Length == 0 || string.Equals(currentExpand, "None", StringComparison.OrdinalIgnoreCase);
                bool same = string.Equals(currentExpand, expand, StringComparison.OrdinalIgnoreCase);
                if (deleted || !inUse || (deleted && blank))
                {
                    sb.Append("UPDATE Erp_BudgetReportLine SET UpdatedAt=@Now, UpdatedBy=@UserId");
                    if (deleted)
                        sb.Append(", IsDeleted=0, DeletedAt=NULL, DeletedBy=NULL");
                    if (deleted || !inUse)
                        sb.Append(", InUse=1");
                    if (deleted && blank)
                        sb.Append(", ExpandMode=N'").Append(expand).Append("'");
                    sb.Append(" WHERE RecId=").Append(BudgetDb.Int(row["RecId"])).Append(" AND CompanyId=@CompanyId").AppendLine(";");
                }

                if (!hasFact)
                    FactOn(sb, BudgetDb.Int(row["RecId"]), cdType, prefix);
                if (deleted && !blank && !same)
                {
                    if (notes.Length > 0)
                        notes.Append(' ');
                    notes.Append(code).Append(" satırı geri açıldı. Açılım ").Append(currentExpand).Append(" olarak bırakıldı.");
                }
            }
        }

        static void FactOn(StringBuilder sb, int lineId, byte cdType, string prefix)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, BudgetType, CdType, Measure, AccountPrefix, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, ").Append(lineId).Append(", 10, 1, N'Fact', ").Append(BudgetManagementConsts.GLAccountBudgetType).Append(", ").Append(cdType);
            sb.Append(", N'Amount', N'").Append(prefix).AppendLine("', @Now, @UserId, 0);");
        }

        static void AppendBudget(StringBuilder sb)
        {
            Formula(sb, "@BudgetId", 1, "TONAJ", "Aylık Yıkama KG", "Tonaj", "Detail", "Quantity", "Sum", "Yok", "Hizmet", false, "GG.T:*+GG.TONAJ");
            Formula(sb, "@BudgetId", 2, "KUR", "KUR", "Kur", "Detail", "ForexRate", "AverageNonZero", "Yok", "Doviz", false, "GG.KUR");
            Head(sb, "@BudgetId", 3, "GELIR_HDR", "GELİRLER", "Gelir");
            Income(sb, 4, "YIKAMA", "YIKAMA GELİRİ", "GL01", "Yok");
            Income(sb, 5, "KURU", "KURU TEMİZLEME GELİRİ", "GL02", "Yok");
            Income(sb, 6, "DIS_CAMASIR", "DIŞ ÇAMAŞIRHANE GELİRLERİ", "GL03", "Yok");
            Income(sb, 7, "TEKSTIL_KIRA", "TEKSTİL KİRALAMA GELİRİ", "GL04", "Yok");
            Income(sb, 8, "NAKLIYE_GEL", "NAKLİYE GELİRLERİ", "GL05", "Yok");
            Income(sb, 9, "TEKSTIL_SATIS", "TEKSTİL SATIŞ GELİRİ", "GL06", "Yok");
            Income(sb, 10, "OZEL", "ÖZEL YIKAMA GELİRLERİ", "GL07", "Yok");
            Income(sb, 11, "DIGER_HIZMET", "DİĞER HİZMET GELİRLERİ", "GL08", "Yok");
            Income(sb, 12, "YEMEK_SATIS", "YEMEK SATIŞ GELİRLERİ", "GL09", "Yok");
            Income(sb, 13, "SOGUK_DEPO", "SOĞUK HAVA DEPO KİRA GEL.", "GL10", "Yok");
            Income(sb, 14, "DIGER_SATIS", "DİĞER SATIŞ GELİRLERİ", "GL11", "Yok");
            Income(sb, 15, "PRIM", "PRİM GELİRLERİ", "GL12", "Yok");
            Income(sb, 16, "DIGER_FAAL", "64+67 DİĞ.FAAL.OLAN GEL", "GL13", "DigerFaaliyet");
            Gap(sb, "@BudgetId", 17);
            Gap(sb, "@BudgetId", 18);
            Formula(sb, "@BudgetId", 19, "GELIR_TOP", "GELİRLER TOPLAMI", "Gelir", "Total", "Amount", "Sum", "Yok", "", false,
                "YIKAMA+KURU+DIS_CAMASIR+TEKSTIL_KIRA+NAKLIYE_GEL+TEKSTIL_SATIS",
                "OZEL+DIGER_HIZMET+YEMEK_SATIS+SOGUK_DEPO+DIGER_SATIS+PRIM+DIGER_FAAL");
            Formula(sb, "@BudgetId", 20, "BRUT_KG", "Brüt Gelir Kg", "Sonuc", "Formula", "PerKg", "Recompute", "Yok", "", false, "GELIR_TOP/TONAJ");
            Formula(sb, "@BudgetId", 21, "SATIS_KG", "Satış Fiyat Kg", "Sonuc", "Formula", "PerKg", "Recompute", "Yok", "", false, "(GELIR_TOP-DIGER_FAAL)/TONAJ");
            Formula(sb, "@BudgetId", 22, "NET_KG", "Net Gelir Kg (iade-isk. düşülmüş)", "Sonuc", "Formula", "PerKg", "Recompute", "Yok", "", false, "(GELIR_TOP-DIGER_FAAL-ABS(IADE)-ABS(ISKONTO))/TONAJ");
            Formula(sb, "@BudgetId", 23, "FX_GELIR", "Döviz Gelir", "Sonuc", "Formula", "Fx", "Recompute", "Yok", "", false, "SATIS_KG/KUR");
            Head(sb, "@BudgetId", 24, "GIDER_HDR", "GİDERLER", "Gider");
            Formula(sb, "@BudgetId", 25, "HIZMET", "Hizmet Maliyeti", "Gider", "Detail", "Amount", "Sum", "Yok", "Hesap", false, "GG.HESAP_622");
            Formula(sb, "@BudgetId", 26, "PAZARLAMA", "Pazarlama Satış ve Dağ.Gid.", "Gider", "Detail", "Amount", "Sum", "Yok", "Hesap", false, "GG.HESAP_631");
            Formula(sb, "@BudgetId", 27, "YONETIM", "Yönetim Giderleri", "Gider", "Detail", "Amount", "Sum", "Yok", "Hesap", false, "GG.HESAP_632");
            Formula(sb, "@BudgetId", 28, "FINANS_780", "Finansman Giderleri", "Gider", "Detail", "Amount", "Sum", "Yok", "Hesap", false, "GG.HESAP_66");
            Formula(sb, "@BudgetId", 29, "IADE", "Satıştan İadeler", "Gider", "Detail", "Amount", "Sum", "Iade", "Gelir", true, "GG.IADE:*");
            Formula(sb, "@BudgetId", 30, "ISKONTO", "Satış İskontoları", "Gider", "Detail", "Amount", "Sum", "Iskonto", "Gelir", true, "GG.ISKONTO:*");
            Plain(sb, "@BudgetId", 31, "YEMEK_MAL", "Yemek Maliyeti");
            Plain(sb, "@BudgetId", 32, "SMM", "Satılan Malın Maliyeti");
            Gap(sb, "@BudgetId", 33);
            Cost(sb, 34, "YIKAMA_DET", "Yıkama Deterjan Giderleri", "190");
            Cost(sb, 35, "KURU_DET", "Kuru Temizleme Deterjan Giderleri", "191");
            Cost(sb, 36, "AMBALAJ", "Ambalaj Naylon Askı Band Giderleri", "192");
            Cost(sb, 37, "KAZAN_KIM", "Kazan Kimyasalları", "193");
            Cost(sb, 38, "SU_KIMYA", "Su Kimyasalları", "194");
            Cost(sb, 39, "TUZ", "Tuz", "195");
            Cost(sb, 40, "ARITMA_KIM", "Artıma Kimyasalları", "196");
            Cost(sb, 41, "SU", "Su", "197");
            Cost(sb, 42, "ATIK_SU", "Atık Su", "198");
            Cost(sb, 43, "MAAS", "Maaş(Maaş,mesai,vergi)", "101", "103", "105");
            Cost(sb, 44, "YEMEK_GID", "Yemek Giderleri", "112");
            Cost(sb, 45, "SERVIS", "Servis/Ulaşım Giderleri", "110", "111");
            Cost(sb, 46, "IKRAMIYE", "İkramiye ve Primler", "102");
            Cost(sb, 47, "PER_DIGER", "Personel Diğer Giderleri", "104", "106", "107", "108", "109", "113", "114", "115", "116", "117", "118");
            Cost(sb, 48, "ELEKTRIK", "Elektrik Giderleri", "201");
            Cost(sb, 49, "GAZ", "Gaz Giderleri", "202");
            Cost(sb, 50, "ARITMA_ELK", "Arıtma Elektrik Gid.", "203");
            Cost(sb, 51, "SU_MAL", "Su Maliyet", "204");
            Cost(sb, 52, "KAZAN_ELK", "Kazan Elektrik", "205");
            Cost(sb, 54, "NAKLIYE", "Nakliye Giderleri", "3");
            Cost(sb, 55, "HABERLESME", "Haberleşme Giderleri", "401", "402");
            Cost(sb, 56, "BURO", "Büro Giderleri", "5");
            Cost(sb, 57, "BAKIM", "Bakım Onarım Giderleri", "601", "602", "604", "605");
            Cost(sb, 58, "MALZEME", "Çeşitli Malzeme Giderleri", "701", "702", "703");
            Cost(sb, 59, "SIGORTA", "Sigorta Giderleri", "801", "802", "803", "804", "805");
            Cost(sb, 60, "KIRALAMA", "Kiralama Giderleri", "9");
            Cost(sb, 61, "SEYAHAT", "Seyahat Giderleri", "10");
            Cost(sb, 62, "YIYECEK", "Yiyecek İçecek Giderleri", "11");
            Cost(sb, 63, "TEMSIL", "Temsil Ağırlama Giderleri", "121", "122");
            Cost(sb, 64, "ARAC", "Araç Giderleri (Yakıt Ve Bakım)", "131", "132", "133", "134", "135", "136", "137");
            Cost(sb, 65, "BILGI", "Bilgi Sistemleri Giderleri", "14");
            Cost(sb, 66, "REKLAM", "Reklam ve Tanıtım Giderleri", "151", "152", "153", "154", "155");
            Cost(sb, 67, "CESITLI", "Diğer Çeşitli Giderler", "161", "162", "163", "168", "169", "170", "172", "173");
            Cost(sb, 68, "DISARIDA", "Dışarıda Yaptırılan Giderler", "17");
            Cost(sb, 69, "VERGI", "Vergi Resim ve Harç,Giderleri", "301", "302", "399");
            Ref(sb, "@BudgetId", "@GelirId", 70, "KKEG", "Kkeg Giderleri", "Gider", "Detail", "Amount", "Sum", "Yok", "MasrafYeri", true, "MASRAF", Group("GÇ31"));
            Formula(sb, "@BudgetId", 71, "AMORTISMAN", "Amortisman", "Gider", "Detail", "Amount", "Sum", "Amortisman", "MasrafYeri", true, "GG.GÇ32");
            Formula(sb, "@BudgetId", 72, "FINANS", "Finansman Giderleri", "Gider", "Detail", "Amount", "Sum", "Finansman", "MasrafYeri", true, SheetOf(BudgetDb.CompanyId, false));
            Formula(sb, "@BudgetId", 73, "KUR_FARK", "Kur Farkı", "Gider", "Detail", "Amount", "Sum", "Finansman", "MasrafYeri", true, SheetOf(BudgetDb.CompanyId, true));
            Formula(sb, "@BudgetId", 74, "GIDER_TOP", "GİDERLER TOPLAMI", "Gider", "Total", "Amount", "Sum", "Yok", "", false,
                "IADE+ISKONTO+YEMEK_MAL+SMM",
                "YIKAMA_DET+KURU_DET+AMBALAJ+KAZAN_KIM+SU_KIMYA+TUZ+ARITMA_KIM+SU+ATIK_SU",
                "MAAS+YEMEK_GID+SERVIS+IKRAMIYE+PER_DIGER+ELEKTRIK+GAZ+ARITMA_ELK+SU_MAL+KAZAN_ELK",
                "NAKLIYE+HABERLESME+BURO+BAKIM+MALZEME+SIGORTA+KIRALAMA",
                "SEYAHAT+YIYECEK+TEMSIL+ARAC+BILGI+REKLAM+CESITLI+DISARIDA+VERGI+KKEG",
                "AMORTISMAN+FINANS+KUR_FARK");
            Formula(sb, "@BudgetId", 75, "GIDER_KG", "Kg Başına Genel Maliyet", "Sonuc", "Formula", "PerKg", "Recompute", "Yok", "", false, "GIDER_TOP/TONAJ");
            Formula(sb, "@BudgetId", 76, "AMORT_HARIC_KG", "Amortisman Hariç Kg Mal.", "Sonuc", "Formula", "PerKg", "Recompute", "Yok", "", false, "(GIDER_TOP-AMORTISMAN)/TONAJ");
            Formula(sb, "@BudgetId", 77, "EBITDA_KG", "E Bitda Kg Maliyet", "Sonuc", "Formula", "PerKg", "Recompute", "Yok", "", false, "(GIDER_TOP-AMORTISMAN-FINANS-KUR_FARK)/TONAJ");
            Formula(sb, "@BudgetId", 78, "KAR", "KAR/ZARAR", "Sonuc", "Formula", "Amount", "Sum", "Yok", "", false, "GELIR_TOP-GIDER_TOP");
            Formula(sb, "@BudgetId", 79, "KAR_AMORT", "Amor. Hariç Kar-Zarar", "Sonuc", "Formula", "Amount", "Sum", "Yok", "", false, "KAR+AMORTISMAN");
            Formula(sb, "@BudgetId", 80, "EBITDA", "E Bitda", "Sonuc", "Formula", "Amount", "Sum", "Yok", "", false, "KAR_AMORT+FINANS+KUR_FARK");
            Formula(sb, "@BudgetId", 81, "EBITDA_EUR", "E Bitda €", "Sonuc", "Formula", "Fx", "Recompute", "Yok", "", false, "EBITDA/KUR");
            Formula(sb, "@BudgetId", 82, "EBITDA_PCT", "E Bitda %", "Sonuc", "Formula", "Rate", "Recompute", "Yok", "", false, "EBITDA/(GELIR_TOP-DIGER_FAAL-ABS(IADE)-ABS(ISKONTO))*100");
        }

        static void AppendCover(StringBuilder sb)
        {
            Pull(sb, 1, "TONAJ", "Aylık Yıkama KG", "Tonaj", "Detail", "Quantity", false, "Yok", "TONAJ");
            Pull(sb, 2, "KUR", "KUR", "Kur", "Detail", "ForexRate", false, "Yok", "KUR");
            Head(sb, "@CoverId", 3, "GELIR_HDR", "GELİRLER", "Gelir");
            Pull(sb, 4, "YIKAMA", "YIKAMA GELİRİ", "Gelir", "Detail", "Amount", true, "Yok", "YIKAMA");
            Pull(sb, 5, "KURU", "KURU TEMİZLEME GELİRİ", "Gelir", "Detail", "Amount", true, "Yok", "KURU");
            Pull(sb, 6, "DIS_CAMASIR", "DIŞ ÇAMAŞIRHANE GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "DIS_CAMASIR");
            Pull(sb, 7, "TEKSTIL_KIRA", "TEKSTİL KİRALAMA GELİRİ", "Gelir", "Detail", "Amount", true, "Yok", "TEKSTIL_KIRA");
            Pull(sb, 8, "NAKLIYE_GEL", "NAKLİYE GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "NAKLIYE_GEL");
            Pull(sb, 9, "TEKSTIL_SATIS", "TEKSTİL SATIŞ GELİRİ", "Gelir", "Detail", "Amount", true, "Yok", "TEKSTIL_SATIS");
            Pull(sb, 10, "OZEL", "ÖZEL YIKAMA GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "OZEL");
            Pull(sb, 11, "DIGER_HIZMET", "DİĞER HİZMET GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "DIGER_HIZMET");
            Pull(sb, 12, "YEMEK_SATIS", "YEMEK SATIŞ GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "YEMEK_SATIS");
            Pull(sb, 13, "SOGUK_DEPO", "SOĞUK HAVA DEPO KİRA GEL.", "Gelir", "Detail", "Amount", true, "Yok", "SOGUK_DEPO");
            Pull(sb, 14, "DIGER_SATIS", "DİĞER SATIŞ GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "DIGER_SATIS");
            Pull(sb, 15, "PRIM", "PRİM GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "PRIM");
            Pull(sb, 16, "DIGER_FAAL", "64+67 DİĞ.FAAL.OLAN GEL", "Gelir", "Detail", "Amount", true, "DigerFaaliyet", "DIGER_FAAL");
            Gap(sb, "@CoverId", 17);
            Pull(sb, 18, "GELIR_TOP", "GELİRLER TOPLAMI", "Gelir", "Total", "Amount", false, "Yok", "GELIR_TOP");
            CoverCalc(sb, 19, "BRUT_KG", "Brüt Gelir Kg", "PerKg", "TB.BRUT_KG");
            CoverCalc(sb, 20, "SATIS_KG", "Satış Fiyat Kg", "PerKg", "TB.SATIS_KG");
            CoverCalc(sb, 21, "NET_KG", "Net Gelir Kg (iade iskonto düşülmüş)", "PerKg", "TB.NET_KG");
            CoverCalc(sb, 22, "FX_GELIR", "Döviz Gelir", "Fx", "TB.FX_GELIR");
            Head(sb, "@CoverId", 23, "GIDER_HDR", "GİDERLER", "Gider");
            Pull(sb, 24, "HIZMET", "Hizmet Maliyeti", "Gider", "Detail", "Amount", false, "Yok", "HIZMET");
            Pull(sb, 25, "PAZARLAMA", "Pazarlama Satış ve Dağ.Gid.", "Gider", "Detail", "Amount", false, "Yok", "PAZARLAMA");
            Pull(sb, 26, "YONETIM", "Yönetim Giderleri", "Gider", "Detail", "Amount", false, "Yok", "YONETIM");
            Pull(sb, 27, "FINANS_780", "Finansman Giderleri", "Gider", "Detail", "Amount", false, "Yok", "FINANS_780");
            Pull(sb, 28, "ISKONTO_IADE", "Satış İskontoları-iade", "Gider", "Detail", "Amount", true, "Yok", "IADE", "ISKONTO");
            CoverOwn(sb, 29, "GIDER_ARA", "GİDER TOPLAM", "Gider", "Total", "Amount", "HIZMET+PAZARLAMA+YONETIM+FINANS_780+ISKONTO_IADE");
            Pull(sb, 30, "DETERJAN", "Deterjan Giderleri", "Gider", "Detail", "Amount", true, "Yok", "YIKAMA_DET", "KURU_DET");
            Pull(sb, 31, "AMBALAJ", "Ambalaj Naylon Askı Band Giderleri", "Gider", "Detail", "Amount", true, "Yok", "AMBALAJ");
            Pull(sb, 32, "SU_ATIK", "Su Atık Su Giderleri", "Gider", "Detail", "Amount", true, "Yok", "SU", "ATIK_SU");
            Pull(sb, 33, "PERSONEL", "Personel Giderleri", "Gider", "Detail", "Amount", true, "Yok", "MAAS", "YEMEK_GID", "SERVIS", "IKRAMIYE", "PER_DIGER");
            Pull(sb, 34, "ELEKTRIK", "Elektrik Giderleri", "Gider", "Detail", "Amount", true, "Yok", "ELEKTRIK");
            Pull(sb, 35, "GAZ", "Gaz Giderleri", "Gider", "Detail", "Amount", true, "Yok", "GAZ");
            Pull(sb, 36, "ARAC_LOJISTIK", "Araç-Lojistik Gid", "Gider", "Detail", "Amount", true, "Yok", "NAKLIYE", "ARAC");
            Pull(sb, 37, "BAKIM", "Bakım Onarım Giderleri", "Gider", "Detail", "Amount", true, "Yok", "BAKIM");
            Pull(sb, 38, "DIGER", "Diğer Giderler", "Gider", "Detail", "Amount", true, "Yok",
                "YEMEK_MAL", "SMM", "KAZAN_KIM", "SU_KIMYA", "TUZ", "ARITMA_KIM",
                "ARITMA_ELK", "SU_MAL", "KAZAN_ELK", "HABERLESME", "BURO",
                "MALZEME", "SIGORTA", "KIRALAMA", "SEYAHAT", "YIYECEK", "TEMSIL",
                "BILGI", "REKLAM", "CESITLI", "DISARIDA", "VERGI", "KKEG");
            Pull(sb, 39, "AMORTISMAN", "Amortisman", "Gider", "Detail", "Amount", true, "Amortisman", "AMORTISMAN");
            Pull(sb, 40, "FINANS", "Finansman Giderleri", "Gider", "Detail", "Amount", true, "Finansman", "FINANS");
            Pull(sb, 41, "KUR_FARK", "Kur Farkı", "Gider", "Detail", "Amount", true, "Finansman", "KUR_FARK");
            Pull(sb, 42, "GIDER_TOP", "GİDERLER TOPLAMI", "Gider", "Total", "Amount", false, "Yok", "GIDER_TOP");
            CoverCalc(sb, 43, "GIDER_KG", "Kg Başına Genel Maliyet", "PerKg", "TB.GIDER_KG");
            CoverCalc(sb, 44, "AMORT_HARIC_KG", "Amortisman Hariç Kg Mal.", "PerKg", "TB.AMORT_HARIC_KG");
            CoverCalc(sb, 45, "EBITDA_KG", "E Bitda Kg Maliyet", "PerKg", "TB.EBITDA_KG");
            CoverCalc(sb, 46, "KAR", "KAR/ZARAR", "Amount", "TB.KAR");
            CoverCalc(sb, 47, "KAR_AMORT", "Amor. Hariç Kar-Zarar", "Amount", "TB.KAR_AMORT");
            CoverCalc(sb, 48, "EBITDA", "E Bitda", "Amount", "TB.EBITDA");
            CoverCalc(sb, 49, "EBITDA_EUR", "E Bitda €", "Fx", "TB.EBITDA_EUR");
            CoverCalc(sb, 50, "EBITDA_PCT", "E Bitda %", "Rate", "TB.EBITDA_PCT");
        }

        static void Income(StringBuilder sb, int sort, string code, string label, string group, string role) =>
            Ref(sb, "@BudgetId", "@GelirId", sort, code, label, "Gelir", "Detail", "Amount", "Sum", role, "Gelir", true, "GELIR", Group(group));

        static void Cost(StringBuilder sb, int sort, string code, string label, params string[] centers) =>
            Ref(sb, "@BudgetId", "@GelirId", sort, code, label, "Gider", "Detail", "Amount", "Sum", "Yok", "MasrafYeri", true, "MASRAF", Centers(centers));

        static string[] Group(string code) => new[] { "MainGroup|" + code };

        static string[] Centers(string[] centers)
        {
            string[] members = new string[centers.Length];
            for (int i = 0; i < centers.Length; i++)
                members[i] = "CostCenter|" + centers[i];
            return members;
        }

        static void Pull(StringBuilder sb, int sort, string code, string label, string section, string kind, string value, bool include, string role, params string[] lines)
        {
            Line(sb, "@CoverId", sort, code, label, section, kind, value, "Recompute", role, "", include);
            int order = 10;
            foreach (string item in lines)
            {
                SourceLine(sb, "@BudgetId", item, order);
                order += 10;
            }
        }

        static void CoverCalc(StringBuilder sb, int sort, string code, string label, string value, string formula) =>
            CoverOwn(sb, sort, code, label, "Sonuc", "Formula", value, formula);

        static void CoverOwn(StringBuilder sb, int sort, string code, string label, string section, string kind, string value, string formula)
        {
            Line(sb, "@CoverId", sort, code, label, section, kind, value, "Recompute", "Yok", "", false);
            SourceFormula(sb, formula, 10);
        }

        static void FactLine(StringBuilder sb, string reportVar, int sort, string code, string label, string section, string expand, string marker, byte cdType, string prefix)
        {
            Line(sb, reportVar, sort, code, label, section, "Detail", "Amount", "Sum", "Yok", marker, true, expand);
            sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, BudgetType, CdType, Measure, AccountPrefix, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @LineId, 10, 1, N'Fact', ").Append(BudgetManagementConsts.GLAccountBudgetType).Append(", ").Append(cdType);
            sb.Append(", N'Amount', N'").Append(prefix).AppendLine("', @Now, @UserId, 0);");
            sb.AppendLine("SET @SrcId = SCOPE_IDENTITY();");
        }

        static void Formula(StringBuilder sb, string reportVar, int sort, string code, string label, string section, string kind, string value, string year, string role, string marker, bool include, params string[] formulas)
        {
            Line(sb, reportVar, sort, code, label, section, kind, value, year, role, marker, include);
            int order = 10;
            foreach (string formula in formulas)
            {
                SourceFormula(sb, formula, order);
                order += 10;
            }
        }

        static void Ref(StringBuilder sb, string reportVar, string sourceVar, int sort, string code, string label, string section, string kind, string value, string year, string role, string marker, bool include, string refLine, string[] members)
        {
            Line(sb, reportVar, sort, code, label, section, kind, value, year, role, marker, include);
            SourceLine(sb, sourceVar, refLine, 10);
            int order = 10;
            foreach (string member in members)
            {
                int split = member.IndexOf('|');
                string memberKind = member.Substring(0, split);
                string memberCode = member.Substring(split + 1);
                sb.AppendLine("INSERT INTO Erp_BudgetReportSourceMember (CompanyId, SourceId, MemberKind, MemberCode, SortOrder, InsertedAt, InsertedBy, IsDeleted)");
                sb.Append("VALUES (@CompanyId, @SrcId, N'").Append(memberKind).Append("', N'").Append(Esc(memberCode)).Append("', ").Append(order).AppendLine(", @Now, @UserId, 0);");
                order += 10;
            }
        }

        static void Head(StringBuilder sb, string reportVar, int sort, string code, string label, string section) =>
            Line(sb, reportVar, sort, code, label, section, "Header", "Amount", "Sum", "Yok", "", false);

        static void Gap(StringBuilder sb, string reportVar, int sort) =>
            Line(sb, reportVar, sort, "GAP" + sort, "·", "Gider", "Header", "Amount", "Sum", "Yok", "", false);

        static void Plain(StringBuilder sb, string reportVar, int sort, string code, string label) =>
            Line(sb, reportVar, sort, code, label, "Gider", "Detail", "Amount", "Sum", "Yok", "", true);

        static void Report(StringBuilder sb, string idVar, string code, string name, byte level, string sourceVar, bool showAccount, bool showCost, int sort)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReport (CompanyId, ReportCode, ReportName, ReportLevel, SourceReportId, ShowAccount, ShowCostCenter, GroupByReportCard, SortOrder, InUse, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, N'").Append(code).Append("', N'").Append(Esc(name)).Append("', ").Append(level).Append(", ");
            sb.Append(sourceVar ?? "NULL").Append(", ").Append(showAccount ? 1 : 0).Append(", ").Append(showCost ? 1 : 0);
            sb.Append(", 0, ").Append(sort).AppendLine(", 1, @Now, @UserId, 0);");
            sb.Append("SET ").Append(idVar).AppendLine(" = SCOPE_IDENTITY();");
        }

        static void Line(StringBuilder sb, string reportVar, int sort, string code, string label, string section, string kind, string value, string year, string role, string marker, bool include, string expand = "None")
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportLine (CompanyId, ReportId, LineCode, Label, SortOrder, Section, LineKind, ExpandMode, ValueKind, YearRule, Role, Marker, IncludeInTotal, InUse, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, ").Append(reportVar).Append(", N'").Append(code).Append("', N'").Append(Esc(label)).Append("', ").Append(sort);
            sb.Append(", N'").Append(section).Append("', N'").Append(kind).Append("', N'").Append(expand).Append("', N'").Append(value);
            sb.Append("', N'").Append(year).Append("', N'").Append(Esc(role)).Append("', ");
            if (string.IsNullOrEmpty(marker))
                sb.Append("NULL");
            else
                sb.Append("N'").Append(marker).Append("'");
            sb.Append(", ").Append(include ? 1 : 0).AppendLine(", 1, @Now, @UserId, 0);");
            sb.AppendLine("SET @LineId = SCOPE_IDENTITY();");
        }

        static void SourceFormula(StringBuilder sb, string formula, int sort)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, Formula, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @LineId, ").Append(sort).Append(", 1, N'Formula', N'").Append(Esc(formula)).AppendLine("', @Now, @UserId, 0);");
            sb.AppendLine("SET @SrcId = SCOPE_IDENTITY();");
        }

        static void SourceLine(StringBuilder sb, string reportVar, string refLine, int sort)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, RefReportId, RefLineCode, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @LineId, ").Append(sort).Append(", 1, N'ReportLine', ").Append(reportVar);
            sb.Append(", N'").Append(refLine).AppendLine("', @Now, @UserId, 0);");
            sb.AppendLine("SET @SrcId = SCOPE_IDENTITY();");
        }

        static int Level1Source(int companyId, int reportId)
        {
            object id = BudgetDb.Scalar(@"
SELECT TOP 1 src.RecId
FROM Erp_BudgetReport r WITH (NOLOCK)
INNER JOIN Erp_BudgetReport src WITH (NOLOCK) ON src.RecId = r.SourceReportId
WHERE r.CompanyId=@C AND r.RecId=@Id AND ISNULL(r.IsDeleted,0)=0
  AND ISNULL(src.IsDeleted,0)=0 AND ISNULL(src.ReportLevel,1)=1",
                BudgetDb.Args("C", companyId, "Id", reportId));
            return BudgetDb.Int(id);
        }

        static bool Referenced(int companyId, int reportId)
        {
            object heads = BudgetDb.Scalar(@"
SELECT COUNT(*)
FROM Erp_BudgetReport
WHERE CompanyId=@C AND SourceReportId=@Id AND RecId<>@Id AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Id", reportId));
            if (BudgetDb.Int(heads) > 0)
                return true;
            object lines = BudgetDb.Scalar(@"
SELECT COUNT(*)
FROM Erp_BudgetReportSource s
INNER JOIN Erp_BudgetReportLine l ON l.RecId = s.LineId
WHERE s.CompanyId=@C AND s.RefReportId=@Id AND l.ReportId<>@Id AND ISNULL(s.IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Id", reportId));
            return BudgetDb.Int(lines) > 0;
        }

        static void DropReport(StringBuilder sb, int reportId)
        {
            sb.AppendLine("DELETE m FROM Erp_BudgetReportSourceMember m INNER JOIN Erp_BudgetReportSource s ON s.RecId=m.SourceId INNER JOIN Erp_BudgetReportLine l ON l.RecId=s.LineId WHERE l.ReportId=" + reportId + " AND l.CompanyId=@CompanyId;");
            sb.AppendLine("DELETE s FROM Erp_BudgetReportSource s INNER JOIN Erp_BudgetReportLine l ON l.RecId=s.LineId WHERE l.ReportId=" + reportId + " AND l.CompanyId=@CompanyId;");
            sb.AppendLine("DELETE FROM Erp_BudgetReportLine WHERE ReportId=" + reportId + " AND CompanyId=@CompanyId;");
            sb.AppendLine("DELETE FROM Erp_BudgetReport WHERE RecId=" + reportId + " AND CompanyId=@CompanyId;");
        }

        /// <summary>
        /// E Bitda kapak formülüdür: amortisman hariç kara finansman ve kur farkı eklenir.
        /// Diğer faaliyet geliri düşülmez. Finansman GÇ33, kur farkı GÇ34'tür.
        /// </summary>
        static string AlignEbitda(int companyId, int userId)
        {
            string finance = SheetOf(companyId, false);
            string exchange = SheetOf(companyId, true);
            string financeList = SqlList(DeadFinance);
            string exchangeList = SqlList(DeadExchange);
            string sql = @"
UPDATE s
SET Formula = REPLACE(REPLACE(REPLACE(s.Formula, N'-DIGER_FAAL', N''), N'-GL13', N''), N'KAR + AMORT - FINANS', N'KAR + AMORT + FINANS'),
    UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_BudgetReportSource s
INNER JOIN Erp_BudgetReportLine l ON l.RecId = s.LineId AND l.CompanyId = s.CompanyId
WHERE s.CompanyId = @CompanyId AND ISNULL(s.IsDeleted,0) = 0 AND ISNULL(l.IsDeleted,0) = 0
  AND l.LineCode = N'EBITDA' AND s.SourceKind = N'Formula'
  AND (s.Formula LIKE N'%-GL13%' OR s.Formula LIKE N'%-DIGER_FAAL%' OR s.Formula LIKE N'%AMORT - FINANS%');
UPDATE s
SET Formula = N'" + finance + @"', UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_BudgetReportSource s
INNER JOIN Erp_BudgetReportLine l ON l.RecId = s.LineId AND l.CompanyId = s.CompanyId
WHERE s.CompanyId = @CompanyId AND ISNULL(s.IsDeleted,0) = 0 AND ISNULL(l.IsDeleted,0) = 0
  AND l.LineCode = N'FINANS' AND s.SourceKind = N'Formula'
  AND (s.Formula IN (" + financeList + @") OR s.Formula LIKE N'%GD06%' OR s.Formula LIKE N'%GÇ40%' OR s.Formula LIKE N'%GC40%');
UPDATE s
SET Formula = N'" + exchange + @"', UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_BudgetReportSource s
INNER JOIN Erp_BudgetReportLine l ON l.RecId = s.LineId AND l.CompanyId = s.CompanyId
WHERE s.CompanyId = @CompanyId AND ISNULL(s.IsDeleted,0) = 0 AND ISNULL(l.IsDeleted,0) = 0
  AND l.LineCode = N'KUR_FARK' AND s.SourceKind = N'Formula'
  AND (s.Formula IN (" + exchangeList + @") OR s.Formula LIKE N'%GD04%' OR s.Formula LIKE N'%GÇ41%' OR s.Formula LIKE N'%GC41%');
UPDATE l
SET l.IsDeleted = 1, l.InUse = 0, l.UpdatedAt = GETDATE(), l.UpdatedBy = @UserId
FROM Erp_BudgetReportLine l
INNER JOIN Erp_BudgetReportSource s ON s.LineId = l.RecId AND s.CompanyId = l.CompanyId AND ISNULL(s.IsDeleted,0) = 0
INNER JOIN Erp_BudgetReportSourceMember m ON m.SourceId = s.RecId AND ISNULL(m.IsDeleted,0) = 0
WHERE l.CompanyId = @CompanyId AND ISNULL(l.IsDeleted,0) = 0
  AND m.MemberKind = N'MainGroup'
  AND REPLACE(REPLACE(UPPER(m.MemberCode), N'Ç', N'C'), N'ç', N'c') IN (N'GD04', N'GD06')
  AND NOT EXISTS (
      SELECT 1 FROM Erp_BudgetReportSourceMember o
      WHERE o.SourceId = s.RecId AND ISNULL(o.IsDeleted,0) = 0
        AND REPLACE(REPLACE(UPPER(o.MemberCode), N'Ç', N'C'), N'ç', N'c') NOT IN (N'GD04', N'GD06'));
IF OBJECT_ID(N'Erp_BudgetCoverLine', N'U') IS NOT NULL
BEGIN
UPDATE Erp_BudgetCoverLine
SET Formula = N'KAR + AMORT + FINANS'
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted,0) = 0 AND LineCode = N'EBITDA'
  AND Formula LIKE N'%AMORT - FINANS%';
UPDATE Erp_BudgetCoverLine
SET Formula = N'DIV(GIDER - AMORT - FINANS, TONAJ)',
    YearFormula = N'DIV(Y(GIDER_TOP) - AMORT - FINANS, Y(TONAJ))'
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted,0) = 0 AND LineCode = N'EBITDA_KG'
  AND Formula = N'DIV(GIDER - AMORT, TONAJ)';
END";
            return BudgetDb.Execute(sql, BudgetDb.Args("CompanyId", companyId, "UserId", userId));
        }

        static readonly string[] DeadFinance =
        {
            "780:GÇ33", "780:GC33", "GG.GÇ33", "GG.GC33", "GG.GÇ40", "GG.GC40", "GG.GÇ40+GG.GC40", "GG.D:GÇ32|1|FINANS", "GG.GD06"
        };

        static readonly string[] DeadExchange =
        {
            "780:GÇ34", "780:GC34", "GG.GÇ34", "GG.GC34", "GG.GÇ41", "GG.GC41", "GG.GÇ41+GG.GC41", "GG.D:GÇ32|1|KUR", "GG.GD04"
        };

        static string SqlList(string[] values)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string value in values)
            {
                if (sb.Length > 0)
                    sb.Append(", ");
                sb.Append("N'").Append(value.Replace("'", "''")).Append("'");
            }
            return sb.ToString();
        }

        static string SheetOf(int companyId, bool exchange)
        {
            return exchange ? "GG.GÇ34" : "GG.GÇ33";
        }

        static string RenameTonajLabel(int companyId, int userId)
        {
            string sql = @"
UPDATE Erp_BudgetReportLine
SET Label = N'Aylık Yıkama KG', UpdatedAt = GETDATE(), UpdatedBy = @UserId
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted,0) = 0
  AND LineCode IN (N'TONAJ', N'AYLIK_TONAJ')
  AND Label IN (N'AYLIK TONAJ', N'Aylık Tonaj', N'Aylık tonaj', N'Tonaj');
IF OBJECT_ID(N'Erp_BudgetCoverLine', N'U') IS NOT NULL
UPDATE Erp_BudgetCoverLine
SET Label = N'Aylık Yıkama KG'
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted,0) = 0
  AND LineCode = N'TONAJ'
  AND Label IN (N'AYLIK TONAJ', N'Aylık Tonaj', N'Aylık tonaj', N'Tonaj');
UPDATE Erp_BudgetReport
SET ReportName = N'Ana Grup Detay'
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted,0) = 0
  AND ReportName = N'001 (a) Ana grup detay';";
            return BudgetDb.Execute(sql, BudgetDb.Args("CompanyId", companyId, "UserId", userId));
        }

        static int ActiveId(int companyId, string code)
        {
            object id = BudgetDb.Scalar(
                "SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId=@C AND ReportCode=@Code AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Code", code));
            return BudgetDb.Int(id);
        }

        static int LineCount(int companyId, int reportId)
        {
            object count = BudgetDb.Scalar(
                "SELECT COUNT(1) FROM Erp_BudgetReportLine WITH (NOLOCK) WHERE CompanyId=@C AND ReportId=@R AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "R", reportId));
            return BudgetDb.Int(count);
        }

        static int AnyId(int companyId, string code)
        {
            object id = BudgetDb.Scalar(
                "SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId=@C AND ReportCode=@Code",
                BudgetDb.Args("C", companyId, "Code", code));
            return BudgetDb.Int(id);
        }

        static string Esc(string value) => (value ?? string.Empty).Replace("'", "''");
    }
}
