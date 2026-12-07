using System;
using System.Collections.Generic;
using System.Data;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Başka bir veritabanındaki yılın fiili hareketini okur, kartları bu oturumun şirketinde koda göre eşler
    /// ve seçilen modülleri Erp_BudgetActual kümesine yazar. Kaynak RecId kopyalanmaz.
    /// </summary>
    public static class BudgetArchiveService
    {
        public const string InvoiceKey = "Invoice";
        public const string DespatchKey = "Despatch";
        public const string IncomeKey = "Income";
        public const string ExpenseKey = "Expense";
        public const string ForexKey = "Forex";
        public const string AssetKey = "Asset";

        public sealed class ArchiveStep
        {
            public string Key { get; set; }
            public DataTable Rows { get; set; }
            public string Error { get; set; }
            public int Unmatched { get; set; }
        }

        public static List<string> ListDatabases(out string skipped)
        {
            skipped = null;
            DataTable table = BudgetDb.Query("ArchiveDatabases", @"
SELECT d.name AS DbName
FROM sys.databases d
WHERE d.state = 0
  AND d.database_id > 4
  AND HAS_DBACCESS(d.name) = 1
ORDER BY d.name");
            List<string> names = new List<string>();
            List<string> missed = new List<string>();
            foreach (DataRow row in table.Rows)
            {
                string name = BudgetDb.Str(row["DbName"]).Trim();
                if (!SafeName(name))
                    continue;
                try
                {
                    object exists = BudgetDb.Scalar("SELECT OBJECT_ID(N'" + Quoted(name) + ".dbo.Erp_Company')");
                    if (exists != null)
                        names.Add(name);
                }
                catch (Exception ex)
                {
                    missed.Add(name + ": " + ex.Message);
                }
            }
            if (missed.Count > 0)
                skipped = string.Join(Environment.NewLine, missed);
            return names;
        }

        public static DataTable Companies(string database)
        {
            string db = Quoted(database);
            return BudgetDb.Query("ArchiveCompanies", @"
SELECT RecId,
       LTRIM(RTRIM(ISNULL(CompanyCode, N''))) AS CompanyCode,
       LTRIM(RTRIM(ISNULL(CompanyName, N''))) AS CompanyName
FROM " + db + @".dbo.Erp_Company WITH (NOLOCK)
WHERE ISNULL(IsDeleted, 0) = 0
ORDER BY CompanyCode, CompanyName");
        }

        public static List<ArchiveStep> Read(string database, int sourceCompanyId, int targetCompanyId, int year, IReadOnlyList<string> keys)
        {
            string db = Quoted(database);
            CheckYear(year);
            if (sourceCompanyId <= 0)
                throw new InvalidOperationException("Kaynak şirket seçilmedi.");
            List<ArchiveStep> steps = new List<ArchiveStep>();
            foreach (string key in Normalize(keys))
            {
                ArchiveStep step = new ArchiveStep { Key = key, Rows = Empty() };
                string columnError = ColumnError(database, key);
                if (columnError != null)
                {
                    step.Error = columnError;
                    steps.Add(step);
                    continue;
                }
                try
                {
                    step.Rows = BudgetDb.Query("BudgetArchive", PreviewSql(key, db), Args(sourceCompanyId, targetCompanyId, year));
                    if (step.Rows == null)
                        step.Rows = Empty();
                    foreach (DataRow row in step.Rows.Rows)
                    {
                        if (BudgetDb.Str(row["Eslesme"]).Length > 0)
                            step.Unmatched++;
                    }
                }
                catch (Exception ex)
                {
                    step.Error = ex.Message;
                    step.Rows = Empty();
                }
                steps.Add(step);
            }
            return steps;
        }

        /// <summary>Seçilen modüllerin satırlarını bu oturumun şirketinde değiştirir. Başarıda null döner.</summary>
        public static string Write(string database, int sourceCompanyId, string sourceCompanyCode, int year, IReadOnlyList<string> keys)
        {
            try
            {
                string db = Quoted(database);
                CheckYear(year);
                int targetCompanyId = BudgetDb.CompanyId;
                int userId = BudgetDb.UserId;
                if (sourceCompanyId <= 0)
                    return "Kaynak şirket seçilmedi.";
                if (targetCompanyId <= 0)
                    return "Oturum şirketi yok.";
                List<string> selected = Normalize(keys);
                if (selected.Count == 0)
                    return "Modül seçilmedi.";
                foreach (string key in selected)
                {
                    string columnError = ColumnError(database, key);
                    if (columnError != null)
                        return columnError;
                }

                long serviceId = 0;
                int reportId = 0;
                int unitId = 0;
                string serviceCode = string.Empty;
                string serviceName = string.Empty;
                string groupCode = string.Empty;
                string groupName = string.Empty;
                if (NeedsService(selected))
                {
                    string serviceError = ResolveService(targetCompanyId, out serviceId, out reportId, out unitId, out serviceCode, out serviceName, out groupCode, out groupName);
                    if (serviceError != null)
                        return serviceError;
                }

                string explanation = "Arşiv " + database + " / " + (sourceCompanyCode ?? string.Empty).Trim();
                if (explanation.Length > 250)
                    explanation = explanation.Substring(0, 250);

                StringBuilder sql = new StringBuilder();
                sql.AppendLine("DECLARE @Id BIGINT;");
                sql.AppendLine("SELECT @Id = RecId FROM Erp_BudgetActual");
                sql.AppendLine(" WHERE CompanyId = @TargetCompany AND FiscalYear = @Year");
                sql.AppendLine("   AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(IsApproved, 0) = 1;");
                sql.AppendLine("IF @Id IS NULL");
                sql.AppendLine("BEGIN");
                sql.AppendLine("    DELETE i FROM Erp_BudgetActualItem i");
                sql.AppendLine("     INNER JOIN Erp_BudgetActual a ON a.RecId = i.BudgetActualId");
                sql.AppendLine("     WHERE a.CompanyId = @TargetCompany AND a.FiscalYear = @Year AND ISNULL(a.IsApproved, 0) = 0;");
                sql.AppendLine("    DELETE FROM Erp_BudgetActual");
                sql.AppendLine("     WHERE CompanyId = @TargetCompany AND FiscalYear = @Year AND ISNULL(IsApproved, 0) = 0;");
                sql.AppendLine("    INSERT INTO Erp_BudgetActual");
                sql.AppendLine("        (CompanyId, BudgetNo, FiscalYear, StartDate, EndDate, Explanation, SpecialCode,");
                sql.AppendLine("         IsApproved, IsDeleted, InsertedAt, InsertedBy)");
                sql.AppendLine("    VALUES");
                sql.AppendLine("        (@TargetCompany, N'LIVE-' + CONVERT(NVARCHAR(4), @Year), @Year,");
                sql.AppendLine("         DATEFROMPARTS(@Year, 1, 1), DATEFROMPARTS(@Year, 12, 31),");
                sql.AppendLine("         @Explanation, N'Arsiv', 0, 0, GETDATE(), @UserId);");
                sql.AppendLine("    SET @Id = SCOPE_IDENTITY();");
                sql.AppendLine("END");
                sql.AppendLine("ELSE");
                sql.AppendLine("BEGIN");
                sql.AppendLine("    UPDATE Erp_BudgetActual");
                sql.AppendLine("       SET Explanation = @Explanation, SpecialCode = N'Arsiv', UpdatedAt = GETDATE(), UpdatedBy = @UserId");
                sql.AppendLine("     WHERE RecId = @Id;");
                sql.AppendLine("END");
                sql.AppendLine("IF @Id IS NULL");
                sql.AppendLine("    RAISERROR(N'Fiili başlık yazılamadı.', 16, 1);");
                sql.AppendLine("DELETE FROM Erp_BudgetActualItem");
                sql.AppendLine(" WHERE CompanyId = @TargetCompany AND BudgetActualId = @Id AND ItemType IN (" + TypeList(selected) + ");");
                foreach (string key in selected)
                    AppendInsert(sql, key, db);
                sql.AppendLine("UPDATE i");
                sql.AppendLine("   SET i.BudgetGroupId = NULLIF(x.BudgetGroupId, 0),");
                sql.AppendLine("       i.BudgetGroupCode = mg.BudgetGroupCode,");
                sql.AppendLine("       i.BudgetGroupName = mg.BudgetGroupName");
                sql.AppendLine("  FROM Erp_BudgetActualItem i");
                sql.AppendLine(" CROSS APPLY (");
                sql.AppendLine("    SELECT TOP 1 a.BudgetGroupId");
                sql.AppendLine("      FROM Erp_GLAccount a WITH (NOLOCK)");
                sql.AppendLine("     WHERE a.CompanyId = i.CompanyId AND ISNULL(a.IsDeleted, 0) = 0 AND a.AccountCode = i.AccountCode");
                sql.AppendLine("     ORDER BY a.RecId");
                sql.AppendLine(" ) x");
                sql.AppendLine("  LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = NULLIF(x.BudgetGroupId, 0) AND ISNULL(mg.IsDeleted, 0) = 0");
                sql.AppendLine(" WHERE i.BudgetActualId = @Id AND i.CompanyId = @TargetCompany AND ISNULL(i.AccountCode, N'') <> N'';");
                sql.AppendLine("UPDATE Erp_BudgetActual");
                sql.AppendLine("   SET IsApproved = 1, ApprovedAt = GETDATE(), ApprovedBy = @UserId");
                sql.AppendLine(" WHERE RecId = @Id;");

                string error = BudgetDb.Execute(sql.ToString(), BudgetDb.Args(
                    "SourceCompany", sourceCompanyId,
                    "TargetCompany", targetCompanyId,
                    "Year", year,
                    "UserId", userId,
                    "Explanation", explanation,
                    "ServiceId", serviceId,
                    "ServiceCode", serviceCode,
                    "ServiceName", serviceName,
                    "ReportId", reportId,
                    "UnitId", unitId,
                    "GroupCode", groupCode,
                    "GroupName", groupName));
                if (error == null)
                    ActualSnapshot.Forget(targetCompanyId, year);
                return error;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        static void AppendInsert(StringBuilder sql, string key, string db)
        {
            string from = "FROM " + Source(key, db) + ";";
            if (key == InvoiceKey)
            {
                sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
                sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth,");
                sql.AppendLine("     CurrentAccountId, ServiceCardId, ServiceCode, ServiceName, BudgetReportId, BudgetGroupCode, BudgetGroupName,");
                sql.AppendLine("     Quantity, Amount, UnitPrice, UnitId, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
                sql.AppendLine("SELECT @TargetCompany, @Id,");
                sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY s.Ay, s.Kod),");
                sql.AppendLine("       1, s.Ay,");
                sql.AppendLine("       ca.RecId, @ServiceId, @ServiceCode, @ServiceName, NULLIF(@ReportId, 0), @GroupCode, @GroupName,");
                sql.AppendLine("       ISNULL(s.Miktar, 0), ISNULL(s.Tutar, 0),");
                sql.AppendLine("       CAST(CAST(ISNULL(s.Tutar, 0) AS float) / NULLIF(CAST(ISNULL(s.Miktar, 0) AS float), 0) AS decimal(28, 8)),");
                sql.AppendLine("       NULLIF(@UnitId, 0), 1, 0, GETDATE(), @UserId");
                sql.AppendLine(from);
                return;
            }
            if (key == DespatchKey)
            {
                sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
                sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth,");
                sql.AppendLine("     CurrentAccountId, CategoryId, ServiceCardId, ServiceCode, ServiceName, BudgetReportId, BudgetGroupCode, BudgetGroupName,");
                sql.AppendLine("     Quantity, Amount, UnitPrice, UnitId, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
                sql.AppendLine("SELECT @TargetCompany, @Id,");
                sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY s.Ay, s.Kod, s.Ek),");
                sql.AppendLine("       5, s.Ay,");
                sql.AppendLine("       ca.RecId, cat.RecId, @ServiceId, @ServiceCode, @ServiceName, NULLIF(@ReportId, 0), @GroupCode, @GroupName,");
                sql.AppendLine("       ISNULL(s.Miktar, 0), ISNULL(s.Tutar, 0),");
                sql.AppendLine("       CAST(CAST(ISNULL(s.Tutar, 0) AS float) / NULLIF(CAST(ISNULL(s.Miktar, 0) AS float), 0) AS decimal(28, 8)),");
                sql.AppendLine("       NULLIF(@UnitId, 0), 1, 0, GETDATE(), @UserId");
                sql.AppendLine(from);
                return;
            }
            if (key == IncomeKey)
            {
                sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
                sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, CDType,");
                sql.AppendLine("     AccountId, AccountCode, AccountName, BudgetGroupId, BudgetGroupCode, BudgetGroupName,");
                sql.AppendLine("     Debit, Credit, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
                sql.AppendLine("SELECT @TargetCompany, @Id,");
                sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY s.Ay, s.Kod),");
                sql.AppendLine("       2, s.Ay, 0,");
                sql.AppendLine("       ta.RecId, s.Kod, ISNULL(ta.AccountName, s.Ad),");
                sql.AppendLine("       NULL, NULL, NULL,");
                sql.AppendLine("       ISNULL(s.Borc, 0), ISNULL(s.Alacak, 0),");
                sql.AppendLine("       1, 0, GETDATE(), @UserId");
                sql.AppendLine(from);
                return;
            }
            if (key == ExpenseKey)
            {
                sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
                sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, CDType,");
                sql.AppendLine("     AccountId, AccountCode, AccountName, CostCenterId, CostCenterCode, CostCenterName,");
                sql.AppendLine("     ProjectId, ProjectCode, BudgetGroupId, BudgetGroupCode, BudgetGroupName,");
                sql.AppendLine("     AccountGroupCode, BudgetReportId, Debit, Credit, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
                sql.AppendLine("SELECT @TargetCompany, @Id,");
                sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY s.Ay, s.Kod, s.Ek, s.EkAd),");
                sql.AppendLine("       3, s.Ay, 1,");
                sql.AppendLine("       ta.RecId, s.Kod, ISNULL(ta.AccountName, s.Ad),");
                sql.AppendLine("       tc.RecId, s.Ek, ISNULL(tc.CostCenterName, s.CcName),");
                sql.AppendLine("       tp.RecId, s.EkAd,");
                sql.AppendLine("       NULL, NULL, NULL,");
                sql.AppendLine("       ISNULL(ag.BudgetGroupCode, N''), rc.RecId,");
                sql.AppendLine("       ISNULL(s.Borc, 0), ISNULL(s.Alacak, 0),");
                sql.AppendLine("       1, 0, GETDATE(), @UserId");
                sql.AppendLine(from);
                return;
            }
            if (key == AssetKey)
            {
                sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
                sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, CDType,");
                sql.AppendLine("     InventoryId, ServiceCode, ServiceName,");
                sql.AppendLine("     AccountId, AccountCode, AccountName,");
                sql.AppendLine("     ProjectId, ProjectCode,");
                sql.AppendLine("     Amount, Debit, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
                sql.AppendLine("SELECT @TargetCompany, @Id,");
                sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY s.Ay, s.Kod, s.Ek, s.EkAd),");
                sql.AppendLine("       6, s.Ay, 1,");
                sql.AppendLine("       inv.RecId, s.Kod, s.Ad,");
                sql.AppendLine("       ta.RecId, s.Ek, ISNULL(ta.AccountName, s.CcName),");
                sql.AppendLine("       tp.RecId, s.EkAd,");
                sql.AppendLine("       ISNULL(s.Tutar, 0), ISNULL(s.Tutar, 0),");
                sql.AppendLine("       1, 0, GETDATE(), @UserId");
                sql.AppendLine(from);
                return;
            }
            if (key != ForexKey)
                return;
            sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
            sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth,");
            sql.AppendLine("     ForexId, ForexRate, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("SELECT @TargetCompany, @Id,");
            sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY s.Ay, s.Kod),");
            sql.AppendLine("       4, s.Ay,");
            sql.AppendLine("       fx.RecId, ISNULL(s.Kur, 0),");
            sql.AppendLine("       1, 0, GETDATE(), @UserId");
            sql.AppendLine(from);
        }

        static string PreviewSql(string key, string db)
        {
            return "SELECT ROW_NUMBER() OVER (ORDER BY s.Ay, s.Kod, s.Ek, s.EkAd) AS Sira, s.Ay, s.Kod, s.Ad, s.Ek, s.EkAd, " + GroupExpr(key) + " AS Grup, s.Miktar, s.Tutar, s.Borc, s.Alacak, s.Kur, "
                + MatchExpr(key) + " AS Eslesme FROM " + Source(key, db)
                + " ORDER BY s.Ay, s.Kod, s.Ek, s.EkAd";
        }

        static string Source(string key, string db)
        {
            return "(" + Inner(key, db) + ") s " + Apply(key);
        }

        static string GroupExpr(string key)
        {
            if (key == IncomeKey || key == ExpenseKey)
                return "ISNULL(mg.BudgetGroupCode, s.Grup)";
            return "s.Grup";
        }

        static string MatchExpr(string key)
        {
            if (key == InvoiceKey)
                return "CASE WHEN ca.RecId IS NULL THEN N'Cari yok' ELSE N'' END";
            if (key == DespatchKey)
                return "LTRIM(RTRIM(CASE WHEN ca.RecId IS NULL THEN N'Cari yok ' ELSE N'' END + CASE WHEN s.Ek <> N'' AND cat.RecId IS NULL THEN N'Kategori yok' ELSE N'' END))";
            if (key == IncomeKey)
                return "CASE WHEN ta.RecId IS NULL THEN N'Hesap yok' ELSE N'' END";
            if (key == ExpenseKey)
                return "LTRIM(RTRIM(CASE WHEN s.Kod <> N'' AND ta.RecId IS NULL THEN N'Hesap yok ' ELSE N'' END + CASE WHEN s.Ek <> N'' AND tc.RecId IS NULL THEN N'Masraf yok ' ELSE N'' END + CASE WHEN s.EkAd <> N'' AND tp.RecId IS NULL THEN N'Proje yok' ELSE N'' END))";
            if (key == AssetKey)
                return "LTRIM(RTRIM(CASE WHEN s.Kod <> N'' AND inv.RecId IS NULL THEN N'Kıymet yok ' ELSE N'' END + CASE WHEN s.Ek <> N'' AND ta.RecId IS NULL THEN N'Hesap yok ' ELSE N'' END + CASE WHEN s.EkAd <> N'' AND tp.RecId IS NULL THEN N'Proje yok' ELSE N'' END))";
            return "CASE WHEN fx.RecId IS NULL THEN N'Döviz yok' ELSE N'' END";
        }

        static string Apply(string key)
        {
            if (key == InvoiceKey)
                return @"
OUTER APPLY (
    SELECT TOP 1 ca.RecId
    FROM Erp_CurrentAccount ca WITH (NOLOCK)
    WHERE ca.CompanyId = @TargetCompany AND ISNULL(ca.IsDeleted, 0) = 0 AND ca.CurrentAccountCode = s.Kod
    ORDER BY ca.RecId
) ca";
            if (key == DespatchKey)
                return @"
OUTER APPLY (
    SELECT TOP 1 ca.RecId
    FROM Erp_CurrentAccount ca WITH (NOLOCK)
    WHERE ca.CompanyId = @TargetCompany AND ISNULL(ca.IsDeleted, 0) = 0 AND ca.CurrentAccountCode = s.Kod
    ORDER BY ca.RecId
) ca
OUTER APPLY (
    SELECT TOP 1 cat.RecId
    FROM Erp_Category cat WITH (NOLOCK)
    WHERE cat.CompanyId = @TargetCompany AND ISNULL(cat.IsDeleted, 0) = 0 AND cat.CategoryName = s.Ek AND s.Ek <> N''
    ORDER BY cat.RecId
) cat";
            if (key == IncomeKey)
                return @"
OUTER APPLY (
    SELECT TOP 1 x.RecId, x.AccountName, x.BudgetGroupId
    FROM Erp_GLAccount x WITH (NOLOCK)
    WHERE x.CompanyId = @TargetCompany AND ISNULL(x.IsDeleted, 0) = 0 AND x.AccountCode = s.Kod
    ORDER BY x.RecId
) ta
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = NULLIF(ta.BudgetGroupId, 0) AND ISNULL(mg.IsDeleted, 0) = 0";
            if (key == ExpenseKey)
                return @"
OUTER APPLY (
    SELECT TOP 1 x.RecId, x.AccountName, x.BudgetGroupId
    FROM Erp_GLAccount x WITH (NOLOCK)
    WHERE x.CompanyId = @TargetCompany AND ISNULL(x.IsDeleted, 0) = 0 AND x.AccountCode = s.Kod
    ORDER BY x.RecId
) ta
OUTER APPLY (
    SELECT TOP 1 c.RecId, c.CostCenterName, c.BudgetGroupId, c.BudgetReportId
    FROM Erp_CostCenter c WITH (NOLOCK)
    WHERE c.CompanyId = @TargetCompany AND ISNULL(c.IsDeleted, 0) = 0 AND c.CostCenterCode = s.Ek AND s.Ek <> N''
    ORDER BY c.RecId
) tc
OUTER APPLY (
    SELECT TOP 1 p.RecId
    FROM Erp_Project p WITH (NOLOCK)
    WHERE p.CompanyId = @TargetCompany AND ISNULL(p.IsDeleted, 0) = 0 AND p.ProjectCode = s.EkAd AND s.EkAd <> N''
    ORDER BY p.RecId
) tp
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = NULLIF(ta.BudgetGroupId, 0) AND ISNULL(mg.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(ta.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = NULLIF(tc.BudgetReportId, 0) AND ISNULL(rc.IsDeleted, 0) = 0";
            if (key == AssetKey)
                return @"
OUTER APPLY (
    SELECT TOP 1 inv.RecId
    FROM Erp_Inventory inv WITH (NOLOCK)
    WHERE inv.CompanyId = @TargetCompany AND inv.InventoryType = 2 AND ISNULL(inv.IsDeleted, 0) = 0
      AND inv.InventoryCode = s.Kod AND s.Kod <> N''
    ORDER BY inv.RecId
) inv
OUTER APPLY (
    SELECT TOP 1 x.RecId, x.AccountName
    FROM Erp_GLAccount x WITH (NOLOCK)
    WHERE x.CompanyId = @TargetCompany AND ISNULL(x.IsDeleted, 0) = 0 AND x.AccountCode = s.Ek AND s.Ek <> N''
    ORDER BY x.RecId
) ta
OUTER APPLY (
    SELECT TOP 1 p.RecId
    FROM Erp_Project p WITH (NOLOCK)
    WHERE p.CompanyId = @TargetCompany AND ISNULL(p.IsDeleted, 0) = 0 AND p.ProjectCode = s.EkAd AND s.EkAd <> N''
    ORDER BY p.RecId
) tp";
            return @"
OUTER APPLY (
    SELECT TOP 1 f.RecId
    FROM Meta_Forex f WITH (NOLOCK)
    WHERE ISNULL(f.IsDeleted, 0) = 0 AND f.ForexCode = s.Kod
    ORDER BY CASE WHEN ISNULL(f.InUse, 0) = 1 THEN 0 ELSE 1 END, f.RecId
) fx";
        }

        const string BlankText = "CAST(N'' AS nvarchar(200))";
        const string BlankDec = "CAST(NULL AS decimal(28, 8))";

        static string Inner(string key, string db)
        {
            if (key == InvoiceKey)
                return @"
SELECT MONTH(inv.ReceiptDate) AS Ay,
       LTRIM(RTRIM(ISNULL(c.CurrentAccountCode, N''))) AS Kod,
       MIN(LTRIM(RTRIM(ISNULL(c.CurrentAccountName, N'')))) AS Ad,
       " + BlankText + @" AS Ek,
       " + BlankText + @" AS CcName,
       " + BlankText + @" AS EkAd,
       " + BlankText + @" AS Grup,
       " + BlankText + @" AS GrupAd,
       CAST(SUM(ISNULL(inv.UD_Kilo, 0)) AS decimal(28, 8)) AS Miktar,
       CAST(SUM(ISNULL(inv.SubTotal, 0)) AS decimal(28, 8)) AS Tutar,
       " + BlankDec + @" AS Borc,
       " + BlankDec + @" AS Alacak,
       " + BlankDec + @" AS Kur
FROM " + db + @".dbo.Erp_Invoice inv WITH (NOLOCK)
INNER JOIN " + db + @".dbo.Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = inv.CurrentAccountId
WHERE inv.CompanyId = @SourceCompany AND c.CompanyId = @SourceCompany
  AND inv.ReceiptType = 138 AND inv.SpecialCode = N'Laundry'
  AND ISNULL(inv.IsApproved, 0) = 1 AND ISNULL(inv.IsCancelled, 0) = 0 AND ISNULL(inv.IsDeleted, 0) = 0
  AND inv.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND inv.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)
GROUP BY MONTH(inv.ReceiptDate), LTRIM(RTRIM(ISNULL(c.CurrentAccountCode, N'')))";

            if (key == DespatchKey)
                return @"
SELECT MONTH(ir.ReceiptDate) AS Ay,
       LTRIM(RTRIM(ISNULL(c.CurrentAccountCode, N''))) AS Kod,
       MIN(LTRIM(RTRIM(ISNULL(c.CurrentAccountName, N'')))) AS Ad,
       LTRIM(RTRIM(ISNULL(cat.CategoryName, N''))) AS Ek,
       " + BlankText + @" AS CcName,
       " + BlankText + @" AS EkAd,
       " + BlankText + @" AS Grup,
       " + BlankText + @" AS GrupAd,
       CAST(SUM(ISNULL(iri.UD_KG, 0)) AS decimal(28, 8)) AS Miktar,
       CAST(SUM(ISNULL(iri.ItemTotal, 0)) AS decimal(28, 8)) AS Tutar,
       " + BlankDec + @" AS Borc,
       " + BlankDec + @" AS Alacak,
       " + BlankDec + @" AS Kur
FROM " + db + @".dbo.Erp_InventoryReceipt ir WITH (NOLOCK)
INNER JOIN " + db + @".dbo.Erp_InventoryReceiptItem iri WITH (NOLOCK) ON iri.InventoryReceiptId = ir.RecId
   AND ISNULL(iri.IsDeleted, 0) = 0 AND ISNULL(iri.IsCancelled, 0) = 0
INNER JOIN " + db + @".dbo.Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = ir.CurrentAccountId
LEFT JOIN " + db + @".dbo.Erp_Inventory n WITH (NOLOCK) ON n.RecId = iri.InventoryId AND ISNULL(n.IsDeleted, 0) = 0
LEFT JOIN " + db + @".dbo.Erp_Category cat WITH (NOLOCK) ON cat.RecId = n.CategoryId AND ISNULL(cat.IsDeleted, 0) = 0
WHERE ir.CompanyId = @SourceCompany AND c.CompanyId = @SourceCompany
  AND ir.ReceiptType = 125 AND ir.SpecialCode > N''
  AND ISNULL(ir.IsApproved, 0) = 1 AND ISNULL(ir.IsDeleted, 0) = 0 AND ISNULL(ir.IsCancelled, 0) = 0
  AND ir.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND ir.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)
GROUP BY MONTH(ir.ReceiptDate),
         LTRIM(RTRIM(ISNULL(c.CurrentAccountCode, N''))),
         LTRIM(RTRIM(ISNULL(cat.CategoryName, N'')))";

            if (key == IncomeKey)
                return @"
SELECT MONTH(gi.ReceiptDate) AS Ay,
       LTRIM(RTRIM(ISNULL(a.AccountCode, N''))) AS Kod,
       MIN(LTRIM(RTRIM(ISNULL(a.AccountName, N'')))) AS Ad,
       " + BlankText + @" AS Ek,
       " + BlankText + @" AS CcName,
       " + BlankText + @" AS EkAd,
       " + BlankText + @" AS Grup,
       " + BlankText + @" AS GrupAd,
       " + BlankDec + @" AS Miktar,
       " + BlankDec + @" AS Tutar,
       CAST(SUM(ISNULL(gi.Debit, 0)) AS decimal(28, 8)) AS Borc,
       CAST(SUM(ISNULL(gi.Credit, 0)) AS decimal(28, 8)) AS Alacak,
       " + BlankDec + @" AS Kur
FROM " + db + @".dbo.Erp_GLReceiptItem gi WITH (NOLOCK)
INNER JOIN " + db + @".dbo.Erp_GLReceipt g WITH (NOLOCK) ON g.RecId = gi.GLReceiptId
INNER JOIN " + db + @".dbo.Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
CROSS APPLY (SELECT Digits = REPLACE(REPLACE(REPLACE(ISNULL(a.AccountCode, N''), N' ', N''), N'.', N''), N'-', N'')) d
WHERE g.CompanyId = @SourceCompany
  AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)"
                + BudgetActualService.ReceiptFilter + BudgetActualService.GlSourceFilter + @"
  AND a.AccountCode LIKE N'" + IncomePrefix() + @"%'
  AND LEN(d.Digits) >= 2 AND LEFT(d.Digits, 1) = N'6'
  AND LEFT(d.Digits, 2) IN (N'60', N'61', N'62', N'63', N'64', N'65', N'66', N'67', N'68', N'69')
GROUP BY MONTH(gi.ReceiptDate), LTRIM(RTRIM(ISNULL(a.AccountCode, N'')))";

            if (key == ExpenseKey)
                return @"
SELECT MONTH(gi.ReceiptDate) AS Ay,
       LTRIM(RTRIM(ISNULL(a.AccountCode, N''))) AS Kod,
       MIN(LTRIM(RTRIM(ISNULL(a.AccountName, N'')))) AS Ad,
       LTRIM(RTRIM(ISNULL(cc.CostCenterCode, N''))) AS Ek,
       MIN(LTRIM(RTRIM(ISNULL(cc.CostCenterName, N'')))) AS CcName,
       LTRIM(RTRIM(ISNULL(p.ProjectCode, N''))) AS EkAd,
       " + BlankText + @" AS Grup,
       " + BlankText + @" AS GrupAd,
       " + BlankDec + @" AS Miktar,
       " + BlankDec + @" AS Tutar,
       CAST(SUM(ISNULL(gi.Debit, 0)) AS decimal(28, 8)) AS Borc,
       CAST(SUM(ISNULL(gi.Credit, 0)) AS decimal(28, 8)) AS Alacak,
       " + BlankDec + @" AS Kur
FROM " + db + @".dbo.Erp_GLReceiptItem gi WITH (NOLOCK)
INNER JOIN " + db + @".dbo.Erp_GLReceipt g WITH (NOLOCK) ON g.RecId = gi.GLReceiptId
INNER JOIN " + db + @".dbo.Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
LEFT JOIN " + db + @".dbo.Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(gi.CostCenterId, 0)
LEFT JOIN " + db + @".dbo.Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(gi.ProjectId, 0)
WHERE g.CompanyId = @SourceCompany
  AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)"
                + BudgetActualService.ReceiptFilter
                + BudgetActualService.GlSourceFilter
                + BudgetActualService.ExpenseAccountFilter + @"
GROUP BY MONTH(gi.ReceiptDate),
         LTRIM(RTRIM(ISNULL(a.AccountCode, N''))),
         LTRIM(RTRIM(ISNULL(cc.CostCenterCode, N''))),
         LTRIM(RTRIM(ISNULL(p.ProjectCode, N'')))";

            if (key == AssetKey)
                return FixedAssetActual.ArchiveInner(db);

            return @"
SELECT MONTH(r.RateDate) AS Ay,
       LTRIM(RTRIM(ISNULL(f.ForexCode, N''))) AS Kod,
       " + BlankText + @" AS Ad,
       " + BlankText + @" AS Ek,
       " + BlankText + @" AS CcName,
       " + BlankText + @" AS EkAd,
       " + BlankText + @" AS Grup,
       " + BlankText + @" AS GrupAd,
       " + BlankDec + @" AS Miktar,
       " + BlankDec + @" AS Tutar,
       " + BlankDec + @" AS Borc,
       " + BlankDec + @" AS Alacak,
       CAST(ROUND(AVG(CAST(r.Price AS decimal(28, 8))), 8) AS decimal(28, 8)) AS Kur
FROM " + db + @".dbo.Meta_ForexRate r WITH (NOLOCK)
INNER JOIN " + db + @".dbo.Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId AND ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.InUse, 0) = 1
WHERE r.RateDate >= DATEFROMPARTS(@Year, 1, 1) AND r.RateDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND ISNULL(r.Price, 0) <> 0
GROUP BY MONTH(r.RateDate), LTRIM(RTRIM(ISNULL(f.ForexCode, N'')))";
        }

        static string ResolveService(int companyId, out long serviceId, out int reportId, out int unitId, out string serviceCode, out string serviceName, out string groupCode, out string groupName)
        {
            serviceId = 0;
            reportId = 0;
            unitId = 0;
            serviceCode = string.Empty;
            serviceName = string.Empty;
            groupCode = string.Empty;
            groupName = string.Empty;
            if (string.IsNullOrWhiteSpace(BudgetSettings.ActualTonnageServiceCode))
                return "Fiili tonaj hizmet kodu parametrede seçili değil.";
            if (BudgetSettings.ActualTonnageUnitItemId <= 0)
                return "Öndeğer birim seçili değil.";
            DataRow card = BudgetSettings.ActualTonnageService(companyId);
            if (card == null)
                return "Fiili tonaj hizmet kartı bulunamadı.";
            serviceId = Convert.ToInt64(card["RecId"]);
            DataRow unit = BudgetSettings.ActualTonnageUnit(companyId, serviceId);
            if (unit == null)
                return "Öndeğer birim seçili değil.";
            reportId = BudgetDb.Int(card["BudgetReportId"]);
            unitId = BudgetDb.Int(unit["UnitSetId"]);
            serviceCode = BudgetDb.Str(card["ServiceCode"]);
            serviceName = BudgetDb.Str(card["ServiceName"]);
            groupCode = BudgetDb.Str(card["BudgetGroupCode"]);
            groupName = BudgetDb.Str(card["BudgetGroupName"]);
            return null;
        }

        static string ColumnError(string database, string key)
        {
            if (key == InvoiceKey && !HasColumn(database, "Erp_Invoice", "UD_Kilo"))
                return "Fatura kilo kolonu bulunamadı: UD_Kilo";
            if (key == DespatchKey && !HasColumn(database, "Erp_InventoryReceiptItem", "UD_KG"))
                return "İrsaliye satırı kilo kolonu bulunamadı: UD_KG";
            if (key == AssetKey && !FixedAssetActual.Ready(database))
                return "Sabit kıymet amortisman tablosu bulunamadı.";
            return null;
        }

        static bool HasColumn(string database, string table, string column)
        {
            if (!SafeName(table) || !SafeName(column))
                return false;
            string db = Quoted(database);
            object value = BudgetDb.Scalar(@"
SELECT 1
FROM " + db + @".sys.columns c
INNER JOIN " + db + @".sys.tables t ON t.object_id = c.object_id
INNER JOIN " + db + @".sys.schemas s ON s.schema_id = t.schema_id
WHERE s.name = N'dbo' AND t.name = N'" + table + "' AND c.name = N'" + column + "'");
            return value != null;
        }

        static bool NeedsService(IReadOnlyList<string> keys)
        {
            foreach (string key in keys)
            {
                if (key == InvoiceKey || key == DespatchKey)
                    return true;
            }
            return false;
        }

        static List<string> Normalize(IReadOnlyList<string> keys)
        {
            List<string> list = new List<string>();
            if (keys == null)
                return list;
            string[] order = { InvoiceKey, DespatchKey, IncomeKey, ExpenseKey, ForexKey, AssetKey };
            foreach (string key in order)
            {
                foreach (string item in keys)
                {
                    if (item == key && !list.Contains(key))
                        list.Add(key);
                }
            }
            return list;
        }

        static string TypeList(IReadOnlyList<string> keys)
        {
            List<int> types = new List<int>();
            foreach (string key in keys)
            {
                int type = key == InvoiceKey ? 1 : key == IncomeKey ? 2 : key == ExpenseKey ? 3 : key == ForexKey ? 4 : key == DespatchKey ? 5 : key == AssetKey ? 6 : 0;
                if (type > 0)
                    types.Add(type);
            }
            return string.Join(", ", types);
        }

        static string IncomePrefix()
        {
            string digits = BudgetSettings.IncomeAccountPrefix ?? string.Empty;
            StringBuilder clean = new StringBuilder();
            foreach (char ch in digits)
            {
                if (ch >= '0' && ch <= '9')
                    clean.Append(ch);
            }
            if (clean.Length < 1 || clean.Length > 4)
                return "6";
            return clean.ToString();
        }

        static Dictionary<string, object> Args(int sourceCompanyId, int targetCompanyId, int year)
        {
            return BudgetDb.Args("SourceCompany", sourceCompanyId, "TargetCompany", targetCompanyId, "Year", year);
        }

        static void CheckYear(int year)
        {
            if (year < 2000 || year > 2100)
                throw new InvalidOperationException("Yıl geçersiz.");
        }

        static bool SafeName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 128)
                return false;
            foreach (char ch in name)
            {
                if (!(char.IsLetterOrDigit(ch) || ch == '_'))
                    return false;
            }
            return true;
        }

        static string Quoted(string name)
        {
            if (!SafeName(name))
                throw new InvalidOperationException("Veritabanı adı kullanılamaz.");
            return "[" + name + "]";
        }

        static DataTable Empty()
        {
            DataTable table = new DataTable("BudgetArchive");
            table.Columns.Add("Sira", typeof(int));
            table.Columns.Add("Ay", typeof(int));
            table.Columns.Add("Kod", typeof(string));
            table.Columns.Add("Ad", typeof(string));
            table.Columns.Add("Ek", typeof(string));
            table.Columns.Add("EkAd", typeof(string));
            table.Columns.Add("Grup", typeof(string));
            table.Columns.Add("Miktar", typeof(decimal));
            table.Columns.Add("Tutar", typeof(decimal));
            table.Columns.Add("Borc", typeof(decimal));
            table.Columns.Add("Alacak", typeof(decimal));
            table.Columns.Add("Kur", typeof(decimal));
            table.Columns.Add("Eslesme", typeof(string));
            return table;
        }
    }
}
