using System;
using System.Collections.Generic;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Önbellekler istemci sürecinde tutulur ve yalnız o istemcinin Yenile / Veri Al / Veri Sil komutlarıyla düşer.
    /// Başka bir kullanıcı fiiliyi yeniden yazarsa bu istemcinin kitapları eski kalır.
    /// Burada onaylı fiili kümenin damgası (RecId ve yayın zamanı) en çok beş saniyede bir okunur.
    /// Damga değişmişse şirket ve yılın bütün önbellekleri düşürülür. İlk okuma yalnız damgayı kaydeder.
    /// Damga okunamazsa hata günlüğe yazılır ve sonraki Refresh yeniden dener.
    /// </summary>
    public static class ActualStamp
    {
        static readonly TimeSpan MinGap = TimeSpan.FromSeconds(5);
        static readonly object Gate = new object();
        static readonly Dictionary<string, Seen> SeenByKey = new Dictionary<string, Seen>(StringComparer.Ordinal);

        sealed class Seen
        {
            public string Stamp;
            public DateTime CheckedAt;
        }

        /// <summary>Önbelleği okumadan önce çağrılır. Kilit tutarken çağrılmamalıdır.</summary>
        public static void Refresh(int companyId, int year)
        {
            if (companyId <= 0 || year <= 0)
                return;
            string key = companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture);
            lock (Gate)
            {
                Seen seen;
                if (SeenByKey.TryGetValue(key, out seen) && DateTime.UtcNow - seen.CheckedAt < MinGap)
                    return;
                if (seen == null)
                {
                    seen = new Seen();
                    SeenByKey[key] = seen;
                }
            }

            string current = ReadStamp(companyId, year);
            if (current == null)
                return;

            bool changed;
            lock (Gate)
            {
                Seen seen = SeenByKey[key];
                seen.CheckedAt = DateTime.UtcNow;
                changed = seen.Stamp != null && seen.Stamp != current;
                seen.Stamp = current;
            }
            if (changed)
                ActualSnapshot.Forget(companyId, year);
        }

        /// <summary>Okuma başarısızsa null. Hazır küme yoksa "none". Hata günlüğe yazılır.</summary>
        static string ReadStamp(int companyId, int year)
        {
            try
            {
                System.Data.DataTable table = BudgetDb.Query("ActualStampRead", @"
SELECT TOP 1 CAST(a.RecId AS NVARCHAR(20)) + N'|' + CONVERT(NVARCHAR(30), COALESCE(a.ApprovedAt, a.InsertedAt), 126) AS Stamp
  FROM Erp_BudgetActual a WITH (NOLOCK)
 WHERE a.CompanyId = @C AND a.FiscalYear = @Y
   AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1
 ORDER BY a.RecId DESC",
                    BudgetDb.Args("C", companyId, "Y", year));
                if (table.Rows.Count == 0)
                    return "none";
                return BudgetDb.Str(table.Rows[0]["Stamp"]);
            }
            catch (Exception ex)
            {
                BudgetErrorLog.TryWrite("ActualStamp.ReadStamp", ex);
                return null;
            }
        }
    }
}
