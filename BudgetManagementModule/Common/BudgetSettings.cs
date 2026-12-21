using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BudgetManagementModule.Parameters;

namespace BudgetManagementModule.Common
{
    /// <summary>
    /// Modül parametrelerini okur; parametre kaydı yoksa sabit varsayılanlara döner.
    /// Oturum, parametre servisi veya okuma hatası varsayılana düşmez.
    /// </summary>
    public static class BudgetSettings
    {
        static BudgetManagementParameters Parameters
        {
            get
            {
                var session = BudgetDb.Session;
                if (session == null || session.ParamService == null)
                    throw new InvalidOperationException("Bütçe parametreleri okunamadı. Oturum veya parametre servisi yok.");
                return session.ParamService.GetParameterClass<BudgetManagementParameters>();
            }
        }

        public static string PersonnelAccountPrefix => BudgetManagementConsts.PersonnelAccountPrefix;

        public static int PersonnelAccountMinLength => Math.Max(PersonnelAccountPrefix.Length, BudgetManagementConsts.PersonnelAccountMinLength);

        public static int[] ExpensePrefixes
        {
            get
            {
                int[] list = ParsePrefixes(Parameters?.ExpenseAccountPrefixes);
                return list.Length == 0 ? BudgetManagementConsts.ExpensePrefixes : list;
            }
        }

        public static string IncomeAccountPrefix
        {
            get
            {
                string value = BudgetCdTypeRules.Digits(Parameters?.IncomeAccountPrefix);
                return string.IsNullOrEmpty(value) ? BudgetManagementConsts.IncomeAccountPrefix : value;
            }
        }

        /// <summary>SQL LIKE önekine yazılan gelir hesap öneki. Yalnız rakam, en çok 4 hane; aksi halde varsayılan.</summary>
        public static string IncomePrefixDigits
        {
            get
            {
                string value = IncomeAccountPrefix;
                return value.Length < 1 || value.Length > 4 ? BudgetManagementConsts.IncomeAccountPrefix : value;
            }
        }

        public static short InvoiceTonnageReceiptType
        {
            get
            {
                short value = Parameters?.InvoiceTonnageReceiptType ?? 0;
                return value > 0 ? value : BudgetManagementConsts.InvoiceTonnageReceiptType;
            }
        }

        public static int InvoiceTonnageTradingGroupId
        {
            get
            {
                int value = Parameters?.InvoiceTonnageTradingGroupId ?? 0;
                return value > 0 ? value : BudgetManagementConsts.InvoiceTonnageTradingGroupId;
            }
        }

        /// <summary>Satış tonajı hizmet kartı özel kodu. Parametre boşsa "Bütçe".</summary>
        public static string SalesServiceSpecialCode
        {
            get
            {
                string value = (Parameters?.SalesServiceSpecialCode ?? string.Empty).Trim();
                return value.Length == 0 ? BudgetManagementConsts.SalesServiceSpecialCode : value;
            }
        }

        /// <summary>Puantaj bütçe girişi proje satırıyla açılır. Parametre 2 ise departman satırı kullanılır.</summary>
        public static bool PersonnelEntryByProject
        {
            get { return (Parameters?.PersonnelBudgetEntryMode ?? 1) != 2; }
        }

        /// <summary>Bütçe çalışma yılı. Parametre boşsa veya 2000-2100 dışında ise bugünün yılı.</summary>
        public static int WorkingYear
        {
            get
            {
                int value = Parameters?.WorkingYear ?? 0;
                return value >= 2000 && value <= 2100 ? value : DateTime.Today.Year;
            }
        }

        public static int YearHigh(int ahead)
        {
            return Math.Max(DateTime.Today.Year + ahead, WorkingYear);
        }

        public static int YearLow(int oldest)
        {
            return Math.Min(oldest, WorkingYear);
        }

        /// <summary>Gelir fiş no başlangıcı. # içeren maske olduğu gibi gider. İki hane seri de geçerlidir.</summary>
        public static string IncomeBudgetSeries => ReceiptSeries(Parameters?.IncomeBudgetSeries, "00");

        /// <summary>Gider fiş no başlangıcı. # içeren maske olduğu gibi gider. Boşsa 01.</summary>
        public static string ExpenseBudgetSeries => ReceiptSeries(Parameters?.ExpenseBudgetSeries, "01");

        static string ReceiptSeries(string value, string fallback)
        {
            string text = (value ?? string.Empty).Trim();
            if (text.IndexOf('#') > 0)
                return text;
            return Series(text, fallback);
        }

        static string Series(string value, string fallback)
        {
            string digits = BudgetCdTypeRules.Digits(value ?? string.Empty);
            if (digits.Length == 0)
                return fallback;
            if (digits.Length == 1)
                digits = "0" + digits;
            return digits.Length == 2 ? digits : fallback;
        }

        public static string PersonnelCodeSql(string accountAlias)
        {
            return "REPLACE(REPLACE(REPLACE(" + accountAlias + ".AccountCode, N' ', N''), N'.', N''), N'-', N'')";
        }

