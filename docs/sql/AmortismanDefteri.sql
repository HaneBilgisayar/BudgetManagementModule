/*
    SentezLiveErp - Amortisman Defteri (DepreciationBookRpr)

    Tarih yili verir, Donem ayi verir.
    Ornek: Tarih 31.10.2026 ve Donem 1 (Ocak) -> 2026 / 1, ay sonu 31.01.2026.

    @SatilanlarDahil       0/1
    @YenidenDegerleme      0/1   degerleme kolonlarini doldurur
    @KalanDegerAyBazinda   0/1   0: onceki yil Aralik (kart degerlemeliyse ayni yil Aralik)
                                 1: secilen yil ve donem
    @Kapananlar            0 hepsi, 1 kapananlar, 2 kapanmayanlar
    @GrupBilgileri         0/1   grup kolonlarini doldurur

    Rapor tutari yeniden hesaplamaz. Erp_FixedAssetDepreciation satirini okur.
    Type = 1 ana satir, Type = 2 deger arttiran gider.
*/

DECLARE @CompanyId int = 1;
DECLARE @Tarih date = '20261031';
DECLARE @Donem tinyint = 1;
DECLARE @SatilanlarDahil bit = 0;
DECLARE @YenidenDegerleme bit = 0;
DECLARE @KalanDegerAyBazinda bit = 0;
DECLARE @Kapananlar tinyint = 0;
DECLARE @GrupBilgileri bit = 0;

DECLARE @Yil int = YEAR(@Tarih);
DECLARE @AySonu date = EOMONTH(DATEFROMPARTS(@Yil, @Donem, 1));

