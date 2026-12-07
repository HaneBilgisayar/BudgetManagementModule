using System;
using BudgetManagementModule.Common;
using BudgetManagementModule.Reports;

namespace BudgetManagementModule.Services
{
    /// <summary>IE-BMM-2026-016 kabul kontrolleri (hafif, çalışma zamanı).</summary>
    public static class BudgetReportAcceptance
    {
        public static string VerifySeedIdempotent(int companyId, int userId)
        {
            string first = BudgetReportSeed.Ensure(companyId, userId);
            if (first != null && first.IndexOf("eksik", StringComparison.OrdinalIgnoreCase) >= 0)
                return first;
            string second = BudgetReportSeed.Ensure(companyId, userId);
            if (second != null)
                return "İkinci Ensure hata: " + second;
            return null;
        }

        public static string VerifyPersonnelBuckets(int companyId)
        {
            object n = BudgetDb.Scalar(@"
SELECT COUNT(1) FROM Erp_BudgetReportLine l WITH (NOLOCK)
INNER JOIN Erp_BudgetReport r WITH (NOLOCK) ON r.RecId=l.ReportId
WHERE r.CompanyId=@C AND r.ReportCode=N'ICMAL' AND l.LineCode IN (N'MAAS',N'YEMEK',N'SERVIS',N'IKRAMIYE',N'PER_DIGER')
  AND ISNULL(l.IncludeInTotal,1)=0 AND ISNULL(l.IsDeleted,0)=0", BudgetDb.Args("C", companyId));
            if (BudgetDb.Int(n) != 5)
                return "ICMAL personel kovaları (IncludeInTotal=0) eksik: " + n;
            return null;
        }

        public static string VerifyKapakNoFact(int companyId)
        {
            object n = BudgetDb.Scalar(@"
SELECT COUNT(1)
FROM Erp_BudgetReportSource s WITH (NOLOCK)
INNER JOIN Erp_BudgetReportLine l WITH (NOLOCK) ON l.RecId=s.LineId
INNER JOIN Erp_BudgetReport r WITH (NOLOCK) ON r.RecId=l.ReportId
WHERE r.CompanyId=@C AND r.ReportCode=N'KAPAK' AND s.SourceKind=N'Fact' AND ISNULL(s.IsDeleted,0)=0",
                BudgetDb.Args("C", companyId));
            if (BudgetDb.Int(n) != 0)
                return "KAPAK Fact kaynağı içermemeli.";
            return null;
        }

        /// <summary>Eski Bütçe Kapak raporu / Cover servisi derleme zamanında duruyor olmalı.</summary>
        public static bool CoverUntouched()
        {
            return typeof(BudgetCoverService) != null && typeof(BudgetCoverRpr) != null;
        }
    }
}
