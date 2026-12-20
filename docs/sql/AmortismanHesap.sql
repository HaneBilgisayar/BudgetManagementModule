/*
    SentezLiveErp - FixedAssetDepreciationService demirbaş (Type = 1) tutarı.

    @HesapTipi
        1 = Aylık     dönem tutarı = yıllık / 12          ay = 1..12
        2 = 3 Aylık   dönem tutarı = yıllık / 12 * 3      dönem 1..4 -> ay 3, 6, 9, 12
        3 = Yıllık    dönem tutarı = yılın tamamı         ay = 12

    Yeniden değerleme, taşıt tavanı ve değer artıran gider (Type = 2) bu sorguda yoktur.
*/

DECLARE @CompanyId int = 1;
DECLARE @Yil int = 2026;
DECLARE @Donem tinyint = 11;    -- aylık: 1-12, 3 aylık: 1-4, yıllık: yok sayılır
DECLARE @HesapTipi tinyint = 1; -- 1 aylık, 2 üç aylık, 3 yıllık
DECLARE @Hane tinyint = 2;

DECLARE @Ay tinyint =
    CASE @HesapTipi
        WHEN 2 THEN CASE @Donem WHEN 2 THEN 6 WHEN 3 THEN 9 WHEN 4 THEN 12 ELSE 3 END
        WHEN 3 THEN 12
        ELSE @Donem
    END;

DECLARE @AySonu date = EOMONTH(DATEFROMPARTS(@Yil, @Ay, 1));

