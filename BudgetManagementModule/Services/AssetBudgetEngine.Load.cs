using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Sabit kıymet bütçesinin tek ekranı. İki kart listesi okunur, listeler birleştirilmez.
    /// Yıllık tutar on iki aya eşit bölünür. Aralık kuruş farkını alır. Fiş yazılmaz.
    /// </summary>

    public static partial class AssetBudgetEngine
    {
        static List<Asset> DepreciationOf(int companyId, int year)
        {
            bool dimension = HasColumn("Erp_GLAccountDimension", "ProjectId");
            bool project = !dimension && HasColumn("Erp_GLAccount", "UD_Project");
            bool usage = !dimension && !project && HasColumn("Erp_Inventory", "UD_KullanimYeri");
            string projectSql = dimension || project || usage ? "ISNULL(Proje.ProjectCode, N'')" : "N''";
            string projectNameSql = dimension || project || usage ? "ISNULL(Proje.ProjectName, N'')" : "N''";
            string giderExtra = dimension ? ", G.RecId GLAccountId" : project ? ", G.UD_Project" : "";
            string projeApply = dimension
                ? @"OUTER APPLY (
    SELECT TOP (1) P.ProjectCode, P.ProjectName
    FROM Erp_GLAccountDimension D WITH (NOLOCK)
    INNER JOIN Erp_Project P WITH (NOLOCK) ON P.RecId = D.ProjectId AND P.CompanyId = @C AND ISNULL(P.IsDeleted, 0) = 0
    WHERE D.GLAccountId = Gider.GLAccountId AND ISNULL(D.IsDeleted, 0) = 0 AND ISNULL(D.InUse, 1) = 1 AND ISNULL(D.ProjectId, 0) <> 0
    ORDER BY CASE WHEN D.Type = 2 THEN 0 ELSE 1 END, D.RecId) Proje"
                : project
                ? @"OUTER APPLY (
    SELECT TOP (1) P.ProjectCode, P.ProjectName FROM Erp_Project P WITH (NOLOCK)
    WHERE P.CompanyId = @C AND LTRIM(RTRIM(P.ProjectCode)) = LTRIM(RTRIM(Gider.UD_Project)) AND ISNULL(P.IsDeleted, 0) = 0
    ORDER BY P.RecId) Proje"
                : usage
                ? @"OUTER APPLY (
    SELECT TOP (1) P.ProjectCode, P.ProjectName FROM Erp_Project P WITH (NOLOCK)
    WHERE P.CompanyId = I.CompanyId AND ISNULL(P.IsDeleted, 0) = 0
      AND LEN(LTRIM(RTRIM(ISNULL(I.UD_KullanimYeri, N'')))) >= 4
      AND LTRIM(RTRIM(ISNULL(I.UD_KullanimYeri, N''))) LIKE N'%[^0-9]%'
      AND (
            LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI = LTRIM(RTRIM(I.UD_KullanimYeri)) COLLATE Turkish_CI_AI
         OR LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI LIKE LTRIM(RTRIM(I.UD_KullanimYeri)) COLLATE Turkish_CI_AI + N'%'
         OR LTRIM(RTRIM(I.UD_KullanimYeri)) COLLATE Turkish_CI_AI LIKE LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI + N'%'
      )
    ORDER BY CASE WHEN LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI = LTRIM(RTRIM(I.UD_KullanimYeri)) COLLATE Turkish_CI_AI THEN 0 ELSE 1 END,
             LEN(LTRIM(RTRIM(P.ProjectName))) DESC, P.RecId) Proje"
                : @"OUTER APPLY (SELECT CAST(N'' AS nvarchar(50)) ProjectCode, CAST(N'' AS nvarchar(200)) ProjectName) Proje";
            DataTable table = BudgetDb.Query("SabitAmortisman", @"
DECLARE @YearStart date = DATEFROMPARTS(@Y, 1, 1);
SELECT I.InventoryCode, ISNULL(I.InventoryName, N''), I.DepreciationStartDate, I.DepreciationEndDate, I.SoldDate,
       ISNULL(I.PurchaseAmount, 0), ISNULL(Amortisman.AccountCode, N''), ISNULL(Gider.AccountCode, N''), ISNULL(Gider.AccountName, N''),
       " + projectSql + @" ProjeKod, " + projectNameSql + @",
       D.DepreciationYear, D.Period, ISNULL(D.Rate, 0), ISNULL(D.CurrentValue, 0), ISNULL(D.CurrentDepreciationAmount, 0),
       ISNULL(D.PreviousDepreciationAmount, 0), ISNULL(D.CurrentYearDepreciationAmount, 0), ISNULL(D.TotalAccumulatedDepreciationAmount, 0)
FROM Erp_Inventory I WITH (NOLOCK)
OUTER APPLY (
    SELECT TOP (1) G.AccountCode FROM Erp_InventoryIA IA WITH (NOLOCK)
    INNER JOIN Erp_GLAccount G WITH (NOLOCK) ON G.RecId = IA.GLAccountId
    WHERE IA.InventoryId = I.RecId AND IA.TypeNo = 3 ORDER BY IA.RecId) Amortisman
OUTER APPLY (
    SELECT TOP (1) G.AccountCode, G.AccountName" + giderExtra + @"
    FROM Erp_InventoryIA IA WITH (NOLOCK)
    INNER JOIN Erp_GLAccount G WITH (NOLOCK) ON G.RecId = IA.GLAccountId
    WHERE IA.InventoryId = I.RecId AND IA.TypeNo = 2 ORDER BY IA.RecId) Gider
" + projeApply + @"
OUTER APPLY (
    SELECT TOP (1) d.DepreciationYear, d.Period, d.Rate, d.CurrentValue, d.CurrentDepreciationAmount,
           d.PreviousDepreciationAmount, d.CurrentYearDepreciationAmount, d.TotalAccumulatedDepreciationAmount
    FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
    WHERE d.InventoryId = I.RecId AND d.Type = 1 AND ISNULL(d.IsDeleted, 0) = 0 AND d.DepreciationYear <= @Y
    ORDER BY d.DepreciationYear DESC, d.Period DESC, d.RecId DESC) D
WHERE I.InventoryType = 2 AND I.CompanyId = @C AND ISNULL(I.IsDeleted, 0) = 0
  AND I.DepreciationStartDate >= '19010101' AND YEAR(I.DepreciationStartDate) <= @Y AND YEAR(I.DepreciationEndDate) >= @Y
  AND (I.SoldDate IS NULL OR I.SoldDate <= '19010101' OR I.SoldDate >= @YearStart)
ORDER BY I.InventoryCode",
                BudgetDb.Args("C", companyId, "Y", year));
            List<Asset> list = new List<Asset>();
            foreach (DataRow row in table.Rows)
            {
                list.Add(new Asset
                {
                    Code = BudgetDb.Str(row[0]).Trim(),
                    Name = BudgetDb.Str(row[1]).Trim(),
                    Start = DateOf(row[2]),
                    End = DateOf(row[3]),
                    Sold = DateOf(row[4]),
                    Purchase = BudgetDb.Dec(row[5]),
                    AccumulatedAccount = BudgetDb.Str(row[6]).Trim(),
                    ExpenseAccount = BudgetDb.Str(row[7]).Trim(),
                    ExpenseName = BudgetDb.Str(row[8]).Trim(),
                    ProjectCode = BudgetDb.Str(row[9]).Trim(),
                    ProjectName = BudgetDb.Str(row[10]).Trim(),
                    DepreciationYear = row[11] == DBNull.Value ? (int?)null : BudgetDb.Int(row[11]),
                    Period = row[12] == DBNull.Value ? (int?)null : BudgetDb.Int(row[12]),
                    Rate = BudgetDb.Dec(row[13]),
                    CurrentValue = BudgetDb.Dec(row[14]),
                    PeriodAmount = BudgetDb.Dec(row[15]),
                    Prior = BudgetDb.Dec(row[16]),
                    Annual = BudgetDb.Dec(row[17]),
                    Accumulated = BudgetDb.Dec(row[18])
                });
            }
            return list;
        }

        static List<ReportAsset> ReportOf(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("SabitRapor", @"
DECLARE @SourceYear int =
(
    SELECT MAX(d.DepreciationYear)
    FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
    INNER JOIN Erp_Inventory i WITH (NOLOCK) ON i.RecId = d.InventoryId
    WHERE i.CompanyId = @C AND i.InventoryType = 2 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(d.IsDeleted, 0) = 0 AND d.Type = 1 AND d.DepreciationYear <= @Y
);
;WITH lasty AS
(
    SELECT d.InventoryId, MAX(d.DepreciationYear) AS DepreciationYear
    FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
    INNER JOIN Erp_Inventory i WITH (NOLOCK) ON i.RecId = d.InventoryId
    WHERE i.CompanyId = @C AND i.InventoryType = 2 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(d.IsDeleted, 0) = 0 AND d.Type = 1 AND d.DepreciationYear <= @Y
    GROUP BY d.InventoryId
),
lastp AS
(
    SELECT d.InventoryId, lasty.DepreciationYear, MAX(d.Period) AS Period
    FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
    INNER JOIN lasty ON lasty.InventoryId = d.InventoryId AND lasty.DepreciationYear = d.DepreciationYear
    WHERE ISNULL(d.IsDeleted, 0) = 0 AND d.Type = 1
    GROUP BY d.InventoryId, lasty.DepreciationYear
)
SELECT i.InventoryCode, ISNULL(i.InventoryName, N''), ISNULL(d.Rate, ISNULL(i.DepreciationRate, 0)),
       ISNULL(d.CurrentValue, 0), ISNULL(d.CurrentYearDepreciationAmount, 0), i.DepreciationStartDate, i.DepreciationEndDate
FROM lastp
INNER JOIN Erp_FixedAssetDepreciation d WITH (NOLOCK)
    ON d.InventoryId = lastp.InventoryId AND d.DepreciationYear = lastp.DepreciationYear AND d.Period = lastp.Period
   AND d.Type = 1 AND ISNULL(d.IsDeleted, 0) = 0
INNER JOIN Erp_Inventory i WITH (NOLOCK) ON i.RecId = d.InventoryId
WHERE i.CompanyId = @C AND i.InventoryType = 2 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(d.CurrentYearDepreciationAmount, 0) <> 0
  AND i.DepreciationStartDate >= '19010101' AND YEAR(i.DepreciationStartDate) <= @Y
  AND (i.DepreciationEndDate IS NULL OR i.DepreciationEndDate < '19010101' OR YEAR(i.DepreciationEndDate) >= @Y)
  AND (lastp.DepreciationYear = @SourceYear OR YEAR(i.DepreciationEndDate) = @Y)
  AND (i.SoldDate IS NULL OR i.SoldDate < '19010101' OR i.SoldDate >= DATEFROMPARTS(@Y, 1, 1))
ORDER BY i.InventoryCode",
                BudgetDb.Args("C", companyId, "Y", year));
            List<ReportAsset> list = new List<ReportAsset>();
            foreach (DataRow row in table.Rows)
            {
                list.Add(new ReportAsset
                {
                    Code = BudgetDb.Str(row[0]).Trim(),
                    Name = BudgetDb.Str(row[1]).Trim(),
                    Rate = BudgetDb.Dec(row[2]),
                    CurrentValue = BudgetDb.Dec(row[3]),
                    Annual = BudgetDb.Dec(row[4]),
                    Start = DateOf(row[5]),
                    End = DateOf(row[6])
                });
            }
            return list;
        }

        static List<Line> BudgetOf(int companyId, int year)
        {
            bool ud = HasColumn("Erp_BudgetItem", "UD_ProjectCode");
            string projectExpr = ud ? "ISNULL(p.ProjectCode, ISNULL(i.UD_ProjectCode, N''))" : "ISNULL(p.ProjectCode, N'')";
            DataTable table = BudgetDb.Query("SabitButce", @"
SELECT ISNULL(g.BudgetGroupCode, N''), " + projectExpr + @",
       ISNULL(g.BudgetGroupName, N''), ISNULL(p.ProjectName, N''),
       ISNULL(a.AccountCode, N''), MONTH(i.StartDate), SUM(ISNULL(i.Amount, 0))
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = p.BudgetReportId AND g.CompanyId = b.CompanyId AND g.BudgetType = 100 AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @C AND b.BudgetType = 2
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND LTRIM(RTRIM(c.CostCenterCode)) NOT LIKE N'%[^0-9]%'
  AND LTRIM(RTRIM(c.CostCenterCode)) <> N''
  AND CAST(LTRIM(RTRIM(c.CostCenterCode)) AS int) = 32
GROUP BY ISNULL(g.BudgetGroupCode, N''), " + projectExpr + @", ISNULL(g.BudgetGroupName, N''), ISNULL(p.ProjectName, N''),
         ISNULL(a.AccountCode, N''), MONTH(i.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, Line> map = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row[5]);
                if (month < 1 || month > 12)
                    continue;
                string group = BudgetDb.Str(row[0]).Trim();
                string projectCode = BudgetDb.Str(row[1]).Trim();
                string groupName = BudgetDb.Str(row[2]).Trim();
                string projectName = BudgetDb.Str(row[3]).Trim();
                string project = group.Length > 0 ? group : projectCode;
                string name = group.Length > 0 && groupName.Length > 0 ? groupName : projectName;
                string account = BudgetDb.Str(row[4]);
                string key = project + "\u001f" + account;
                Line line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new Line { Look = "Detail" };
                    line.Values["Project"] = project;
                    line.Values["ProjectName"] = name;
                    line.Values["Code"] = account;
                    map[key] = line;
                }
                else if (Value(line, "ProjectName").Length == 0 && name.Length > 0)
                    line.Values["ProjectName"] = name;
                line.Amounts[month] += BudgetDb.Dec(row[6]);
            }
            List<Line> list = map.Values.OrderBy(line => Value(line, "Project"), StringComparer.OrdinalIgnoreCase).ThenBy(line => Value(line, "Code"), StringComparer.OrdinalIgnoreCase).ToList();
            foreach (Line line in list)
                WriteMonths(line);
            return list;
        }

        static List<ForexLine> ForexOf(int companyId)
        {
            DataTable table = BudgetDb.Query("SabitDoviz", @"
DECLARE @TodayRate decimal(28, 8) =
(
    SELECT TOP (1) r.Price FROM Meta_ForexRate r WITH (NOLOCK)
    WHERE r.RateDate <= CAST(GETDATE() AS date) AND r.ForexId = 1 AND r.RateId = 1
    ORDER BY r.RateDate DESC
);
WITH Source AS (
    SELECT I.RecId AS InventoryId, ISNULL(I.InventoryCode, N'') AS InventoryCode, ISNULL(I.InventoryName, N'') AS InventoryName,
           MAX(FE.ExpenseDate) AS PurchaseDate, SUM(ISNULL(FE.Amount, 0)) AS PurchaseCost, I.DepreciationEndDate, 2 AS FType
    FROM Erp_FixedAssetExpense FE WITH (NOLOCK)
    INNER JOIN Erp_Inventory I WITH (NOLOCK) ON I.RecId = FE.InventoryId
    WHERE I.CompanyId = @C AND (I.SoldDate IS NULL OR I.SoldDate <= '19000101')
    GROUP BY I.RecId, ISNULL(I.InventoryCode, N''), ISNULL(I.InventoryName, N''), I.DepreciationEndDate
    UNION ALL
    SELECT I.RecId, ISNULL(I.InventoryCode, N''), ISNULL(I.InventoryName, N''), I.PurchaseDate, ISNULL(I.PurchaseCost, 0), I.DepreciationEndDate, 1
    FROM Erp_Inventory I WITH (NOLOCK)
    WHERE I.CompanyId = @C AND I.InventoryType = 2 AND (I.SoldDate IS NULL OR I.SoldDate <= '19000101')
)
SELECT s.InventoryCode, s.InventoryName, s.PurchaseDate, s.PurchaseCost, s.DepreciationEndDate, s.FType,
       ISNULL(fx.Price, 0),
       CASE WHEN ISNULL(fx.Price, 0) = 0 THEN CAST(0 AS decimal(28, 8)) ELSE ROUND(s.PurchaseCost / fx.Price, 2) END,
       ISNULL(d.CurrentValue, 0), ISNULL(@TodayRate, 0),
       CASE WHEN ISNULL(@TodayRate, 0) = 0 THEN CAST(0 AS decimal(28, 8)) ELSE ROUND(ISNULL(d.CurrentValue, 0) / @TodayRate, 2) END
FROM Source s
CROSS APPLY (
    SELECT TOP (1) dep.CurrentValue FROM Erp_FixedAssetDepreciation dep WITH (NOLOCK)
    WHERE dep.InventoryId = s.InventoryId AND dep.Type = s.FType AND ISNULL(dep.IsDeleted, 0) = 0
    ORDER BY dep.DepreciationYear DESC, dep.Period DESC, dep.RecId DESC
) d
OUTER APPLY (
    SELECT TOP (1) r.Price FROM Meta_ForexRate r WITH (NOLOCK)
    WHERE r.RateDate <= s.PurchaseDate AND r.ForexId = 1 AND r.RateId = 1
    ORDER BY r.RateDate DESC
) fx
ORDER BY s.InventoryCode, s.FType",
                BudgetDb.Args("C", companyId));
            List<ForexLine> list = new List<ForexLine>();
            foreach (DataRow row in table.Rows)
            {
                int kind = BudgetDb.Int(row[5]);
                list.Add(new ForexLine
                {
                    Code = BudgetDb.Str(row[0]).Trim(),
                    Name = BudgetDb.Str(row[1]).Trim(),
                    PurchaseDate = Day(DateOf(row[2])),
                    Purchase = BudgetDb.Dec(row[3]),
                    EndDate = Day(DateOf(row[4])),
                    Kind = kind == 1 ? "Sabit Kıymet" : "Değer Arttıran Gider",
                    PurchaseRate = BudgetDb.Dec(row[6]),
                    PurchaseForex = BudgetDb.Dec(row[7]),
                    CurrentValue = BudgetDb.Dec(row[8]),
                    TodayRate = BudgetDb.Dec(row[9]),
                    TodayForex = BudgetDb.Dec(row[10])
                });
            }
            return list;
        }

        static List<ShareLine> SharesOf(int companyId, out string note)
        {
            DataTable table = BudgetDb.Query("SabitDagitim", @"
WITH Source AS (
    SELECT d.RecId, ISNULL(d.Code, N'') Kod, d.StartDate, d.EndDate, ISNULL(a.AccountCode, N'') SourceAccount, ISNULL(a.AccountName, N'') SourceName,
           ROW_NUMBER() OVER (PARTITION BY d.DebitAccountId ORDER BY d.EndDate DESC, d.RecId DESC) Pick
    FROM Erp_OzgorkeyGLExpenseDist d WITH (NOLOCK)
    INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = d.DebitAccountId
    WHERE d.CompanyId = @C AND ISNULL(d.IsDeleted, 0) = 0 AND ISNULL(d.InUse, 1) = 1
      AND ISNULL(a.IsDeleted, 0) = 0 AND REPLACE(ISNULL(a.AccountCode, N''), N' ', N'') LIKE N'812%'
)
SELECT s.Kod, s.SourceAccount, s.SourceName, s.StartDate, s.EndDate,
       ISNULL(t.AccountCode, N'') Hedef, ISNULL(t.AccountName, N'') HedefAd,
       ISNULL(c.CostCenterCode, N'') Masraf, ISNULL(p.ProjectCode, N'') Proje, ISNULL(p.ProjectName, N'') ProjeAd,
       ISNULL(i.Rate, 0) Oran
FROM Source s
INNER JOIN Erp_OzgorkeyGLExpenseDistItem i WITH (NOLOCK) ON i.DistId = s.RecId AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.InUse, 1) = 1
LEFT JOIN Erp_GLAccount t WITH (NOLOCK) ON t.RecId = i.CreditAccountId
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = i.ProjectId
WHERE s.Pick = 1
ORDER BY s.SourceAccount, i.RecId",
                BudgetDb.Args("C", companyId));
            List<ShareLine> list = new List<ShareLine>();
            List<string> ends = new List<string>();
            foreach (DataRow row in table.Rows)
            {
                string end = Day(DateOf(row["EndDate"]));
                if (end.Length > 0 && !ends.Contains(end))
                    ends.Add(end);
                list.Add(new ShareLine
                {
                    Distribution = BudgetDb.Str(row["Kod"]).Trim(),
                    Source = BudgetDb.Str(row["SourceAccount"]).Trim(),
                    SourceName = BudgetDb.Str(row["SourceName"]).Trim(),
                    StartText = Day(DateOf(row["StartDate"])),
                    EndText = end,
                    Target = BudgetDb.Str(row["Hedef"]).Trim(),
                    TargetName = BudgetDb.Str(row["HedefAd"]).Trim(),
                    CostCenter = BudgetDb.Str(row["Masraf"]).Trim(),
                    Project = BudgetDb.Str(row["Proje"]).Trim(),
                    ProjectName = BudgetDb.Str(row["ProjeAd"]).Trim(),
                    Rate = BudgetDb.Dec(row["Oran"])
                });
            }
            if (list.Count == 0)
                note = "812 hesap için dağıtım başlığı yok.";
            else if (ends.Count == 0)
                note = "Her 812 hesabın bitiş tarihi en büyük başlığı.";
            else
                note = "Her 812 hesabın bitiş tarihi en büyük başlığı. Bitiş " + string.Join(", ", ends.ToArray()) + ".";
            return list;
        }
    }
}
