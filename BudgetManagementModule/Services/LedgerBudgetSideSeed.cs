using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Boş Erp_Budget.CDType alanını bir kez doldurur; dolu değere dokunmaz.</summary>
    public static class LedgerBudgetSideSeed
    {
        public static bool ColumnExists()
        {
            object o = BudgetDb.Scalar(
                "SELECT CASE WHEN COL_LENGTH(N'Erp_Budget', N'CDType') IS NULL THEN 0 ELSE 1 END");
            return BudgetDb.Int(o) == 1;
        }

        public static string MissingColumnMessage()
        {
            return SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; Erp_Budget.CDType alanı eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı.");
        }

        public static string Ensure(int companyId)
        {
            if (companyId <= 0)
                return null;
            if (!ColumnExists())
                return MissingColumnMessage();
            if (!NeedsFill(companyId))
                return null;

            string acct = BudgetManagementConsts.BudgetAccountExpr;
            string body = @"
UPDATE b SET CDType = 0
FROM Erp_Budget b
WHERE b.CompanyId = @CompanyId AND b.BudgetType = 2 AND ISNULL(b.IsDeleted, 0) = 0
  AND b.CDType IS NULL AND b.BudgetNo LIKE N'GL00%';

UPDATE b SET CDType = 1
FROM Erp_Budget b
WHERE b.CompanyId = @CompanyId AND b.BudgetType = 2 AND ISNULL(b.IsDeleted, 0) = 0
  AND b.CDType IS NULL AND b.BudgetNo LIKE N'GD01%';

;WITH LineSides AS (
  SELECT i.BudgetId,
    SUM(CASE WHEN REPLACE(REPLACE(REPLACE(a.AccountCode, N' ', N''), N'.', N''), N'-', N'') LIKE N'6%' THEN 1 ELSE 0 END) AS IncCnt,
    SUM(CASE WHEN REPLACE(REPLACE(REPLACE(a.AccountCode, N' ', N''), N'.', N''), N'-', N'') LIKE N'7%' THEN 1 ELSE 0 END) AS ExpCnt,
    COUNT(1) AS TotalCnt
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + acct + @"
  WHERE b.CompanyId = @CompanyId AND b.BudgetType = 2 AND ISNULL(b.IsDeleted, 0) = 0 AND b.CDType IS NULL
    AND ISNULL(i.IsDeleted, 0) = 0
  GROUP BY i.BudgetId
)
UPDATE b SET CDType = 0
FROM Erp_Budget b
INNER JOIN LineSides s ON s.BudgetId = b.RecId
WHERE b.CDType IS NULL AND s.TotalCnt > 0 AND s.IncCnt = s.TotalCnt AND s.ExpCnt = 0;

;WITH LineSides2 AS (
  SELECT i.BudgetId,
    SUM(CASE WHEN REPLACE(REPLACE(REPLACE(a.AccountCode, N' ', N''), N'.', N''), N'-', N'') LIKE N'6%' THEN 1 ELSE 0 END) AS IncCnt,
    SUM(CASE WHEN REPLACE(REPLACE(REPLACE(a.AccountCode, N' ', N''), N'.', N''), N'-', N'') LIKE N'7%' THEN 1 ELSE 0 END) AS ExpCnt,
    COUNT(1) AS TotalCnt
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + acct + @"
  WHERE b.CompanyId = @CompanyId AND b.BudgetType = 2 AND ISNULL(b.IsDeleted, 0) = 0 AND b.CDType IS NULL
    AND ISNULL(i.IsDeleted, 0) = 0
  GROUP BY i.BudgetId
)
UPDATE b SET CDType = 1
FROM Erp_Budget b
INNER JOIN LineSides2 s ON s.BudgetId = b.RecId
WHERE b.CDType IS NULL AND s.TotalCnt > 0 AND s.ExpCnt = s.TotalCnt AND s.IncCnt = 0;

UPDATE b SET CDType = 1
FROM Erp_Budget b
WHERE b.CompanyId = @CompanyId AND b.BudgetType = 2 AND ISNULL(b.IsDeleted, 0) = 0
  AND b.CDType IS NULL
  AND b.BudgetNo NOT LIKE N'GL00%'
  AND NOT (b.BudgetNo LIKE N'0000%' AND b.BudgetNo NOT LIKE N'%[^0-9]%');

UPDATE i SET CDType = b.CDType, UpdatedAt = GETDATE()
FROM Erp_BudgetItem i
INNER JOIN Erp_Budget b ON b.RecId = i.BudgetId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = 2 AND ISNULL(b.IsDeleted, 0) = 0
  AND b.CDType IS NOT NULL AND ISNULL(i.IsDeleted, 0) = 0
  AND (i.CDType IS NULL OR i.CDType <> b.CDType);
";
            return BudgetDb.Execute(body, BudgetDb.Args("CompanyId", companyId));
        }

        /// <summary>
        /// Dolu taraflara dokunulmaz. Sayaç fişi boş kalır. Yazma yalnız boş taraf veya boş satır varken açılır.
        /// </summary>
        static bool NeedsFill(int companyId)
        {
            object header = BudgetDb.Scalar(@"
SELECT TOP 1 1
FROM Erp_Budget b WITH (NOLOCK)
WHERE b.CompanyId = @C AND b.BudgetType = 2 AND ISNULL(b.IsDeleted, 0) = 0
  AND b.CDType IS NULL
  AND NOT (b.BudgetNo LIKE N'0000%' AND b.BudgetNo NOT LIKE N'%[^0-9]%')",
                BudgetDb.Args("C", companyId));
            if (BudgetDb.Int(header) == 1)
                return true;

            object item = BudgetDb.Scalar(@"
SELECT TOP 1 1
FROM Erp_Budget b WITH (NOLOCK)
WHERE b.CompanyId = @C AND b.BudgetType = 2 AND ISNULL(b.IsDeleted, 0) = 0
  AND b.CDType IS NOT NULL
  AND EXISTS (
        SELECT 1 FROM Erp_BudgetItem i WITH (NOLOCK)
        WHERE i.BudgetId = b.RecId AND ISNULL(i.IsDeleted, 0) = 0 AND i.CDType IS NULL)",
                BudgetDb.Args("C", companyId));
            return BudgetDb.Int(item) == 1;
        }
    }
}