WITH Kart AS (
    SELECT
        I.RecId,
        I.InventoryCode,
        I.InventoryName,
        I.DepreciationType,
        I.DepreciationStartDate,
        I.DepreciationEndDate,
        ISNULL(I.PartialDepreciation, 0) AS PartialDepreciation,
        CAST(ISNULL(I.PurchaseCost, 0) AS decimal(28, 8)) AS PurchaseCost,
        CAST(CASE
            WHEN I.DepreciationType = 2 AND ISNULL(I.DepreciationRate, 0) < 50
                THEN ISNULL(I.DepreciationRate, 0) * 2
            ELSE ISNULL(I.DepreciationRate, 0)
        END AS decimal(28, 8)) AS HamOran
    FROM Erp_Inventory I WITH (NOLOCK)
    WHERE I.CompanyId = @CompanyId
      AND ISNULL(I.IsDeleted, 0) = 0
      AND I.InventoryType = 2
      AND ISNULL(I.InUse, 0) = 1
      AND (
            ISNULL(I.SoldDate, '19000101') <= '19000101'
         OR ISNULL(I.SoldDate, '19000101') > @AySonu
         OR (SELECT MIN(ActualStock) FROM Erp_InventoryTotal WITH (NOLOCK)
             WHERE InventoryId = I.RecId AND TotalDate IS NULL) > 0
      )
),
Oranli AS (
    SELECT *,
        CASE WHEN HamOran > 50 THEN CAST(50 AS decimal(28, 8)) ELSE HamOran END AS Oran
    FROM Kart
    WHERE HamOran <> 0
),
Onceki AS (
    SELECT d.InventoryId, d.CurrentValue, d.AccumulatedAmount, d.AppreciationAmount
    FROM (
        SELECT d.*,
            ROW_NUMBER() OVER (PARTITION BY d.InventoryId ORDER BY d.DepreciationYear DESC, d.Period DESC) AS Sira
        FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
        WHERE d.Type = 1
          AND (
                (d.DepreciationYear = @Yil AND d.Period <= @Ay - 1)
             OR d.DepreciationYear < @Yil
          )
    ) d
    WHERE d.Sira = 1
),
BuYilOnceki AS (
    SELECT InventoryId,
        SUM(ISNULL(CurrentDepreciationAmount, 0)) AS OncekiAylar
    FROM Erp_FixedAssetDepreciation WITH (NOLOCK)
    WHERE Type = 1
      AND DepreciationYear = @Yil
      AND Period <= @Ay - 1
    GROUP BY InventoryId
),
Esas AS (
    SELECT
        k.*,
        CAST(CASE WHEN o.InventoryId IS NULL THEN k.PurchaseCost ELSE o.CurrentValue END AS decimal(28, 8)) AS EsasTutar,
        CAST(CASE
            WHEN o.InventoryId IS NULL THEN 0
            WHEN (@HesapTipi = 1 AND @Ay > 1) OR (@HesapTipi = 2 AND @Ay > 3) THEN o.AccumulatedAmount
            ELSE o.AppreciationAmount
        END AS decimal(28, 8)) AS Birikmis,
        CAST(ISNULL(y.OncekiAylar, 0) AS decimal(28, 8)) AS OncekiAylar
    FROM Oranli k
    LEFT JOIN Onceki o ON o.InventoryId = k.RecId
    LEFT JOIN BuYilOnceki y ON y.InventoryId = k.RecId
),
Yillik AS (
    SELECT *,
        ROUND(CASE
            WHEN DepreciationType IN (1, 2) AND YEAR(DepreciationEndDate) = @Yil
                THEN EsasTutar - Birikmis
            WHEN DepreciationType = 1
                THEN EsasTutar * Oran / 100.0
            WHEN DepreciationType = 2
                THEN (EsasTutar - Birikmis) * Oran / 100.0
            ELSE 0
        END, @Hane) AS YillikTutar
    FROM Esas
),
Donem AS (
    SELECT *,
        CASE
            WHEN PartialDepreciation = 1
             AND YEAR(DepreciationStartDate) = @Yil
             AND DepreciationStartDate > '19940706'
                THEN ROUND(YillikTutar / 12.0 * (13 - MONTH(DepreciationStartDate)), @Hane)
            ELSE YillikTutar
        END AS YillikKist,
        CASE
            WHEN PartialDepreciation = 1
             AND YEAR(DepreciationStartDate) = @Yil
             AND DepreciationStartDate > '19940706'
                THEN (YillikTutar / 12.0 * @Ay)
                   - (YillikTutar - ROUND(YillikTutar / 12.0 * (13 - MONTH(DepreciationStartDate)), @Hane))
                   - OncekiAylar
            WHEN PartialDepreciation = 0
             AND YEAR(DepreciationStartDate) = @Yil
             AND OncekiAylar = 0
             AND (
                    (@HesapTipi = 1 AND MONTH(DepreciationStartDate) > 1 AND @Ay > 1)
                 OR (@HesapTipi = 2 AND MONTH(DepreciationStartDate) > 3 AND @Ay > 3)
             )
                THEN ROUND(YillikTutar / 12.0 * @Ay, @Hane)
            WHEN @HesapTipi = 1 THEN YillikTutar / 12.0
            WHEN @HesapTipi = 2 THEN YillikTutar / 12.0 * 3
            ELSE YillikTutar
        END AS DonemHam
    FROM Yillik
)
SELECT
    InventoryCode AS SabitKiymetKodu,
    InventoryName AS SabitKiymetAdi,
    CASE DepreciationType WHEN 1 THEN N'Normal' WHEN 2 THEN N'Hızlı' ELSE N'' END AS AmortismanSekli,
    Oran,
    @Yil AS Yil,
    @Ay AS Ay,
    CASE @HesapTipi WHEN 1 THEN N'Aylık' WHEN 2 THEN N'3 Aylık' ELSE N'Yıllık' END AS HesapTipi,
    ROUND(EsasTutar, @Hane) AS KasaDegeri,
    ROUND(Birikmis, @Hane) AS BirikmisAmortisman,
    YillikKist AS CariYilAmortisman,
    ROUND(OncekiAylar, @Hane) AS OncekiDonemKumulatif,
    ROUND(DonemHam, @Hane) AS CariAmortisman,
    ROUND(DonemHam + Birikmis + OncekiAylar, @Hane) AS ToplamBirikmisAmortisman
FROM Donem
ORDER BY InventoryCode;
