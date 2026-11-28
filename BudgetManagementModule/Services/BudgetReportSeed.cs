using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// GENEL / ICMAL / KAPAK tohumu.
    /// GENEL: Özgörkey gelir-gider Excel yapısı (tonaj, kur, gelir kalemleri, kg, gider grupları, KAR/EBITDA formülleri).
    /// </summary>
    public static class BudgetReportSeed
    {
        static readonly (string Code, string Label, string Group, string Role)[] GenelIncome =
        {
            ("YIKAMA", "YIKAMA GELİRİ", "GL01", CoverRoles.Yok),
            ("KURU", "KURU TEMİZLEME GELİRİ", "GL02", CoverRoles.Yok),
            ("DIS_CAMASIR", "DIŞ ÇAMAŞIRHANE GELİRLERİ", "GL03", CoverRoles.Yok),
            ("TEKSTIL_KIRA", "TEKSTİL KİRALAMA GELİRİ", "GL04", CoverRoles.Yok),
            ("NAKLIYE", "NAKLİYE GELİRLERİ", "GL05", CoverRoles.Yok),
            ("TEKSTIL_SATIS", "TEKSTİL SATIŞ GELİRİ", "GL06", CoverRoles.Yok),
            ("OZEL", "ÖZEL YIKAMA GELİRLERİ", "GL07", CoverRoles.Yok),
            ("DIGER_HIZMET", "DİĞER HİZMET GELİRLERİ", "GL08", CoverRoles.Yok),
            ("YEMEK_SATIS", "YEMEK SATIŞ GELİRLERİ", "GL09", CoverRoles.Yok),
            ("SOGUK_DEPO", "SOĞUK HAVA DEPO KİRA GEL.", "GL10", CoverRoles.Yok),
            ("DIGER_SATIS", "DİĞER SATIŞ GELİRLERİ", "GL11", CoverRoles.Yok),
            ("PRIM", "PRİM GELİRLERİ", "GL12", CoverRoles.Yok),
            ("DIGER_FAAL", "64-67 DİĞ.FAAL. OLAN GEL", "GL13", CoverRoles.DigerFaaliyet)
        };

        public static bool TableExists()
        {
            object o = BudgetDb.Scalar("SELECT CASE WHEN OBJECT_ID(N'Erp_BudgetReport', N'U') IS NULL THEN 0 ELSE 1 END");
            return BudgetDb.Int(o) == 1;
        }

        public static string MissingTableMessage()
        {
            return SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; bütçe rapor tanım tabloları (Erp_BudgetReport) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı.");
        }

        public static string Ensure(int companyId, int userId)
        {
            if (companyId <= 0)
                return null;
            if (!TableExists())
                return MissingTableMessage();

            int genel = ActiveId(companyId, BudgetReportCodes.Genel);
            int icmal = ActiveId(companyId, BudgetReportCodes.Icmal);
            int kapak = ActiveId(companyId, BudgetReportCodes.Kapak);
            if (genel > 0 && icmal > 0 && kapak > 0)
                return null;

            bool genelBlocked = genel <= 0 && AnyId(companyId, BudgetReportCodes.Genel) > 0;
            bool icmalBlocked = icmal <= 0 && AnyId(companyId, BudgetReportCodes.Icmal) > 0;
            bool kapakBlocked = kapak <= 0 && AnyId(companyId, BudgetReportCodes.Kapak) > 0;
            if ((genel > 0 || genelBlocked) && (icmal > 0 || icmalBlocked) && (kapak > 0 || kapakBlocked))
                return null;

            return SeedMissing(companyId, userId, genel, icmal, kapak, genelBlocked, icmalBlocked, kapakBlocked);
        }

        static int ActiveId(int companyId, string code)
        {
            object id = BudgetDb.Scalar(
                "SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId = @C AND ReportCode = @Code AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Code", code));
            return BudgetDb.Int(id);
        }

        static int AnyId(int companyId, string code)
        {
            object id = BudgetDb.Scalar(
                "SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId = @C AND ReportCode = @Code",
                BudgetDb.Args("C", companyId, "Code", code));
            return BudgetDb.Int(id);
        }

        static string SeedMissing(
            int companyId, int userId,
            int genel, int icmal, int kapak,
            bool genelBlocked, bool icmalBlocked, bool kapakBlocked)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Now DATETIME = GETDATE();");
            sb.AppendLine("DECLARE @GenelId INT, @IcmalId INT, @KapakId INT;");
            sb.AppendLine("DECLARE @LineId INT, @SrcId INT;");

            if (genel > 0)
                sb.Append("SET @GenelId = ").Append(genel).AppendLine(";");
            else if (!genelBlocked)
            {
                AppendReport(sb, "@GenelId", BudgetReportCodes.Genel, "Genel Gelir Gider Bütçe Raporu", BudgetReportLevels.Genel, null, true, true, false, 10);
                AppendGenel(sb, companyId);
            }

            bool genelReady = genel > 0 || !genelBlocked;
            if (icmal > 0)
                sb.Append("SET @IcmalId = ").Append(icmal).AppendLine(";");
            else if (!icmalBlocked && genelReady)
            {
                AppendReport(sb, "@IcmalId", BudgetReportCodes.Icmal, "Bütçe İcmal Raporu", BudgetReportLevels.Icmal, "@GenelId", false, false, false, 20);
                AppendIcmal(sb);
            }

            bool icmalReady = icmal > 0 || (!icmalBlocked && genelReady);
            if (kapak <= 0 && !kapakBlocked && icmalReady)
            {
                AppendReport(sb, "@KapakId", BudgetReportCodes.Kapak, "Bütçe Kapak Sunum Raporu", BudgetReportLevels.Kapak, "@IcmalId", false, false, false, 30);
                AppendKapak(sb);
            }

            if (sb.ToString().IndexOf("INSERT INTO", StringComparison.Ordinal) < 0)
                return null;
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", companyId, "UserId", userId));
        }

        /// <summary>Mevcut GENEL/ICMAL/KAPAK tanımlarını soft-delete edip Excel yapılı varsayılanı yeniden yazar.</summary>
        public static string Reset(int companyId, int userId)
        {
            if (companyId <= 0)
                return SLanguage.GetString("Şirket seçili değil.");
            if (!TableExists())
                return MissingTableMessage();

            string err = SoftDeleteCompanyReports(companyId, userId);
            if (err != null)
                return err;
            return SeedAll(companyId, userId);
        }

        static string SoftDeleteCompanyReports(int companyId, int userId)
        {
            return BudgetDb.Execute(@"
UPDATE m SET IsDeleted=1, DeletedAt=GETDATE(), DeletedBy=@U
FROM Erp_BudgetReportSourceMember m
INNER JOIN Erp_BudgetReportSource s ON s.RecId = m.SourceId
INNER JOIN Erp_BudgetReportLine l ON l.RecId = s.LineId
INNER JOIN Erp_BudgetReport r ON r.RecId = l.ReportId
WHERE r.CompanyId=@C AND ISNULL(m.IsDeleted,0)=0;

UPDATE s SET IsDeleted=1, DeletedAt=GETDATE(), DeletedBy=@U
FROM Erp_BudgetReportSource s
INNER JOIN Erp_BudgetReportLine l ON l.RecId = s.LineId
INNER JOIN Erp_BudgetReport r ON r.RecId = l.ReportId
WHERE r.CompanyId=@C AND ISNULL(s.IsDeleted,0)=0;

UPDATE l SET IsDeleted=1, DeletedAt=GETDATE(), DeletedBy=@U
FROM Erp_BudgetReportLine l
INNER JOIN Erp_BudgetReport r ON r.RecId = l.ReportId
WHERE r.CompanyId=@C AND ISNULL(l.IsDeleted,0)=0;

UPDATE Erp_BudgetReport SET IsDeleted=1, DeletedAt=GETDATE(), DeletedBy=@U
WHERE CompanyId=@C AND ISNULL(IsDeleted,0)=0;",
                BudgetDb.Args("C", companyId, "U", userId));
        }

        static string SeedAll(int companyId, int userId)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Now DATETIME = GETDATE();");
            sb.AppendLine("DECLARE @GenelId INT, @IcmalId INT, @KapakId INT;");
            sb.AppendLine("DECLARE @LineId INT, @SrcId INT;");

            AppendReport(sb, "@GenelId", BudgetReportCodes.Genel, "Genel Gelir Gider Bütçe Raporu", BudgetReportLevels.Genel, null, true, true, false, 10);
            AppendReport(sb, "@IcmalId", BudgetReportCodes.Icmal, "Bütçe İcmal Raporu", BudgetReportLevels.Icmal, "@GenelId", false, false, false, 20);
            AppendReport(sb, "@KapakId", BudgetReportCodes.Kapak, "Bütçe Kapak Sunum Raporu", BudgetReportLevels.Kapak, "@IcmalId", false, false, false, 30);

            AppendGenel(sb, companyId);
            AppendIcmal(sb);
            AppendKapak(sb);

            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", companyId, "UserId", userId));
        }

        static void AppendGenel(StringBuilder sb, int companyId)
        {
            int sort = 0;
            int Next() { sort += 10; return sort; }

            AppendLine(sb, "@GenelId", "TONAJ", "Aylık Yıkama KG", BudgetReportSections.Tonaj, Next(),
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Quantity,
                BudgetReportYearRules.Sum, BudgetReportMarkers.Hizmet, CoverRoles.Yok, true);
            AppendFact(sb, BudgetManagementConsts.SalesBudgetType, null, BudgetReportMeasures.Quantity, null, null);

            AppendLine(sb, "@GenelId", "KUR", "KUR", BudgetReportSections.Kur, Next(),
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.ForexRate,
                BudgetReportYearRules.AverageNonZero, BudgetReportMarkers.Doviz, CoverRoles.Yok, true);
            AppendFact(sb, BudgetManagementConsts.ForexBudgetType, null, BudgetReportMeasures.ForexRate, null, null);
            AppendMember(sb, BudgetReportMemberKinds.Forex, "EUR");

            AppendLine(sb, "@GenelId", "GELIR_HDR", "GELİRLER", BudgetReportSections.Gelir, Next(),
                BudgetReportLineKinds.Header, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, false);

            foreach ((string code, string label, string group, string role) in GenelIncome)
            {
                AppendLine(sb, "@GenelId", code, label, BudgetReportSections.Gelir, Next(),
                    BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                    BudgetReportYearRules.Sum, BudgetReportMarkers.Gelir, role, true);
                AppendFact(sb, BudgetManagementConsts.GLAccountBudgetType, BudgetManagementConsts.CDTypeIncome,
                    BudgetReportMeasures.Amount, "6", null);
                AppendMember(sb, BudgetReportMemberKinds.MainGroup, group);
            }

            AppendLine(sb, "@GenelId", "GELIR_TOP", "GELİRLER TOPLAMI", BudgetReportSections.Gelir, Next(),
                BudgetReportLineKinds.Total, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, true);
            AppendFormula(sb, "GELIR");

            AppendLine(sb, "@GenelId", "BRUT_KG", "Brüt Gelir Kg", BudgetReportSections.Gelir, Next(),
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.PerKg,
                BudgetReportYearRules.Recompute, null, CoverRoles.Yok, false);
            AppendFormula(sb, "DIV(GELIR, TONAJ)");

            AppendLine(sb, "@GenelId", "SATIS_KG", "Satış Fiyat Kg", BudgetReportSections.Gelir, Next(),
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.PerKg,
                BudgetReportYearRules.Recompute, null, CoverRoles.Yok, false);
            AppendFormula(sb, "DIV(GELIR - DIGER, TONAJ)");

            AppendLine(sb, "@GenelId", "FX_GELIR", "Döviz Gelir", BudgetReportSections.Gelir, Next(),
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.Fx,
                BudgetReportYearRules.Recompute, null, CoverRoles.Yok, false);
            AppendFormula(sb, "DIV(SATIS_KG, KUR)");

            AppendLine(sb, "@GenelId", "GIDER_HDR", "GİDERLER", BudgetReportSections.Gider, Next(),
                BudgetReportLineKinds.Header, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, false);

            foreach (GroupInfo group in LoadExpenseGroups(companyId))
            {
                string role = RoleForExpense(group.Code, group.Name);
                string lineCode = "G" + SanitizeCode(group.Code);
                AppendLine(sb, "@GenelId", lineCode, group.Name, BudgetReportSections.Gider, Next(),
                    BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                    BudgetReportYearRules.Sum, BudgetReportMarkers.MasrafYeri, role, true);
                bool incomeSide = role == CoverRoles.Iade || role == CoverRoles.Iskonto;
                AppendFact(sb, BudgetManagementConsts.GLAccountBudgetType,
                    incomeSide ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense,
                    BudgetReportMeasures.Amount, incomeSide ? "6" : "7", null);
                AppendMember(sb, BudgetReportMemberKinds.MainGroup, group.Code);
            }

            AppendLine(sb, "@GenelId", "ANT_HIZMET", "ANT-HİZMET MALİYET TOPLAMI", BudgetReportSections.Gider, Next(),
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, BudgetReportMarkers.MasrafYeri, CoverRoles.Yok, true);
            AppendFact(sb, BudgetManagementConsts.GLAccountBudgetType, BudgetManagementConsts.CDTypeExpense,
                BudgetReportMeasures.Amount, "740", null);

            AppendLine(sb, "@GenelId", "GIDER_TOP", "GİDERLER TOPLAMI", BudgetReportSections.Gider, Next(),
                BudgetReportLineKinds.Total, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, true);
            AppendFormula(sb, "GIDER");

            AppendLine(sb, "@GenelId", "GIDER_KG", "Kg Başına Genel Maliyet", BudgetReportSections.Sonuc, Next(),
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.PerKg,
                BudgetReportYearRules.Recompute, null, CoverRoles.Yok, false);
            AppendFormula(sb, "DIV(GIDER, TONAJ)");

            AppendLine(sb, "@GenelId", "KAR", "KAR/ZARAR", BudgetReportSections.Sonuc, Next(),
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, false);
            AppendFormula(sb, "GELIR - GIDER");

            AppendLine(sb, "@GenelId", "KAR_AMORT", "Amor. Hariç Kar-Zarar", BudgetReportSections.Sonuc, Next(),
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, false);
            AppendFormula(sb, "KAR + AMORT");

            AppendLine(sb, "@GenelId", "EBITDA", "E Bitda", BudgetReportSections.Sonuc, Next(),
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, false);
            AppendFormula(sb, "KAR + AMORT + FINANS");

            AppendLine(sb, "@GenelId", "EBITDA_PCT", "E Bitda %", BudgetReportSections.Sonuc, Next(),
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.Rate,
                BudgetReportYearRules.Recompute, null, CoverRoles.Yok, false);
            AppendFormula(sb, "PCT(EBITDA, GELIR - DIGER)");

            // ICMAL personel kovaları için hesap+masraf açılımlı gizli satır (toplama girmez)
            AppendLine(sb, "@GenelId", "GIDER_DET", "Gider (hesap/masraf detay)", BudgetReportSections.Sonuc, Next(),
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.ByAccountAndCost, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, BudgetReportMarkers.MasrafYeri, CoverRoles.Yok, false);
            AppendFact(sb, BudgetManagementConsts.GLAccountBudgetType, BudgetManagementConsts.CDTypeExpense,
                BudgetReportMeasures.Amount, "7", null);
        }

        static void AppendIcmal(StringBuilder sb)
        {
            AppendLine(sb, "@IcmalId", "AYLIK_TONAJ", "Aylık Yıkama KG", BudgetReportSections.Tonaj, 10,
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Quantity,
                BudgetReportYearRules.Sum, BudgetReportMarkers.Hizmet, CoverRoles.Yok, true);
            AppendReportLine(sb, "@GenelId", "TONAJ");

            AppendLine(sb, "@IcmalId", "GELIR", "Gelir", BudgetReportSections.Gelir, 20,
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, BudgetReportMarkers.Gelir, CoverRoles.Yok, true);
            AppendReportLine(sb, "@GenelId", "GELIR_TOP");

            AppendLine(sb, "@IcmalId", "GIDER_ANA", "Gider Ana Grup", BudgetReportSections.Gider, 40,
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.ByMainGroup, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, BudgetReportMarkers.MasrafYeri, CoverRoles.Yok, true);
            AppendReportLine(sb, "@GenelId", "GIDER_DET");

            AppendPersonnelBucket(sb, "MAAS", "Maaş (Maaş, mesai, vergi)", 50, "101", "103", "105");
            AppendPersonnelBucket(sb, "YEMEK", "Yemek Giderleri", 60, "112");
            AppendPersonnelBucket(sb, "SERVIS", "Servis/Ulaşım Giderleri", 70, "110", "111");
            AppendPersonnelBucket(sb, "IKRAMIYE", "İkramiye ve Primler", 80, "102");
            AppendPersonnelBucket(sb, "PER_DIGER", "Personel Diğer Giderleri", 90,
                "104", "106", "107", "108", "109", "113", "114", "115", "116", "117", "118");

            AppendLine(sb, "@IcmalId", "GIDER_TOP", "Gider Toplamı", BudgetReportSections.Gider, 100,
                BudgetReportLineKinds.Total, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, true);
            AppendReportLine(sb, "@GenelId", "GIDER_TOP");

            AppendLine(sb, "@IcmalId", "KAR", "KAR/ZARAR", BudgetReportSections.Sonuc, 110,
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, false);
            AppendFormula(sb, "GELIR - GIDER_TOP");
        }

        static void AppendKapak(StringBuilder sb)
        {
            AppendLine(sb, "@KapakId", "TONAJ", "Aylık Yıkama KG", BudgetReportSections.Tonaj, 10,
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Quantity,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, true);
            AppendReportLine(sb, "@IcmalId", "AYLIK_TONAJ");

            AppendLine(sb, "@KapakId", "GELIR", "Gelir", BudgetReportSections.Gelir, 20,
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, true);
            AppendReportLine(sb, "@IcmalId", "GELIR");

            AppendLine(sb, "@KapakId", "GIDER", "Gider", BudgetReportSections.Gider, 30,
                BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Sum, null, CoverRoles.Yok, true);
            AppendReportLine(sb, "@IcmalId", "GIDER_TOP");

            AppendLine(sb, "@KapakId", "KAR", "Kar", BudgetReportSections.Sonuc, 40,
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.Amount,
                BudgetReportYearRules.Recompute, null, CoverRoles.Yok, true);
            AppendFormula(sb, "GELIR-GIDER");

            AppendLine(sb, "@KapakId", "BRUT_KG", "Brüt Kg", BudgetReportSections.Sonuc, 50,
                BudgetReportLineKinds.Formula, BudgetReportExpandModes.None, BudgetReportValueKinds.PerKg,
                BudgetReportYearRules.Recompute, null, CoverRoles.Yok, true);
            AppendFormula(sb, "DIV(GELIR, TONAJ)");
        }

        static string RoleForExpense(string code, string name)
        {
            if (code.Equals("GD01", StringComparison.OrdinalIgnoreCase))
                return CoverRoles.Iade;
            if (code.Equals("GD02", StringComparison.OrdinalIgnoreCase))
                return CoverRoles.Iskonto;
            if (code.Equals(BudgetManagementConsts.AmortizationGroupCode, StringComparison.OrdinalIgnoreCase)
                || code.Equals("GC32", StringComparison.OrdinalIgnoreCase)
                || (name ?? string.Empty).IndexOf("AMORT", StringComparison.OrdinalIgnoreCase) >= 0)
                return CoverRoles.Amortisman;
            string upper = (name ?? string.Empty).ToUpper(BudgetManagementConsts.Turkish);
            if (upper.Contains("FİNANSMAN") || upper.Contains("FINANSMAN") || upper.Contains("KUR FARK"))
                return CoverRoles.Finansman;
            return CoverRoles.Yok;
        }

        static string SanitizeCode(string code)
        {
            return (code ?? string.Empty).Replace("Ç", "C").Replace("ç", "c").Replace(" ", "_");
        }

        sealed class GroupInfo
        {
            public string Code;
            public string Name;
        }

        static List<GroupInfo> LoadExpenseGroups(int companyId)
        {
            DataTable table = BudgetDb.Query("RptSeedExpGrp", @"
SELECT ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, ExpenseOrderNo
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
ORDER BY BudgetGroupCode, RecId", BudgetDb.Args("CompanyId", companyId));

            return table.Rows.Cast<DataRow>()
                .Select(r => new GroupInfo
                {
                    Code = BudgetDb.Str(r["Code"]).Trim(),
                    Name = BudgetDb.Str(r["Name"]).Trim()
                })
                .Where(g => g.Code.Length > 0)
                .Where(g => (Starts(g.Code, "GD") || Starts(g.Code, "GÇ") || Starts(g.Code, "GC"))
                    && !g.Code.Equals("GD04", StringComparison.OrdinalIgnoreCase)
                    && !g.Code.Equals("GD06", StringComparison.OrdinalIgnoreCase))
                .OrderBy(g => Starts(g.Code, "GD") ? 0 : 1)
                .ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static bool Starts(string code, string prefix)
        {
            return (code ?? string.Empty).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        static void AppendReport(StringBuilder sb, string idVar, string code, string name, byte level, string sourceVar,
            bool showAccount, bool showCostCenter, bool groupBy, int sort)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReport (CompanyId, ReportCode, ReportName, ReportLevel, SourceReportId, ShowAccount, ShowCostCenter, GroupByReportCard, SortOrder, InUse, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, N'").Append(code).Append("', N'").Append(Esc(name)).Append("', ").Append(level).Append(", ");
            sb.Append(sourceVar ?? "NULL").Append(", ").Append(showAccount ? 1 : 0).Append(", ").Append(showCostCenter ? 1 : 0).Append(", ");
            sb.Append(groupBy ? 1 : 0).Append(", ").Append(sort).Append(", 1, @Now, @UserId, 0);");
            sb.AppendLine();
            sb.Append("SET ").Append(idVar).AppendLine(" = SCOPE_IDENTITY();");
        }

        static void AppendLine(StringBuilder sb, string reportVar, string code, string label, string section, int sort,
            string lineKind, string expand, string valueKind, string yearRule, string marker, string role, bool includeInTotal)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportLine (CompanyId, ReportId, LineCode, Label, SortOrder, Section, LineKind, ExpandMode, ValueKind, YearRule, Role, Marker, IncludeInTotal, InUse, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, ").Append(reportVar).Append(", N'").Append(code).Append("', N'").Append(Esc(label)).Append("', ").Append(sort);
            sb.Append(", N'").Append(section).Append("', N'").Append(lineKind).Append("', N'").Append(expand).Append("', N'").Append(valueKind);
            sb.Append("', N'").Append(yearRule).Append("', N'").Append(Esc(role ?? CoverRoles.Yok)).Append("', ");
            if (string.IsNullOrEmpty(marker))
                sb.Append("NULL");
            else
                sb.Append("N'").Append(marker).Append("'");
            sb.Append(", ").Append(includeInTotal ? 1 : 0).Append(", 1, @Now, @UserId, 0);");
            sb.AppendLine();
            sb.AppendLine("SET @LineId = SCOPE_IDENTITY();");
        }

        static void AppendFact(StringBuilder sb, short budgetType, byte? cdType, string measure, string prefix, byte? accountSide)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, BudgetType, CdType, Measure, AccountPrefix, AccountSide, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @LineId, 10, 1, N'Fact', ").Append(budgetType).Append(", ");
            sb.Append(cdType.HasValue ? cdType.Value.ToString() : "NULL").Append(", N'").Append(measure).Append("', ");
            if (string.IsNullOrEmpty(prefix))
                sb.Append("NULL");
            else
                sb.Append("N'").Append(prefix).Append("'");
            sb.Append(", ").Append(accountSide.HasValue ? accountSide.Value.ToString() : "NULL");
            sb.AppendLine(", @Now, @UserId, 0);");
            sb.AppendLine("SET @SrcId = SCOPE_IDENTITY();");
        }

        static void AppendReportLine(StringBuilder sb, string refReportVar, string refLineCode)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, RefReportId, RefLineCode, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @LineId, 10, 1, N'ReportLine', ").Append(refReportVar);
            sb.Append(", N'").Append(refLineCode).AppendLine("', @Now, @UserId, 0);");
            sb.AppendLine("SET @SrcId = SCOPE_IDENTITY();");
        }

        static void AppendFormula(StringBuilder sb, string formula)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, Formula, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @LineId, 10, 1, N'Formula', N'").Append(Esc(formula)).AppendLine("', @Now, @UserId, 0);");
            sb.AppendLine("SET @SrcId = SCOPE_IDENTITY();");
        }

        static void AppendMember(StringBuilder sb, string kind, string code)
        {
            sb.AppendLine("INSERT INTO Erp_BudgetReportSourceMember (CompanyId, SourceId, MemberKind, MemberCode, SortOrder, InsertedAt, InsertedBy, IsDeleted)");
            sb.Append("VALUES (@CompanyId, @SrcId, N'").Append(kind).Append("', N'").Append(Esc(code)).AppendLine("', 10, @Now, @UserId, 0);");
        }

        static void AppendPersonnelBucket(StringBuilder sb, string code, string label, int sort, params string[] costCenters)
        {
            AppendLine(sb, "@IcmalId", code, label, BudgetReportSections.Gider, sort, BudgetReportLineKinds.Detail,
                BudgetReportExpandModes.None, BudgetReportValueKinds.Amount, BudgetReportYearRules.Sum,
                BudgetReportMarkers.MasrafYeri, CoverRoles.Yok, false);
            AppendReportLine(sb, "@GenelId", "GIDER_DET");
            foreach (string cc in costCenters)
                AppendMember(sb, BudgetReportMemberKinds.CostCenter, cc);
        }

        static string Esc(string s) => (s ?? string.Empty).Replace("'", "''");

        public sealed class GenelLineContract
        {
            public string Code { get; set; }
            public string Kind { get; set; }
            public string Expand { get; set; }
            public bool IncludeInTotal { get; set; }
        }

        public static IReadOnlyList<GenelLineContract> FixedGenelContract()
        {
            return new[]
            {
                Line("GIDER", BudgetReportLineKinds.Internal, BudgetReportExpandModes.ByCostCenter, true),
                Line("H740", BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, true),
                Line("H760", BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, true),
                Line("H770", BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, true),
                Line("H780", BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, true),
                Line("DIGER", BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, false),
                Line("GELIR_BORC", BudgetReportLineKinds.Detail, BudgetReportExpandModes.None, true)
            };
        }

        static GenelLineContract Line(string code, string kind, string expand, bool includeInTotal)
        {
            return new GenelLineContract
            {
                Code = code,
                Kind = kind,
                Expand = expand,
                IncludeInTotal = includeInTotal
            };
        }
    }
}