WITH Kart AS (
    SELECT
        i.RecId,
        i.InventoryCode,
        i.InventoryName,
        i.SpecialCode,
        i.DepreciationStartDate,
        i.DepreciationEndDate,
        i.DepreciationType,
        ISNULL(i.DepreciationRate, 0) AS DepreciationRate,
        i.PurchaseDate,
        ISNULL(i.PurchaseCost, 0) AS PurchaseCost,
        ISNULL(i.LocalCurrencyForexRate2, 0) AS Kur2,
        ISNULL(i.LocalCurrencyForexRate3, 0) AS Kur3,
        i.SoldDate,
        ISNULL(i.Revaluation, 0) AS Revaluation,
        ig.GroupCode,
        ig.GroupName,
        ISNULL(st.ActualStock, 0) AS ActualStock,
        ISNULL(sonCv.CurrentValue, 0) AS SonKasa,
        ISNULL(sonAp.AppreciationAmount, 0) AS SonBirikmis
    FROM Erp_Inventory i WITH (NOLOCK)
    LEFT JOIN Erp_InventoryGroup ig WITH (NOLOCK) ON ig.RecId = i.GroupId
    OUTER APPLY (
        SELECT SUM(ISNULL(ActualStock, 0)) AS ActualStock
        FROM Erp_InventoryTotal WITH (NOLOCK)
        WHERE InventoryId = i.RecId AND TotalDate IS NULL
    ) st
    OUTER APPLY (
        SELECT TOP 1 ISNULL(CurrentValue, 0) AS CurrentValue
        FROM Erp_FixedAssetDepreciation WITH (NOLOCK)
        WHERE InventoryId = i.RecId
        ORDER BY RecId DESC
    ) sonCv
    OUTER APPLY (
        SELECT TOP 1 ISNULL(AppreciationAmount, 0) AS AppreciationAmount
        FROM Erp_FixedAssetDepreciation WITH (NOLOCK)
        WHERE InventoryId = i.RecId
        ORDER BY DepreciationYear DESC, Period DESC
    ) sonAp
    WHERE i.CompanyId = @CompanyId
      AND ISNULL(i.InventoryType, 0) = 2
      AND ISNULL(i.IsClass, 0) = 0
      AND i.DepreciationStartDate <= @AySonu
      AND EXISTS (
            SELECT 1 FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
            WHERE d.InventoryId = i.RecId
      )
      AND (
            @SatilanlarDahil = 1
         OR i.SoldDate IS NULL
         OR i.SoldDate <= '19000101'
         OR i.SoldDate > @AySonu
         OR (
                ISNULL(i.SoldDate, '19000101') <> '19000101'
            AND st.ActualStock > 0
         )
      )
      AND (
            @Kapananlar = 0
         OR (
                @Kapananlar = 1
            AND sonCv.CurrentValue = sonAp.AppreciationAmount
            AND YEAR(i.DepreciationEndDate) <= @Yil
         )
         OR (
                @Kapananlar = 2
            AND sonCv.CurrentValue > sonAp.AppreciationAmount
         )
      )
),
AcilisAralik AS (
    SELECT d.InventoryId, d.DepreciationYear, d.CurrentValue, d.AppreciationAmount
    FROM (
        SELECT
            InventoryId,
            DepreciationYear,
            ISNULL(CurrentValue, 0) AS CurrentValue,
            ISNULL(AppreciationAmount, 0) AS AppreciationAmount,
            ROW_NUMBER() OVER (PARTITION BY InventoryId, DepreciationYear ORDER BY RecId DESC) AS Sira
        FROM Erp_FixedAssetDepreciation WITH (NOLOCK)
        WHERE ISNULL(Type, 0) = 1
          AND Period = 12
    ) d
    WHERE d.Sira = 1
),
AcilisSon AS (
    SELECT d.InventoryId, d.CurrentValue, d.AppreciationAmount
    FROM (
        SELECT
            InventoryId,
            ISNULL(CurrentValue, 0) AS CurrentValue,
            ISNULL(AppreciationAmount, 0) AS AppreciationAmount,
            ROW_NUMBER() OVER (PARTITION BY InventoryId ORDER BY RecId DESC) AS Sira
        FROM Erp_FixedAssetDepreciation WITH (NOLOCK)
        WHERE ISNULL(Type, 0) = 1
          AND (
                @KalanDegerAyBazinda = 0
             OR (DepreciationYear = @Yil AND Period = @Donem)
          )
    ) d
    WHERE d.Sira = 1
),
AcilisTip2 AS (
    SELECT
        InventoryId,
        SUM(ISNULL(CurrentValue, 0)) AS CurrentValue,
        SUM(ISNULL(AppreciationAmount, 0)) AS AppreciationAmount
    FROM Erp_FixedAssetDepreciation WITH (NOLOCK)
    WHERE ISNULL(Type, 0) = 2
      AND DepreciationYear = @Yil
      AND Period = @Donem
    GROUP BY InventoryId
),
DonemTip1 AS (
    SELECT d.*
    FROM (
        SELECT d.*,
            ROW_NUMBER() OVER (PARTITION BY d.InventoryId ORDER BY d.RecId DESC) AS Sira
        FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
        WHERE ISNULL(d.Type, 0) = 1
          AND d.DepreciationYear = @Yil
          AND d.Period = @Donem
    ) d
    WHERE d.Sira = 1
),
DonemTip2 AS (
    SELECT
        InventoryId,
        SUM(ISNULL(CurrentValue, 0)) AS CurrentValue,
        SUM(ISNULL(AccumulatedAmount, 0)) AS AccumulatedAmount,
        SUM(ISNULL(CurrentDepreciationAmount, 0)) AS CurrentDepreciationAmount,
        SUM(ISNULL(CurrentYearDepreciationAmount, 0)) AS CurrentYearDepreciationAmount,
        SUM(ISNULL(PreviousDepreciationAmount, 0)) AS PreviousDepreciationAmount,
        SUM(ISNULL(AppreciationAmount, 0)) AS AppreciationAmount,
        SUM(ISNULL(RevaluationPurchaseCost, 0)) AS RevaluationPurchaseCost,
        SUM(ISNULL(RevaluationAccumulatedAmount, 0)) AS RevaluationAccumulatedAmount,
        SUM(ISNULL(RevaluationNetAmount, 0)) AS RevaluationNetAmount,
        SUM(ISNULL(RevaluationAppreciationAmount, 0)) AS RevaluationAppreciationAmount,
        SUM(ISNULL(RevaluationCurrentYearDepreciation, 0)) AS RevaluationCurrentYearDepreciation,
        SUM(ISNULL(RevaluationCurrentPeriodDepreciation, 0)) AS RevaluationCurrentPeriodDepreciation,
        SUM(ISNULL(RevaluationPriorPeriodDepreciationDifference, 0)) AS RevaluationPriorPeriodDepreciationDifference,
        SUM(ISNULL(RevaluationCurrentDepreciationAmount, 0)) AS RevaluationCurrentDepreciationAmount,
        SUM(ISNULL(CashValueAdjustmentDifference, 0)) AS CashValueAdjustmentDifference,
        SUM(ISNULL(DepreciationAdjustmentDifference, 0)) AS DepreciationAdjustmentDifference
    FROM Erp_FixedAssetDepreciation WITH (NOLOCK)
    WHERE ISNULL(Type, 0) = 2
      AND DepreciationYear = @Yil
      AND Period = @Donem
    GROUP BY InventoryId
),
SonTip1 AS (
    SELECT d.*
    FROM (
        SELECT d.*,
            ROW_NUMBER() OVER (
                PARTITION BY d.InventoryId
                ORDER BY d.DepreciationYear DESC, d.Period DESC, d.RecId DESC
            ) AS Sira
        FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
        WHERE ISNULL(d.Type, 0) = 1
          AND d.DepreciationYear <= @Yil
    ) d
    WHERE d.Sira = 1
),
SonTip2 AS (
    SELECT d.*
    FROM (
        SELECT d.*,
            ROW_NUMBER() OVER (
                PARTITION BY d.InventoryId
                ORDER BY d.DepreciationYear DESC, d.Period DESC, d.RecId DESC
            ) AS Sira
        FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
        WHERE ISNULL(d.Type, 0) = 2
          AND d.DepreciationYear <= @Yil
    ) d
    WHERE d.Sira = 1
),
Acilis AS (
    SELECT
        k.RecId,
        CASE
            WHEN src.CurrentValue IS NULL THEN CAST(0 AS decimal(28, 8))
            ELSE src.CurrentValue + ISNULL(t2.CurrentValue, 0)
        END AS KasaDegeri,
        CASE
            WHEN src.CurrentValue IS NULL THEN CAST(0 AS decimal(28, 8))
            ELSE src.AppreciationAmount + ISNULL(t2.AppreciationAmount, 0)
        END AS Birikmis2
    FROM Kart k
    LEFT JOIN AcilisAralik aralik
        ON aralik.InventoryId = k.RecId
       AND aralik.DepreciationYear = CASE WHEN k.Revaluation = 1 THEN @Yil ELSE @Yil - 1 END
    LEFT JOIN AcilisSon son ON son.InventoryId = k.RecId
    LEFT JOIN AcilisTip2 t2 ON t2.InventoryId = k.RecId
    OUTER APPLY (
        SELECT
            CASE
                WHEN @KalanDegerAyBazinda = 0 AND aralik.InventoryId IS NOT NULL THEN aralik.CurrentValue
                ELSE son.CurrentValue
            END AS CurrentValue,
            CASE
                WHEN @KalanDegerAyBazinda = 0 AND aralik.InventoryId IS NOT NULL THEN aralik.AppreciationAmount
                ELSE son.AppreciationAmount
            END AS AppreciationAmount
    ) src
),
Satir AS (
    SELECT
        k.*,
        a.KasaDegeri,
        a.Birikmis2,
        a.KasaDegeri - a.Birikmis2 AS KalanDeger,
        CASE WHEN t1.InventoryId IS NOT NULL THEN 1 ELSE 0 END AS DonemVar,
        CASE
            WHEN t1.InventoryId IS NOT NULL THEN ISNULL(t1.CurrentValue, 0) + ISNULL(t2.CurrentValue, 0)
            WHEN @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
                THEN ISNULL(s1.CurrentValue, 0) + CASE WHEN s2.InventoryId IS NULL THEN 0 ELSE ISNULL(s2.CurrentValue, 0) END
            ELSE CAST(0 AS decimal(28, 8))
        END AS KasaBirikmisAmortisman,
        CASE
            WHEN t1.InventoryId IS NOT NULL THEN ISNULL(t1.AccumulatedAmount, 0) + ISNULL(t2.AccumulatedAmount, 0)
            WHEN @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
                THEN ISNULL(s1.AccumulatedAmount, 0) + CASE WHEN s2.InventoryId IS NULL THEN 0 ELSE ISNULL(s2.AccumulatedAmount, 0) END
            ELSE CAST(0 AS decimal(28, 8))
        END AS BirikmisAmortisman,
        CASE
            WHEN t1.InventoryId IS NOT NULL THEN ISNULL(t1.CurrentDepreciationAmount, 0) + ISNULL(t2.CurrentDepreciationAmount, 0)
            WHEN @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
                THEN CASE WHEN @Yil > s1.DepreciationYear THEN 0 ELSE ISNULL(s1.CurrentDepreciationAmount, 0) END
                   + CASE
                        WHEN s2.InventoryId IS NULL OR @Yil > s2.DepreciationYear THEN 0
                        ELSE ISNULL(s2.CurrentDepreciationAmount, 0)
                     END
            ELSE CAST(0 AS decimal(28, 8))
        END AS CariAmortisman,
        CASE
            WHEN t1.InventoryId IS NOT NULL THEN ISNULL(t1.CurrentYearDepreciationAmount, 0) + ISNULL(t2.CurrentYearDepreciationAmount, 0)
            WHEN @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
                THEN CASE WHEN @Yil > s1.DepreciationYear THEN 0 ELSE ISNULL(s1.CurrentYearDepreciationAmount, 0) END
                   + CASE
                        WHEN s2.InventoryId IS NULL OR @Yil > s2.DepreciationYear THEN 0
                        ELSE ISNULL(s2.CurrentYearDepreciationAmount, 0)
                     END
            ELSE CAST(0 AS decimal(28, 8))
        END AS CariYilAmortisman,
        CASE
            WHEN t1.InventoryId IS NOT NULL THEN ISNULL(t1.TotalAccumulatedDepreciationAmount, 0) + ISNULL(t2.CurrentYearDepreciationAmount, 0)
            WHEN @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
                THEN ISNULL(s1.TotalAccumulatedDepreciationAmount, 0)
                   + CASE WHEN s2.InventoryId IS NULL THEN 0 ELSE ISNULL(s2.CurrentYearDepreciationAmount, 0) END
            ELSE CAST(0 AS decimal(28, 8))
        END AS DonemKumulatif,
        CASE
            WHEN t1.InventoryId IS NOT NULL THEN ISNULL(t1.PreviousDepreciationAmount, 0) + ISNULL(t2.PreviousDepreciationAmount, 0)
            WHEN @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
                THEN ISNULL(s1.PreviousDepreciationAmount, 0)
                   + CASE WHEN s2.InventoryId IS NULL THEN 0 ELSE ISNULL(s2.PreviousDepreciationAmount, 0) END
            ELSE CAST(0 AS decimal(28, 8))
        END AS OncekiDonemKumulatif,
        CASE
            WHEN t1.InventoryId IS NOT NULL THEN ISNULL(t1.AppreciationAmount, 0) + ISNULL(t2.AppreciationAmount, 0)
            WHEN @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
                THEN ISNULL(s1.AppreciationAmount, 0)
                   + CASE WHEN s2.InventoryId IS NULL THEN 0 ELSE ISNULL(s2.AppreciationAmount, 0) END
            ELSE CAST(0 AS decimal(28, 8))
        END AS ToplamBirikmis,
        CASE
            WHEN t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluatedExpenseAmount, 0) + ISNULL(t2.AppreciationAmount, 0)
            WHEN @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
                THEN ISNULL(s1.RevaluatedExpenseAmount, 0)
                   + CASE WHEN s2.InventoryId IS NULL THEN 0 ELSE ISNULL(s2.AppreciationAmount, 0) END
            ELSE CAST(0 AS decimal(28, 8))
        END AS DegerArttiranGider,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationRate, 0) ELSE 0 END AS YdOrani,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationPurchaseCost, 0) + ISNULL(t2.RevaluationPurchaseCost, 0) ELSE 0 END AS DegerlenmisGiris,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationAccumulatedAmount, 0) + ISNULL(t2.RevaluationAccumulatedAmount, 0) ELSE 0 END AS DegerlenmisBirikmis,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationNetAmount, 0) + ISNULL(t2.RevaluationNetAmount, 0) ELSE 0 END AS DegerlenmisNet,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationAppreciationAmount, 0) + ISNULL(t2.RevaluationAppreciationAmount, 0) ELSE 0 END AS YdArtis,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationCurrentYearDepreciation, 0) + ISNULL(t2.RevaluationCurrentYearDepreciation, 0) ELSE 0 END AS DegerlemeCariYil,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationCurrentPeriodDepreciation, 0) + ISNULL(t2.RevaluationCurrentPeriodDepreciation, 0) ELSE 0 END AS DegerlemeBuDonem,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationPriorPeriodDepreciationDifference, 0) + ISNULL(t2.RevaluationPriorPeriodDepreciationDifference, 0) ELSE 0 END AS DegerlemeOncekiFark,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.RevaluationCurrentDepreciationAmount, 0) + ISNULL(t2.RevaluationCurrentDepreciationAmount, 0) ELSE 0 END AS DegerlenmisBuDonem,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.CashValueAdjustmentDifference, 0) + ISNULL(t2.CashValueAdjustmentDifference, 0) ELSE 0 END AS KasaDuzeltmeFarki,
        CASE WHEN @YenidenDegerleme = 1 AND t1.InventoryId IS NOT NULL THEN ISNULL(t1.DepreciationAdjustmentDifference, 0) + ISNULL(t2.DepreciationAdjustmentDifference, 0) ELSE 0 END AS AmortismanDuzeltmeFarki,
        CASE
            WHEN @YenidenDegerleme = 1 AND @Kapananlar IN (0, 1) AND t1.InventoryId IS NULL AND s1.InventoryId IS NOT NULL
                THEN ISNULL(s1.RevaluationRate, 0)
            ELSE 0
        END AS YdOraniSon,
        s1.RevaluationPurchaseCost AS SonDegerlenmisGiris,
        s1.RevaluationAccumulatedAmount AS SonDegerlenmisBirikmis,
        s1.RevaluationNetAmount AS SonDegerlenmisNet,
        s1.RevaluationAppreciationAmount AS SonYdArtis,
        s1.RevaluationCurrentYearDepreciation AS SonDegerlemeCariYil,
        s1.RevaluationCurrentPeriodDepreciation AS SonDegerlemeBuDonem,
        s1.RevaluationPriorPeriodDepreciationDifference AS SonDegerlemeOncekiFark,
        s1.RevaluationCurrentDepreciationAmount AS SonDegerlenmisBuDonem,
        s1.CashValueAdjustmentDifference AS SonKasaDuzeltme,
        s1.DepreciationAdjustmentDifference AS SonAmortismanDuzeltme,
        s2.RevaluationPurchaseCost AS Son2DegerlenmisGiris,
        s2.RevaluationAccumulatedAmount AS Son2DegerlenmisBirikmis,
        s2.RevaluationNetAmount AS Son2DegerlenmisNet,
        s2.RevaluationAppreciationAmount AS Son2YdArtis,
        s2.RevaluationCurrentYearDepreciation AS Son2DegerlemeCariYil,
        s2.RevaluationCurrentPeriodDepreciation AS Son2DegerlemeBuDonem,
        s2.RevaluationPriorPeriodDepreciationDifference AS Son2DegerlemeOncekiFark,
        s2.RevaluationCurrentDepreciationAmount AS Son2DegerlenmisBuDonem,
        s2.CashValueAdjustmentDifference AS Son2KasaDuzeltme,
        s2.DepreciationAdjustmentDifference AS Son2AmortismanDuzeltme
    FROM Kart k
    INNER JOIN Acilis a ON a.RecId = k.RecId
    LEFT JOIN DonemTip1 t1 ON t1.InventoryId = k.RecId
    LEFT JOIN DonemTip2 t2 ON t2.InventoryId = k.RecId AND t1.InventoryId IS NOT NULL
    LEFT JOIN SonTip1 s1 ON s1.InventoryId = k.RecId AND t1.InventoryId IS NULL AND @Kapananlar IN (0, 1)
    LEFT JOIN SonTip2 s2 ON s2.InventoryId = k.RecId AND t1.InventoryId IS NULL AND @Kapananlar IN (0, 1) AND s1.InventoryId IS NOT NULL
    WHERE NOT (
            @SatilanlarDahil = 1
        AND k.SoldDate > '19000101'
        AND k.SoldDate <= @Tarih
        AND ISNULL(k.ActualStock, 0) = 0
    )
)
SELECT
    InventoryCode AS [Sabit Kiymet Kodu],
    InventoryName AS [Sabit Kiymet Adi],
    CASE WHEN @GrupBilgileri = 1 THEN GroupCode END AS [Sabit Kiymet Grup Kodu],
    CASE WHEN @GrupBilgileri = 1 THEN GroupName END AS [Sabit Kiymet Grup Adi],
    SpecialCode AS [Ozel Kod],
    CASE DepreciationType WHEN 1 THEN N'Normal' WHEN 2 THEN N'Hızlı' ELSE N'' END AS [Amortisman Sekli],
    DepreciationRate AS [Amortisman Orani],
    PurchaseDate AS [Alim Tarihi],
    PurchaseCost AS [Alim Fiyati],
    KasaDegeri AS [Kasa Degeri],
    Birikmis2 AS [Birikmis Amortisman2],
    KalanDeger AS [Kalan Deger],
    KasaBirikmisAmortisman AS [Kasa Degeri Birikmis Amortisman],
    BirikmisAmortisman AS [Birikmis Amortisman],
    DegerArttiranGider AS [Deger Arttiran Gider],
    CariAmortisman AS [Cari Amortisman],
    CariYilAmortisman AS [Cari Yil Amortisman],
    DonemKumulatif AS [Donem Kumulatif Amortisman],
    OncekiDonemKumulatif AS [Onceki Donem Kumulatif Amortisman],
    ToplamBirikmis AS [Toplam Birikmis Amortisman],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN YdOrani
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN YdOraniSon
        ELSE 0
    END AS [YD Orani],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN DegerlenmisGiris
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonDegerlenmisGiris, 0) + ISNULL(Son2DegerlenmisGiris, 0)
        ELSE 0
    END AS [Degerlenmis Giris Maliyeti],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN DegerlenmisBirikmis
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonDegerlenmisBirikmis, 0) + ISNULL(Son2DegerlenmisBirikmis, 0)
        ELSE 0
    END AS [Degerlenmis Bir. Amor.],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN DegerlenmisNet
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonDegerlenmisNet, 0) + ISNULL(Son2DegerlenmisNet, 0)
        ELSE 0
    END AS [Degerlenmis Net Aktif Deger],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN YdArtis
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonYdArtis, 0) + ISNULL(Son2YdArtis, 0)
        ELSE 0
    END AS [YD Artis Tutari],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN DegerlemeCariYil
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonDegerlemeCariYil, 0) + ISNULL(Son2DegerlemeCariYil, 0)
        ELSE 0
    END AS [Degerleme Sonrasi Cari Yil Amortismani],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN DegerlemeBuDonem
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonDegerlemeBuDonem, 0) + ISNULL(Son2DegerlemeBuDonem, 0)
        ELSE 0
    END AS [Degerleme Sonrasi Bu Donem Amortisman],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN DegerlemeOncekiFark
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonDegerlemeOncekiFark, 0) + ISNULL(Son2DegerlemeOncekiFark, 0)
        ELSE 0
    END AS [Degerleme Sonrasi Onceki Donem Amortisman Farki],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN DegerlenmisBuDonem
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonDegerlenmisBuDonem, 0) + ISNULL(Son2DegerlenmisBuDonem, 0)
        ELSE 0
    END AS [Degerlenmis Bu Donem Amortisman],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN KasaDuzeltmeFarki
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonKasaDuzeltme, 0) + ISNULL(Son2KasaDuzeltme, 0)
        ELSE 0
    END AS [Kasa Degeri Duzeltme Farki],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 THEN AmortismanDuzeltmeFarki
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 THEN ISNULL(SonAmortismanDuzeltme, 0) + ISNULL(Son2AmortismanDuzeltme, 0)
        ELSE 0
    END AS [Amortisman Duzeltme Farki],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 AND DegerlenmisGiris <> 0 THEN DegerlenmisGiris
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 AND ISNULL(SonDegerlenmisGiris, 0) + ISNULL(Son2DegerlenmisGiris, 0) <> 0
            THEN ISNULL(SonDegerlenmisGiris, 0) + ISNULL(Son2DegerlenmisGiris, 0)
        ELSE KasaDegeri
    END AS [Mevcut Kasa Degeri],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 AND DegerlenmisBirikmis <> 0 THEN DegerlenmisBirikmis
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0 AND ISNULL(SonDegerlenmisBirikmis, 0) + ISNULL(Son2DegerlenmisBirikmis, 0) <> 0
            THEN ISNULL(SonDegerlenmisBirikmis, 0) + ISNULL(Son2DegerlenmisBirikmis, 0)
        WHEN DonemVar = 1 OR (@Kapananlar IN (0, 1) AND KasaBirikmisAmortisman <> 0) THEN BirikmisAmortisman
        ELSE Birikmis2
    END AS [Mevcut Birikmis Amortisman],
    CASE
        WHEN @YenidenDegerleme = 1 AND DonemVar = 1 AND DegerlenmisBirikmis <> 0
            THEN DegerlenmisBirikmis + DegerlemeCariYil
        WHEN @YenidenDegerleme = 1 AND DonemVar = 0
         AND ISNULL(SonDegerlenmisBirikmis, 0) + ISNULL(Son2DegerlenmisBirikmis, 0) <> 0
            THEN ISNULL(SonDegerlenmisBirikmis, 0) + ISNULL(Son2DegerlenmisBirikmis, 0)
               + ISNULL(SonDegerlemeCariYil, 0) + ISNULL(Son2DegerlemeCariYil, 0)
        WHEN DonemVar = 1 OR @Kapananlar IN (0, 1) THEN ToplamBirikmis
        ELSE CAST(0 AS decimal(28, 8))
    END AS [Mevcut Toplam Birikmis Amortisman],
    Kur2 AS [Sabit Kur 2],
    Kur3 AS [Sabit Kur 3],
    SoldDate AS [Satis Tarihi],
    CASE
        WHEN @SatilanlarDahil = 1 AND SoldDate > '19000101' AND SoldDate <= @Tarih THEN N'S A T I L D I'
        ELSE N''
    END AS [Satis Bilgisi]
FROM Satir
ORDER BY InventoryCode;
