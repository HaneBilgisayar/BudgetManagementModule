using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kapak satır tanımı. Bütçe ve fiili ayrı parametre satırında, XML olarak durur.
    /// </summary>
    public static class CoverRowXml
    {
        public const string Budget = "Budget";
        public const string Actual = "Actual";

        public sealed class Row
        {
            public int Sort;
            public string Code = "";
            public string Name = "";
            public string Kind = BudgetReportLineKinds.Detail;
            public string Section = BudgetReportSections.Gider;
            public string Formula = "";
            public string Year = BudgetReportYearRules.Sum;
            public bool Include = true;
            public bool InUse = true;
        }

        public static List<Row> Read(string xml, out string error)
        {
            error = null;
            List<Row> rows = new List<Row>();
            if (string.IsNullOrWhiteSpace(xml))
                return rows;
            try
            {
                XmlReaderSettings settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                };
                using (XmlReader reader = XmlReader.Create(new StringReader(xml), settings))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType != XmlNodeType.Element || reader.Name != "Row")
                            continue;
                        rows.Add(new Row
                        {
                            Sort = IntOf(reader.GetAttribute("Sort")),
                            Code = Text(reader.GetAttribute("Code")),
                            Name = Text(reader.GetAttribute("Name")),
                            Kind = Text(reader.GetAttribute("Kind")),
                            Section = Text(reader.GetAttribute("Section")),
                            Formula = Text(reader.GetAttribute("Formula")),
                            Year = Text(reader.GetAttribute("Year")),
                            Include = Flag(reader.GetAttribute("Include"), true),
                            InUse = Flag(reader.GetAttribute("Use"), true)
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                rows.Clear();
            }
            return rows;
        }

        public static string Write(IList<Row> rows, string type)
        {
            StringBuilder text = new StringBuilder();
            XmlWriterSettings settings = new XmlWriterSettings
            {
                OmitXmlDeclaration = true,
                Indent = false,
                ConformanceLevel = ConformanceLevel.Document
            };
            using (XmlWriter writer = XmlWriter.Create(text, settings))
            {
                writer.WriteStartElement("CoverRows");
                writer.WriteAttributeString("Type", type == Actual ? Actual : Budget);
                if (rows != null)
                {
                    foreach (Row row in rows)
                    {
                        if (row == null)
                            continue;
                        writer.WriteStartElement("Row");
                        writer.WriteAttributeString("Sort", row.Sort.ToString(CultureInfo.InvariantCulture));
                        writer.WriteAttributeString("Code", row.Code ?? "");
                        writer.WriteAttributeString("Name", row.Name ?? "");
                        writer.WriteAttributeString("Kind", row.Kind ?? "");
                        writer.WriteAttributeString("Section", row.Section ?? "");
                        writer.WriteAttributeString("Year", row.Year ?? "");
                        writer.WriteAttributeString("Include", row.Include ? "1" : "0");
                        writer.WriteAttributeString("Use", row.InUse ? "1" : "0");
                        writer.WriteAttributeString("Formula", row.Formula ?? "");
                        writer.WriteEndElement();
                    }
                }
                writer.WriteEndElement();
            }
            return text.ToString();
        }

        public static DataTable Table(IList<Row> rows)
        {
            DataTable table = new DataTable();
            table.Columns.Add("SortOrder", typeof(int));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Kind", typeof(string));
            table.Columns.Add("Section", typeof(string));
            table.Columns.Add("Formula", typeof(string));
            table.Columns.Add("YearRule", typeof(string));
            table.Columns.Add("IncludeInTotal", typeof(bool));
            table.Columns.Add("InUse", typeof(bool));
            table.Columns["Kind"].DefaultValue = BudgetReportLineKinds.Detail;
            table.Columns["Section"].DefaultValue = BudgetReportSections.Gider;
            table.Columns["YearRule"].DefaultValue = BudgetReportYearRules.Sum;
            table.Columns["Formula"].DefaultValue = "";
            table.Columns["IncludeInTotal"].DefaultValue = true;
            table.Columns["InUse"].DefaultValue = true;
            if (rows != null)
            {
                foreach (Row row in rows)
                {
                    DataRow data = table.NewRow();
                    data["SortOrder"] = row.Sort;
                    data["Code"] = row.Code ?? "";
                    data["Name"] = row.Name ?? "";
                    data["Kind"] = row.Kind ?? "";
                    data["Section"] = row.Section ?? "";
                    data["Formula"] = row.Formula ?? "";
                    data["YearRule"] = row.Year ?? "";
                    data["IncludeInTotal"] = row.Include;
                    data["InUse"] = row.InUse;
                    table.Rows.Add(data);
                }
            }
            table.AcceptChanges();
            return table;
        }

        public static List<Row> FromTable(DataTable table)
        {
            List<Row> rows = new List<Row>();
            if (table == null)
                return rows;
            foreach (DataRow data in table.Rows)
            {
                if (data.RowState == DataRowState.Deleted || data.RowState == DataRowState.Detached)
                    continue;
                rows.Add(new Row
                {
                    Sort = IntOf(Cell(data, "SortOrder")),
                    Code = Cell(data, "Code"),
                    Name = Cell(data, "Name"),
                    Kind = Cell(data, "Kind"),
                    Section = Cell(data, "Section"),
                    Formula = Cell(data, "Formula"),
                    Year = Cell(data, "YearRule"),
                    Include = Bit(data, "IncludeInTotal", true),
                    InUse = Bit(data, "InUse", true)
                });
            }
            return rows;
        }

        public static string Validate(DataTable table, string title)
        {
            List<Row> rows = FromTable(table);
            HashSet<string> codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> costs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Row row in rows)
            {
                bool empty = row.Code.Length == 0 && row.Name.Length == 0 && row.Formula.Length == 0;
                if (empty)
                    continue;
                if (row.Code.Length == 0 || row.Name.Length == 0)
                    return title + " satırında kod ve kalem birlikte yazılır.";
                if (!CodeOk(row.Code))
                    return title + " satır kodu harf ile başlar; harf, rakam ve alt çizgi kullanılır. Tire yazılamaz: " + row.Code;
                if (!codes.Add(row.Code))
                    return title + " satır kodu yinelenemez: " + row.Code;
                if (KindOf(row.Kind) == null)
                    return title + " türü Başlık, Kalem veya Formül olmalıdır: " + row.Code;
                if (SectionOf(row.Section) == null)
                    return title + " bölümü Tonaj, Kur, Gelir, Gider veya Sonuç olmalıdır: " + row.Code;
                if (YearOf(row.Year) == null)
                    return title + " yıl kuralı listeden seçilir: " + row.Code;
                if (!string.Equals(KindOf(row.Kind), BudgetReportLineKinds.Detail, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!CostList(row.Formula))
                    continue;
                foreach (string cost in SplitCosts(row.Formula))
                {
                    string owner;
                    if (costs.TryGetValue(cost, out owner))
                        return title + " masraf yeri " + cost + " hem " + owner + " hem " + row.Code + " satırında.";
                    costs[cost] = row.Code;
                }
            }
            return null;
        }

        public static List<Row> Open(string xml, string title, out string error)
        {
            List<Row> rows = Read(xml, out error);
            if (!string.IsNullOrEmpty(error))
            {
                error = title + " kaydı okunamadı. Liste öndeğerle açıldı.";
                return Catalog();
            }
            if (rows.Count == 0)
                return Catalog();
            return rows;
        }

        public static List<Row> Catalog()
        {
            List<Row> rows = new List<Row>();
            string sum = BudgetReportYearRules.Sum;
            string avg = BudgetReportYearRules.AverageNonZero;
            string rec = BudgetReportYearRules.Recompute;
            string detail = BudgetReportLineKinds.Detail;
            string header = BudgetReportLineKinds.Header;
            string formula = BudgetReportLineKinds.Formula;
            string gelir = BudgetReportSections.Gelir;
            string gider = BudgetReportSections.Gider;
            string sonuc = BudgetReportSections.Sonuc;
            void Add(string code, string name, string section, string kind, string year, string text, bool include, string costs)
            {
                rows.Add(new Row
                {
                    Sort = (rows.Count + 1) * 10,
                    Code = code,
                    Name = name,
                    Section = section,
                    Kind = kind,
                    Year = year,
                    Formula = string.IsNullOrEmpty(text) ? (costs ?? "") : text,
                    Include = include,
                    InUse = true
                });
            }

            Add("TONAJ", "Aylık Yıkama Kg", BudgetReportSections.Tonaj, detail, sum, "", false, "");
            Add("KUR", "Kur", BudgetReportSections.Kur, detail, avg, "", false, "");
            Add("GELIR_HDR", "Gelirler", gelir, header, sum, "", false, "");
            Add("GL01", "Yıkama Geliri", gelir, detail, sum, "", true, "");
            Add("GL02", "Kuru Temizleme Geliri", gelir, detail, sum, "", true, "");
            Add("GL03", "Dış Çamaşırhane Gelirleri", gelir, detail, sum, "", true, "");
            Add("GL04", "Tekstil Kiralama Geliri", gelir, detail, sum, "", true, "");
            Add("GL05", "Nakliye Gelirleri", gelir, detail, sum, "", true, "");
            Add("GL06", "Tekstil Satış Geliri", gelir, detail, sum, "", true, "");
            Add("GL07", "Özel Yıkama Gelirleri", gelir, detail, sum, "", true, "");
            Add("GL08", "Diğer Hizmet Gelirleri", gelir, detail, sum, "", true, "");
            Add("GL09", "Yemek Satış Gelirleri", gelir, detail, sum, "", true, "");
            Add("GL10", "Soğuk Hava Depo Kira Gel.", gelir, detail, sum, "", true, "");
            Add("GL11", "Diğer Satış Gelirleri", gelir, detail, sum, "", true, "");
            Add("GL12", "Prim Gelirleri", gelir, detail, sum, "", true, "");
            Add("GL13", "64+67 Diğ.Faal.Olan Gel", gelir, detail, sum, "", true, "");
            Add("GL14", "Kur Farkı-646", gelir, detail, sum, "", true, "");
            Add("GL15", "Olağandışı Gelir Ve Karlar-679", gelir, detail, sum, "", true, "");
            Add("GGTOP", "Gelirler Toplamı", gelir, formula, sum, "GELIR", false, "");
            Add("GGKG", "Brüt Gelir Kg", gelir, formula, rec, "GGTOP/TONAJ", false, "");
            Add("SFKG", "Satış Fiyat Kg", gelir, formula, rec, "(GGTOP-GL13)/TONAJ", false, "");
            Add("NETGELIR", "Net Gelir", gelir, formula, sum, "GELIR_TOP-GD01-GD02-GD09", false, "");
            Add("NETKG", "Net Gelir Kg", gelir, formula, rec, "(GGTOP-GL13-GD01-GD02)/TONAJ", false, "");
            Add("DVKG", "Döviz Gelir", gelir, formula, avg, "SFKG/KUR", false, "");
            Add("GIDER_HDR", "Giderler", gider, header, sum, "", false, "");
            Add("GD01", "Satıştan İadeler", gider, detail, sum, "", true, "");
            Add("GD02", "Satış İskontoları", gider, detail, sum, "", true, "");
            Add("GD03", "Yemek Satış Maliyeti", gider, detail, sum, "", false, "");
            Add("GD04", "Satılan Malın Maliyeti", gider, detail, sum, "", false, "");
            Add("GD05", "Hizmet Maliy.(Yık+K.Tem+Tek.+Art.Dış Çam)", gider, detail, sum, "", false, "");
            Add("GD06", "Soğuk Hava Deposu Maliyeti", gider, detail, sum, "", false, "");
            Add("GD07", "Pazarlama Satış Ve Dağ.Gid.", gider, detail, sum, "", false, "");
            Add("GD08", "Yönetim Giderleri", gider, detail, sum, "", false, "");
            Add("GD09", "65+66+68 Diğ.Faal.Olan Giderler", gider, detail, sum, "", true, "");
            Add("GD10", "Finansman Giderleri", gider, detail, sum, "", true, "");
            Add("GD11", "Kur Farkı", gider, detail, sum, "", true, "");
            Add("GD12", "Döviz Faiz Giderleri", gider, detail, sum, "", true, "");
            Add("GDTOP", "Gd-Giderler Toplamı", gider, formula, sum, "GDXX", false, "");
            Add("GÇ00", "İlk Madde Malzeme", gider, detail, sum, "", true, "190+191+192+193+194+195+196+197+198");
            Add("GÇ01", "Personel-1", gider, detail, sum, "", true, "101+102+103+104+105+106+107+108+109+110+111+112+113+114+115+116+117+118");
            Add("GÇ02", "Enerji", gider, detail, sum, "", true, "201+202+203+204+205");
            Add("GÇ03", "Nakliye", gider, detail, sum, "", true, "3");
            Add("GÇ04", "Haberleşme", gider, detail, sum, "", true, "401+402");
            Add("GÇ05", "Büro Giderleri", gider, detail, sum, "", true, "5");
            Add("GÇ06", "Bakım Onarım Giderleri", gider, detail, sum, "", true, "601+602+604+605");
            Add("GÇ07", "Çeşitli Malzeme Giderleri", gider, detail, sum, "", true, "701+702+703");
            Add("GÇ08", "Sigortalar", gider, detail, sum, "", true, "801+802+803+804+805");
            Add("GÇ09", "Kiralama Gideri", gider, detail, sum, "", true, "9");
            Add("GÇ10", "Seyahat Giderleri", gider, detail, sum, "", true, "10");
            Add("GÇ11", "Yiyecek İçecek Giderleri", gider, detail, sum, "", true, "11");
            Add("GÇ12", "Temsil Ağırlama", gider, detail, sum, "", true, "121+122");
            Add("GÇ13", "Araç Giderleri", gider, detail, sum, "", true, "131+132+133+134+135+136+137");
            Add("GÇ14", "Bilgi İşlem", gider, detail, sum, "", true, "14");
            Add("GÇ15", "Reklam Ve Tanıtım Giderleri", gider, detail, sum, "", true, "151+152+153+154+155");
            Add("GÇ16", "Diğer Çeşitli Giderler", gider, detail, sum, "", true, "161+162+163+168+169+170+172+173");
            Add("GÇ17", "Dışarda Yaptırılan", gider, detail, sum, "", true, "17");
            Add("GÇ30", "Vergi Resim Ve Harçlar", gider, detail, sum, "", true, "301+302+399");
            Add("GÇ31", "Kanunen Kabul Edilmeyen Giderler", gider, detail, sum, "", true, "311+312+313+314+316+317+318");
            Add("GÇ32", "Amortismanlar", gider, detail, sum, "", true, "32");
            Add("GÇ33", "Fınansman Gıderlerı", gider, detail, sum, "", true, "1");
            Add("GÇ34", "Kur Farkı", gider, detail, sum, "", true, "");
            Add("GÇTOP", "Giderler Toplamı", gider, formula, sum, "KPXX+GÇ33+GÇ34+GD01+GD02+GD09", false, "");
            Add("GÇKG", "Kg Başına Genel Maliyet", sonuc, formula, rec, "GÇTOP/TONAJ", false, "");
            Add("AHKG", "Amortisman Hariç Kg", sonuc, formula, rec, "(GÇTOP-KP038)/TONAJ", false, "");
            Add("EBKG", "E Bitda Kg", sonuc, formula, rec, "(GÇTOP-KP038-GÇ33)/TONAJ", false, "");
            Add("DGKG", "Döviz Gider/Kg Başına", sonuc, formula, avg, "EBKG/KUR", false, "");
            Add("KAR", "Kar", sonuc, formula, sum, "GGTOP-GÇTOP", false, "");
            Add("AHKAR", "Amortisman Hariç Kar-Zarar", sonuc, formula, sum, "GGTOP-(GÇTOP-KP038)", false, "");
            Add("EBITDA", "E Bitda", sonuc, formula, sum, "AHKAR+GÇ33+GÇ34+GD03+GD09-GL13", false, "");
            Add("EBDVZ", "E Bitda Döviz", sonuc, formula, avg, "EBITDA/KUR", false, "");
            Add("EBORAN", "E Bitda Oran", sonuc, formula, rec, "EBITDA/NETGELIR*100", false, "");
            return rows;
        }

        static bool CostList(string formula)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return true;
            foreach (char c in formula)
            {
                if (char.IsDigit(c) || c == '+' || c == ',' || char.IsWhiteSpace(c))
                    continue;
                return false;
            }
            return true;
        }

        static IEnumerable<string> SplitCosts(string formula)
        {
            if (string.IsNullOrWhiteSpace(formula))
                yield break;
            string[] parts = formula.Split(new[] { '+', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string cost = part.Trim();
                if (cost.Length > 0)
                    yield return cost;
            }
        }

        static bool CodeOk(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length > 100)
                return false;
            if (!char.IsLetter(code[0]) && code[0] != '_')
                return false;
            for (int i = 1; i < code.Length; i++)
            {
                char c = code[i];
                if (!char.IsLetter(c) && !char.IsDigit(c) && c != '_')
                    return false;
            }
            return true;
        }

        static string KindOf(string value)
        {
            if (Same(value, BudgetReportLineKinds.Header))
                return BudgetReportLineKinds.Header;
            if (Same(value, BudgetReportLineKinds.Detail))
                return BudgetReportLineKinds.Detail;
            if (Same(value, BudgetReportLineKinds.Formula) || Same(value, BudgetReportLineKinds.Total))
                return BudgetReportLineKinds.Formula;
            return null;
        }

        static string SectionOf(string value)
        {
            if (Same(value, BudgetReportSections.Tonaj))
                return BudgetReportSections.Tonaj;
            if (Same(value, BudgetReportSections.Kur))
                return BudgetReportSections.Kur;
            if (Same(value, BudgetReportSections.Gelir))
                return BudgetReportSections.Gelir;
            if (Same(value, BudgetReportSections.Gider))
                return BudgetReportSections.Gider;
            if (Same(value, BudgetReportSections.Sonuc))
                return BudgetReportSections.Sonuc;
            return null;
        }

        static string YearOf(string value)
        {
            if (value.Length == 0 || Same(value, BudgetReportYearRules.Sum))
                return BudgetReportYearRules.Sum;
            if (Same(value, BudgetReportYearRules.Recompute))
                return BudgetReportYearRules.Recompute;
            if (Same(value, BudgetReportYearRules.AverageNonZero))
                return BudgetReportYearRules.AverageNonZero;
            return null;
        }

        static bool Same(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        static string Text(string value)
        {
            return (value ?? "").Trim();
        }

        static int IntOf(string value)
        {
            int number;
            if (int.TryParse(Text(value), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                return number;
            if (int.TryParse(Text(value), NumberStyles.Integer, CultureInfo.CurrentCulture, out number))
                return number;
            return 0;
        }

        static bool Flag(string value, bool fallback)
        {
            string text = Text(value);
            if (text.Length == 0)
                return fallback;
            if (text == "1" || Same(text, "true"))
                return true;
            if (text == "0" || Same(text, "false"))
                return false;
            return fallback;
        }

        static string Cell(DataRow row, string column)
        {
            if (row == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return "";
            return Convert.ToString(row[column]).Trim();
        }

        static bool Bit(DataRow row, string column, bool fallback)
        {
            if (row == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return fallback;
            object value = row[column];
            if (value is bool bit)
                return bit;
            return Flag(Convert.ToString(value), fallback);
        }
    }
}
