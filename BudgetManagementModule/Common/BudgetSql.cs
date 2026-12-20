using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BudgetManagementModule.Common
{
    /// <summary>
    /// Raporların paylaştığı fiili türevleri. Dış sorgu kolonları adıyla okur; ek kolon sonucu değiştirmez.
    /// </summary>
    public static class BudgetSql
    {
        static readonly Regex NoLockHint = new Regex(@"[ \t]*WITH[ \t]*\([ \t]*NOLOCK[ \t]*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Kalıcı kopya yazan betikler (fiili Veri Al) için tablo ipucunu kaldırır. NOLOCK kirli okuma yapar;
        /// fiş girişi sürerken alınan kopyada toplamlar tutarsız çıkabilir. Raporlar NOLOCK kullanmaya devam eder.
        /// </summary>
        public static string WithoutNoLock(string sql)
        {
            return string.IsNullOrEmpty(sql) ? sql : NoLockHint.Replace(sql, string.Empty);
        }

        /// <summary>Onaylı muhasebe fiili. Kalem tipi 2 ve 3. Alias çağıran sorgudadır.</summary>
        public const string ApprovedActual =
            "(SELECT i.RecId, a.RecId AS GLReceiptId, a.CompanyId, i.AccountId, ISNULL(i.ProjectId, 0) AS ProjectId, ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(i.Debit, 0) AS Debit, ISNULL(i.Credit, 0) AS Credit, DATEFROMPARTS(a.FiscalYear, CASE WHEN ISNULL(i.FiscalMonth, 1) BETWEEN 1 AND 12 THEN ISNULL(i.FiscalMonth, 1) ELSE 1 END, 1) AS ReceiptDate, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, CAST(0 AS tinyint) AS IsReflecting, ISNULL(i.ItemOrderNo, 0) AS ItemOrderNo, ISNULL(i.Explanation, N'') AS Explanation, CAST(1 AS smallint) AS ReceiptType FROM Erp_BudgetActualItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + "))";

        /// <summary>
        /// Onaylı gelir ve gider fiili. Şirket ve mali yıl süzgeci türev tablonun içindedir.
        /// companyParam parametre adıdır, @ olmadan. yearParam parametre adı (@Y) ya da YEAR(@S) ifadesidir.
        /// </summary>
        public static string ActualLines(string companyParam, string yearParam)
        {
            return "(SELECT i.RecId, a.RecId AS GLReceiptId, a.CompanyId, i.AccountId, ISNULL(i.ProjectId, 0) AS ProjectId, ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(i.Debit, 0) AS Debit, ISNULL(i.Credit, 0) AS Credit, DATEFROMPARTS(a.FiscalYear, CASE WHEN ISNULL(i.FiscalMonth, 1) BETWEEN 1 AND 12 THEN ISNULL(i.FiscalMonth, 1) ELSE 1 END, 1) AS ReceiptDate, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, CAST(0 AS tinyint) AS IsReflecting, ISNULL(i.ItemOrderNo, 0) AS ItemOrderNo, ISNULL(i.Explanation, N'') AS Explanation, CAST(1 AS smallint) AS ReceiptType FROM Erp_BudgetActualItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId WHERE a.CompanyId = @"
                + Param(companyParam) + " AND a.FiscalYear = " + YearSql(yearParam)
                + " AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType IN ("
                + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + "))";
        }

        /// <summary>
        /// Kodları @önek0, @önek1 parametrelerine yazar. Dönüş IN parantezinin içidir.
        /// Boş listede hiçbir kod eşleşmez. Aynı sorguda bir önek bir kez kullanılır.
        /// </summary>
        public static string Codes(IDictionary<string, object> args, IEnumerable<string> codes, string prefix)
        {
            List<string> names = new List<string>();
            int index = 0;
            if (codes != null)
            {
                foreach (string code in codes)
                {
                    string text = (code ?? string.Empty).Trim();
                    if (text.Length == 0)
                        continue;
                    string name = prefix + index.ToString(CultureInfo.InvariantCulture);
                    args[name] = text;
                    names.Add("@" + name);
                    index++;
                }
            }
            if (names.Count == 0)
                return "(SELECT N'' WHERE 1 = 0)";
            return string.Join(", ", names);
        }

        /// <summary>Onaylı fiili başlığı. Alias çağıran sorgudadır. GLReceiptId ile bağlanır.</summary>
        public const string ActualHeader =
            "(SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1)";

        /// <summary>Onaylı fiili başlığı. Şirket ve mali yıl süzgeci türev tablonun içindedir. Parametre kuralı ActualLines ile aynıdır.</summary>
        public static string HeaderLines(string companyParam, string yearParam)
        {
            return "(SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE a.CompanyId = @"
                + Param(companyParam) + " AND a.FiscalYear = " + YearSql(yearParam)
                + " AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1)";
        }

        static string Param(string name)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("Parametre adı boş.");
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');
                if (!ok)
                    throw new ArgumentException("Parametre adı geçersiz.");
            }
            return name;
        }

        static string YearSql(string yearParam)
        {
            if (string.Equals(yearParam, "YEAR(@S)", StringComparison.Ordinal))
                return "YEAR(@S)";
            return "@" + Param(yearParam);
        }

        /// <summary>Onaylı kur fiili. Kolonlar: ForexId, RateDate, Price, IsDeleted.</summary>
        public const string ForexRates =
            "(SELECT i.ForexId, DATEFROMPARTS(a.FiscalYear, CASE WHEN ISNULL(i.FiscalMonth, 1) BETWEEN 1 AND 12 THEN ISNULL(i.FiscalMonth, 1) ELSE 1 END, 1) AS RateDate, ISNULL(i.ForexRate, 0) AS Price, CAST(0 AS tinyint) AS IsDeleted FROM Erp_BudgetActualItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + " AND ISNULL(i.ForexId, 0) <> 0)";

        /// <summary>Metni N'...' SQL değişmezine çevirir. Tek tırnağı kaçışlar.</summary>
        public static string Literal(string value)
        {
            return "N'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }

        /// <summary>Gider hesap aralığı. Alias a.</summary>
        public const string ExpenseAccountBand = "a.AccountCode >= N'7' AND a.AccountCode < N'8'";

        /// <summary>
        /// Onaylı tonaj fiili. Kalem tipi 1. Alias çağıran sorgudadır.
        /// Kolonlar: RecId, CompanyId, FiscalYear, FiscalMonth, CurrentAccountId, ServiceCardId, ItemId, BudgetReportId, ServiceCode, ServiceName, Quantity, Amount.
        /// </summary>
        public const string TonnageActual =
            "(SELECT i.RecId, a.CompanyId, a.FiscalYear, i.FiscalMonth, ISNULL(i.CurrentAccountId, 0) AS CurrentAccountId, ISNULL(i.ServiceCardId, 0) AS ServiceCardId, ISNULL(i.ItemId, 0) AS ItemId, ISNULL(i.BudgetReportId, 0) AS BudgetReportId, ISNULL(i.ServiceCode, N'') AS ServiceCode, ISNULL(i.ServiceName, N'') AS ServiceName, ISNULL(i.Quantity, 0) AS Quantity, ISNULL(i.Amount, 0) AS Amount FROM Erp_BudgetActualItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + ")";

        /// <summary>Onaylı satış fiili. Fiş tipi @R, yani InvoiceTonnageReceiptType. Alias çağıran sorgudadır.</summary>
        public const string InvoiceActual =
            "(SELECT i.RecId, a.CompanyId, i.CurrentAccountId, i.ServiceCardId, DATEFROMPARTS(a.FiscalYear, CASE WHEN ISNULL(i.FiscalMonth, 1) BETWEEN 1 AND 12 THEN ISNULL(i.FiscalMonth, 1) ELSE 1 END, 1) AS ReceiptDate, CAST(@R AS int) AS ReceiptType, N'Laundry' AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, ISNULL(i.Quantity, 0) AS UD_Kilo, ISNULL(i.Amount, 0) AS SubTotal, CAST(0 AS decimal(18, 2)) AS DiscountsTotal, CAST(0 AS decimal(18, 2)) AS VatAmount, CAST(0 AS decimal(18, 2)) AS WithholdingAmount1, CAST(0 AS decimal(18, 2)) AS WithholdingAmount2, ISNULL(i.Amount, 0) AS GrandTotal, N'Temiz' AS UD_Beyan, CAST(0 AS decimal(18, 2)) AS UD_Bedelsiz FROM Erp_BudgetActualItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + ")";
    }
}
