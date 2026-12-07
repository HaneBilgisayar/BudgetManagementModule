using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Fiili kümenin dönem kopyası. Canlı Erp_BudgetActual satırına yazılmaz.
    /// </summary>
    public static class PeriodCloseStore
    {
        public const string MissingText = "Fiili kapanış tablosu yok. Live yeniden açılınca veritabanı güncellemesi tabloyu kurar.";

        public static bool TablesReady()
        {
            object exists = BudgetDb.Scalar("SELECT CASE WHEN OBJECT_ID(N'Erp_BudgetActualClose', N'U') IS NULL OR OBJECT_ID(N'Erp_BudgetActualCloseItem', N'U') IS NULL OR COL_LENGTH(N'Erp_BudgetActualClose', N'ArchiveTime') IS NULL OR COL_LENGTH(N'Erp_BudgetActualCloseItem', N'ReceiptNo') IS NULL THEN 0 ELSE 1 END");
            return BudgetDb.Int(exists) == 1;
        }

        /// <summary>
        /// Tablo yoksa kurulum betiğini çalıştırır. Live şema sürümü aynı kaldığı için güncelleme bu tabloları atlamış olabilir.
        /// Başarıda null döner.
        /// </summary>
        public static string Ensure()
        {
            if (TablesReady())
                return null;
            string script = Script();
            if (string.IsNullOrEmpty(script))
                return MissingText;
            string firstError = null;
            foreach (string batch in Batches(script))
            {
                string error = BudgetDb.Execute(batch);
                if (!string.IsNullOrEmpty(error) && firstError == null)
                    firstError = error;
            }
            if (TablesReady())
                return null;
            return string.IsNullOrEmpty(firstError) ? MissingText : firstError;
        }

        static string Script()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("BudgetManagementModule.Sql.Erp_BudgetActualClose.sql"))
            {
                if (stream == null)
                    return null;
                using (StreamReader reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
        }

        static IEnumerable<string> Batches(string script)
        {
            foreach (string part in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            {
                string body = Regex.Replace(part, @"/\*[\s\S]*?\*/", "").Trim();
                if (body.Length == 0)
                    continue;
                if (Regex.IsMatch(body, @"^SET\s+(ANSI_NULLS|QUOTED_IDENTIFIER)\s+(ON|OFF)\s*;?\s*$", RegexOptions.IgnoreCase))
                    continue;
                yield return body;
            }
        }

        public static DataTable Headers(int companyId, int year)
        {
            return BudgetDb.Query("Erp_BudgetActualClose", @"
SELECT c.RecId,
       c.FiscalYear,
       c.FiscalMonth,
       c.VersionNo,
       CASE WHEN ISNULL(c.IsCurrent, 0) = 1 THEN N'Güncel' ELSE N'Eski' END AS CurrentName,
       c.ArchiveTime,
       c.ArchiveComputer,
       c.ArchiveUserId,
       c.Note,
       c.BudgetNo,
       (SELECT COUNT(1) FROM Erp_BudgetActualCloseItem i WITH (NOLOCK) WHERE i.CloseId = c.RecId AND ISNULL(i.IsDeleted, 0) = 0) AS ItemCount
  FROM Erp_BudgetActualClose c WITH (NOLOCK)
 WHERE c.CompanyId = @CompanyId AND c.FiscalYear = @Year AND ISNULL(c.IsDeleted, 0) = 0
 ORDER BY c.FiscalMonth DESC, c.VersionNo DESC",
                BudgetDb.Args("CompanyId", companyId, "Year", year));
        }

        public static DataTable Items(long closeId)
        {
            return BudgetDb.Query("Erp_BudgetActualCloseItem", ItemSql("i.CloseId = @CloseId"),
                BudgetDb.Args("CloseId", closeId));
        }

        /// <summary>Seçilen aya kadar olan hazır fiili satırları yeni sürüme kopyalar. Başarıda null döner.</summary>
        public static string Close(int companyId, int year, int month, int userId, string computer, string note)
        {
            if (month < 1 || month > 12)
                return "Ay 1 ile 12 arasında olmalıdır.";
            string ready = Ensure();
            if (!string.IsNullOrEmpty(ready))
                return ready;
            object source = BudgetDb.Scalar(@"
SELECT RecId FROM Erp_BudgetActual WITH (NOLOCK)
 WHERE CompanyId = @CompanyId AND FiscalYear = @Year AND ISNULL(IsApproved, 0) = 1 AND ISNULL(IsDeleted, 0) = 0",
                BudgetDb.Args("CompanyId", companyId, "Year", year));
            if (source == null || source == System.DBNull.Value)
                return "Bu yıl için hazır fiili küme yok. Önce gerçek değerler alınmalı.";
            long sourceId = System.Convert.ToInt64(source);
            if (computer != null && computer.Length > 50)
                computer = computer.Substring(0, 50);
            if (note != null && note.Length > 100)
                note = note.Substring(0, 100);

            return BudgetDb.Execute(@"
DECLARE @Ver SMALLINT, @Id BIGINT;
SELECT @Ver = ISNULL(MAX(VersionNo), 0) + 1
  FROM Erp_BudgetActualClose WITH (UPDLOCK, HOLDLOCK)
 WHERE CompanyId = @CompanyId AND FiscalYear = @Year AND FiscalMonth = @Month AND ISNULL(IsDeleted, 0) = 0;

UPDATE Erp_BudgetActualClose
   SET IsCurrent = 0, UpdatedAt = GETDATE(), UpdatedBy = @User
 WHERE CompanyId = @CompanyId AND FiscalYear = @Year AND FiscalMonth = @Month AND ISNULL(IsCurrent, 0) = 1 AND ISNULL(IsDeleted, 0) = 0;

INSERT INTO Erp_BudgetActualClose
    (CompanyId, WorkplaceId, BudgetNo, FiscalYear, FiscalMonth, StartDate, EndDate, Explanation, SpecialCode,
     IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, ControlCode,
     VersionNo, IsCurrent, ClosedAt, ClosedBy, ArchiveTime, ArchiveComputer, ArchiveUserId, SourceActualId, Note,
     InsertedAt, InsertedBy, IsDeleted)
SELECT a.CompanyId, a.WorkplaceId, a.BudgetNo, a.FiscalYear, @Month, a.StartDate, a.EndDate, a.Explanation, a.SpecialCode,
       a.IsChecked, a.IsApproved, a.ApprovedAt, a.ApprovedBy, a.IsLocked, 1, a.IsCancelled, a.ControlCode,
       @Ver, 1, GETDATE(), @User, GETDATE(), @Computer, @User, a.RecId, @Note,
       GETDATE(), @User, 0
  FROM Erp_BudgetActual a
 WHERE a.RecId = @Source;
SET @Id = SCOPE_IDENTITY();

INSERT INTO Erp_BudgetActualCloseItem
    (CompanyId, CloseId, SourceItemId, ItemOrderNo, ItemType, FiscalMonth, StartDate, EndDate, CDType,
     AccountId, ItemId, AccountCode, AccountName, CostCenterId, CostCenterCode, CostCenterName,
     ProjectId, ProjectCode, DepartmentId, CurrentAccountId, ServiceCardId, ServiceCode, ServiceName,
     InventoryId, CategoryId, ForexId, ForexRate, BudgetGroupId, BudgetGroupCode, BudgetGroupName, AccountGroupCode, BudgetReportId,
     Quantity, UnitId, Amount, UnitPrice, Pax, Debit, Credit, ForexDebit, ForexCredit, Explanation, ReceiptNo,
     IsApproved, ApprovedAt, ApprovedBy, IsCancelled, ControlCode, InsertedAt, InsertedBy, IsDeleted)
SELECT i.CompanyId, @Id, i.RecId, i.ItemOrderNo, i.ItemType, i.FiscalMonth, i.StartDate, i.EndDate, i.CDType,
       i.AccountId, i.ItemId, i.AccountCode, i.AccountName, i.CostCenterId, i.CostCenterCode, i.CostCenterName,
       i.ProjectId, i.ProjectCode, i.DepartmentId, i.CurrentAccountId, i.ServiceCardId, i.ServiceCode, i.ServiceName,
       i.InventoryId, i.CategoryId, i.ForexId, i.ForexRate, i.BudgetGroupId, i.BudgetGroupCode, i.BudgetGroupName, i.AccountGroupCode, i.BudgetReportId,
       i.Quantity, i.UnitId, i.Amount, i.UnitPrice, i.Pax, i.Debit, i.Credit, i.ForexDebit, i.ForexCredit, i.Explanation, i.ReceiptNo,
       i.IsApproved, i.ApprovedAt, i.ApprovedBy, i.IsCancelled, i.ControlCode, GETDATE(), @User, 0
  FROM Erp_BudgetActualItem i
 WHERE i.BudgetActualId = @Source AND ISNULL(i.IsDeleted, 0) = 0
   AND ISNULL(i.FiscalMonth, 0) BETWEEN 1 AND @Month;",
                BudgetDb.Args(
                    "CompanyId", companyId,
                    "Year", year,
                    "Month", month,
                    "User", userId,
                    "Computer", computer ?? string.Empty,
                    "Note", note ?? string.Empty,
                    "Source", sourceId));
        }

        /// <summary>
        /// Seçilen bütçe grubunda güncel fiili ile kapanmış fiili tutmayan fişler.
        /// Tutar, raporla aynıdır: 6'lı hesapta alacak eksi borç, 7'li hesapta borç eksi alacak.
        /// Fark, kapanmış eksi günceldir.
        /// </summary>
        public static DataTable GroupReceipts(int companyId, long closeId, string groupCode)
        {
            string group = FoldGroup(groupCode);
            if (group.Length == 0 || closeId <= 0)
                return new DataTable();
            string canteen = BudgetManagementConsts.CanteenProjectCode.Replace("'", "''");
            return BudgetDb.Query("ArchiveGroupReceipts", @"
DECLARE @Year SMALLINT, @Month TINYINT;
SELECT @Year = FiscalYear, @Month = FiscalMonth
  FROM Erp_BudgetActualClose WITH (NOLOCK)
 WHERE RecId = @CloseId AND CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0;

;WITH live AS (
    SELECT " + ReceiptKey("i") + @" AS MatchKey,
           " + ReportGroup("i", "ag") + @" AS GroupCode,
           i.FiscalMonth,
           " + AccountCode("i", "acc") + @" AS AccountCode,
           " + AccountName("i", "acc") + @" AS AccountName,
           ISNULL(i.CostCenterCode, N'') AS CostCenterCode,
           ISNULL(i.ReceiptNo, N'') AS ReceiptNo,
           i.StartDate,
           " + ReportAmount("i", "acc") + @" AS Amt
      FROM Erp_BudgetActualItem i WITH (NOLOCK)
      INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
      LEFT JOIN Erp_GLAccount acc WITH (NOLOCK) ON acc.RecId = i.AccountId
      LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(acc.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
      LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
     WHERE a.CompanyId = @CompanyId AND a.FiscalYear = @Year
       AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(a.IsDeleted, 0) = 0
       AND ISNULL(i.IsDeleted, 0) = 0
       AND ISNULL(i.FiscalMonth, 0) BETWEEN 1 AND 12
       AND ISNULL(i.ProjectCode, N'') <> N'" + canteen + @"'
       AND ISNULL(p.ProjectCode, N'') <> N'" + canteen + @"'
       AND " + AccountBand("i", "acc") + @"
),
arch AS (
    SELECT " + ReceiptKey("i") + @" AS MatchKey,
           " + ReportGroup("i", "ag") + @" AS GroupCode,
           i.FiscalMonth,
           " + AccountCode("i", "acc") + @" AS AccountCode,
           " + AccountName("i", "acc") + @" AS AccountName,
           ISNULL(i.CostCenterCode, N'') AS CostCenterCode,
           ISNULL(i.ReceiptNo, N'') AS ReceiptNo,
           i.StartDate,
           " + ReportAmount("i", "acc") + @" AS Amt
      FROM Erp_BudgetActualCloseItem i WITH (NOLOCK)
      LEFT JOIN Erp_GLAccount acc WITH (NOLOCK) ON acc.RecId = i.AccountId
      LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(acc.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
      LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
     WHERE i.CloseId = @CloseId AND ISNULL(i.IsDeleted, 0) = 0
       AND ISNULL(i.ProjectCode, N'') <> N'" + canteen + @"'
       AND ISNULL(p.ProjectCode, N'') <> N'" + canteen + @"'
       AND " + AccountBand("i", "acc") + @"
)
SELECT CASE
           WHEN l.MatchKey IS NULL THEN N'Yalnız arşiv'
           WHEN r.MatchKey IS NULL THEN N'Yalnız güncel'
           WHEN " + FoldSql("l.GroupCode") + @" <> " + FoldSql("r.GroupCode") + @" THEN N'Grup değişti'
           ELSE N'Fark'
       END AS Durum,
       ISNULL(l.FiscalMonth, r.FiscalMonth) AS Ay,
       CONVERT(nvarchar(10), ISNULL(l.StartDate, r.StartDate), 104) AS Tarih,
       ISNULL(l.AccountCode, r.AccountCode) AS Hesap,
       ISNULL(l.AccountName, r.AccountName) AS HesapAdi,
       ISNULL(NULLIF(l.ReceiptNo, N''), ISNULL(r.ReceiptNo, N'')) AS FisNo,
       ISNULL(NULLIF(l.CostCenterCode, N''), ISNULL(r.CostCenterCode, N'')) AS Masraf,
       l.Amt AS Guncel,
       r.Amt AS Kapanmis,
       ISNULL(r.Amt, 0) - ISNULL(l.Amt, 0) AS Fark
  FROM live l
  FULL OUTER JOIN arch r ON r.MatchKey = l.MatchKey
 WHERE (" + FoldSql("l.GroupCode") + @" = @Group OR " + FoldSql("r.GroupCode") + @" = @Group)
   AND (l.MatchKey IS NULL OR r.MatchKey IS NULL
        OR ABS(ISNULL(l.Amt, 0) - ISNULL(r.Amt, 0)) > 0.004
        OR " + FoldSql("l.GroupCode") + @" <> " + FoldSql("r.GroupCode") + @")
 ORDER BY ISNULL(l.AccountCode, r.AccountCode), ISNULL(l.FiscalMonth, r.FiscalMonth), ISNULL(l.ReceiptNo, r.ReceiptNo)",
                BudgetDb.Args("CompanyId", companyId, "CloseId", closeId, "Group", group));
        }

        static string FoldGroup(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return string.Empty;
            return code.Trim().ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")).Replace('Ç', 'C').Replace('ç', 'C');
        }

        static string FoldSql(string expression)
        {
            return "REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(" + expression + ", N'')))), N'Ç', N'C'), N'ç', N'c')";
        }

        static string AccountCode(string item, string account)
        {
            return "ISNULL(NULLIF(LTRIM(RTRIM(" + item + ".AccountCode)), N''), ISNULL(" + account + ".AccountCode, N''))";
        }

        static string AccountName(string item, string account)
        {
            return "ISNULL(NULLIF(LTRIM(RTRIM(" + item + ".AccountName)), N''), ISNULL(" + account + ".AccountName, N''))";
        }

        static string AccountBand(string item, string account)
        {
            string code = AccountCode(item, account);
            return "((" + code + " >= N'6' AND " + code + " < N'7' AND " + item + ".ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + "))"
                + " OR (" + code + " >= N'7' AND " + code + " < N'8' AND " + item + ".ItemType = " + BudgetManagementConsts.ActualItemExpense
                + " AND " + code + " NOT LIKE N'" + BudgetManagementConsts.CanteenProjectCode.Replace("'", "''") + "%'))";
        }

        static string ReportGroup(string item, string accountGroup)
        {
            string code = AccountCode(item, "acc");
            string accountWins = FoldSql(accountGroup + ".BudgetGroupCode") + " IN (N'GC33', N'GC34')";
            string incomeGroup = "ISNULL(NULLIF(" + accountGroup + ".BudgetGroupCode, N''), ISNULL(" + item + ".BudgetGroupCode, N''))";
            string expenseGroup = "CASE WHEN " + accountWins + " THEN ISNULL(" + accountGroup + ".BudgetGroupCode, N'') ELSE ISNULL(" + item + ".BudgetGroupCode, N'') END";
            return "CASE WHEN " + code + " >= N'6' AND " + code + " < N'7' THEN " + incomeGroup + " ELSE " + expenseGroup + " END";
        }

        static string ReportAmount(string item, string account)
        {
            string code = AccountCode(item, account);
            return "CASE WHEN " + code + " >= N'6' AND " + code + " < N'7' THEN ISNULL(" + item + ".Credit, 0) - ISNULL(" + item + ".Debit, 0) ELSE ISNULL(" + item + ".Debit, 0) - ISNULL(" + item + ".Credit, 0) END";
        }

        static string ReceiptKey(string alias)
        {
            return "CONCAT(ISNULL(" + alias + ".ItemType, 0), N'|', ISNULL(" + alias + ".FiscalMonth, 0), N'|', ISNULL(" + alias + ".AccountId, 0), N'|', ISNULL(" + alias + ".CostCenterId, 0), N'|', ISNULL(" + alias + ".ProjectId, 0), N'|', ISNULL(" + alias + ".DepartmentId, 0), N'|', ISNULL(" + alias + ".CurrentAccountId, 0), N'|', ISNULL(" + alias + ".ServiceCardId, 0), N'|', ISNULL(" + alias + ".InventoryId, 0), N'|', ISNULL(" + alias + ".CategoryId, 0), N'|', ISNULL(" + alias + ".ForexId, 0), N'|', ISNULL(" + alias + ".AccountCode, N''), N'|', ISNULL(" + alias + ".ReceiptNo, N''), N'|', ISNULL(CONVERT(nvarchar(8), " + alias + ".StartDate, 112), N''))";
        }

        public static DataTable Compare(int companyId, long closeId, bool onlyDifferent)
        {
            return BudgetDb.Query("ActualArchiveCompare", @"
DECLARE @Year SMALLINT, @Month TINYINT;
SELECT @Year = FiscalYear, @Month = FiscalMonth
  FROM Erp_BudgetActualClose WITH (NOLOCK)
 WHERE RecId = @CloseId AND CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0;

;WITH live AS (
    SELECT " + KeySql("i") + @" AS MatchKey,
           i.ItemType, i.FiscalMonth, i.AccountCode, i.AccountName, i.CostCenterCode, i.ProjectCode,
           ISNULL(ca.CurrentAccountCode, N'') AS CurrentAccountCode,
           ISNULL(f.ForexCode, N'') AS ForexCode,
           i.ReceiptNo, i.StartDate,
           i.Quantity, i.Amount, i.Debit, i.Credit, i.ForexRate
      FROM Erp_BudgetActualItem i WITH (NOLOCK)
      INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
      LEFT JOIN Erp_CurrentAccount ca WITH (NOLOCK) ON ca.RecId = i.CurrentAccountId
      LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
     WHERE a.CompanyId = @CompanyId AND a.FiscalYear = @Year AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(a.IsDeleted, 0) = 0
       AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.FiscalMonth, 0) BETWEEN 1 AND @Month
),
arch AS (
    SELECT " + KeySql("i") + @" AS MatchKey,
           i.ItemType, i.FiscalMonth, i.AccountCode, i.AccountName, i.CostCenterCode, i.ProjectCode,
           ISNULL(ca.CurrentAccountCode, N'') AS CurrentAccountCode,
           ISNULL(f.ForexCode, N'') AS ForexCode,
           i.ReceiptNo, i.StartDate,
           i.Quantity, i.Amount, i.Debit, i.Credit, i.ForexRate
      FROM Erp_BudgetActualCloseItem i WITH (NOLOCK)
      LEFT JOIN Erp_CurrentAccount ca WITH (NOLOCK) ON ca.RecId = i.CurrentAccountId
      LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
     WHERE i.CloseId = @CloseId AND ISNULL(i.IsDeleted, 0) = 0
)
SELECT CASE
           WHEN l.MatchKey IS NULL THEN N'Arsiv'
           WHEN r.MatchKey IS NULL THEN N'Guncel'
           WHEN ABS(ISNULL(l.Quantity, 0) - ISNULL(r.Quantity, 0)) > 0.0000001
             OR ABS(ISNULL(l.Amount, 0) - ISNULL(r.Amount, 0)) > 0.0000001
             OR ABS(ISNULL(l.Debit, 0) - ISNULL(r.Debit, 0)) > 0.0000001
             OR ABS(ISNULL(l.Credit, 0) - ISNULL(r.Credit, 0)) > 0.0000001
             OR ABS(ISNULL(l.ForexRate, 0) - ISNULL(r.ForexRate, 0)) > 0.0000001 THEN N'Fark'
           ELSE N'Esit'
       END AS Look,
       CASE
           WHEN l.MatchKey IS NULL THEN N'Yalnız arşiv'
           WHEN r.MatchKey IS NULL THEN N'Yalnız güncel'
           WHEN ABS(ISNULL(l.Quantity, 0) - ISNULL(r.Quantity, 0)) > 0.0000001
             OR ABS(ISNULL(l.Amount, 0) - ISNULL(r.Amount, 0)) > 0.0000001
             OR ABS(ISNULL(l.Debit, 0) - ISNULL(r.Debit, 0)) > 0.0000001
             OR ABS(ISNULL(l.Credit, 0) - ISNULL(r.Credit, 0)) > 0.0000001
             OR ABS(ISNULL(l.ForexRate, 0) - ISNULL(r.ForexRate, 0)) > 0.0000001 THEN N'Fark'
           ELSE N'Eşit'
       END AS Durum,
       CASE ISNULL(l.ItemType, r.ItemType) WHEN 1 THEN N'Fatura' WHEN 2 THEN N'Gelir' WHEN 3 THEN N'Gider' WHEN 4 THEN N'Kur' WHEN 5 THEN N'İrsaliye' WHEN 6 THEN N'Sabit Kıymet' ELSE N'' END AS ItemTypeName,
       ISNULL(l.FiscalMonth, r.FiscalMonth) AS FiscalMonth,
       ISNULL(l.AccountCode, r.AccountCode) AS AccountCode,
       ISNULL(l.AccountName, r.AccountName) AS AccountName,
       ISNULL(l.CostCenterCode, r.CostCenterCode) AS CostCenterCode,
       ISNULL(l.ProjectCode, r.ProjectCode) AS ProjectCode,
       ISNULL(l.CurrentAccountCode, r.CurrentAccountCode) AS CurrentAccountCode,
       ISNULL(l.ForexCode, r.ForexCode) AS ForexCode,
       ISNULL(l.ReceiptNo, r.ReceiptNo) AS ReceiptNo,
       CONVERT(nvarchar(10), ISNULL(l.StartDate, r.StartDate), 104) AS ReceiptDate,
       l.Quantity AS LiveQuantity, r.Quantity AS ArchiveQuantity, ISNULL(l.Quantity, 0) - ISNULL(r.Quantity, 0) AS DiffQuantity,
       l.Amount AS LiveAmount, r.Amount AS ArchiveAmount, ISNULL(l.Amount, 0) - ISNULL(r.Amount, 0) AS DiffAmount,
       l.Debit AS LiveDebit, r.Debit AS ArchiveDebit, ISNULL(l.Debit, 0) - ISNULL(r.Debit, 0) AS DiffDebit,
       l.Credit AS LiveCredit, r.Credit AS ArchiveCredit, ISNULL(l.Credit, 0) - ISNULL(r.Credit, 0) AS DiffCredit,
       l.ForexRate AS LiveForexRate, r.ForexRate AS ArchiveForexRate, ISNULL(l.ForexRate, 0) - ISNULL(r.ForexRate, 0) AS DiffForexRate
  FROM live l
  FULL OUTER JOIN arch r ON r.MatchKey = l.MatchKey
 WHERE @OnlyDifferent = 0
    OR l.MatchKey IS NULL OR r.MatchKey IS NULL
    OR ABS(ISNULL(l.Quantity, 0) - ISNULL(r.Quantity, 0)) > 0.0000001
    OR ABS(ISNULL(l.Amount, 0) - ISNULL(r.Amount, 0)) > 0.0000001
    OR ABS(ISNULL(l.Debit, 0) - ISNULL(r.Debit, 0)) > 0.0000001
    OR ABS(ISNULL(l.Credit, 0) - ISNULL(r.Credit, 0)) > 0.0000001
    OR ABS(ISNULL(l.ForexRate, 0) - ISNULL(r.ForexRate, 0)) > 0.0000001
 ORDER BY ISNULL(l.ItemType, r.ItemType), ISNULL(l.FiscalMonth, r.FiscalMonth), ISNULL(l.AccountCode, r.AccountCode), ISNULL(l.ReceiptNo, r.ReceiptNo)",
                BudgetDb.Args("CompanyId", companyId, "CloseId", closeId, "OnlyDifferent", onlyDifferent ? 1 : 0));
        }

        static string KeySql(string alias)
        {
            return "CONCAT(ISNULL(" + alias + ".ItemType, 0), N'|', ISNULL(" + alias + ".FiscalMonth, 0), N'|', ISNULL(" + alias + ".AccountId, 0), N'|', ISNULL(" + alias + ".CostCenterId, 0), N'|', ISNULL(" + alias + ".ProjectId, 0), N'|', ISNULL(" + alias + ".DepartmentId, 0), N'|', ISNULL(" + alias + ".CurrentAccountId, 0), N'|', ISNULL(" + alias + ".ServiceCardId, 0), N'|', ISNULL(" + alias + ".InventoryId, 0), N'|', ISNULL(" + alias + ".CategoryId, 0), N'|', ISNULL(" + alias + ".ForexId, 0), N'|', ISNULL(" + alias + ".BudgetGroupCode, N''), N'|', ISNULL(" + alias + ".AccountCode, N''), N'|', ISNULL(" + alias + ".ReceiptNo, N''), N'|', ISNULL(CONVERT(nvarchar(8), " + alias + ".StartDate, 112), N''))";
        }

        static string ItemSql(string filter)
        {
            return @"
SELECT i.ItemType,
       CASE i.ItemType WHEN 1 THEN N'Fatura' WHEN 2 THEN N'Gelir' WHEN 3 THEN N'Gider' WHEN 4 THEN N'Kur' WHEN 5 THEN N'İrsaliye' WHEN 6 THEN N'Sabit Kıymet' ELSE N'' END AS ItemTypeName,
       i.FiscalMonth,
       i.ReceiptNo,
       i.StartDate,
       i.AccountCode,
       i.AccountName,
       i.CostCenterCode,
       i.ProjectCode,
       ISNULL(ca.CurrentAccountCode, N'') AS CurrentAccountCode,
       ISNULL(ca.CurrentAccountName, N'') AS CurrentAccountName,
       i.ServiceCode,
       i.Quantity,
       i.Amount,
       i.Debit,
       i.Credit,
       ISNULL(f.ForexCode, N'') AS ForexCode,
       i.ForexRate,
       i.BudgetGroupCode,
       ISNULL(cat.CategoryName, N'') AS CategoryName
  FROM Erp_BudgetActualCloseItem i WITH (NOLOCK)
  LEFT JOIN Erp_CurrentAccount ca WITH (NOLOCK) ON ca.RecId = i.CurrentAccountId AND ISNULL(ca.IsDeleted, 0) = 0
  LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId AND ISNULL(f.IsDeleted, 0) = 0
  LEFT JOIN Erp_Category cat WITH (NOLOCK) ON cat.RecId = i.CategoryId AND ISNULL(cat.IsDeleted, 0) = 0
 WHERE " + filter + @" AND ISNULL(i.IsDeleted, 0) = 0
 ORDER BY i.ItemType, i.FiscalMonth, i.ItemOrderNo";
        }

        /// <summary>Seçilen kapanış başlığı. Fiili satır değildir.</summary>
        public sealed class ClosedBudget
        {
            public string Error;
            public int Month;
            public int Version;
            public string Note;
            public DateTime? ArchiveTime;
        }

        public static ClosedBudget LoadBudgetReport(int companyId, long closeId)
        {
            ClosedBudget result = new ClosedBudget();
            if (closeId <= 0)
                return result;
            DataTable head = BudgetDb.Query("Erp_BudgetActualClose", @"
SELECT TOP 1 RecId, FiscalMonth, VersionNo, ArchiveTime, Note
  FROM Erp_BudgetActualClose WITH (NOLOCK)
 WHERE RecId = @CloseId AND CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0",
                BudgetDb.Args("CloseId", closeId, "CompanyId", companyId));
            if (head.Rows.Count == 0)
                return result;
            DataRow header = head.Rows[0];
            result.Month = BudgetDb.Int(header["FiscalMonth"]);
            result.Version = BudgetDb.Int(header["VersionNo"]);
            result.Note = BudgetDb.Str(header["Note"]);
            if (header["ArchiveTime"] != DBNull.Value)
                result.ArchiveTime = Convert.ToDateTime(header["ArchiveTime"]);
            return result;
        }

        public static int LatestClosedMonth(int companyId, int year)
        {
            object month = BudgetDb.Scalar(@"
SELECT TOP 1 FiscalMonth FROM Erp_BudgetActualClose WITH (NOLOCK)
 WHERE CompanyId = @CompanyId AND FiscalYear = @Year AND ISNULL(IsCurrent, 0) = 1 AND ISNULL(IsDeleted, 0) = 0
 ORDER BY FiscalMonth DESC",
                BudgetDb.Args("CompanyId", companyId, "Year", year));
            int value = BudgetDb.Int(month);
            return value >= 1 && value <= 12 ? value : 0;
        }
    }
}
