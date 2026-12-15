using BudgetManagementModule.Common;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Fiili okuma kapısı. Kayıt yoksa ekran dolmadan yükleme sorulur.
    /// Evet, seçilen yılın kümesini yeniden yazar. Hayır, hesaplamayı durdurur.
    /// </summary>
    public static class ActualSnapshot
    {
        public const string MissingText = "Erp_BudgetActual / Erp_BudgetActualItem tablolarında veri yok. Güncel değerleri yüklemeniz gerekiyor.";
        public const string AskText = "Güncel değerleri yüklemek istiyor musunuz?";
        public const string EmptyText = "Fiili değerler bulunamadı.";

        static int _askedCompany;
        static int _askedYear;
        static bool _declined;
        static int _busy;
        static int _knownCompany;
        static int _knownYear;
        static bool _known;
        static System.DateTime? _knownAt;

        /// <summary>Aynı yıl için verilmiş hayır cevabını kaldırır. Yenile bunu çağırır.</summary>
        public static void ResetAsk()
        {
            _askedCompany = 0;
            _askedYear = 0;
            _declined = false;
        }

        /// <summary>Veri Al ve Veri Sil, o şirket ve yılın kapı hafızasını siler.</summary>
        public static void Forget(int companyId, int year)
        {
            if (_askedCompany == companyId && _askedYear == year)
            {
                _askedCompany = 0;
                _askedYear = 0;
                _declined = false;
            }
            if (_known && _knownCompany == companyId && _knownYear == year)
            {
                _known = false;
                _knownAt = null;
            }
            BudgetDetailEngine.Forget(companyId, year);
            IncomeAccountTrialEngine.Forget(companyId, year);
        }

        /// <summary>Onaylı kümenin yükleme anı. Yoksa null.</summary>
        public static System.DateTime? ReadAt(int companyId, int year)
        {
            if (companyId <= 0 || year <= 0)
                return null;
            if (!Remember(companyId, year))
                return null;
            return _knownAt;
        }

        public static bool HasData(int companyId, int year)
        {
            if (companyId <= 0 || year <= 0)
                return false;
            return Remember(companyId, year);
        }

        static bool Known(int companyId, int year)
        {
            return _known && _knownCompany == companyId && _knownYear == year;
        }

        /// <summary>Aynı yıl için varlık ve okuma anı tek sorguda tutulur.</summary>
        static bool Remember(int companyId, int year)
        {
            if (Known(companyId, year))
                return true;
            try
            {
                System.Data.DataTable table = BudgetDb.Query("ActualStamp", @"
SELECT TOP 1 COALESCE(a.ApprovedAt, a.InsertedAt) AS At
FROM Erp_BudgetActual a WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = a.RecId AND ISNULL(i.IsDeleted, 0) = 0
WHERE a.CompanyId = @C AND a.FiscalYear = @Y
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1
ORDER BY a.RecId DESC",
                    BudgetDb.Args("C", companyId, "Y", year));
                if (table.Rows.Count == 0)
                    return false;
                object value = table.Rows[0]["At"];
                _knownCompany = companyId;
                _knownYear = year;
                _known = true;
                _knownAt = value == null || value == System.DBNull.Value ? (System.DateTime?)null : System.Convert.ToDateTime(value);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Kayıt varsa true. Yoksa uyarı ve evet/hayır. Hayırda false.</summary>
        public static bool Ensure(int companyId, int year)
        {
            if (companyId <= 0 || year <= 0)
                return false;
            if (HasData(companyId, year))
            {
                _declined = false;
                return true;
            }
            if (_declined && _askedCompany == companyId && _askedYear == year)
                return false;
            if (System.Threading.Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
                return HasData(companyId, year);

            try
            {
                _askedCompany = companyId;
                _askedYear = year;
                var window = SysMng.Instance?.ActWndMng;
                window?.ShowMsg(SLanguage.GetString(MissingText), ConstantStr.Warning);
                if (!BudgetRights.CanUpdateActual)
                {
                    _declined = true;
                    window?.ShowMsg(SLanguage.GetString("Fiili veri güncelleme yetkisi yok."), ConstantStr.Warning);
                    return false;
                }
                if (window == null || window.ShowMsgYesNo(SLanguage.GetString(AskText), ConstantStr.Warning) != MessageBoxResult.Yes)
                {
                    _declined = true;
                    window?.ShowMsg(SLanguage.GetString(EmptyText), ConstantStr.Warning);
                    return false;
                }

                string error;
                try
                {
                    error = ActualValueStore.Take(companyId, year, BudgetDb.UserId);
                }
                catch (System.Exception ex)
                {
                    error = ex.Message;
                }
                if (!string.IsNullOrEmpty(error) || !HasData(companyId, year))
                {
                    _declined = true;
                    window?.ShowMsg(string.IsNullOrEmpty(error) ? SLanguage.GetString(EmptyText) : error, ConstantStr.Warning);
                    return false;
                }
                _declined = false;
                return true;
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _busy, 0);
            }
        }
    }
}