        public static string PersonnelLikeSql(string accountAlias, bool match)
        {
            string op = match ? "LIKE" : "NOT LIKE";
            return " AND " + PersonnelCodeSql(accountAlias) + " " + op + " N'" + PersonnelAccountPrefix + "%'";
        }

        /// <summary>Fiili kilogram satırına yazılacak hizmet kodu. Parametre boşsa boş döner.</summary>
        public static string ActualTonnageServiceCode
        {
            get { return (Parameters?.ActualTonnageServiceCode ?? string.Empty).Trim(); }
        }

        /// <summary>Öndeğer birim kalemi. Seçilmemişse 0.</summary>
        public static int ActualTonnageUnitItemId
        {
            get { return Parameters?.ActualTonnageUnitItemId ?? 0; }
        }

        /// <summary>
        /// Seçilen hizmet kartının Erp_ServiceUnitItemSize birimi.
        /// Kolonlar: UnitItemId, UnitCode, UnitName, UnitSetId, SetCode. Seçim yoksa null.
        /// </summary>
        public static System.Data.DataRow ActualTonnageUnit(int companyId, long serviceId)
        {
            int itemId = ActualTonnageUnitItemId;
            if (itemId <= 0 || companyId <= 0 || serviceId <= 0)
                return null;
            System.Data.DataTable table = BudgetDb.Query("ActualTonnageUnit", @"
SELECT TOP (1) ui.RecId AS UnitItemId, ui.UnitCode, ui.UnitName, us.RecId AS UnitSetId, us.SetCode
FROM Erp_ServiceUnitItemSize z WITH (NOLOCK)
INNER JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = z.ServiceId
INNER JOIN Meta_UnitSetItem ui WITH (NOLOCK) ON ui.RecId = z.UnitItemId
INNER JOIN Meta_UnitSet us WITH (NOLOCK) ON us.RecId = ui.UnitSetId AND ISNULL(us.IsDeleted, 0) = 0
WHERE s.CompanyId = @CompanyId
  AND s.RecId = @ServiceId
  AND ui.RecId = @UnitItemId
  AND ISNULL(s.IsDeleted, 0) = 0
  AND ISNULL(z.IsDeleted, 0) = 0
  AND ISNULL(z.InUse, 1) = 1",
                BudgetDb.Args("CompanyId", companyId, "ServiceId", serviceId, "UnitItemId", itemId));
            return table.Rows.Count == 0 ? null : table.Rows[0];
        }

        /// <summary>
        /// Fiili kilogram insert'inin hizmet kartı. ServiceCode parametreden gelir.
        /// Kolonlar: RecId, ServiceCode, ServiceName, BudgetReportId, UnitId, BudgetGroupCode, BudgetGroupName. Kart yoksa null.
        /// </summary>
        public static System.Data.DataRow ActualTonnageService(int companyId)
        {
            string code = ActualTonnageServiceCode;
            if (code.Length == 0 || companyId <= 0)
                return null;
            System.Data.DataTable table = BudgetDb.Query("ActualTonnageService", @"
SELECT TOP (1) s.RecId, s.ServiceCode, s.ServiceName, s.BudgetReportId,
       NULLIF(s.UnitId, 0) AS UnitId,
       ISNULL(rc.BudgetGroupCode, N'') AS BudgetGroupCode,
       ISNULL(rc.BudgetGroupName, N'') AS BudgetGroupName
FROM Erp_Service s WITH (NOLOCK)
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = s.BudgetReportId AND ISNULL(rc.IsDeleted, 0) = 0
WHERE s.CompanyId = @CompanyId
  AND ISNULL(s.IsDeleted, 0) = 0
  AND s.ServiceCode = @ServiceCode
  AND LTRIM(RTRIM(ISNULL(s.SpecialCode, N''))) IN (N'Bütçe', N'Budget')",
                BudgetDb.Args("CompanyId", companyId, "ServiceCode", code));
            return table.Rows.Count == 0 ? null : table.Rows[0];
        }

        /// <summary>Fatura satırındaki fiili kg kolon adı. Yalnız harf, rakam ve alt çizgi kabul edilir; aksi halde UD_KG.</summary>
        public static string InvoiceLineKgColumn
        {
            get
            {
                string value = (Parameters?.InvoiceLineKgColumn ?? string.Empty).Trim();
                return Regex.IsMatch(value, @"^[A-Za-z_][A-Za-z0-9_]{0,39}$") ? value : "UD_KG";
            }
        }

        static int[] ParsePrefixes(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new int[0];
            List<int> list = new List<int>();
            foreach (string part in text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string digits = BudgetCdTypeRules.Digits(part);
                if (digits.Length == 3 && int.TryParse(digits, out int prefix) && prefix >= 700 && prefix <= 799 && !list.Contains(prefix))
                    list.Add(prefix);
            }
            return list.OrderBy(x => x).ToArray();
        }
    }
}
