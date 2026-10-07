using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Döviz kuru bütçesi (tip 10): yyyyMM başlıklarında döviz kartı başına aylık bütçe kuru.
    /// </summary>
    public static class ForexBudgetService
    {
        public const int RateDecimals = 8;

        /// <summary>Anahtar: ForexId; değer 13 elemanlı dizi (1..12 ay).</summary>
        public static Dictionary<int, decimal[]> Read(int year)
        {
            string sql = @"
SELECT i.ForexId, MONTH(b.StartDate) AS Mon, MAX(ISNULL(i.ForexRate, 0)) AS ForexRate
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND i.ForexId IS NOT NULL" + BudgetWriter.ActiveBudgetFilter + @"
GROUP BY i.ForexId, MONTH(b.StartDate)";

            Dictionary<int, decimal[]> map = new Dictionary<int, decimal[]>();
            foreach (DataRow row in BudgetDb.Query("ForexBudget", sql, BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId, "BudgetType", BudgetManagementConsts.ForexBudgetType, "Year", year)).Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                int forexId = BudgetDb.Int(row["ForexId"]);
                if (!map.TryGetValue(forexId, out decimal[] months))
                {
                    months = new decimal[13];
                    map[forexId] = months;
                }
                months[month] = BudgetDb.Dec(row["ForexRate"]);
            }
            return map;
        }

        /// <summary>Kurları yazar; sıfır kur mevcut satırı siler. Başarıda null, hata halinde mesaj döner.</summary>
        public static string Save(int year, IDictionary<int, decimal[]> rates, string explanation)
        {
            List<string> values = new List<string>();
            foreach (KeyValuePair<int, decimal[]> pair in rates)
            {
                for (int m = 1; m <= 12; m++)
                {
                    decimal rate = decimal.Round(pair.Value[m], RateDecimals, System.MidpointRounding.AwayFromZero);
                    values.Add(string.Format(CultureInfo.InvariantCulture, "({0},{1},{2})", m, pair.Key, rate));
                }
            }
            if (values.Count == 0)
                return null;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Cells TABLE (Mon INT, ForexId INT, Rate DECIMAL(28,8));");
            foreach (IEnumerable<string> chunk in values.Select((v, i) => new { v, i }).GroupBy(x => x.i / 800, x => x.v))
                sb.AppendLine("INSERT INTO @Cells (Mon, ForexId, Rate) VALUES " + string.Join(",", chunk) + ";");
            sb.AppendLine(@"
INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, ControlCode, InsertedAt, InsertedBy)
SELECT @CompanyId, @BudgetType, CONVERT(NVARCHAR(25), @Year * 100 + m.Mon), DATEFROMPARTS(@Year, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Year, m.Mon, 1)),
       LEFT(@Explanation + N' - ' + CONVERT(NVARCHAR(10), @Year * 100 + m.Mon), 100), 0, 1, GETDATE(), @UserId, 0, 0, 0, 0, 0, GETDATE(), @UserId
FROM (SELECT DISTINCT Mon FROM @Cells WHERE Rate <> 0) m
WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = CONVERT(NVARCHAR(25), @Year * 100 + m.Mon) AND ISNULL(b.IsDeleted, 0) = 0);

DECLARE @Target TABLE (Mon INT, BudgetId BIGINT, StartDate DATETIME, EndDate DATETIME);
INSERT INTO @Target (Mon, BudgetId, StartDate, EndDate)
SELECT m.Mon, MIN(b.RecId), MIN(b.StartDate), MIN(b.EndDate)
FROM (SELECT DISTINCT Mon FROM @Cells) m
INNER JOIN Erp_Budget b ON b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = CONVERT(NVARCHAR(25), @Year * 100 + m.Mon) AND ISNULL(b.IsDeleted, 0) = 0
GROUP BY m.Mon;

UPDATE i
SET IsDeleted = CASE WHEN c.Rate = 0 THEN 1 ELSE 0 END,
    DeletedAt = CASE WHEN c.Rate = 0 THEN GETDATE() ELSE i.DeletedAt END,
    DeletedBy = CASE WHEN c.Rate = 0 THEN @UserId ELSE i.DeletedBy END,
    ForexRate = CASE WHEN c.Rate = 0 THEN i.ForexRate ELSE c.Rate END,
    UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN @Target t ON t.BudgetId = i.BudgetId
INNER JOIN @Cells c ON c.Mon = t.Mon AND c.ForexId = i.ForexId
WHERE ISNULL(i.IsDeleted, 0) = 0;

INSERT INTO Erp_BudgetItem (BudgetId, StartDate, EndDate, ForexId, ForexRate, Amount, Quantity, Explanation, ItemOrderNo,
                            IsDeleted, IsCancelled, IsApproved, ApprovedAt, ApprovedBy, ControlCode, InsertedAt, InsertedBy)
SELECT t.BudgetId, t.StartDate, t.EndDate, c.ForexId, c.Rate, 0, 0, LEFT(ISNULL(f.ForexCode, N''), 100),
       ISNULL((SELECT MAX(x.ItemOrderNo) FROM Erp_BudgetItem x WHERE x.BudgetId = t.BudgetId), 0)
         + ROW_NUMBER() OVER (PARTITION BY t.BudgetId ORDER BY f.ForexCode),
       0, 0, 1, GETDATE(), @UserId, 0, GETDATE(), @UserId
FROM @Cells c
INNER JOIN @Target t ON t.Mon = c.Mon
LEFT JOIN Meta_Forex f ON f.RecId = c.ForexId
WHERE c.Rate <> 0
  AND NOT EXISTS (SELECT 1 FROM Erp_BudgetItem i WHERE i.BudgetId = t.BudgetId AND i.ForexId = c.ForexId AND ISNULL(i.IsDeleted, 0) = 0);
");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId,
                "UserId", BudgetDb.UserId,
                "Year", year,
                "BudgetType", BudgetManagementConsts.ForexBudgetType,
                "Explanation", explanation ?? string.Empty));
        }

        public static string SetBudgetInUse(int forexId, bool inUse)
        {
            return BudgetDb.Execute("UPDATE Meta_Forex SET BudgetInUse = @InUse WHERE RecId = @ForexId;",
                BudgetDb.Args("InUse", inUse, "ForexId", forexId));
        }
    }
}
