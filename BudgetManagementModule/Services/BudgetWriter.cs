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

    public sealed class FixtureLine
    {
        public int Month { get; set; }
        public int AccountId { get; set; }
        public int CostCenterId { get; set; }
        public int ProjectId { get; set; }
        public int DepartmentId { get; set; }
        public int ServiceCardId { get; set; }
        public int CurrentAccountId { get; set; }
        public int ForexId { get; set; }
        public byte CDType { get; set; }
        public decimal Amount { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public int Pax { get; set; }
        public int ActualPax { get; set; }
        public decimal ForexRate { get; set; }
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
    /// Muhasebe (tip 2) satırlarını gelir GL / gider GD başlığına, fiiliyi (tip 20) GLR0 / GDR1 başlığına yazar.
    /// Eski yyyyMM başlığının numarası değişmez; aynı anahtar yeni başlığa yazılınca eski satır düşer.
    /// Diğer tipler yyyyMM numarasını kullanır. Satır anahtarı: hesap + masraf yeri + proje + departman + satır türü.
    /// </summary>
    public static class BudgetWriter
    {
        const int ChunkSize = 800;

        static string N(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        static string NumberOf(BudgetCell cell, int year, short budgetType)
        {
            bool income = cell.CDType == BudgetManagementConsts.CDTypeIncome;
            if (budgetType == BudgetManagementConsts.ActualBudgetType)
                return BudgetManagementConsts.ActualBudgetNo(year, cell.Month, income);
            if (budgetType != BudgetManagementConsts.GLAccountBudgetType)
                return BudgetManagementConsts.BudgetNo(year, cell.Month);
            string series = income ? BudgetSettings.IncomeBudgetSeries : BudgetSettings.ExpenseBudgetSeries;
            return BudgetManagementConsts.SideBudgetNo(year, cell.Month, income, series);
        }

        static string SqlText(string value)
        {
            return ExcelCells.SqlText(value);
        }

        static string HeaderSql(short budgetType)
        {
            if (budgetType == BudgetManagementConsts.GLAccountBudgetType)
            {
                return @"
INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, CDType, IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, ControlCode, InsertedAt, InsertedBy)
SELECT @CompanyId, " + budgetType + @", m.BudgetNo, DATEFROMPARTS(@Year, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Year, m.Mon, 1)),
       LEFT(@Explanation + N' - ' + m.BudgetNo, 100), m.CDType, 0, 1, GETDATE(), @UserId, 0, 0, 0, 0, 0, GETDATE(), @UserId
FROM (
  SELECT Mon, BudgetNo, MIN(CDType) AS CDType
  FROM @Cells
  GROUP BY Mon, BudgetNo
) m
WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + budgetType + @" AND b.BudgetNo = m.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0);

UPDATE b SET CDType = m.CDType, UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_Budget b
INNER JOIN (
  SELECT BudgetNo, MIN(CDType) AS CDType
  FROM @Cells
  GROUP BY BudgetNo
) m ON m.BudgetNo = b.BudgetNo
WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + budgetType + @" AND ISNULL(b.IsDeleted, 0) = 0 AND b.CDType IS NULL;
";
            }

            return @"
INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, ControlCode, InsertedAt, InsertedBy)
SELECT @CompanyId, " + budgetType + @", m.BudgetNo, DATEFROMPARTS(@Year, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Year, m.Mon, 1)),
       LEFT(@Explanation + N' - ' + m.BudgetNo, 100), 0, 1, GETDATE(), @UserId, 0, 0, 0, 0, 0, GETDATE(), @UserId
FROM (SELECT DISTINCT Mon, BudgetNo FROM @Cells) m
WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + budgetType + @" AND b.BudgetNo = m.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0);
";
        }

        static void AppendCells(StringBuilder sb, IList<BudgetCell> cells, int year, short budgetType)
        {
            sb.AppendLine("DECLARE @Cells TABLE (Mon INT, BudgetNo NVARCHAR(25), AccountId INT, CostCenterId INT, ProjectId INT, DepartmentId INT, Kind INT, Amount DECIMAL(28,8), Pax INT, CDType TINYINT);");
            for (int start = 0; start < cells.Count; start += ChunkSize)
            {
                sb.AppendLine("INSERT INTO @Cells (Mon, BudgetNo, AccountId, CostCenterId, ProjectId, DepartmentId, Kind, Amount, Pax, CDType) VALUES");
                IEnumerable<BudgetCell> chunk = cells.Skip(start).Take(ChunkSize);
                sb.AppendLine(string.Join(",\r\n", chunk.Select(c => string.Format(CultureInfo.InvariantCulture,
                    "({0},{1},{2},{3},{4},{5},{6},{7},{8},{9})",
                    c.Month, SqlText(NumberOf(c, year, budgetType)), c.AccountId, c.CostCenterId, c.ProjectId, c.DepartmentId, (int)c.Kind, N(BudgetManagementConsts.Round2(c.Amount)), c.Pax, c.CDType))) + ";");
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
            AppendCells(sb, cells, year, budgetType);
            sb.AppendLine(HeaderSql(budgetType));
            sb.AppendLine(@"
DECLARE @Target TABLE (Mon INT, BudgetNo NVARCHAR(25), BudgetId BIGINT, StartDate DATETIME, EndDate DATETIME);
INSERT INTO @Target (Mon, BudgetNo, BudgetId, StartDate, EndDate)
SELECT m.Mon, m.BudgetNo, MIN(b.RecId), MIN(b.StartDate), MIN(b.EndDate)
FROM (SELECT DISTINCT Mon, BudgetNo FROM @Cells) m
INNER JOIN Erp_Budget b ON b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = m.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0
GROUP BY m.Mon, m.BudgetNo;

UPDATE i
SET Amount = CASE WHEN c.Kind = 0 THEN c.Amount ELSE 0 END,
    Pax = CASE WHEN c.Kind = 1 THEN c.Pax ELSE NULL END,
    CDType = c.CDType,
    UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN @Target t ON t.BudgetId = i.BudgetId
INNER JOIN @Cells c ON c.Mon = t.Mon AND c.BudgetNo = t.BudgetNo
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
INNER JOIN @Target t ON t.Mon = c.Mon AND t.BudgetNo = c.BudgetNo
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

UPDATE i SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN Erp_Budget b ON b.RecId = i.BudgetId
INNER JOIN @Cells c ON MONTH(b.StartDate) = c.Mon
    AND ISNULL(i.AccountId, 0) = c.AccountId
    AND ISNULL(i.CostCenterId, 0) = c.CostCenterId
    AND ISNULL(i.ProjectId, 0) = c.ProjectId
    AND ISNULL(i.DepartmentId, 0) = c.DepartmentId
    AND (CASE WHEN i.Pax IS NULL THEN 0 ELSE 1 END) = c.Kind
    AND ISNULL(i.CDType, 1) = c.CDType
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND b.BudgetNo = CONVERT(NVARCHAR(25), @Year * 100 + c.Mon)
  AND c.BudgetNo <> b.BudgetNo;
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

        /// <summary>Tip 5, 20, 21 ve 30 yazar. Tip 1, 2 veya 10 gelirse yazmaz. Aynı ayda yalnız o tip ve o numaranın eşleşen satırları yenilenir.</summary>
        public static string SaveFixture(int year, short budgetType, IList<FixtureLine> lines, string explanation)
        {
            if (budgetType == BudgetManagementConsts.SalesBudgetType
                || budgetType == BudgetManagementConsts.GLAccountBudgetType
                || budgetType == BudgetManagementConsts.ForexBudgetType
                || (budgetType != BudgetManagementConsts.PersonnelBudgetType
                    && budgetType != BudgetManagementConsts.ActualBudgetType
                    && budgetType != BudgetManagementConsts.SalesActualBudgetType
                    && budgetType != BudgetManagementConsts.ForexActualBudgetType))
                return "Bu yazıcı tip 1, 2 ve 10 fişi yazmaz.";
            if (lines == null || lines.Count == 0)
                return null;

            List<FixtureLine> ready = new List<FixtureLine>();
            foreach (FixtureLine line in lines)
            {
                if (line.Month < 1 || line.Month > 12)
                    continue;
                if (budgetType == BudgetManagementConsts.ActualBudgetType && line.CDType == BudgetManagementConsts.CDTypeIncome)
                {
                    line.CostCenterId = 0;
                    line.ProjectId = 0;
                }
                if (budgetType == BudgetManagementConsts.PersonnelBudgetType)
                    line.CDType = BudgetManagementConsts.CDTypeExpense;
                bool keep = Keeps(budgetType, line);
                if (keep && (budgetType == BudgetManagementConsts.PersonnelBudgetType || budgetType == BudgetManagementConsts.ActualBudgetType) && line.AccountId <= 0)
                    return "Hesap kartı yok, kayıt yazılmadı.";
                if (keep && budgetType == BudgetManagementConsts.SalesActualBudgetType && line.ServiceCardId <= 0)
                    return "Hizmet kartı yok, aktarım durdu.";
                if (keep && budgetType == BudgetManagementConsts.ForexActualBudgetType && line.ForexId <= 0)
                    return "Döviz kartı yok, aktarım durdu.";
                ready.Add(line);
            }
            if (ready.Count == 0)
                return null;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Fix TABLE (Mon INT, BudgetNo NVARCHAR(25), AccountId INT, CostCenterId INT, ProjectId INT, DepartmentId INT, ServiceCardId INT, CurrentAccountId INT, ForexId INT, CDType TINYINT, ItemType SMALLINT, Amount DECIMAL(28,8), Quantity DECIMAL(28,8), UnitPrice DECIMAL(28,8), Pax INT, ActualPax INT, ForexRate DECIMAL(28,8), Keep BIT);");
            for (int start = 0; start < ready.Count; start += ChunkSize)
            {
                sb.AppendLine("INSERT INTO @Fix (Mon, BudgetNo, AccountId, CostCenterId, ProjectId, DepartmentId, ServiceCardId, CurrentAccountId, ForexId, CDType, ItemType, Amount, Quantity, UnitPrice, Pax, ActualPax, ForexRate, Keep) VALUES");
                sb.AppendLine(string.Join(",\r\n", ready.Skip(start).Take(ChunkSize).Select(line => FixtureValue(line, year, budgetType))) + ";");
            }
            sb.AppendLine(@"
INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, ControlCode, InsertedAt, InsertedBy)
SELECT @CompanyId, @BudgetType, m.BudgetNo, DATEFROMPARTS(@Year, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Year, m.Mon, 1)),
       LEFT(@Explanation + N' - ' + m.BudgetNo, 100), 0, 1, GETDATE(), @UserId, 0, 0, 0, 0, 0, GETDATE(), @UserId
FROM (SELECT DISTINCT Mon, BudgetNo FROM @Fix WHERE Keep = 1) m
WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = m.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0);

DECLARE @Target TABLE (Mon INT, BudgetNo NVARCHAR(25), BudgetId BIGINT, StartDate DATETIME, EndDate DATETIME);
INSERT INTO @Target (Mon, BudgetNo, BudgetId, StartDate, EndDate)
SELECT m.Mon, m.BudgetNo, MIN(b.RecId), MIN(b.StartDate), MIN(b.EndDate)
FROM (SELECT DISTINCT Mon, BudgetNo FROM @Fix) m
INNER JOIN Erp_Budget b ON b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = m.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0
GROUP BY m.Mon, m.BudgetNo;

UPDATE i SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN @Target t ON t.BudgetId = i.BudgetId
INNER JOIN @Fix c ON c.Mon = t.Mon AND c.BudgetNo = t.BudgetNo AND " + FixtureKeyMatch() + @"
WHERE ISNULL(i.IsDeleted, 0) = 0;

INSERT INTO Erp_BudgetItem (BudgetId, StartDate, EndDate, AccountId, ItemId, CostCenterId, ProjectId, DepartmentId, ServiceCardId, CurrentAccountId, ForexId, ForexRate,
                            ItemType, Amount, Quantity, UnitPrice, Pax, ActualPax, CDType, Explanation, ItemOrderNo,
                            IsDeleted, IsCancelled, IsApproved, ApprovedAt, ApprovedBy, ControlCode, InsertedAt, InsertedBy)
SELECT t.BudgetId, t.StartDate, t.EndDate,
       CASE WHEN @BudgetType IN (21, 30) THEN NULL ELSE NULLIF(c.AccountId, 0) END,
       CASE WHEN @BudgetType = 21 THEN NULLIF(c.ServiceCardId, 0) WHEN @BudgetType = 30 THEN NULL ELSE NULLIF(c.AccountId, 0) END,
       NULLIF(c.CostCenterId, 0), NULLIF(c.ProjectId, 0), NULLIF(c.DepartmentId, 0),
       NULLIF(c.ServiceCardId, 0), NULLIF(c.CurrentAccountId, 0), NULLIF(c.ForexId, 0),
       CASE WHEN @BudgetType = 30 THEN c.ForexRate ELSE NULL END,
       NULLIF(c.ItemType, -1),
       CASE WHEN @BudgetType = 30 THEN 0 ELSE c.Amount END,
       CASE WHEN @BudgetType = 21 THEN c.Quantity ELSE 0 END,
       CASE WHEN @BudgetType = 21 THEN c.UnitPrice ELSE 0 END,
       CASE WHEN @BudgetType = 5 THEN c.Pax ELSE NULL END,
       CASE WHEN @BudgetType = 5 THEN c.ActualPax ELSE NULL END,
       NULLIF(c.CDType, 255),
       LEFT(CASE WHEN @BudgetType = 21 THEN ISNULL(s.ServiceCode, N'') WHEN @BudgetType = 30 THEN ISNULL(f.ForexCode, N'') ELSE ISNULL(a.AccountCode, N'') END, 100),
       ISNULL((SELECT MAX(x.ItemOrderNo) FROM Erp_BudgetItem x WHERE x.BudgetId = t.BudgetId AND ISNULL(x.IsDeleted, 0) = 0), 0)
         + ROW_NUMBER() OVER (PARTITION BY t.BudgetId ORDER BY c.AccountId, c.ServiceCardId, c.ForexId, c.ProjectId),
       0, 0, 1, GETDATE(), @UserId, 0, GETDATE(), @UserId
FROM @Fix c
INNER JOIN @Target t ON t.Mon = c.Mon AND t.BudgetNo = c.BudgetNo
LEFT JOIN Erp_GLAccount a ON a.RecId = NULLIF(c.AccountId, 0)
LEFT JOIN Erp_Service s ON s.RecId = NULLIF(c.ServiceCardId, 0)
LEFT JOIN Meta_Forex f ON f.RecId = NULLIF(c.ForexId, 0)
WHERE c.Keep = 1;
");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId,
                "UserId", BudgetDb.UserId,
                "Year", year,
                "BudgetType", budgetType,
                "Explanation", explanation ?? string.Empty));
        }

        static bool Keeps(short budgetType, FixtureLine line)
        {
            if (budgetType == BudgetManagementConsts.ForexActualBudgetType)
                return line.ForexRate != 0m;
            if (budgetType == BudgetManagementConsts.SalesActualBudgetType)
                return line.Quantity != 0m || line.Amount != 0m;
            if (budgetType == BudgetManagementConsts.PersonnelBudgetType)
                return line.Amount != 0m || line.Pax != 0;
            return line.Amount != 0m;
        }

        static string FixtureNumber(FixtureLine line, int year, short budgetType)
        {
            if (budgetType == BudgetManagementConsts.ActualBudgetType)
                return BudgetManagementConsts.ActualBudgetNo(year, line.Month, line.CDType == BudgetManagementConsts.CDTypeIncome);
            if (budgetType == BudgetManagementConsts.SalesActualBudgetType)
                return BudgetManagementConsts.SalesActualBudgetNo(year, line.Month);
            if (budgetType == BudgetManagementConsts.ForexActualBudgetType)
                return BudgetManagementConsts.ForexActualBudgetNo(year, line.Month);
            return BudgetManagementConsts.BudgetNo(year, line.Month);
        }

        static string FixtureValue(FixtureLine line, int year, short budgetType)
        {
            bool keep = Keeps(budgetType, line);
            int itemType = budgetType == BudgetManagementConsts.SalesActualBudgetType ? 2 : -1;
            int cdType = 255;
            if (budgetType == BudgetManagementConsts.PersonnelBudgetType)
                cdType = BudgetManagementConsts.CDTypeExpense;
            else if (budgetType == BudgetManagementConsts.ActualBudgetType)
                cdType = line.CDType;
            return string.Format(CultureInfo.InvariantCulture,
                "({0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15},{16},{17})",
                line.Month, SqlText(FixtureNumber(line, year, budgetType)), line.AccountId, line.CostCenterId, line.ProjectId, line.DepartmentId,
                line.ServiceCardId, line.CurrentAccountId, line.ForexId, cdType, itemType,
                N(BudgetManagementConsts.Round2(line.Amount)), N(line.Quantity), N(line.UnitPrice), line.Pax, line.ActualPax, N(line.ForexRate), keep ? 1 : 0);
        }

        static string FixtureKeyMatch()
        {
            return @"((@BudgetType = 5 AND ISNULL(i.AccountId, 0) = c.AccountId AND ISNULL(i.ProjectId, 0) = c.ProjectId AND ISNULL(i.DepartmentId, 0) = c.DepartmentId)
        OR (@BudgetType = 20 AND c.CDType = 0 AND ISNULL(i.AccountId, 0) = c.AccountId AND ISNULL(i.CDType, 0) = 0)
        OR (@BudgetType = 20 AND c.CDType <> 0 AND ISNULL(i.AccountId, 0) = c.AccountId AND ISNULL(i.CostCenterId, 0) = c.CostCenterId AND ISNULL(i.ProjectId, 0) = c.ProjectId AND ISNULL(i.CDType, 1) = c.CDType)
        OR (@BudgetType = 21 AND ISNULL(i.ServiceCardId, 0) = c.ServiceCardId AND ISNULL(i.CurrentAccountId, 0) = c.CurrentAccountId)
        OR (@BudgetType = 30 AND ISNULL(i.ForexId, 0) = c.ForexId))";
        }

        /// <summary>Tip 2 başlık ve satır filtre koşulu (onaylı, silinmemiş, iptal edilmemiş).</summary>
        public const string ActiveBudgetFilter = @"
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0";
    }
}
