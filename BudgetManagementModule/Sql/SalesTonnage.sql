/*
Satış Tonaj raporu. Yenile bu iki sorguyu çalıştırır.
Dönem, görünüm ve tutar/tonaj/fiyat kutuları fişi yeniden okumaz.

@C  şirket RecId
@Y  yıl
@T  bütçe tipi, satış = 1

Fiili: fiş tipi 138, özel kod Laundry. Kilo UD_Kilo. Tutar ara toplam eksi iskonto.
Rapor ay ay toplar; fiş satırı ile ay toplamı aynıdır.
*/
SET NOCOUNT ON;
SET STATISTICS TIME ON;
SET STATISTICS IO ON;

DECLARE @C INT = 1;
DECLARE @Y INT = 2026;
DECLARE @T SMALLINT = 1;

/* 1. Bütçe. Onaylı satış bütçesi, carisi dolu satırlar. Ay, satır başlangıcıdır. */
SELECT ISNULL(ca.CurrentAccountCode, N'') Code,
       ISNULL(ca.CurrentAccountName, N'') Name,
       MONTH(i.StartDate) Mon,
       SUM(ISNULL(i.Quantity, 0)) Qty,
       SUM(ISNULL(i.Amount, 0)) Amt
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_CurrentAccount ca WITH (NOLOCK) ON ca.RecId = i.CurrentAccountId
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(i.CurrentAccountId, 0) <> 0
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
GROUP BY ISNULL(ca.CurrentAccountCode, N''), ISNULL(ca.CurrentAccountName, N''), MONTH(i.StartDate);

/* 2. Fiili. Tip 138, özel kod Laundry. Kilo kolonu yoksa miktar 0 kalır. Ay toplamı fiş toplamıyla aynıdır. */
DECLARE @Kg NVARCHAR(80) = CASE WHEN COL_LENGTH(N'Erp_Invoice', N'UD_Kilo') IS NULL THEN N'0' ELSE N'ISNULL(inv.UD_Kilo, 0)' END;
DECLARE @Sql NVARCHAR(MAX) = N'
SELECT ISNULL(c.CurrentAccountCode, N'''') Code,
       MAX(ISNULL(c.CurrentAccountName, N'''')) Name,
       MONTH(inv.ReceiptDate) Mon,
       SUM(' + @Kg + N') Qty,
       SUM(ISNULL(inv.SubTotal, 0) - ISNULL(inv.DiscountsTotal, 0)) Amt
FROM Erp_Invoice inv WITH (NOLOCK)
INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = inv.CurrentAccountId
WHERE inv.CompanyId = @C AND c.CompanyId = @C
  AND inv.ReceiptType = 138 AND inv.SpecialCode = N''Laundry''
  AND ISNULL(inv.IsApproved, 0) = 1 AND ISNULL(inv.IsDeleted, 0) = 0 AND ISNULL(inv.IsCancelled, 0) = 0
  AND inv.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND inv.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)
GROUP BY ISNULL(c.CurrentAccountCode, N''''), MONTH(inv.ReceiptDate)';
EXEC sp_executesql @Sql, N'@C INT, @Y INT', @C, @Y;
