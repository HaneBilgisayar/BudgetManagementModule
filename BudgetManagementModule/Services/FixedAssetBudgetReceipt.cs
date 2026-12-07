using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Sabit kıymet bütçesini tip 33 ve SKB0yyyyMM fişine yazar. Fiili ve tip 133 yazılmaz.
    /// </summary>
    public static class FixedAssetBudgetReceipt
    {
        public const short BudgetType = 33;
        public const string Prefix = "SKB0";
        public const string CostCode = "32";

        public static bool Exists(int companyId, int year)
        {
            object value = BudgetDb.Scalar(@"
SELECT CASE WHEN EXISTS (
    SELECT 1
    FROM Erp_Budget b WITH (NOLOCK)
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND b.BudgetNo LIKE @No
      AND b.StartDate >= DATEFROMPARTS(@Y, 1, 1)
      AND b.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
      AND ISNULL(b.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0
) THEN 1 ELSE 0 END",
                BudgetDb.Args("C", companyId, "T", BudgetType, "Y", year, "No", Prefix + year.ToString(CultureInfo.InvariantCulture) + "%"));
            return BudgetDb.Int(value) == 1;
        }

        public static string Write(int companyId, int year, int userId, IList<AssetBudgetEngine.ReceiptLine> lines)
        {
            if (lines == null || lines.Count == 0)
                return year.ToString(CultureInfo.InvariantCulture) + " için yazılacak amortisman tutarı yok.";

            List<string> missing = MissingAccounts(companyId, lines);
            if (missing.Count > 0)
            {
                IEnumerable<string> shown = missing.Count <= 8 ? missing : missing.Take(8).Concat(new[] { "…" });
                return "Hesap kartı yok: " + string.Join(", ", shown) + ". Bütçe yazılmadı.";
            }

            int? costId = CostCenterId(companyId);
            if (costId == null)
                return "Masraf yeri 32 kartı yok. Bütçe yazılmadı.";

            bool projectCode = HasColumn("Erp_BudgetItem", "UD_ProjectCode");
            Dictionary<string, object> args = new Dictionary<string, object>();
            args["CompanyId"] = companyId;
            args["Year"] = year;
            args["UserId"] = userId;
            args["BudgetType"] = BudgetType;
            args["NoLike"] = Prefix + year.ToString(CultureInfo.InvariantCulture) + "%";
            args["CostId"] = costId.Value;
            StringBuilder sql = new StringBuilder();
            sql.AppendLine("DECLARE @Line TABLE (AccountCode NVARCHAR(50) NOT NULL, ProjectCode NVARCHAR(50) NOT NULL, Ay TINYINT NOT NULL, Amount DECIMAL(18,2) NOT NULL);");
            AppendLines(sql, args, lines);
            sql.AppendLine(@"
UPDATE i
SET IsDeleted = 1
FROM Erp_BudgetItem i
INNER JOIN Erp_Budget b ON b.RecId = i.BudgetId
WHERE b.CompanyId = @CompanyId
  AND b.BudgetType = @BudgetType
  AND b.BudgetNo LIKE @NoLike
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1)
  AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND ISNULL(i.IsDeleted, 0) = 0;

UPDATE b
SET IsDeleted = 1
FROM Erp_Budget b
WHERE b.CompanyId = @CompanyId
  AND b.BudgetType = @BudgetType
  AND b.BudgetNo LIKE @NoLike
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1)
  AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0;

DECLARE @Month TABLE (Ay TINYINT PRIMARY KEY, BudgetNo NVARCHAR(25), Explanation NVARCHAR(100), StartDate DATETIME, EndDate DATETIME);");
            sql.AppendLine("INSERT INTO @Month (Ay, BudgetNo, Explanation, StartDate, EndDate)");
            sql.AppendLine("SELECT v.Ay, N'" + Prefix + "' + CONVERT(NVARCHAR(25), @Year * 100 + v.Ay), N'Sabit kıymet bütçesi - ' + v.Ad, DATEFROMPARTS(@Year, v.Ay, 1), EOMONTH(DATEFROMPARTS(@Year, v.Ay, 1))");
            sql.Append("FROM (VALUES ");
            List<string> months = new List<string>();
            for (int month = 1; month <= 12; month++)
            {
                string name = "@Ad" + month.ToString(CultureInfo.InvariantCulture);
                args[name.Substring(1)] = BudgetManagementConsts.MonthName(month);
                months.Add("(" + month.ToString(CultureInfo.InvariantCulture) + "," + name + ")");
            }
            sql.Append(string.Join(",", months));
            sql.AppendLine(") v(Ay, Ad)");
            sql.AppendLine("WHERE EXISTS (SELECT 1 FROM @Line l WHERE l.Ay = v.Ay);");
            sql.AppendLine(@"
UPDATE b
SET IsDeleted = 0, IsCancelled = 0, IsApproved = 1,
    StartDate = m.StartDate, EndDate = m.EndDate, Explanation = m.Explanation,
    UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_Budget b
INNER JOIN @Month m ON m.BudgetNo = b.BudgetNo
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType;

INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, ControlCode, InsertedAt, InsertedBy)
SELECT @CompanyId, @BudgetType, m.BudgetNo, m.StartDate, m.EndDate, m.Explanation, 0, 1, GETDATE(), @UserId, 0, 0, 0, 0, 0, GETDATE(), @UserId
FROM @Month m
WHERE NOT EXISTS (
    SELECT 1 FROM Erp_Budget b
    WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = m.BudgetNo
);");
            string projectColumn = projectCode ? ", UD_ProjectCode" : "";
            string projectValue = projectCode ? ", l.ProjectCode" : "";
            sql.AppendLine(@"
INSERT INTO Erp_BudgetItem
    (BudgetId, StartDate, EndDate, CostCenterId, ProjectId, AccountId, ItemId,
     Amount, Quantity, Explanation" + projectColumn + @", ItemOrderNo,
     IsDeleted, IsCancelled, IsApproved, ApprovedAt, ApprovedBy, ControlCode, InsertedAt, InsertedBy)
SELECT b.RecId, b.StartDate, b.EndDate, @CostId, p.RecId, a.RecId, a.RecId,
       l.Amount, 0,
       LEFT(l.AccountCode + N' / ' + l.ProjectCode + N' / " + CostCode + @"', 100)" + projectValue + @",
       ROW_NUMBER() OVER (PARTITION BY b.RecId ORDER BY l.AccountCode, l.ProjectCode),
       0, 0, 1, GETDATE(), @UserId, 0, GETDATE(), @UserId
FROM @Line l
INNER JOIN @Month m ON m.Ay = l.Ay
INNER JOIN Erp_Budget b
    ON b.CompanyId = @CompanyId
   AND b.BudgetType = @BudgetType
   AND b.BudgetNo = m.BudgetNo
   AND ISNULL(b.IsDeleted, 0) = 0
INNER JOIN (
    SELECT LTRIM(RTRIM(AccountCode)) AS Code, RecId,
           ROW_NUMBER() OVER (
               PARTITION BY LTRIM(RTRIM(AccountCode))
               ORDER BY CASE WHEN ISNULL(InUse, 0) = 1 THEN 0 ELSE 1 END, RecId) AS N
    FROM Erp_GLAccount
    WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
) a ON a.N = 1 AND a.Code = l.AccountCode
LEFT JOIN (
    SELECT LTRIM(RTRIM(ProjectCode)) AS Code, RecId,
           ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(ProjectCode)) ORDER BY RecId) AS N
    FROM Erp_Project
    WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
) p ON p.N = 1 AND p.Code = l.ProjectCode AND l.ProjectCode <> N'';");
            return BudgetDb.Execute(sql.ToString(), args);
        }

        static void AppendLines(StringBuilder sql, Dictionary<string, object> args, IList<AssetBudgetEngine.ReceiptLine> lines)
        {
            const int chunk = 250;
            for (int start = 0; start < lines.Count; start += chunk)
            {
                sql.Append("INSERT INTO @Line (AccountCode, ProjectCode, Ay, Amount) VALUES ");
                List<string> rows = new List<string>();
                int end = Math.Min(start + chunk, lines.Count);
                for (int i = start; i < end; i++)
                {
                    AssetBudgetEngine.ReceiptLine line = lines[i];
                    string n = i.ToString(CultureInfo.InvariantCulture);
                    args["A" + n] = Left(line.Account, 50);
                    args["P" + n] = Left(line.Project, 50);
                    args["Y" + n] = line.Month;
                    args["M" + n] = line.Amount;
                    rows.Add("(@A" + n + ",@P" + n + ",@Y" + n + ",@M" + n + ")");
                }
                sql.AppendLine(string.Join(",", rows) + ";");
            }
        }

        static List<string> MissingAccounts(int companyId, IList<AssetBudgetEngine.ReceiptLine> lines)
        {
            List<string> codes = lines.Select(line => (line.Account ?? "").Trim()).Where(code => code.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(code => code, StringComparer.OrdinalIgnoreCase).ToList();
            HashSet<string> found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const int chunk = 80;
            for (int start = 0; start < codes.Count; start += chunk)
            {
                List<string> part = codes.Skip(start).Take(chunk).ToList();
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["C"] = companyId;
                List<string> names = new List<string>();
                for (int i = 0; i < part.Count; i++)
                {
                    args["A" + i.ToString(CultureInfo.InvariantCulture)] = part[i];
                    names.Add("@A" + i.ToString(CultureInfo.InvariantCulture));
                }
                var table = BudgetDb.Query("SkbHesap", @"
SELECT LTRIM(RTRIM(AccountCode))
FROM Erp_GLAccount WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
  AND LTRIM(RTRIM(AccountCode)) IN (" + string.Join(", ", names) + ")", args);
                foreach (System.Data.DataRow row in table.Rows)
                    found.Add(BudgetDb.Str(row[0]));
            }
            return codes.Where(code => !found.Contains(code)).ToList();
        }

        static int? CostCenterId(int companyId)
        {
            object value = BudgetDb.Scalar(@"
SELECT TOP (1) c.RecId
FROM Erp_CostCenter c WITH (NOLOCK)
WHERE c.CompanyId = @C
  AND ISNULL(c.IsDeleted, 0) = 0
  AND LTRIM(RTRIM(c.CostCenterCode)) NOT LIKE N'%[^0-9]%'
  AND LTRIM(RTRIM(c.CostCenterCode)) <> N''
  AND CAST(LTRIM(RTRIM(c.CostCenterCode)) AS int) = " + CostCode + @"
ORDER BY c.RecId", BudgetDb.Args("C", companyId));
            if (value == null)
                return null;
            return BudgetDb.Int(value);
        }

        static bool HasColumn(string table, string column)
        {
            object value = BudgetDb.Scalar("SELECT COL_LENGTH(@T, @C)", BudgetDb.Args("T", table, "C", column));
            return value != null && value != DBNull.Value;
        }

        static string Left(string value, int length)
        {
            string text = value ?? "";
            return text.Length <= length ? text : text.Substring(0, length);
        }
    }
}
