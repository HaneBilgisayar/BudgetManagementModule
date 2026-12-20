using System.Data;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Fiili kümeyi yazar. Yükleme, seçilen yılın Erp_BudgetActual ve Erp_BudgetActualItem satırlarını siler, sonra yeniden ekler.
    /// </summary>
    public static class ActualValueStore
    {
        /// <summary>
        /// Seçilen yılın fatura tonajı, irsaliye tonajı, gelir, gider, kur ve sabit kıymet amortismanını yazar.
        /// Başarıda null döner.
        /// </summary>
        public static string Take(int companyId, int year, int userId)
        {
            if (string.IsNullOrWhiteSpace(BudgetSettings.ActualTonnageServiceCode))
                return "Fiili tonaj hizmet kodu parametrede seçili değil.";
            if (BudgetSettings.ActualTonnageUnitItemId <= 0)
                return "Öndeğer birim seçili değil.";
            if (BudgetDb.Scalar("SELECT COL_LENGTH(N'Erp_Invoice', N'UD_Kilo')") == null)
                return "Fatura kilo kolonu bulunamadı: UD_Kilo";
            if (BudgetDb.Scalar("SELECT COL_LENGTH(N'Erp_InventoryReceiptItem', N'UD_KG')") == null)
                return "İrsaliye satırı kilo kolonu bulunamadı: UD_KG";
            string receiptColumn = EnsureReceiptNo();
            if (!string.IsNullOrEmpty(receiptColumn))
                return receiptColumn;

            DataRow card = BudgetSettings.ActualTonnageService(companyId);
            if (card == null)
                return "Fiili tonaj hizmet kartı bulunamadı.";

            long serviceId = System.Convert.ToInt64(card["RecId"]);
            DataRow unit = BudgetSettings.ActualTonnageUnit(companyId, serviceId);
            if (unit == null)
                return "Öndeğer birim seçili değil.";
            int reportId = BudgetDb.Int(card["BudgetReportId"]);
            int unitId = BudgetDb.Int(unit["UnitSetId"]);
            string serviceCode = BudgetDb.Str(card["ServiceCode"]);
            string serviceName = BudgetDb.Str(card["ServiceName"]);
            string groupCode = BudgetDb.Str(card["BudgetGroupCode"]);
            string groupName = BudgetDb.Str(card["BudgetGroupName"]);

            StringBuilder sql = new StringBuilder();
            sql.AppendLine("DECLARE @Id BIGINT;");
            sql.AppendLine("DECLARE @Staff TABLE (FiscalMonth TINYINT, ProjectId INT, ProjectCode NVARCHAR(100), Pax INT);");
            sql.AppendLine("INSERT INTO @Staff (FiscalMonth, ProjectId, ProjectCode, Pax)");
            sql.AppendLine("SELECT i.FiscalMonth, i.ProjectId, LEFT(LTRIM(RTRIM(ISNULL(i.ProjectCode, N''))), 100), ISNULL(i.Pax, 0)");
            sql.AppendLine("  FROM Erp_BudgetActualItem i");
            sql.AppendLine(" INNER JOIN Erp_BudgetActual a ON a.RecId = i.BudgetActualId");
            sql.AppendLine(" WHERE a.CompanyId = @CompanyId AND a.FiscalYear = @Year");
            sql.AppendLine("   AND i.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + " AND ISNULL(i.IsDeleted, 0) = 0;");
            sql.AppendLine("DELETE i");
            sql.AppendLine("  FROM Erp_BudgetActualItem i");
            sql.AppendLine(" INNER JOIN Erp_BudgetActual a ON a.RecId = i.BudgetActualId");
            sql.AppendLine(" WHERE a.CompanyId = @CompanyId AND a.FiscalYear = @Year;");
            sql.AppendLine("DELETE FROM Erp_BudgetActual WHERE CompanyId = @CompanyId AND FiscalYear = @Year;");
            sql.AppendLine("INSERT INTO Erp_BudgetActual");
            sql.AppendLine("    (CompanyId, BudgetNo, FiscalYear, StartDate, EndDate, Explanation, SpecialCode,");
            sql.AppendLine("     IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("VALUES");
            sql.AppendLine("    (@CompanyId, N'LIVE-' + CONVERT(NVARCHAR(4), @Year), @Year,");
            sql.AppendLine("     DATEFROMPARTS(@Year, 1, 1), DATEFROMPARTS(@Year, 12, 31),");
            sql.AppendLine("     N'Canlı fiili', N'Live', 0, 0, GETDATE(), @UserId);");
            sql.AppendLine("SET @Id = SCOPE_IDENTITY();");
            sql.AppendLine();
            AppendInvoiceTonnage(sql);
            AppendDespatchTonnage(sql);
            AppendLedger(sql);
            AppendForex(sql);
            FixedAssetActual.AppendTake(sql);
            sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
            sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, StartDate, EndDate, CDType,");
            sql.AppendLine("     ProjectId, ProjectCode, Pax, Explanation, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("SELECT @CompanyId, @Id, ROW_NUMBER() OVER (ORDER BY FiscalMonth, ProjectCode, ProjectId),");
            sql.AppendLine("       " + BudgetManagementConsts.ActualItemPersonnel + ", FiscalMonth,");
            sql.AppendLine("       DATEFROMPARTS(@Year, FiscalMonth, 1), EOMONTH(DATEFROMPARTS(@Year, FiscalMonth, 1)), 1,");
            sql.AppendLine("       ProjectId, ProjectCode, Pax, N'Fiili kişi', 1, 0, GETDATE(), @UserId");
            sql.AppendLine("  FROM @Staff");
            sql.AppendLine(" WHERE FiscalMonth BETWEEN 1 AND 12 AND ISNULL(ProjectId, 0) > 0;");
            sql.AppendLine("UPDATE Erp_BudgetActual");
            sql.AppendLine("   SET IsApproved = 1, ApprovedAt = GETDATE(), ApprovedBy = @UserId");
            sql.AppendLine(" WHERE RecId = @Id;");

            // Kalıcı kopya: onaylı okuma. NOLOCK ipuçları betikten çıkarılır.
            return BudgetDb.Execute(BudgetSql.WithoutNoLock(sql.ToString()), BudgetDb.Args(
                "CompanyId", companyId,
                "Year", year,
                "UserId", userId,
                "ServiceId", serviceId,
                "ServiceCode", serviceCode,
                "ServiceName", serviceName,
                "ReportId", reportId,
                "UnitId", unitId,
                "GroupCode", groupCode,
                "GroupName", groupName,
                "IncomeLike", IncomePrefix() + "%"));
        }

        static string EnsureReceiptNo()
        {
            return BudgetDb.Execute(@"
IF COL_LENGTH(N'Erp_BudgetActualItem', N'ReceiptNo') IS NULL
    ALTER TABLE Erp_BudgetActualItem ADD ReceiptNo nvarchar(100) NULL;
IF OBJECT_ID(N'Erp_BudgetActualCloseItem', N'U') IS NOT NULL AND COL_LENGTH(N'Erp_BudgetActualCloseItem', N'ReceiptNo') IS NULL
    ALTER TABLE Erp_BudgetActualCloseItem ADD ReceiptNo nvarchar(100) NULL;");
        }

        /// <summary>Seçilen kümeyi ve satırlarını silinmiş işaretler. Başarıda null döner.</summary>
        public static string Delete(int companyId, long headerId, int userId)
        {
            if (headerId <= 0)
                return "Silinecek küme yok.";
            return BudgetDb.Execute(@"
UPDATE Erp_BudgetActualItem
   SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId
 WHERE CompanyId = @CompanyId AND BudgetActualId = @BudgetActualId AND ISNULL(IsDeleted, 0) = 0;
UPDATE Erp_BudgetActual
   SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId
 WHERE CompanyId = @CompanyId AND RecId = @BudgetActualId AND ISNULL(IsDeleted, 0) = 0;",
                BudgetDb.Args("CompanyId", companyId, "BudgetActualId", headerId, "UserId", userId));
        }

        static void AppendInvoiceTonnage(StringBuilder sql)
        {
            sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
            sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, StartDate,");
            sql.AppendLine("     CurrentAccountId, ServiceCardId, ServiceCode, ServiceName, BudgetReportId, BudgetGroupCode, BudgetGroupName,");
            sql.AppendLine("     Quantity, Amount, UnitPrice, UnitId, ReceiptNo, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("SELECT @CompanyId, @Id,");
            sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY MONTH(inv.ReceiptDate), inv.CurrentAccountId, " + ReceiptNo("inv") + "),");
            sql.AppendLine("       1, MONTH(inv.ReceiptDate), CAST(inv.ReceiptDate AS date),");
            sql.AppendLine("       inv.CurrentAccountId, @ServiceId, @ServiceCode, @ServiceName, NULLIF(@ReportId, 0), @GroupCode, @GroupName,");
            sql.AppendLine("       SUM(ISNULL(inv.UD_Kilo, 0)),");
            sql.AppendLine("       SUM(ISNULL(inv.SubTotal, 0)),");
            sql.AppendLine("       CAST(CAST(SUM(ISNULL(inv.SubTotal, 0)) AS float) / NULLIF(CAST(SUM(ISNULL(inv.UD_Kilo, 0)) AS float), 0) AS decimal(28,8)),");
            sql.AppendLine("       NULLIF(@UnitId, 0), " + ReceiptNo("inv") + ", 1, 0, GETDATE(), @UserId");
            sql.AppendLine("FROM Erp_Invoice inv WITH (NOLOCK)");
            sql.AppendLine("INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = inv.CurrentAccountId");
            sql.AppendLine("WHERE inv.CompanyId = @CompanyId AND c.CompanyId = @CompanyId");
            sql.AppendLine("  AND inv.ReceiptType = 138 AND inv.SpecialCode = N'Laundry'");
            sql.AppendLine("  AND ISNULL(inv.IsApproved, 0) = 1 AND ISNULL(inv.IsCancelled, 0) = 0 AND ISNULL(inv.IsDeleted, 0) = 0");
            sql.AppendLine("  AND inv.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND inv.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)");
            sql.AppendLine("GROUP BY inv.CurrentAccountId, MONTH(inv.ReceiptDate), CAST(inv.ReceiptDate AS date), " + ReceiptNo("inv") + ";");
            sql.AppendLine();
        }

        static void AppendDespatchTonnage(StringBuilder sql)
        {
            sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
            sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, StartDate,");
            sql.AppendLine("     CurrentAccountId, CategoryId, ServiceCardId, ServiceCode, ServiceName, BudgetReportId, BudgetGroupCode, BudgetGroupName,");
            sql.AppendLine("     Quantity, Amount, UnitPrice, UnitId, ReceiptNo, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("SELECT @CompanyId, @Id,");
            sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY MONTH(ir.ReceiptDate), ir.CurrentAccountId, ISNULL(n.CategoryId, 0), " + ReceiptNo("ir") + "),");
            sql.AppendLine("       5, MONTH(ir.ReceiptDate), CAST(ir.ReceiptDate AS date),");
            sql.AppendLine("       ir.CurrentAccountId, NULLIF(n.CategoryId, 0), @ServiceId, @ServiceCode, @ServiceName, NULLIF(@ReportId, 0), @GroupCode, @GroupName,");
            sql.AppendLine("       SUM(ISNULL(iri.UD_KG, 0)),");
            sql.AppendLine("       SUM(ISNULL(iri.ItemTotal, 0)),");
            sql.AppendLine("       CAST(CAST(SUM(ISNULL(iri.ItemTotal, 0)) AS float) / NULLIF(CAST(SUM(ISNULL(iri.UD_KG, 0)) AS float), 0) AS decimal(28,8)),");
            sql.AppendLine("       NULLIF(@UnitId, 0), " + ReceiptNo("ir") + ", 1, 0, GETDATE(), @UserId");
            sql.AppendLine("FROM Erp_InventoryReceipt ir WITH (NOLOCK)");
            sql.AppendLine("INNER JOIN Erp_InventoryReceiptItem iri WITH (NOLOCK) ON iri.InventoryReceiptId = ir.RecId");
            sql.AppendLine("   AND ISNULL(iri.IsDeleted, 0) = 0 AND ISNULL(iri.IsCancelled, 0) = 0");
            sql.AppendLine("INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = ir.CurrentAccountId");
            sql.AppendLine("LEFT JOIN Erp_Inventory n WITH (NOLOCK) ON n.RecId = iri.InventoryId AND ISNULL(n.IsDeleted, 0) = 0");
            sql.AppendLine("WHERE ir.CompanyId = @CompanyId AND c.CompanyId = @CompanyId");
            sql.AppendLine("  AND ir.ReceiptType = 125 AND ir.SpecialCode > N''");
            sql.AppendLine("  AND ISNULL(ir.IsApproved, 0) = 1 AND ISNULL(ir.IsDeleted, 0) = 0 AND ISNULL(ir.IsCancelled, 0) = 0");
            sql.AppendLine("  AND ir.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND ir.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)");
            sql.AppendLine("GROUP BY ir.CurrentAccountId, MONTH(ir.ReceiptDate), CAST(ir.ReceiptDate AS date), n.CategoryId, " + ReceiptNo("ir") + ";");
            sql.AppendLine();
        }

        /// <summary>Gelir ve gider fiş satırını bir kez okur. Toplamlar ayrı ayrı aynı anahtarla yazılır.</summary>
        static void AppendLedger(StringBuilder sql)
        {
            string income = "a.AccountCode LIKE @IncomeLike"
                + " AND LEN(d.Digits) >= 2 AND LEFT(d.Digits, 1) = N'6'"
                + " AND LEFT(d.Digits, 2) IN (N'60', N'61', N'62', N'63', N'64', N'65', N'66', N'67', N'68', N'69')";
            string expense = BudgetActualService.ExpenseAccountFilter.Trim();
            if (expense.StartsWith("AND ", System.StringComparison.OrdinalIgnoreCase))
                expense = expense.Substring(4).Trim();

            sql.AppendLine("DROP TABLE IF EXISTS #Gl;");
            sql.AppendLine("CREATE TABLE #Gl (");
            sql.AppendLine("    Mon int NOT NULL,");
            sql.AppendLine("    StartDate date NOT NULL,");
            sql.AppendLine("    ReceiptNo nvarchar(100) NOT NULL,");
            sql.AppendLine("    AccountId int NOT NULL,");
            sql.AppendLine("    CostCenterId int NOT NULL,");
            sql.AppendLine("    ProjectId int NOT NULL,");
            sql.AppendLine("    Debit decimal(28, 8) NOT NULL,");
            sql.AppendLine("    Credit decimal(28, 8) NOT NULL);");
            sql.AppendLine("INSERT INTO #Gl (Mon, StartDate, ReceiptNo, AccountId, CostCenterId, ProjectId, Debit, Credit)");
            sql.AppendLine("SELECT MONTH(gi.ReceiptDate), CAST(gi.ReceiptDate AS date), " + ReceiptNo("g") + ",");
            sql.AppendLine("       a.RecId, ISNULL(NULLIF(gi.CostCenterId, 0), 0), ISNULL(NULLIF(gi.ProjectId, 0), 0),");
            sql.AppendLine("       SUM(ISNULL(gi.Debit, 0)), SUM(ISNULL(gi.Credit, 0))");
            sql.AppendLine("FROM Erp_GLReceiptItem gi WITH (NOLOCK)");
            sql.AppendLine("INNER JOIN Erp_GLReceipt g WITH (NOLOCK) ON g.RecId = gi.GLReceiptId");
            sql.AppendLine("INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId");
            sql.AppendLine("CROSS APPLY (SELECT Digits = REPLACE(REPLACE(REPLACE(ISNULL(a.AccountCode, N''), N' ', N''), N'.', N''), N'-', N'')) d");
            sql.AppendLine("WHERE g.CompanyId = @CompanyId");
            sql.AppendLine("  AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)");
            sql.Append(BudgetActualService.ReceiptFilter);
            sql.Append(BudgetActualService.GlSourceFilter);
            sql.AppendLine("  AND ((" + income + ") OR (" + expense + "))");
            sql.AppendLine("GROUP BY MONTH(gi.ReceiptDate), CAST(gi.ReceiptDate AS date), " + ReceiptNo("g") + ",");
            sql.AppendLine("         a.RecId, ISNULL(NULLIF(gi.CostCenterId, 0), 0), ISNULL(NULLIF(gi.ProjectId, 0), 0);");
            sql.AppendLine();
            sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
            sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, StartDate, CDType,");
            sql.AppendLine("     AccountId, AccountCode, AccountName, BudgetGroupId, BudgetGroupCode, BudgetGroupName,");
            sql.AppendLine("     Debit, Credit, ReceiptNo, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("SELECT @CompanyId, @Id,");
            sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY s.Mon, ISNULL(a.AccountCode, N''), s.ReceiptNo),");
            sql.AppendLine("       " + BudgetManagementConsts.ActualItemIncome + ", s.Mon, s.StartDate, 0,");
            sql.AppendLine("       MIN(a.RecId), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),");
            sql.AppendLine("       MIN(mg.RecId), ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''),");
            sql.AppendLine("       SUM(s.Debit), SUM(s.Credit),");
            sql.AppendLine("       s.ReceiptNo, 1, 0, GETDATE(), @UserId");
            sql.AppendLine("FROM #Gl s");
            sql.AppendLine("INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = s.AccountId");
            sql.AppendLine("LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = a.BudgetGroupId AND ISNULL(mg.IsDeleted, 0) = 0");
            sql.AppendLine("CROSS APPLY (SELECT Digits = REPLACE(REPLACE(REPLACE(ISNULL(a.AccountCode, N''), N' ', N''), N'.', N''), N'-', N'')) d");
            sql.AppendLine("WHERE " + income);
            sql.AppendLine("GROUP BY s.Mon, s.StartDate, s.ReceiptNo,");
            sql.AppendLine("         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),");
            sql.AppendLine("         ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N'');");
            sql.AppendLine();
            sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
            sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, StartDate, CDType,");
            sql.AppendLine("     AccountId, AccountCode, AccountName, CostCenterId, CostCenterCode, CostCenterName,");
            sql.AppendLine("     ProjectId, ProjectCode, BudgetGroupId, BudgetGroupCode, BudgetGroupName,");
            sql.AppendLine("     AccountGroupCode, BudgetReportId, Debit, Credit, ReceiptNo, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("SELECT @CompanyId, @Id,");
            sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY s.Mon, ISNULL(a.AccountCode, N''), ISNULL(cc.CostCenterCode, N''), s.ReceiptNo),");
            sql.AppendLine("       " + BudgetManagementConsts.ActualItemExpense + ", s.Mon, s.StartDate, 1,");
            sql.AppendLine("       MIN(a.RecId), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),");
            sql.AppendLine("       MIN(cc.RecId), ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''),");
            sql.AppendLine("       MIN(p.RecId), ISNULL(p.ProjectCode, N''),");
            sql.AppendLine("       MIN(mg.RecId), ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''),");
            sql.AppendLine("       ISNULL(ag.BudgetGroupCode, N''), MIN(rc.RecId),");
            sql.AppendLine("       SUM(s.Debit), SUM(s.Credit),");
            sql.AppendLine("       s.ReceiptNo, 1, 0, GETDATE(), @UserId");
            sql.AppendLine("FROM #Gl s");
            sql.AppendLine("INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = s.AccountId");
            sql.AppendLine("LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(s.CostCenterId, 0)");
            sql.AppendLine("LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(s.ProjectId, 0)");
            sql.AppendLine("LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK)");
            sql.AppendLine("       ON mg.RecId = COALESCE(NULLIF(cc.BudgetGroupId, 0), NULLIF(a.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0");
            sql.AppendLine("LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0");
            sql.AppendLine("LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = cc.BudgetReportId AND ISNULL(rc.IsDeleted, 0) = 0");
            sql.AppendLine("WHERE " + expense);
            sql.AppendLine("GROUP BY s.Mon, s.StartDate, s.ReceiptNo,");
            sql.AppendLine("         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),");
            sql.AppendLine("         ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), ISNULL(p.ProjectCode, N''),");
            sql.AppendLine("         ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''), ISNULL(ag.BudgetGroupCode, N''),");
            sql.AppendLine("         ISNULL(rc.BudgetGroupCode, N''), ISNULL(rc.BudgetGroupName, N'');");
            sql.AppendLine("DROP TABLE IF EXISTS #Gl;");
        }

        static string ReceiptNo(string alias)
        {
            return "LEFT(LTRIM(RTRIM(ISNULL(" + alias + ".ReceiptNo, N''))), 100)";
        }

        static string IncomePrefix()
        {
            return BudgetSettings.IncomePrefixDigits;
        }

        static void AppendForex(StringBuilder sql)
        {
            sql.AppendLine("INSERT INTO Erp_BudgetActualItem");
            sql.AppendLine("    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth,");
            sql.AppendLine("     ForexId, ForexRate, IsApproved, IsDeleted, InsertedAt, InsertedBy)");
            sql.AppendLine("SELECT @CompanyId, @Id,");
            sql.AppendLine("       ROW_NUMBER() OVER (ORDER BY MONTH(r.RateDate), ISNULL(f.ForexCode, N'')),");
            sql.AppendLine("       4, MONTH(r.RateDate),");
            sql.AppendLine("       MIN(f.RecId), ROUND(AVG(CAST(r.Price AS DECIMAL(28, 8))), 8),");
            sql.AppendLine("       1, 0, GETDATE(), @UserId");
            sql.AppendLine("FROM Meta_ForexRate r WITH (NOLOCK)");
            sql.AppendLine("INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId AND ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.InUse, 0) = 1");
            sql.AppendLine("WHERE r.RateDate >= DATEFROMPARTS(@Year, 1, 1) AND r.RateDate < DATEFROMPARTS(@Year + 1, 1, 1)");
            sql.AppendLine("  AND ISNULL(r.Price, 0) <> 0");
            sql.AppendLine("GROUP BY MONTH(r.RateDate), ISNULL(f.ForexCode, N'');");
        }
    }
}
