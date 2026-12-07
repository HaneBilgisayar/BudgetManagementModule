using System;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Sabit kıymetin dönem amortismanını fiili kümenin 6. satır türüne yazar.
    /// Tutar, Erp_FixedAssetDepreciation.CurrentDepreciationAmount ve dönem 1–12'dir.
    /// Gider yevmiyesine eklenmez; 7xx amortisman zaten tür 3'te duruyorsa burada tekrar sayılmaz.
    /// </summary>
    public static class FixedAssetActual
    {
        public static bool Ready(string database)
        {
            return HasColumn(database, "Erp_FixedAssetDepreciation", "CurrentDepreciationAmount");
        }

        /// <summary>Aynı veritabanından yazar. Amortisman tablosu yoksa hiçbir şey eklemez.</summary>
        public static void AppendTake(StringBuilder sql)
        {
            if (!Ready(null))
                return;
            sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
            sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, CDType,");
            sql.AppendLine("     InventoryId, ServiceCode, ServiceName,");
            sql.AppendLine("     AccountId, AccountCode, AccountName,");
            sql.AppendLine("     ProjectId, ProjectCode,");
            sql.AppendLine("     Amount, Debit, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("SELECT @CompanyId, @Id,");
            sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY d.Period, LTRIM(RTRIM(ISNULL(i.InventoryCode, N''))), LTRIM(RTRIM(ISNULL(gider.AccountCode, N''))), LTRIM(RTRIM(ISNULL(proje.ProjectCode, N'')))),");
            sql.AppendLine("       6, d.Period, 1,");
            sql.AppendLine("       MIN(i.RecId), MIN(LTRIM(RTRIM(ISNULL(i.InventoryCode, N'')))), MIN(LTRIM(RTRIM(ISNULL(i.InventoryName, N'')))),");
            sql.AppendLine("       MIN(gider.RecId), MIN(LTRIM(RTRIM(ISNULL(gider.AccountCode, N'')))), MIN(LTRIM(RTRIM(ISNULL(gider.AccountName, N'')))),");
            sql.AppendLine("       MIN(proje.RecId), MIN(LTRIM(RTRIM(ISNULL(proje.ProjectCode, N'')))),");
            sql.AppendLine("       SUM(ISNULL(d.CurrentDepreciationAmount, 0)), SUM(ISNULL(d.CurrentDepreciationAmount, 0)),");
            sql.AppendLine("       1, 0, GETDATE(), @UserId");
            sql.Append(Body(string.Empty, "@CompanyId", null));
            sql.AppendLine(";");
            sql.AppendLine();
        }

        /// <summary>Arşiv önizlemesinin iç sorgusu. Kodlar kaynak veritabanındandır; kimlikler yazılırken hedefte eşlenir.</summary>
        public static string ArchiveInner(string quotedDb)
        {
            string raw = quotedDb != null && quotedDb.Length >= 2 && quotedDb[0] == '[' && quotedDb[quotedDb.Length - 1] == ']'
                ? quotedDb.Substring(1, quotedDb.Length - 2)
                : quotedDb;
            return @"
SELECT d.Period AS Ay,
       LTRIM(RTRIM(ISNULL(i.InventoryCode, N''))) AS Kod,
       MIN(LTRIM(RTRIM(ISNULL(i.InventoryName, N'')))) AS Ad,
       LTRIM(RTRIM(ISNULL(gider.AccountCode, N''))) AS Ek,
       MIN(LTRIM(RTRIM(ISNULL(gider.AccountName, N'')))) AS CcName,
       LTRIM(RTRIM(ISNULL(proje.ProjectCode, N''))) AS EkAd,
       CAST(N'' AS nvarchar(200)) AS Grup,
       CAST(N'' AS nvarchar(200)) AS GrupAd,
       CAST(NULL AS decimal(28, 8)) AS Miktar,
       CAST(SUM(ISNULL(d.CurrentDepreciationAmount, 0)) AS decimal(28, 8)) AS Tutar,
       CAST(SUM(ISNULL(d.CurrentDepreciationAmount, 0)) AS decimal(28, 8)) AS Borc,
       CAST(NULL AS decimal(28, 8)) AS Alacak,
       CAST(NULL AS decimal(28, 8)) AS Kur
" + Body(quotedDb + ".dbo.", "@SourceCompany", raw);
        }

        static string Body(string prefix, string company, string database)
        {
            bool dimension = HasColumn(database, "Erp_GLAccountDimension", "ProjectId");
            bool project = !dimension && HasColumn(database, "Erp_GLAccount", "UD_Project");
            bool usage = !dimension && !project && HasColumn(database, "Erp_Inventory", "UD_KullanimYeri");
            string giderExtra = dimension ? ", g.RecId AS GLAccountId" : project ? ", g.UD_Project" : "";
            return @"
FROM " + prefix + @"Erp_Inventory i WITH (NOLOCK)
INNER JOIN " + prefix + @"Erp_FixedAssetDepreciation d WITH (NOLOCK)
    ON d.InventoryId = i.RecId AND d.Type = 1 AND ISNULL(d.IsDeleted, 0) = 0
   AND d.DepreciationYear = @Year AND d.Period BETWEEN 1 AND 12
OUTER APPLY (
    SELECT TOP (1) g.RecId, g.AccountCode, g.AccountName" + giderExtra + @"
    FROM " + prefix + @"Erp_InventoryIA ia WITH (NOLOCK)
    INNER JOIN " + prefix + @"Erp_GLAccount g WITH (NOLOCK) ON g.RecId = ia.GLAccountId
    WHERE ia.InventoryId = i.RecId AND ia.TypeNo = 2
    ORDER BY ia.RecId
) gider
" + ProjectApply(prefix, company, dimension, project, usage) + @"
WHERE i.InventoryType = 2 AND i.CompanyId = " + company + @" AND ISNULL(i.IsDeleted, 0) = 0
  AND i.DepreciationStartDate >= '19010101'
  AND YEAR(i.DepreciationStartDate) <= @Year
  AND YEAR(i.DepreciationEndDate) >= @Year
  AND (i.SoldDate IS NULL OR i.SoldDate <= '19010101' OR i.SoldDate >= DATEFROMPARTS(@Year, 1, 1))
GROUP BY d.Period,
         LTRIM(RTRIM(ISNULL(i.InventoryCode, N''))),
         LTRIM(RTRIM(ISNULL(gider.AccountCode, N''))),
         LTRIM(RTRIM(ISNULL(proje.ProjectCode, N'')))
HAVING SUM(ISNULL(d.CurrentDepreciationAmount, 0)) <> 0";
        }

        static string ProjectApply(string prefix, string company, bool dimension, bool project, bool usage)
        {
            if (dimension)
                return @"OUTER APPLY (
    SELECT TOP (1) P.RecId, P.ProjectCode
    FROM " + prefix + @"Erp_GLAccountDimension D WITH (NOLOCK)
    INNER JOIN " + prefix + @"Erp_Project P WITH (NOLOCK) ON P.RecId = D.ProjectId AND P.CompanyId = " + company + @" AND ISNULL(P.IsDeleted, 0) = 0
    WHERE D.GLAccountId = gider.GLAccountId AND ISNULL(D.IsDeleted, 0) = 0 AND ISNULL(D.InUse, 1) = 1 AND ISNULL(D.ProjectId, 0) <> 0
    ORDER BY CASE WHEN D.Type = 2 THEN 0 ELSE 1 END, D.RecId) proje";
            if (project)
                return @"OUTER APPLY (
    SELECT TOP (1) P.RecId, P.ProjectCode FROM " + prefix + @"Erp_Project P WITH (NOLOCK)
    WHERE P.CompanyId = " + company + @" AND LTRIM(RTRIM(P.ProjectCode)) = LTRIM(RTRIM(gider.UD_Project)) AND ISNULL(P.IsDeleted, 0) = 0
    ORDER BY P.RecId) proje";
            if (usage)
                return @"OUTER APPLY (
    SELECT TOP (1) P.RecId, P.ProjectCode FROM " + prefix + @"Erp_Project P WITH (NOLOCK)
    WHERE P.CompanyId = i.CompanyId AND ISNULL(P.IsDeleted, 0) = 0
      AND LEN(LTRIM(RTRIM(ISNULL(i.UD_KullanimYeri, N'')))) >= 4
      AND LTRIM(RTRIM(ISNULL(i.UD_KullanimYeri, N''))) LIKE N'%[^0-9]%'
      AND (
            LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI = LTRIM(RTRIM(i.UD_KullanimYeri)) COLLATE Turkish_CI_AI
         OR LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI LIKE LTRIM(RTRIM(i.UD_KullanimYeri)) COLLATE Turkish_CI_AI + N'%'
         OR LTRIM(RTRIM(i.UD_KullanimYeri)) COLLATE Turkish_CI_AI LIKE LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI + N'%'
      )
    ORDER BY CASE WHEN LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI = LTRIM(RTRIM(i.UD_KullanimYeri)) COLLATE Turkish_CI_AI THEN 0 ELSE 1 END,
             LEN(LTRIM(RTRIM(P.ProjectName))) DESC, P.RecId) proje";
            return "OUTER APPLY (SELECT CAST(NULL AS bigint) RecId, CAST(N'' AS nvarchar(50)) ProjectCode) proje";
        }

        static bool HasColumn(string database, string table, string column)
        {
            if (!Safe(table) || !Safe(column))
                return false;
            if (string.IsNullOrEmpty(database))
            {
                object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'" + table + "', N'" + column + "')");
                return value != null && value != DBNull.Value;
            }
            if (!Safe(database))
                return false;
            object found = BudgetDb.Scalar(@"
SELECT 1
FROM [" + database + @"].sys.columns c
INNER JOIN [" + database + @"].sys.tables t ON t.object_id = c.object_id
INNER JOIN [" + database + @"].sys.schemas s ON s.schema_id = t.schema_id
WHERE s.name = N'dbo' AND t.name = N'" + table + "' AND c.name = N'" + column + "'");
            return found != null && found != DBNull.Value;
        }

        static bool Safe(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 128)
                return false;
            foreach (char ch in name)
            {
                if (!(char.IsLetterOrDigit(ch) || ch == '_'))
                    return false;
            }
            return true;
        }
    }
}
