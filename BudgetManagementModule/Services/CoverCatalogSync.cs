using System;
using System.Collections.Generic;
using System.Data;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kayıtlı kapak Bütçe Raporu'na bakıyor ve 50 katalog satırı duruyorsa yeniden yazılmaz.
    /// Şekil tutmuyorsa satır kodu aynı olan kaydın kimliği korunur. Katalog dışı satır kalkar.
    /// </summary>
    public static class CoverCatalogSync
    {
        public static string Ensure(int companyId, int userId)
        {
            if (companyId <= 0 || !BudgetReportSeed.TableExists())
                return null;
            int cover = Id(companyId, UsedReportSeed.CoverCode);
            int budget = Id(companyId, UsedReportSeed.BudgetCode);
            if (cover <= 0 || budget <= 0)
                return null;
            if (SourceId(companyId, cover) == budget && ShapeMatches(companyId, cover))
                return null;

            Dictionary<string, int> kept = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            DataTable lines = BudgetDb.Query("CoverLines", @"
SELECT RecId, LineCode
FROM Erp_BudgetReportLine WITH (NOLOCK)
WHERE CompanyId=@C AND ReportId=@R AND ISNULL(IsDeleted,0)=0
ORDER BY SortOrder, RecId", BudgetDb.Args("C", companyId, "R", cover));
            foreach (DataRow row in lines.Rows)
            {
                string code = BudgetDb.Str(row["LineCode"]);
                if (code.Length == 0 || kept.ContainsKey(code))
                    continue;
                kept[code] = BudgetDb.Int(row["RecId"]);
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Now DATETIME = GETDATE();");
            sb.AppendLine("DECLARE @LineId INT, @SrcId INT;");
            sb.Append("UPDATE Erp_BudgetReport SET SourceReportId=").Append(budget);
            sb.Append(", ReportName=N'").Append(Esc(UsedReportSeed.CoverName)).Append("', ReportLevel=3, UpdatedAt=@Now, UpdatedBy=@UserId");
            sb.Append(" WHERE CompanyId=@CompanyId AND RecId=").Append(cover).AppendLine(";");

            HashSet<string> catalog = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Spec spec in Lines)
            {
                catalog.Add(spec.Code);
                if (kept.TryGetValue(spec.Code, out int recId))
                {
                    sb.Append("UPDATE Erp_BudgetReportLine SET Label=N'").Append(Esc(spec.Label));
                    sb.Append("', SortOrder=").Append(spec.Sort);
                    sb.Append(", Section=N'").Append(Esc(spec.Section));
                    sb.Append("', LineKind=N'").Append(spec.Kind);
                    sb.Append("', ExpandMode=N'None', ValueKind=N'").Append(spec.Value);
                    sb.Append("', YearRule=N'Recompute', Role=N'").Append(Esc(spec.Role));
                    sb.Append("', IncludeInTotal=").Append(spec.Include ? 1 : 0);
                    sb.Append(", InUse=1, IsDeleted=0, UpdatedAt=@Now, UpdatedBy=@UserId WHERE CompanyId=@CompanyId AND RecId=").Append(recId).AppendLine(";");
                    sb.AppendLine("DELETE m FROM Erp_BudgetReportSourceMember m INNER JOIN Erp_BudgetReportSource s ON s.RecId=m.SourceId WHERE s.CompanyId=@CompanyId AND s.LineId=" + recId + ";");
                    sb.AppendLine("DELETE FROM Erp_BudgetReportSource WHERE CompanyId=@CompanyId AND LineId=" + recId + ";");
                    sb.Append("SET @LineId = ").Append(recId).AppendLine(";");
                }
                else
                {
                    sb.AppendLine("INSERT INTO Erp_BudgetReportLine (CompanyId, ReportId, LineCode, Label, SortOrder, Section, LineKind, ExpandMode, ValueKind, YearRule, Role, IncludeInTotal, InUse, InsertedAt, InsertedBy, IsDeleted)");
                    sb.Append("VALUES (@CompanyId, ").Append(cover).Append(", N'").Append(spec.Code).Append("', N'").Append(Esc(spec.Label));
                    sb.Append("', ").Append(spec.Sort).Append(", N'").Append(Esc(spec.Section)).Append("', N'").Append(spec.Kind);
                    sb.Append("', N'None', N'").Append(spec.Value).Append("', N'Recompute', N'").Append(Esc(spec.Role));
                    sb.Append("', ").Append(spec.Include ? 1 : 0).AppendLine(", 1, @Now, @UserId, 0);");
                    sb.AppendLine("SET @LineId = SCOPE_IDENTITY();");
                }
                WriteSources(sb, budget, spec);
            }

            foreach (KeyValuePair<string, int> extra in kept)
            {
                if (catalog.Contains(extra.Key))
                    continue;
                sb.Append("UPDATE Erp_BudgetReportLine SET IsDeleted=1, InUse=0, UpdatedAt=@Now, UpdatedBy=@UserId WHERE CompanyId=@CompanyId AND RecId=");
                sb.Append(extra.Value).AppendLine(";");
            }
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", companyId, "UserId", userId));
        }

        static void WriteSources(StringBuilder sb, int budgetId, Spec spec)
        {
            if (!string.IsNullOrEmpty(spec.Formula))
            {
                sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, Formula, InsertedAt, InsertedBy, IsDeleted)");
                sb.Append("VALUES (@CompanyId, @LineId, 10, 1, N'Formula', N'").Append(Esc(spec.Formula)).AppendLine("', @Now, @UserId, 0);");
                return;
            }
            if (spec.Pull == null)
                return;
            int order = 10;
            foreach (string code in spec.Pull)
            {
                sb.AppendLine("INSERT INTO Erp_BudgetReportSource (CompanyId, LineId, SortOrder, Sign, SourceKind, RefReportId, RefLineCode, InsertedAt, InsertedBy, IsDeleted)");
                sb.Append("VALUES (@CompanyId, @LineId, ").Append(order).Append(", 1, N'ReportLine', ").Append(budgetId);
                sb.Append(", N'").Append(code).AppendLine("', @Now, @UserId, 0);");
                order += 10;
            }
        }

        static bool ShapeMatches(int companyId, int coverId)
        {
            DataTable table = BudgetDb.Query("CoverShape", @"
SELECT LineCode
FROM Erp_BudgetReportLine WITH (NOLOCK)
WHERE CompanyId=@C AND ReportId=@R AND ISNULL(IsDeleted,0)=0
ORDER BY SortOrder, RecId", BudgetDb.Args("C", companyId, "R", coverId));
            if (table.Rows.Count != Lines.Length)
                return false;
            for (int i = 0; i < Lines.Length; i++)
            {
                if (!string.Equals(BudgetDb.Str(table.Rows[i]["LineCode"]), Lines[i].Code, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        static int Id(int companyId, string code)
        {
            object id = BudgetDb.Scalar(
                "SELECT TOP 1 RecId FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId=@C AND ReportCode=@Code AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Code", code));
            return BudgetDb.Int(id);
        }

        static int SourceId(int companyId, int reportId)
        {
            object id = BudgetDb.Scalar(
                "SELECT ISNULL(SourceReportId,0) FROM Erp_BudgetReport WITH (NOLOCK) WHERE CompanyId=@C AND RecId=@Id AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", companyId, "Id", reportId));
            return BudgetDb.Int(id);
        }

        static string Esc(string value) => (value ?? string.Empty).Replace("'", "''");

        static readonly string[] Diger =
        {
            "YEMEK_MAL", "SMM", "KAZAN_KIM", "SU_KIMYA", "TUZ", "ARITMA_KIM", "ARITMA_ELK", "SU_MAL", "KAZAN_ELK",
            "HABERLESME", "BURO", "MALZEME", "SIGORTA", "KIRALAMA", "SEYAHAT", "YIYECEK", "TEMSIL",
            "BILGI", "REKLAM", "CESITLI", "DISARIDA", "VERGI", "KKEG"
        };

        static readonly Spec[] Lines =
        {
            Pull(1, "TONAJ", "Aylık Yıkama KG", "Tonaj", "Detail", "Quantity", false, "Yok", "TONAJ"),
            Pull(2, "KUR", "KUR", "Kur", "Detail", "ForexRate", false, "Yok", "KUR"),
            Head(3, "GELIR_HDR", "GELİRLER", "Gelir"),
            Pull(4, "YIKAMA", "YIKAMA GELİRİ", "Gelir", "Detail", "Amount", true, "Yok", "YIKAMA"),
            Pull(5, "KURU", "KURU TEMİZLEME GELİRİ", "Gelir", "Detail", "Amount", true, "Yok", "KURU"),
            Pull(6, "DIS_CAMASIR", "DIŞ ÇAMAŞIRHANE GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "DIS_CAMASIR"),
            Pull(7, "TEKSTIL_KIRA", "TEKSTİL KİRALAMA GELİRİ", "Gelir", "Detail", "Amount", true, "Yok", "TEKSTIL_KIRA"),
            Pull(8, "NAKLIYE_GEL", "NAKLİYE GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "NAKLIYE_GEL"),
            Pull(9, "TEKSTIL_SATIS", "TEKSTİL SATIŞ GELİRİ", "Gelir", "Detail", "Amount", true, "Yok", "TEKSTIL_SATIS"),
            Pull(10, "OZEL", "ÖZEL YIKAMA GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "OZEL"),
            Pull(11, "DIGER_HIZMET", "DİĞER HİZMET GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "DIGER_HIZMET"),
            Pull(12, "YEMEK_SATIS", "YEMEK SATIŞ GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "YEMEK_SATIS"),
            Pull(13, "SOGUK_DEPO", "SOĞUK HAVA DEPO KİRA GEL.", "Gelir", "Detail", "Amount", true, "Yok", "SOGUK_DEPO"),
            Pull(14, "DIGER_SATIS", "DİĞER SATIŞ GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "DIGER_SATIS"),
            Pull(15, "PRIM", "PRİM GELİRLERİ", "Gelir", "Detail", "Amount", true, "Yok", "PRIM"),
            Pull(16, "DIGER_FAAL", "64+67 DİĞ.FAAL.OLAN GEL", "Gelir", "Detail", "Amount", true, "DigerFaaliyet", "DIGER_FAAL"),
            Head(17, "GAP17", "·", "Gider"),
            Pull(18, "GELIR_TOP", "GELİRLER TOPLAMI", "Gelir", "Total", "Amount", false, "Yok", "GELIR_TOP"),
            Formula(19, "BRUT_KG", "Brüt Gelir Kg", "Sonuc", "Formula", "PerKg", "TB.BRUT_KG"),
            Formula(20, "SATIS_KG", "Satış Fiyat Kg", "Sonuc", "Formula", "PerKg", "TB.SATIS_KG"),
            Formula(21, "NET_KG", "Net Gelir Kg (iade iskonto düşülmüş)", "Sonuc", "Formula", "PerKg", "TB.NET_KG"),
            Formula(22, "FX_GELIR", "Döviz Gelir", "Sonuc", "Formula", "Fx", "TB.FX_GELIR"),
            Head(23, "GIDER_HDR", "GİDERLER", "Gider"),
            Pull(24, "HIZMET", "Hizmet Maliyeti", "Gider", "Detail", "Amount", false, "Yok", "HIZMET"),
            Pull(25, "PAZARLAMA", "Pazarlama Satış ve Dağ.Gid.", "Gider", "Detail", "Amount", false, "Yok", "PAZARLAMA"),
            Pull(26, "YONETIM", "Yönetim Giderleri", "Gider", "Detail", "Amount", false, "Yok", "YONETIM"),
            Pull(27, "FINANS_780", "Finansman Giderleri", "Gider", "Detail", "Amount", false, "Yok", "FINANS_780"),
            Pull(28, "ISKONTO_IADE", "Satış İskontoları-iade", "Gider", "Detail", "Amount", true, "Yok", "IADE", "ISKONTO"),
            Formula(29, "GIDER_ARA", "GİDER TOPLAM", "Gider", "Total", "Amount", "HIZMET+PAZARLAMA+YONETIM+FINANS_780+ISKONTO_IADE"),
            Pull(30, "DETERJAN", "Deterjan Giderleri", "Gider", "Detail", "Amount", true, "Yok", "YIKAMA_DET", "KURU_DET"),
            Pull(31, "AMBALAJ", "Ambalaj Naylon Askı Band Giderleri", "Gider", "Detail", "Amount", true, "Yok", "AMBALAJ"),
            Pull(32, "SU_ATIK", "Su Atık Su Giderleri", "Gider", "Detail", "Amount", true, "Yok", "SU", "ATIK_SU"),
            Pull(33, "PERSONEL", "Personel Giderleri", "Gider", "Detail", "Amount", true, "Yok", "MAAS", "YEMEK_GID", "SERVIS", "IKRAMIYE", "PER_DIGER"),
            Pull(34, "ELEKTRIK", "Elektrik Giderleri", "Gider", "Detail", "Amount", true, "Yok", "ELEKTRIK"),
            Pull(35, "GAZ", "Gaz Giderleri", "Gider", "Detail", "Amount", true, "Yok", "GAZ"),
            Pull(36, "ARAC_LOJISTIK", "Araç-Lojistik Gid", "Gider", "Detail", "Amount", true, "Yok", "NAKLIYE", "ARAC"),
            Pull(37, "BAKIM", "Bakım Onarım Giderleri", "Gider", "Detail", "Amount", true, "Yok", "BAKIM"),
            Pull(38, "DIGER", "Diğer Giderler", "Gider", "Detail", "Amount", true, "Yok", Diger),
            Pull(39, "AMORTISMAN", "Amortisman", "Gider", "Detail", "Amount", true, "Amortisman", "AMORTISMAN"),
            Pull(40, "FINANS", "Finansman Giderleri", "Gider", "Detail", "Amount", true, "Finansman", "FINANS"),
            Pull(41, "KUR_FARK", "Kur Farkı", "Gider", "Detail", "Amount", true, "Finansman", "KUR_FARK"),
            Pull(42, "GIDER_TOP", "GİDERLER TOPLAMI", "Gider", "Total", "Amount", false, "Yok", "GIDER_TOP"),
            Formula(43, "GIDER_KG", "Kg Başına Genel Maliyet", "Sonuc", "Formula", "PerKg", "TB.GIDER_KG"),
            Formula(44, "AMORT_HARIC_KG", "Amortisman Hariç Kg Mal.", "Sonuc", "Formula", "PerKg", "TB.AMORT_HARIC_KG"),
            Formula(45, "EBITDA_KG", "E Bitda Kg Maliyet", "Sonuc", "Formula", "PerKg", "TB.EBITDA_KG"),
            Formula(46, "KAR", "KAR/ZARAR", "Sonuc", "Formula", "Amount", "TB.KAR"),
            Formula(47, "KAR_AMORT", "Amor. Hariç Kar-Zarar", "Sonuc", "Formula", "Amount", "TB.KAR_AMORT"),
            Formula(48, "EBITDA", "E Bitda", "Sonuc", "Formula", "Amount", "TB.EBITDA"),
            Formula(49, "EBITDA_EUR", "E Bitda €", "Sonuc", "Formula", "Fx", "TB.EBITDA_EUR"),
            Formula(50, "EBITDA_PCT", "E Bitda %", "Sonuc", "Formula", "Rate", "TB.EBITDA_PCT")
        };

        static Spec Pull(int sort, string code, string label, string section, string kind, string value, bool include, string role, params string[] lines) =>
            new Spec { Sort = sort, Code = code, Label = label, Section = section, Kind = kind, Value = value, Include = include, Role = role, Pull = lines };

        static Spec Head(int sort, string code, string label, string section) =>
            new Spec { Sort = sort, Code = code, Label = label, Section = section, Kind = "Header", Value = "Amount", Role = "Yok" };

        static Spec Formula(int sort, string code, string label, string section, string kind, string value, string formula) =>
            new Spec { Sort = sort, Code = code, Label = label, Section = section, Kind = kind, Value = value, Role = "Yok", Formula = formula };

        sealed class Spec
        {
            public int Sort;
            public string Code;
            public string Label;
            public string Section;
            public string Kind;
            public string Value;
            public string Role;
            public bool Include;
            public string Formula;
            public string[] Pull;
        }
    }
}
