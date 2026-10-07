using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Satış bütçe fişini (tip 1) başlık ve satırlarıyla yeni bütçe numarasına kopyalar.
    /// </summary>
    public static class SalesBudgetCopyService
    {
        static readonly HashSet<string> HeaderSkip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RecId", "BudgetNo", "IsApproved", "ApprovedAt", "ApprovedBy", "IsLocked", "IsClosed",
            "InsertedAt", "InsertedBy", "UpdatedAt", "UpdatedBy", "DeletedAt", "DeletedBy"
        };

        static readonly HashSet<string> ItemSkip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RecId", "BudgetId", "ParentItemId", "IsApproved", "ApprovedAt", "ApprovedBy",
            "InsertedAt", "InsertedBy", "UpdatedAt", "UpdatedBy", "DeletedAt", "DeletedBy"
        };

        static List<string> Columns(string table, HashSet<string> skip)
        {
            DataTable columns = BudgetDb.Query("Columns", @"
SELECT c.COLUMN_NAME
FROM INFORMATION_SCHEMA.COLUMNS c
WHERE c.TABLE_NAME = @Table AND COLUMNPROPERTY(OBJECT_ID(c.TABLE_SCHEMA + '.' + c.TABLE_NAME), c.COLUMN_NAME, 'IsIdentity') = 0
  AND c.DATA_TYPE NOT IN ('timestamp', 'rowversion')
ORDER BY c.ORDINAL_POSITION", BudgetDb.Args("Table", table));
            return columns.Rows.Cast<DataRow>().Select(r => BudgetDb.Str(r["COLUMN_NAME"])).Where(c => !skip.Contains(c)).ToList();
        }

        public static string NextBudgetNo()
        {
            object max = BudgetDb.Scalar(@"
SELECT ISNULL(MAX(CONVERT(INT, BudgetNo)), 0)
FROM Erp_Budget WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND BudgetType = @BudgetType AND LEN(BudgetNo) = 8 AND BudgetNo NOT LIKE '%[^0-9]%'",
                BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "BudgetType", BudgetManagementConsts.SalesBudgetType));
            int next = Math.Min(BudgetDb.Int(max) + 1, 99999999);
            return next.ToString("D8", CultureInfo.InvariantCulture);
        }

        /// <summary>Başarıda yeni fişin RecId değerini döner; hata halinde error doludur.</summary>
        public static long Copy(long sourceId, out string newBudgetNo, out string error)
        {
            newBudgetNo = null;
            error = null;

            object type = BudgetDb.Scalar("SELECT BudgetType FROM Erp_Budget WITH (NOLOCK) WHERE RecId = @RecId AND CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0",
                BudgetDb.Args("RecId", sourceId, "CompanyId", BudgetDb.CompanyId));
            if (type == null || type == DBNull.Value)
            {
                error = SLanguage.GetString("Bütçe fişi bulunamadı.");
                return 0;
            }
            if (BudgetDb.Int(type) != BudgetManagementConsts.SalesBudgetType)
            {
                error = SLanguage.GetString("Yalnız satış bütçe fişi kopyalanır.");
                return 0;
            }

            List<string> header = Columns("Erp_Budget", HeaderSkip);
            List<string> item = Columns("Erp_BudgetItem", ItemSkip);
            newBudgetNo = NextBudgetNo();

            string body = @"
DECLARE @NewId BIGINT;
INSERT INTO Erp_Budget (" + string.Join(", ", header.Select(c => "[" + c + "]")) + @", BudgetNo, IsApproved, IsLocked, IsClosed, InsertedAt, InsertedBy)
SELECT " + string.Join(", ", header.Select(c => "s.[" + c + "]")) + @", @BudgetNo, 0, 0, 0, GETDATE(), @UserId
FROM Erp_Budget s WHERE s.RecId = @SourceId;
SET @NewId = SCOPE_IDENTITY();

INSERT INTO Erp_BudgetItem (" + string.Join(", ", item.Select(c => "[" + c + "]")) + @", BudgetId, IsApproved, InsertedAt, InsertedBy)
SELECT " + string.Join(", ", item.Select(c => "i.[" + c + "]")) + @", @NewId, 0, GETDATE(), @UserId
FROM Erp_BudgetItem i
WHERE i.BudgetId = @SourceId AND ISNULL(i.IsDeleted, 0) = 0
ORDER BY i.ItemOrderNo, i.RecId;";

            error = BudgetDb.Execute(body, BudgetDb.Args("SourceId", sourceId, "BudgetNo", newBudgetNo, "UserId", BudgetDb.UserId));
            if (error != null)
                return 0;

            object newId = BudgetDb.Scalar("SELECT MAX(RecId) FROM Erp_Budget WITH (NOLOCK) WHERE CompanyId = @CompanyId AND BudgetType = @BudgetType AND BudgetNo = @BudgetNo AND ISNULL(IsDeleted, 0) = 0",
                BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "BudgetType", BudgetManagementConsts.SalesBudgetType, "BudgetNo", newBudgetNo));
            if (newId == null)
            {
                error = SLanguage.GetString("Bütçe fişi kopyalanamadı.");
                return 0;
            }
            return Convert.ToInt64(newId, CultureInfo.InvariantCulture);
        }
    }
}
