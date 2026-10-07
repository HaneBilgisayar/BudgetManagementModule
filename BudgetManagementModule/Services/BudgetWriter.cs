using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public enum BudgetLineKind
    {
        Amount = 0,
        Pax = 1
    }

    public sealed class BudgetCell
    {
        public int Month { get; set; }
        public int AccountId { get; set; }
        public int CostCenterId { get; set; }
        public int ProjectId { get; set; }
        public int DepartmentId { get; set; }
        public BudgetLineKind Kind { get; set; }
        public decimal Amount { get; set; }
        public int Pax { get; set; }
        public byte CDType { get; set; } = BudgetManagementConsts.CDTypeExpense;
    }

    /// <summary>
    /// Muhasebe (tip 2) bütçe satırlarını yyyyMM başlıklarına yazar. Satır anahtarı: hesap + masraf yeri + proje + departman + satır türü.
    /// </summary>
    public static class BudgetWriter
    {
        const int ChunkSize = 800;

        static string N(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        static string HeaderSql(short budgetType)
        {
            return @"
INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, ControlCode, InsertedAt, InsertedBy)
SELECT @CompanyId, " + budgetType + @", CONVERT(NVARCHAR(25), @Year * 100 + m.Mon), DATEFROMPARTS(@Year, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Year, m.Mon, 1)),
       LEFT(@Explanation + N' - ' + CONVERT(NVARCHAR(10), @Year * 100 + m.Mon), 100), 0, 1, GETDATE(), @UserId, 0, 0, 0, 0, 0, GETDATE(), @UserId
FROM (SELECT DISTINCT Mon FROM @Cells) m
WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + budgetType + @" AND b.BudgetNo = CONVERT(NVARCHAR(25), @Year * 100 + m.Mon) AND ISNULL(b.IsDeleted, 0) = 0);
";
        }

        static void AppendCells(StringBuilder sb, IList<BudgetCell> cells)
        {
            sb.AppendLine("DECLARE @Cells TABLE (Mon INT, AccountId INT, CostCenterId INT, ProjectId INT, DepartmentId INT, Kind INT, Amount DECIMAL(28,8), Pax INT, CDType TINYINT);");
            for (int start = 0; start < cells.Count; start += ChunkSize)
            {
                sb.AppendLine("INSERT INTO @Cells (Mon, AccountId, CostCenterId, ProjectId, DepartmentId, Kind, Amount, Pax, CDType) VALUES");
                IEnumerable<BudgetCell> chunk = cells.Skip(start).Take(ChunkSize);
                sb.AppendLine(string.Join(",\r\n", chunk.Select(c => string.Format(CultureInfo.InvariantCulture,
                    "({0},{1},{2},{3},{4},{5},{6},{7},{8})",
                    c.Month, c.AccountId, c.CostCenterId, c.ProjectId, c.DepartmentId, (int)c.Kind, N(BudgetManagementConsts.Round2(c.Amount)), c.Pax, c.CDType))) + ";");
            }
        }

        /// <summary>Hücreleri yazar. prelude aynı transaction içinde önce çalışır (@CompanyId, @UserId, @Year, @BudgetType kullanılabilir). Başarıda null, hata halinde mesaj döner.</summary>
        public static string Save(int year, IList<BudgetCell> cells, string explanation, short budgetType = BudgetManagementConsts.GLAccountBudgetType, string prelude = null)
        {
            if (cells == null || cells.Count == 0)
                return null;

            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrEmpty(prelude))
                sb.AppendLine(prelude);
            AppendCells(sb, cells);
            sb.AppendLine(HeaderSql(budgetType));
            sb.AppendLine(@"
DECLARE @Target TABLE (Mon INT, BudgetId BIGINT, StartDate DATETIME, EndDate DATETIME);
INSERT INTO @Target (Mon, BudgetId, StartDate, EndDate)
SELECT m.Mon, MIN(b.RecId), MIN(b.StartDate), MIN(b.EndDate)
FROM (SELECT DISTINCT Mon FROM @Cells) m
INNER JOIN Erp_Budget b ON b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = CONVERT(NVARCHAR(25), @Year * 100 + m.Mon) AND ISNULL(b.IsDeleted, 0) = 0
GROUP BY m.Mon;

UPDATE i
SET Amount = CASE WHEN c.Kind = 0 THEN c.Amount ELSE 0 END,
    Pax = CASE WHEN c.Kind = 1 THEN c.Pax ELSE NULL END,
    CDType = c.CDType,
    UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN @Target t ON t.BudgetId = i.BudgetId
INNER JOIN @Cells c ON c.Mon = t.Mon
    AND ISNULL(i.AccountId, 0) = c.AccountId
    AND ISNULL(i.CostCenterId, 0) = c.CostCenterId
    AND ISNULL(i.ProjectId, 0) = c.ProjectId
    AND ISNULL(i.DepartmentId, 0) = c.DepartmentId
    AND (CASE WHEN i.Pax IS NULL THEN 0 ELSE 1 END) = c.Kind
WHERE ISNULL(i.IsDeleted, 0) = 0;

INSERT INTO Erp_BudgetItem (BudgetId, StartDate, EndDate, AccountId, ItemId, CostCenterId, ProjectId, DepartmentId, Amount, Quantity, Pax, CDType, Explanation, ItemOrderNo,
                            IsDeleted, IsCancelled, IsApproved, ApprovedAt, ApprovedBy, ControlCode, InsertedAt, InsertedBy)
SELECT t.BudgetId, t.StartDate, t.EndDate, NULLIF(c.AccountId, 0), NULLIF(c.AccountId, 0), NULLIF(c.CostCenterId, 0), NULLIF(c.ProjectId, 0), NULLIF(c.DepartmentId, 0),
       CASE WHEN c.Kind = 0 THEN c.Amount ELSE 0 END, 0, CASE WHEN c.Kind = 1 THEN c.Pax ELSE NULL END, c.CDType,
       LEFT(ISNULL(a.AccountCode, N'') + N' / ' + ISNULL(p.ProjectCode, N'') + N' / ' + ISNULL(cc.CostCenterCode, N''), 100),
       ISNULL((SELECT MAX(x.ItemOrderNo) FROM Erp_BudgetItem x WHERE x.BudgetId = t.BudgetId), 0)
         + ROW_NUMBER() OVER (PARTITION BY t.BudgetId ORDER BY a.AccountCode, p.ProjectCode, cc.CostCenterCode),
       0, 0, 1, GETDATE(), @UserId, 0, GETDATE(), @UserId
FROM @Cells c
INNER JOIN @Target t ON t.Mon = c.Mon
LEFT JOIN Erp_GLAccount a ON a.RecId = NULLIF(c.AccountId, 0)
LEFT JOIN Erp_Project p ON p.RecId = NULLIF(c.ProjectId, 0)
LEFT JOIN Erp_CostCenter cc ON cc.RecId = NULLIF(c.CostCenterId, 0)
WHERE (c.Amount <> 0 OR c.Pax <> 0)
  AND NOT EXISTS (
    SELECT 1 FROM Erp_BudgetItem i
    WHERE i.BudgetId = t.BudgetId AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(i.AccountId, 0) = c.AccountId
      AND ISNULL(i.CostCenterId, 0) = c.CostCenterId
      AND ISNULL(i.ProjectId, 0) = c.ProjectId
      AND ISNULL(i.DepartmentId, 0) = c.DepartmentId
      AND (CASE WHEN i.Pax IS NULL THEN 0 ELSE 1 END) = c.Kind);
");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId,
                "UserId", BudgetDb.UserId,
                "Year", year,
                "BudgetType", budgetType,
                "Explanation", explanation ?? string.Empty));
        }

        /// <summary>Verilen yılın satır anahtarına ait tüm ay satırlarını siler (yumuşak silme).</summary>
        public static string DeleteLine(int year, int accountId, int costCenterId, int projectId, int departmentId, BudgetLineKind? kind = null, short budgetType = BudgetManagementConsts.GLAccountBudgetType)
        {
            string kindFilter = kind.HasValue ? " AND (CASE WHEN i.Pax IS NULL THEN 0 ELSE 1 END) = " + (int)kind.Value : string.Empty;
            string body = @"
UPDATE i SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN Erp_Budget b ON b.RecId = i.BudgetId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(b.IsDeleted, 0) = 0
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(i.AccountId, 0) = @AccountId AND ISNULL(i.CostCenterId, 0) = @CostCenterId
  AND ISNULL(i.ProjectId, 0) = @ProjectId AND ISNULL(i.DepartmentId, 0) = @DepartmentId" + kindFilter + ";";
            return BudgetDb.Execute(body, BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId,
                "UserId", BudgetDb.UserId,
                "Year", year,
                "BudgetType", budgetType,
                "AccountId", accountId,
                "CostCenterId", costCenterId,
                "ProjectId", projectId,
                "DepartmentId", departmentId));
        }

        /// <summary>Tip 2 başlık ve satır filtre koşulu (onaylı, silinmemiş, iptal edilmemiş).</summary>
        public const string ActiveBudgetFilter = @"
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0";
    }
}
