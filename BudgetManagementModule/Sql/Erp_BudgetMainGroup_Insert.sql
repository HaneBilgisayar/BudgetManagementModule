/*
  Erp_BudgetMainGroup satırlarını aynı SQL instance üzerindeki
  kaynak veritabanından hedef veritabanına yazar.

  RecId korunur. Hesap, masraf yeri, proje, hizmet ve fiili satırları
  BudgetGroupId ile bu numaraya bağlanır.

  CompanyId ve WorkplaceId hedef kartın RecId değerine çekilir.
  Eşleme şirket kodu ve, şirket içinde, iş yeri kodu iledir.
  Kaynakta boş olan şirket veya iş yeri hedefte de boş kalır.

  Üstteki iki veritabanı adını yazın. Hedefte duran RecId veya
  aynı şirket, iş yeri, bütçe tipi ve grup kodu yeniden eklenmez.
  Eşleşmeyen şirket ve iş yeri satırları atlanır; sonuç kümesinde görünür.

  Hedef tabloda IncomeOrderNo ve ExpenseOrderNo kolonları olmalıdır.
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @SourceDb sysname = N'KaynakVeritabani';
DECLARE @TargetDb sysname = N'HedefVeritabani';

IF DB_ID(@SourceDb) IS NULL
BEGIN
    RAISERROR(N'Kaynak veritabanı yok: %s', 16, 1, @SourceDb);
    RETURN;
END;

IF DB_ID(@TargetDb) IS NULL
BEGIN
    RAISERROR(N'Hedef veritabanı yok: %s', 16, 1, @TargetDb);
    RETURN;
END;

DECLARE @Source nvarchar(260) = QUOTENAME(@SourceDb);
DECLARE @Target nvarchar(260) = QUOTENAME(@TargetDb);

DECLARE @sql nvarchar(max) = N'
USE ' + @Target + N';

IF OBJECT_ID(N''' + @Source + N'.dbo.Erp_BudgetMainGroup'', N''U'') IS NULL
BEGIN
    RAISERROR(N''Kaynakta Erp_BudgetMainGroup yok.'', 16, 1);
    RETURN;
END;

IF OBJECT_ID(N''dbo.Erp_BudgetMainGroup'', N''U'') IS NULL
BEGIN
    RAISERROR(N''Hedefte Erp_BudgetMainGroup yok. Önce şema güncellemesini çalıştırın.'', 16, 1);
    RETURN;
END;

IF COL_LENGTH(N''dbo.Erp_BudgetMainGroup'', N''IncomeOrderNo'') IS NULL
   OR COL_LENGTH(N''dbo.Erp_BudgetMainGroup'', N''ExpenseOrderNo'') IS NULL
BEGIN
    RAISERROR(N''Hedef tabloda IncomeOrderNo veya ExpenseOrderNo yok.'', 16, 1);
    RETURN;
END;

IF OBJECT_ID(N''tempdb..#Plan'') IS NOT NULL
    DROP TABLE #Plan;

CREATE TABLE #Plan (
    RecId int NOT NULL,
    CompanyId int NULL,
    WorkplaceId int NULL,
    BudgetType smallint NULL,
    BudgetGroupCode nvarchar(100) NULL,
    BudgetGroupName nvarchar(1000) NULL,
    Explanation nvarchar(100) NULL,
    CDType tinyint NULL,
    InUse bit NULL,
    InsertedAt datetime NULL,
    InsertedBy int NULL,
    UpdatedAt datetime NULL,
    UpdatedBy int NULL,
    IsDeleted bit NULL,
    DeletedAt datetime NULL,
    DeletedBy int NULL,
    IncomeOrderNo int NULL,
    ExpenseOrderNo int NULL,
    Status nvarchar(60) NOT NULL
);

INSERT INTO #Plan (
    RecId, CompanyId, WorkplaceId, BudgetType, BudgetGroupCode, BudgetGroupName,
    Explanation, CDType, InUse, InsertedAt, InsertedBy, UpdatedAt, UpdatedBy,
    IsDeleted, DeletedAt, DeletedBy, IncomeOrderNo, ExpenseOrderNo, Status
)
SELECT
    s.RecId,
    CASE WHEN s.CompanyId IS NULL THEN NULL ELSE tc.RecId END,
    CASE WHEN s.WorkplaceId IS NULL THEN NULL ELSE tw.RecId END,
    s.BudgetType,
    s.BudgetGroupCode,
    s.BudgetGroupName,
    s.Explanation,
    s.CDType,
    s.InUse,
    s.InsertedAt,
    s.InsertedBy,
    s.UpdatedAt,
    s.UpdatedBy,
    s.IsDeleted,
    s.DeletedAt,
    s.DeletedBy,
    s.IncomeOrderNo,
    s.ExpenseOrderNo,
    CASE
        WHEN s.CompanyId IS NOT NULL AND ISNULL(tc.Cnt, 0) = 0 THEN N''Şirket kodu hedefte yok''
        WHEN s.CompanyId IS NOT NULL AND tc.Cnt > 1 THEN N''Şirket kodu hedefte birden fazla''
        WHEN s.WorkplaceId IS NOT NULL AND ISNULL(tw.Cnt, 0) = 0 THEN N''İş yeri kodu hedefte yok''
        WHEN s.WorkplaceId IS NOT NULL AND tw.Cnt > 1 THEN N''İş yeri kodu hedefte birden fazla''
        WHEN EXISTS (
            SELECT 1
            FROM dbo.Erp_BudgetMainGroup t
            WHERE t.RecId = s.RecId
        ) THEN N''RecId hedefte var''
        WHEN EXISTS (
            SELECT 1
            FROM dbo.Erp_BudgetMainGroup t
            WHERE (t.CompanyId = tc.RecId OR (t.CompanyId IS NULL AND s.CompanyId IS NULL))
              AND (t.WorkplaceId = tw.RecId OR (t.WorkplaceId IS NULL AND s.WorkplaceId IS NULL))
              AND (t.BudgetType = s.BudgetType OR (t.BudgetType IS NULL AND s.BudgetType IS NULL))
              AND (t.BudgetGroupCode = s.BudgetGroupCode OR (t.BudgetGroupCode IS NULL AND s.BudgetGroupCode IS NULL))
        ) THEN N''Grup kodu hedefte var''
        ELSE N''Eklenecek''
    END
FROM ' + @Source + N'.dbo.Erp_BudgetMainGroup s
LEFT JOIN ' + @Source + N'.dbo.Erp_Company sc ON sc.RecId = s.CompanyId
OUTER APPLY (
    SELECT COUNT(*) AS Cnt, MIN(c.RecId) AS RecId
    FROM dbo.Erp_Company c
    WHERE s.CompanyId IS NOT NULL
      AND LTRIM(RTRIM(ISNULL(sc.CompanyCode, N''''))) <> N''''
      AND LTRIM(RTRIM(ISNULL(c.CompanyCode, N''''))) = LTRIM(RTRIM(ISNULL(sc.CompanyCode, N'''')))
      AND ISNULL(c.IsDeleted, 0) = 0
) tc
LEFT JOIN ' + @Source + N'.dbo.Erp_Workplace sw ON sw.RecId = s.WorkplaceId
OUTER APPLY (
    SELECT COUNT(*) AS Cnt, MIN(w.RecId) AS RecId
    FROM dbo.Erp_Workplace w
    WHERE s.WorkplaceId IS NOT NULL
      AND tc.Cnt = 1
      AND w.CompanyId = tc.RecId
      AND LTRIM(RTRIM(ISNULL(sw.WorkplaceCode, N''''))) <> N''''
      AND LTRIM(RTRIM(ISNULL(w.WorkplaceCode, N''''))) = LTRIM(RTRIM(ISNULL(sw.WorkplaceCode, N'''')))
      AND ISNULL(w.IsDeleted, 0) = 0
) tw;

UPDATE p
SET Status = N''Aynı grup kodu bu aktarımda tekrarlı''
FROM #Plan p
WHERE p.Status = N''Eklenecek''
  AND EXISTS (
      SELECT 1
      FROM #Plan o
      WHERE o.Status = N''Eklenecek''
        AND o.RecId < p.RecId
        AND (o.CompanyId = p.CompanyId OR (o.CompanyId IS NULL AND p.CompanyId IS NULL))
        AND (o.WorkplaceId = p.WorkplaceId OR (o.WorkplaceId IS NULL AND p.WorkplaceId IS NULL))
        AND (o.BudgetType = p.BudgetType OR (o.BudgetType IS NULL AND p.BudgetType IS NULL))
        AND (o.BudgetGroupCode = p.BudgetGroupCode OR (o.BudgetGroupCode IS NULL AND p.BudgetGroupCode IS NULL))
  );

BEGIN TRANSACTION;

SET IDENTITY_INSERT dbo.Erp_BudgetMainGroup ON;

INSERT INTO dbo.Erp_BudgetMainGroup (
    RecId, CompanyId, WorkplaceId, BudgetType, BudgetGroupCode, BudgetGroupName,
    Explanation, CDType, InUse, InsertedAt, InsertedBy, UpdatedAt, UpdatedBy,
    IsDeleted, DeletedAt, DeletedBy, IncomeOrderNo, ExpenseOrderNo
)
SELECT
    RecId, CompanyId, WorkplaceId, BudgetType, BudgetGroupCode, BudgetGroupName,
    Explanation, CDType, InUse, InsertedAt, InsertedBy, UpdatedAt, UpdatedBy,
    IsDeleted, DeletedAt, DeletedBy, IncomeOrderNo, ExpenseOrderNo
FROM #Plan
WHERE Status = N''Eklenecek'';

SET IDENTITY_INSERT dbo.Erp_BudgetMainGroup OFF;

COMMIT TRANSACTION;

DECLARE @MaxRecId int;
SELECT @MaxRecId = ISNULL(MAX(RecId), 0) FROM dbo.Erp_BudgetMainGroup;
IF @MaxRecId > 0
    DBCC CHECKIDENT (''dbo.Erp_BudgetMainGroup'', RESEED, @MaxRecId);

SELECT Status, COUNT(*) AS Adet
FROM #Plan
GROUP BY Status
ORDER BY Status;

SELECT RecId, BudgetGroupCode, BudgetGroupName, CompanyId, WorkplaceId, Status
FROM #Plan
WHERE Status <> N''Eklenecek''
ORDER BY Status, BudgetGroupCode, RecId;
';

EXEC sys.sp_executesql @sql;
GO
