using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.ModuleBase;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Rapor satırının zemin ve yazı rengi. Renk Erp_Parameter grup 3035, PrmId 101-117 kaydındadır.
    /// 112-115 grafik bar rengi, 116-117 ay sütunu zemini. Zemin barın rengidir.
    /// Boş şirket satırı öndeğerdir. Dolu şirket satırı onun önüne geçer.
    /// </summary>
    public static class ReportSectionPaint
    {
        public const int GroupId = (int)Modules.ExternalModule37;

        public sealed class Section
        {
            public int ParameterId;
            public string Key;
            public string Title;
            public string Back;
            public string Fore;
            public bool Bold;
        }

        public static readonly Section[] Catalog =
        {
            new Section { ParameterId = 101, Key = "YIKAMA", Title = "Yıkama KG", Back = "#FEF3C7", Fore = "#78350F", Bold = true },
            new Section { ParameterId = 102, Key = "DOVIZ", Title = "Döviz", Back = "#E0E7FF", Fore = "#312E81", Bold = true },
            new Section { ParameterId = 103, Key = "GL_TOPLAM", Title = "Gelirler (GL) Toplam", Back = "#BFDBFE", Fore = "#1E3A8A", Bold = true },
            new Section { ParameterId = 104, Key = "GL_SATIR", Title = "Gelirler Satır (GL)", Back = "#EFF6FF", Fore = "#1E40AF", Bold = false },
            new Section { ParameterId = 105, Key = "GD_TOPLAM", Title = "Giderler (GD) Toplam", Back = "#FDE68A", Fore = "#92400E", Bold = true },
            new Section { ParameterId = 106, Key = "GD_SATIR", Title = "Giderler (GD) Satır", Back = "#FFFBEB", Fore = "#92400E", Bold = false },
            new Section { ParameterId = 107, Key = "GIDER_TOPLAM", Title = "Giderler Toplam", Back = "#FDBA74", Fore = "#7C2D12", Bold = true },
            new Section { ParameterId = 108, Key = "BUTCE_GRUP", Title = "Giderler (Bütçe Grup)", Back = "#86EFAC", Fore = "#14532D", Bold = true },
            new Section { ParameterId = 109, Key = "MASRAF", Title = "Giderler (Masraf Yeri)", Back = "#DCFCE7", Fore = "#166534", Bold = false },
            new Section { ParameterId = 110, Key = "HESAP", Title = "Giderler (Hesap)", Back = "#F0FDF4", Fore = "#14532D", Bold = false },
            new Section { ParameterId = 111, Key = "ALT", Title = "Alt Toplamlar", Back = "#F5D0FE", Fore = "#701A75", Bold = true },
            new Section { ParameterId = 112, Key = "CHART_BUDGET", Title = "Grafik Seçili Yıl Bütçe", Back = "#1D4ED8", Fore = "#1D4ED8", Bold = true },
            new Section { ParameterId = 113, Key = "CHART_REEL", Title = "Grafik Seçili Yıl Reel", Back = "#15803D", Fore = "#15803D", Bold = true },
            new Section { ParameterId = 114, Key = "CHART_CMP_BUDGET", Title = "Grafik Karşılaştırma Bütçe", Back = "#6D28D9", Fore = "#6D28D9", Bold = true },
            new Section { ParameterId = 115, Key = "CHART_CMP_REEL", Title = "Grafik Karşılaştırma Reel", Back = "#64748B", Fore = "#64748B", Bold = true },
            new Section { ParameterId = 116, Key = "CHART_MONTH_A", Title = "Grafik Ay Zemini Tek", Back = "#DBEAFE", Fore = "#1E3A8A", Bold = false },
            new Section { ParameterId = 117, Key = "CHART_MONTH_B", Title = "Grafik Ay Zemini Çift", Back = "#DCFCE7", Fore = "#14532D", Bold = false }
        };

        static bool _seeded;
        static int _cacheCompany = int.MinValue;
        static List<Section> _cache;

        public static Section Find(string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;
            for (int i = 0; i < Catalog.Length; i++)
            {
                if (string.Equals(Catalog[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return Catalog[i];
            }
            return null;
        }

        /// <summary>Boş şirket satırı yoksa bir kez yazar. Duran satırı değiştirmez. Yazılamazsa hata metnini döner.</summary>
        public static string EnsureDefaults()
        {
            if (_seeded)
                return null;
            foreach (Section section in Catalog)
            {
                string error = BudgetDb.Execute(@"
IF NOT EXISTS (
    SELECT 1 FROM Erp_Parameter WITH (NOLOCK)
    WHERE PrmGroup = @Group AND PrmId = @Id AND CompanyId IS NULL AND WorkplaceId IS NULL AND ISNULL(IsDeleted, 0) = 0)
INSERT INTO Erp_Parameter (PrmGroup, PrmId, CompanyId, WorkplaceId, PrmValue, Explanation, IsDeleted, InsertedAt)
VALUES (@Group, @Id, NULL, NULL, @Value, @Explanation, 0, GETDATE());",
                    BudgetDb.Args(
                        "Group", GroupId,
                        "Id", section.ParameterId,
                        "Value", section.Back + "|" + section.Fore,
                        "Explanation", section.Title + " zemin ve yazı rengi"));
                if (!string.IsNullOrEmpty(error))
                    return error;
            }
            _seeded = true;
            return null;
        }

        /// <summary>Şirket satırı varsa o, yoksa boş şirket satırı. Bozuk renk kataloğun öndeğerinde kalır.</summary>
        public static List<Section> Load(int companyId)
        {
            if (_cache != null && _cacheCompany == companyId)
                return _cache;
            string seedError = EnsureDefaults();
            Dictionary<int, Section> map = new Dictionary<int, Section>();
            foreach (Section section in Catalog)
            {
                map[section.ParameterId] = new Section
                {
                    ParameterId = section.ParameterId,
                    Key = section.Key,
                    Title = section.Title,
                    Back = section.Back,
                    Fore = section.Fore,
                    Bold = section.Bold
                };
            }
            string readError = null;
            try
            {
                DataTable table = BudgetDb.Query("SectionPaint", @"
SELECT PrmId, PrmValue, CompanyId
FROM Erp_Parameter WITH (NOLOCK)
WHERE PrmGroup = @Group AND PrmId BETWEEN 101 AND 117
  AND WorkplaceId IS NULL AND ISNULL(IsDeleted, 0) = 0
  AND (CompanyId IS NULL OR CompanyId = @Company)",
                    BudgetDb.Args("Group", GroupId, "Company", companyId));
                List<DataRow> rows = new List<DataRow>();
                foreach (DataRow row in table.Rows)
                    rows.Add(row);
                rows.Sort((left, right) => CompanyRank(left).CompareTo(CompanyRank(right)));
                foreach (DataRow row in rows)
                {
                    int id = BudgetDb.Int(row["PrmId"]);
                    if (!map.TryGetValue(id, out Section section))
                        continue;
                    bool companyRow = row["CompanyId"] != DBNull.Value && BudgetDb.Int(row["CompanyId"]) == companyId;
                    if (!companyRow && row["CompanyId"] != DBNull.Value)
                        continue;
                    Apply(section, BudgetDb.Str(row["PrmValue"]), companyRow);
                }
            }
            catch (Exception ex)
            {
                readError = ex.GetType().Name + ": " + ex.Message;
            }
            List<Section> list = new List<Section>();
            foreach (Section section in Catalog)
                list.Add(map[section.ParameterId]);
            string error = !string.IsNullOrEmpty(seedError) ? seedError : readError;
            Tell(error);
            if (!string.IsNullOrEmpty(error))
                return list;
            _cacheCompany = companyId;
            _cache = list;
            return list;
        }

        static string _told;

        static void Tell(string error)
        {
            if (string.IsNullOrEmpty(error) || error == _told)
                return;
            _told = error;
            SysMng.Instance?.ActWndMng?.ShowMsg(error, ConstantStr.Warning);
        }

        public static Section Color(string key, int companyId)
        {
            Section found = Find(key);
            if (found == null)
                return null;
            foreach (Section section in Load(companyId))
            {
                if (string.Equals(section.Key, key, StringComparison.OrdinalIgnoreCase))
                    return section;
            }
            return found;
        }

        /// <summary>Şirket satırını yazar. Boş şirket öndeğeri durur.</summary>
        public static string SaveCompany(int companyId, IEnumerable<Section> rows)
        {
            if (companyId <= 0 || rows == null)
                return "Şirket seçili değil.";
            _cache = null;
            foreach (Section row in rows)
            {
                Section catalog = null;
                foreach (Section section in Catalog)
                {
                    if (section.ParameterId == row.ParameterId)
                        catalog = section;
                }
                if (catalog == null)
                    continue;
                string back = ColorOf(row.Back) ?? catalog.Back;
                string fore = ColorOf(row.Fore) ?? catalog.Fore;
                string error = BudgetDb.Execute(@"
UPDATE Erp_Parameter
   SET PrmValue = @Value, Explanation = @Explanation, UpdatedAt = GETDATE(), IsDeleted = 0
 WHERE PrmGroup = @Group AND PrmId = @Id AND CompanyId = @Company AND WorkplaceId IS NULL AND ISNULL(IsDeleted, 0) = 0;
IF @@ROWCOUNT = 0
INSERT INTO Erp_Parameter (PrmGroup, PrmId, CompanyId, WorkplaceId, PrmValue, Explanation, IsDeleted, InsertedAt)
VALUES (@Group, @Id, @Company, NULL, @Value, @Explanation, 0, GETDATE());",
                    BudgetDb.Args(
                        "Group", GroupId,
                        "Id", row.ParameterId,
                        "Company", companyId,
                        "Value", back + "|" + fore,
                        "Explanation", catalog.Title + " zemin ve yazı rengi"));
                if (!string.IsNullOrEmpty(error))
                    return error;
            }
            return null;
        }

        /// <summary>Eşit satırda null. Sapma varsa Over, Under, Unbudgeted veya Zero.</summary>
        public static string Overlay(decimal budget, decimal actual)
        {
            if (budget == 0m && actual == 0m)
                return "Zero";
            if (budget == 0m)
                return "Unbudgeted";
            if (actual > budget)
                return "Over";
            if (actual < budget)
                return "Under";
            return null;
        }

        /// <summary>
        /// GL01, GD02, GÇ14 numaralı grup. Aynı aile tek renktir.
        /// Karışık aile veya numarasız kod null döner. Bu satırda bakiye karşılaştırması renk değiştirmez.
        /// </summary>
        public static string NumberedFamily(string code, string groupCode = null)
        {
            string head = UniformHead(groupCode);
            if (head == null)
                return null;
            if (head.Length == 0)
            {
                head = UniformHead(code);
                if (head == null || head.Length == 0)
                    return null;
            }
            if (head == "GL")
                return "GL_SATIR";
            if (head == "GD")
                return "GD_SATIR";
            if (head == "GC")
                return "BUTCE_GRUP";
            return null;
        }

        public static bool KeepsFamilyColor(string code, string groupCode = null)
        {
            return NumberedFamily(code, groupCode) != null;
        }

        /// <summary>İlk uyan kural. Eşleşme yoksa null; satır renksiz kalır.</summary>
        public static string Classify(string code, string kind, string label, string format, string groupCode = null)
        {
            string c = (code ?? string.Empty).Trim();
            string k = (kind ?? string.Empty).Trim();
            string name = (label ?? string.Empty).Trim();
            string fmt = (format ?? string.Empty).Trim();
            string group = (groupCode ?? string.Empty).Trim();

            if (c.StartsWith("GAP", StringComparison.OrdinalIgnoreCase))
                return null;
            if (c.Length == 0 && k.Length == 0 && name.Length == 0)
                return null;

            if (c.Equals("TONAJ", StringComparison.OrdinalIgnoreCase)
                || k.Equals("Tonaj", StringComparison.OrdinalIgnoreCase)
                || k.Equals("Qty", StringComparison.OrdinalIgnoreCase)
                || fmt.Equals("Qty", StringComparison.OrdinalIgnoreCase)
                || fmt.Equals("Quantity", StringComparison.OrdinalIgnoreCase))
                return "YIKAMA";
            if (c.Equals("KUR", StringComparison.OrdinalIgnoreCase)
                || c.Equals("EUR", StringComparison.OrdinalIgnoreCase)
                || k.Equals("Kur", StringComparison.OrdinalIgnoreCase)
                || fmt.Equals("Rate", StringComparison.OrdinalIgnoreCase)
                || fmt.Equals("ForexRate", StringComparison.OrdinalIgnoreCase))
                return "DOVIZ";
            if (c.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase) || c.Equals("GIDER_TOP_ALT", StringComparison.OrdinalIgnoreCase))
                return "GIDER_TOPLAM";
            if (c.Equals("GD_TOP", StringComparison.OrdinalIgnoreCase))
                return "GD_TOPLAM";
            if (c.Equals("GELIR_TOP", StringComparison.OrdinalIgnoreCase) || c.Equals("GELIR_HDR", StringComparison.OrdinalIgnoreCase))
                return "GL_TOPLAM";
            string family = NumberedFamily(c, group);
            if (family != null)
                return family;
            if (IsAccountOrCost(c, k))
                return DetailTone(c, k, group);
            if (IsAlt(c, name, k, fmt))
                return "ALT";
            if (Starts(name, "GELİR"))
                return "GL_TOPLAM";
            if (IsHeader(k) && Starts(name, "GİDER") && name.IndexOf("GÇ", StringComparison.OrdinalIgnoreCase) < 0 && name.IndexOf("GC", StringComparison.OrdinalIgnoreCase) < 0)
                return "GIDER_TOPLAM";
            if (IsHeader(k) && (name.IndexOf("GÇ", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("GC", StringComparison.OrdinalIgnoreCase) >= 0))
                return "BUTCE_GRUP";
            if (c.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase))
                return "GL_TOPLAM";
            if (c.StartsWith("IADE:T:", StringComparison.OrdinalIgnoreCase) || c.StartsWith("ISKONTO:T:", StringComparison.OrdinalIgnoreCase))
                return "GD_TOPLAM";
            if (c.StartsWith("IGA:", StringComparison.OrdinalIgnoreCase) || c.StartsWith("IADE:", StringComparison.OrdinalIgnoreCase) || c.StartsWith("ISKONTO:", StringComparison.OrdinalIgnoreCase))
                return "GD_SATIR";
            if (c.StartsWith("I:", StringComparison.OrdinalIgnoreCase))
                return "GL_SATIR";
            if (c.StartsWith("GD:", StringComparison.OrdinalIgnoreCase) || c.StartsWith("IG:", StringComparison.OrdinalIgnoreCase))
                return "GD_TOPLAM";
            if (c.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                return "BUTCE_GRUP";
            if (c.StartsWith("D:", StringComparison.OrdinalIgnoreCase) || c.StartsWith("A:", StringComparison.OrdinalIgnoreCase) || k.Equals("Hesap", StringComparison.OrdinalIgnoreCase) || k.Equals("Account", StringComparison.OrdinalIgnoreCase))
                return "HESAP";
            if (c.StartsWith("C:", StringComparison.OrdinalIgnoreCase) || c.StartsWith("K:", StringComparison.OrdinalIgnoreCase))
                return "MASRAF";

            string head = Head(group.Length > 0 ? group : c);
            if (head == "GL" && group.Length > 0 && !c.Equals(group, StringComparison.OrdinalIgnoreCase))
                return "GL_SATIR";
            if (head == "GD")
                return "GD_SATIR";
            if (head == "GC" && (group.Length == 0 || c.Equals(group, StringComparison.OrdinalIgnoreCase)))
                return "BUTCE_GRUP";
            if (head == "GC")
                return "MASRAF";

            if (k.Equals("IncomeHeader", StringComparison.OrdinalIgnoreCase) || k.Equals("IncomeTotal", StringComparison.OrdinalIgnoreCase))
                return "GL_TOPLAM";
            if (k.Equals("Income", StringComparison.OrdinalIgnoreCase))
                return "GL_SATIR";
            if (k.Equals("ExpenseHeader", StringComparison.OrdinalIgnoreCase) || k.Equals("ExpenseTotal", StringComparison.OrdinalIgnoreCase) || k.Equals("Grand", StringComparison.OrdinalIgnoreCase))
                return "GIDER_TOPLAM";
            if (k.Equals("ExpenseGroup", StringComparison.OrdinalIgnoreCase) || k.Equals("Group", StringComparison.OrdinalIgnoreCase))
                return "GD_SATIR";
            if (k.Equals("Detail", StringComparison.OrdinalIgnoreCase))
                return c.Length == 0 ? "MASRAF" : "HESAP";
            if (k.Equals("GELIR", StringComparison.OrdinalIgnoreCase))
                return "GL_SATIR";
            if (k.Equals("GIDER", StringComparison.OrdinalIgnoreCase))
                return "GD_SATIR";
            if (k.Equals("Gelir", StringComparison.OrdinalIgnoreCase))
                return "GL_SATIR";
            if (k.Equals("Gider", StringComparison.OrdinalIgnoreCase) || k.Equals("Hesap", StringComparison.OrdinalIgnoreCase))
                return "HESAP";
            if (k.Equals("Masraf", StringComparison.OrdinalIgnoreCase))
                return "MASRAF";
            if (k.Equals("Sonuc", StringComparison.OrdinalIgnoreCase))
                return "ALT";
            return null;
        }

        static int CompanyRank(DataRow row)
        {
            return row["CompanyId"] == DBNull.Value ? 0 : 1;
        }

        static void Apply(Section section, string value, bool companyRow)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            string[] parts = value.Split('|');
            string back = parts.Length > 0 ? ColorOf(parts[0]) : null;
            string fore = parts.Length > 1 ? ColorOf(parts[1]) : null;
            if (back == null && fore == null)
                return;
            if (!companyRow)
            {
                if (back != null)
                    section.Back = back;
                if (fore != null)
                    section.Fore = fore;
                return;
            }
            if (back != null)
                section.Back = back;
            if (fore != null)
                section.Fore = fore;
        }

        public static string ColorOf(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            string raw = text.Trim();
            if (raw.StartsWith("#", StringComparison.Ordinal))
                raw = raw.Substring(1);
            if (raw.Length == 3)
                raw = string.Concat(raw[0], raw[0], raw[1], raw[1], raw[2], raw[2]);
            if (raw.Length != 6)
                return null;
            for (int i = 0; i < raw.Length; i++)
            {
                if (!Uri.IsHexDigit(raw[i]))
                    return null;
            }
            return "#" + raw.ToUpper(CultureInfo.InvariantCulture);
        }

        /// <summary>Hesap ve masraf yeri satırı. Kalem adındaki kelime rengi değiştirmez.</summary>
        static bool IsAccountOrCost(string code, string kind)
        {
            if (kind.Equals("Hesap", StringComparison.OrdinalIgnoreCase)
                || kind.Equals("Account", StringComparison.OrdinalIgnoreCase)
                || kind.Equals("Masraf", StringComparison.OrdinalIgnoreCase)
                || kind.Equals("Detail", StringComparison.OrdinalIgnoreCase))
                return true;
            if (code.StartsWith("D:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("A:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("K:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("IGA:", StringComparison.OrdinalIgnoreCase))
                return true;
            if (code.StartsWith("I:", StringComparison.OrdinalIgnoreCase)
                && !code.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                && !code.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase))
                return true;
            if ((code.StartsWith("IADE:", StringComparison.OrdinalIgnoreCase) && !code.StartsWith("IADE:T:", StringComparison.OrdinalIgnoreCase))
                || (code.StartsWith("ISKONTO:", StringComparison.OrdinalIgnoreCase) && !code.StartsWith("ISKONTO:T:", StringComparison.OrdinalIgnoreCase)))
                return true;
            return false;
        }

        /// <summary>Hesap ve masraf yeri, bağlı olduğu numaralı grubun rengindedir.</summary>
        static string DetailTone(string code, string kind, string group)
        {
            string familyGroup = group.Length > 0 ? group : GroupToken(code);
            string family = NumberedFamily(code, familyGroup);
            if (family != null)
                return family;
            if (code.StartsWith("I:", StringComparison.OrdinalIgnoreCase))
                return "GL_SATIR";
            if (code.StartsWith("IGA:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("IADE:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("ISKONTO:", StringComparison.OrdinalIgnoreCase))
                return "GD_SATIR";
            if (code.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("K:", StringComparison.OrdinalIgnoreCase)
                || kind.Equals("Masraf", StringComparison.OrdinalIgnoreCase))
                return "MASRAF";
            return "HESAP";
        }

        static string GroupToken(string code)
        {
            if (string.IsNullOrEmpty(code))
                return string.Empty;
            if (!(code.StartsWith("D:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("A:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("K:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("G:", StringComparison.OrdinalIgnoreCase)))
                return string.Empty;
            int start = code.IndexOf(':');
            if (start < 0 || start == code.Length - 1)
                return string.Empty;
            int end = code.IndexOf('|', start + 1);
            string body = end > start ? code.Substring(start + 1, end - start - 1) : code.Substring(start + 1);
            return body.Trim();
        }

        static bool IsAlt(string code, string name, string kind, string format)
        {
            if (code.Equals("KAR", StringComparison.OrdinalIgnoreCase)
                || code.Equals("KAR_AMORT", StringComparison.OrdinalIgnoreCase)
                || code.Equals("EBITDA", StringComparison.OrdinalIgnoreCase)
                || code.Equals("FX_GELIR", StringComparison.OrdinalIgnoreCase)
                || code.EndsWith("_KG", StringComparison.OrdinalIgnoreCase))
                return true;
            if (kind.Equals("Ratio", StringComparison.OrdinalIgnoreCase) || format.Equals("PerKg", StringComparison.OrdinalIgnoreCase))
                return true;
            if (name.IndexOf("Kg", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (name.IndexOf("Kar", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("E Bitda", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Ebitda", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (name.IndexOf("Döviz", StringComparison.OrdinalIgnoreCase) >= 0 && name.IndexOf("Gelir", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        static bool IsHeader(string kind)
        {
            return kind.Equals("Header", StringComparison.OrdinalIgnoreCase);
        }

        static bool Starts(string text, string prefix)
        {
            return text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        static string Head(string code)
        {
            if (code.StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                return "GL";
            if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                return "GD";
            if (code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase) || code.StartsWith("GC", StringComparison.OrdinalIgnoreCase))
                return "GC";
            return string.Empty;
        }

        /// <summary>Numaralı grup yoksa "". Tek aile GL, GD veya GC. Karışık aile null.</summary>
        static string UniformHead(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;
            string found = string.Empty;
            string[] parts = text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string head = NumberedHead(part.Trim());
                if (head.Length == 0)
                    continue;
                if (found.Length == 0)
                    found = head;
                else if (!string.Equals(found, head, StringComparison.Ordinal))
                    return null;
            }
            return found;
        }

        static string NumberedHead(string token)
        {
            if (string.IsNullOrEmpty(token) || token.Length < 3)
                return string.Empty;
            string head;
            if (token.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase) || token.StartsWith("GC", StringComparison.OrdinalIgnoreCase))
                head = "GC";
            else if (token.StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                head = "GL";
            else if (token.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                head = "GD";
            else
                return string.Empty;
            if (!char.IsDigit(token[2]))
                return string.Empty;
            return head;
        }
    }
}
