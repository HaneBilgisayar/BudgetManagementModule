/*
Satış Tonaj raporu. Yenile bu iki sorguyu çalıştırır.
Dönem, görünüm ve tutar/tonaj/fiyat kutuları fişi yeniden okumaz.

@C  şirket RecId
@Y  yıl
@T  bütçe tipi, satış = 1

Fiili: onaylı Erp_BudgetActual kümesi, ItemType tonaj = 1.
Kilo Quantity, tutar Amount. Kayıt yoksa rapor açılmaz.
Rapor ay ay toplar.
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
       MAX(ca.ContractStartDate) ContractStart,
       MAX(ca.ContractEndDate) ContractEnd,
       MAX(ca.ContractStatus) ContractStatus,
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

/* 2. Fiili. Onaylı fiili küme, tonaj kalemi. Ay toplamı kayıt toplamıyla aynıdır.
   Uygulama BudgetSql.TonnageActual türevini kullanır: onay, silinme ve ItemType 1 türev içindedir. */
SELECT ISNULL(c.CurrentAccountCode, N'') Code,
       MAX(ISNULL(c.CurrentAccountName, N'')) Name,
       MAX(c.ContractStartDate) ContractStart,
       MAX(c.ContractEndDate) ContractEnd,
       MAX(c.ContractStatus) ContractStatus,
       i.FiscalMonth Mon,
       SUM(ISNULL(i.Quantity, 0)) Qty,
       SUM(ISNULL(i.Amount, 0)) Amt
FROM (
    SELECT a.CompanyId, a.FiscalYear, i.FiscalMonth, ISNULL(i.CurrentAccountId, 0) AS CurrentAccountId,
           ISNULL(i.Quantity, 0) AS Quantity, ISNULL(i.Amount, 0) AS Amount
    FROM Erp_BudgetActualItem i WITH (NOLOCK)
    INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
    WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType = 1
) i
INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
WHERE i.CompanyId = @C AND c.CompanyId = @C AND i.FiscalYear = @Y
GROUP BY ISNULL(c.CurrentAccountCode, N''), i.FiscalMonth;
