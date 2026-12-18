using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kapak rapor alan eşlemesi. Her satır bir bütçe kapak alanına ve bir fiili kapak alanına bağlanır.
    /// Masraf yeri satırında alan boşsa o tarafın hesabına girmez. Aynı alandaki masraf yerleri toplanır.
    /// </summary>
    public static class CoverFieldMap
    {
        public sealed class Row
        {
            public int Sort;
            public string Marker = "";
            public string Code = "";
            public string Name = "";
            public string BudgetField = "";
            public string ActualField = "";
            public string ReportTitle = "";
            public string Group = "";
            public string Formula = "";
            public int ReportSort;
            public bool Locked;
            public bool FormulaSaved;

            public bool CostCenter
            {
                get { return string.Equals(Marker, "MASRAFYERİ", StringComparison.OrdinalIgnoreCase); }
            }

            public string Key
            {
                get { return KeyOf(Marker, Code); }
            }
        }

        public static string KeyOf(string marker, string code)
        {
            return (marker ?? "").Trim() + "|" + (code ?? "").Trim();
        }

        /// <summary>Finansman ve kur farkı toplamı. Tutar satır kodundadır; kapak alanı kodu ayrıca seçilir.</summary>
        public static bool FinanceTotal(string code)
        {
            string key = (code ?? "").Trim().Replace('Ç', 'C').Replace('ç', 'C');
            return string.Equals(key, "GC33", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "GC34", StringComparison.OrdinalIgnoreCase);
        }

        public static List<Row> Open(string xml, out string error)
        {
            error = null;
            Dictionary<string, Row> saved = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (Row row in Read(xml))
                    saved[row.Key] = row;
            }
            catch (Exception ex)
            {
                error = "Kapak rapor alan tanımı okunamadı. Liste eşlemesiz açıldı. " + ex.Message;
            }
            List<Row> rows = Catalog();
            foreach (Row row in rows)
            {
                Row known;
                if (!saved.TryGetValue(row.Key, out known))
                    continue;
                row.BudgetField = known.BudgetField ?? "";
                row.ActualField = known.ActualField ?? "";
                row.ReportTitle = known.ReportTitle ?? "";
                row.Group = known.Group ?? "";
                if (known.ReportSort > 0)
                    row.ReportSort = known.ReportSort;
                row.Locked = known.Locked;
                if (known.FormulaSaved)
                    row.Formula = CoverAmortization(row.Code, known.Formula);
            }
            return rows;
        }

        public static List<Row> Read(string xml)
        {
            List<Row> rows = new List<Row>();
            if (string.IsNullOrWhiteSpace(xml))
                return rows;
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
                        Marker = Text(reader.GetAttribute("Marker")),
                        Code = Text(reader.GetAttribute("Code")),
                        Name = Text(reader.GetAttribute("Name")),
                        BudgetField = Text(reader.GetAttribute("Budget")),
                        ActualField = Text(reader.GetAttribute("Actual")),
                        ReportTitle = Text(reader.GetAttribute("ReportTitle")),
                        Group = Text(reader.GetAttribute("Group")),
                        ReportSort = IntOf(reader.GetAttribute("ReportSort")),
                        Locked = Flag(reader.GetAttribute("Locked")),
                        Formula = Text(reader.GetAttribute("Formula")),
                        FormulaSaved = reader.GetAttribute("Formula") != null
                    });
                }
            }
            return rows;
        }

        public static string Write(IList<Row> rows)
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
                writer.WriteStartElement("CoverFields");
                if (rows != null)
                {
                    foreach (Row row in rows)
                    {
                        if (row == null || (row.Marker.Length == 0 && row.Code.Length == 0 && row.Name.Length == 0))
                            continue;
                        writer.WriteStartElement("Row");
                        writer.WriteAttributeString("Sort", row.Sort.ToString(CultureInfo.InvariantCulture));
                        writer.WriteAttributeString("Marker", row.Marker ?? "");
                        writer.WriteAttributeString("Code", row.Code ?? "");
                        writer.WriteAttributeString("Name", row.Name ?? "");
                        writer.WriteAttributeString("Budget", row.BudgetField ?? "");
                        writer.WriteAttributeString("Actual", row.ActualField ?? "");
                        writer.WriteAttributeString("ReportTitle", row.ReportTitle ?? "");
                        writer.WriteAttributeString("Group", row.Group ?? "");
                        writer.WriteAttributeString("ReportSort", row.ReportSort.ToString(CultureInfo.InvariantCulture));
                        writer.WriteAttributeString("Locked", row.Locked ? "1" : "0");
                        writer.WriteAttributeString("Formula", row.Formula ?? "");
                        writer.WriteEndElement();
                    }
                }
                writer.WriteEndElement();
            }
            return text.ToString();
        }

        /// <summary>
        /// Masraf yeri tutarlarını seçilen kapak alanında toplar. Alan boşsa satır o tarafa girmez.
        /// </summary>
        public static Dictionary<string, decimal> Sum(IList<Row> rows, bool actual, IDictionary<string, decimal> amounts)
        {
            Dictionary<string, decimal> totals = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            if (rows == null)
                return totals;
            foreach (Row row in rows)
            {
                if (row == null || !row.CostCenter)
                    continue;
                string field = actual ? row.ActualField : row.BudgetField;
                field = (field ?? "").Trim();
                if (field.Length == 0)
                    continue;
                decimal amount = AmountOf(amounts, row.Code);
                decimal current;
                totals.TryGetValue(field, out current);
                totals[field] = current + amount;
            }
            return totals;
        }

        public static DataTable Table(IList<Row> rows)
        {
            DataTable table = new DataTable();
            table.Columns.Add("SortOrder", typeof(int));
            table.Columns.Add("Marker", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("BudgetField", typeof(string));
            table.Columns.Add("ActualField", typeof(string));
            table.Columns.Add("ReportTitle", typeof(string));
            table.Columns.Add("Group", typeof(string));
            table.Columns.Add("ReportSort", typeof(int));
            table.Columns.Add("Formula", typeof(string));
            table.Columns.Add("Locked", typeof(bool));
            table.Columns["Marker"].DefaultValue = "";
            table.Columns["Code"].DefaultValue = "";
            table.Columns["Name"].DefaultValue = "";
            table.Columns["BudgetField"].DefaultValue = "";
            table.Columns["ActualField"].DefaultValue = "";
            table.Columns["ReportTitle"].DefaultValue = "";
            table.Columns["Group"].DefaultValue = "";
            table.Columns["Formula"].DefaultValue = "";
            table.Columns["ReportSort"].DefaultValue = 0;
            table.Columns["Locked"].DefaultValue = false;
            if (rows != null)
            {
                foreach (Row row in rows)
                {
                    DataRow data = table.NewRow();
                    data["SortOrder"] = row.Sort;
                    data["Marker"] = row.Marker ?? "";
                    data["Code"] = row.Code ?? "";
                    data["Name"] = row.Name ?? "";
                    data["BudgetField"] = row.BudgetField ?? "";
                    data["ActualField"] = row.ActualField ?? "";
                    data["ReportTitle"] = row.ReportTitle ?? "";
                    data["Group"] = row.Group ?? "";
                    data["Formula"] = row.Formula ?? "";
                    data["ReportSort"] = row.ReportSort;
                    data["Locked"] = row.Locked;
                    table.Rows.Add(data);
                }
            }
            table.DefaultView.Sort = "SortOrder";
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
                string marker = Cell(data, "Marker");
                string code = Cell(data, "Code");
                string name = Cell(data, "Name");
                if (marker.Length == 0 && code.Length == 0 && name.Length == 0)
                    continue;
                rows.Add(new Row
                {
                    Sort = IntOf(Cell(data, "SortOrder")),
                    Marker = marker,
                    Code = code,
                    Name = name,
                    BudgetField = Cell(data, "BudgetField"),
                    ActualField = Cell(data, "ActualField"),
                    ReportTitle = Cell(data, "ReportTitle"),
                    Group = Cell(data, "Group"),
                    Formula = Cell(data, "Formula"),
                    ReportSort = IntOf(Cell(data, "ReportSort")),
                    Locked = Flag(data, "Locked")
                });
            }
            return rows;
        }

        public static string Validate(DataTable table, ICollection<string> budgetCodes, ICollection<string> actualCodes)
        {
            HashSet<string> budget = new HashSet<string>(budgetCodes ?? new string[0], StringComparer.OrdinalIgnoreCase);
            HashSet<string> actual = new HashSet<string>(actualCodes ?? new string[0], StringComparer.OrdinalIgnoreCase);
            List<Row> rows = FromTable(table);
            string duplicate = DuplicateSort(rows);
            if (duplicate != null)
                return duplicate;
            foreach (Row row in rows)
            {
                string label = row.Code.Length == 0 ? row.Name : row.Code;
                if (row.BudgetField.Length > 0 && !budget.Contains(row.BudgetField))
                    return "Bütçe Kapak Alan Tanımları, Bütçe Kapak satırlarında yok: " + label + " / " + row.BudgetField;
                if (row.ActualField.Length > 0 && !actual.Contains(row.ActualField) && !CostCode(row.ActualField, rows))
                    return "Fiili Kapak Alan Tanımları, fiili kapak satırı veya masraf kodu değil: " + label + " / " + row.ActualField;
            }
            return null;
        }

        static string DuplicateSort(IList<Row> rows)
        {
            Dictionary<int, List<string>> used = new Dictionary<int, List<string>>();
            foreach (Row row in rows)
            {
                if (row == null || row.ReportSort <= 0)
                    continue;
                List<string> names;
                if (!used.TryGetValue(row.ReportSort, out names))
                {
                    names = new List<string>();
                    used[row.ReportSort] = names;
                }
                string label = (row.Code ?? "").Trim();
                if (label.Length == 0)
                    label = (row.Name ?? "").Trim();
                names.Add(label.Length == 0 ? row.ReportSort.ToString(CultureInfo.InvariantCulture) : label);
            }
            foreach (KeyValuePair<int, List<string>> pair in used)
            {
                if (pair.Value.Count < 2)
                    continue;
                return "Aynı rapor sıra numarası birden fazla satırda: "
                    + pair.Key.ToString(CultureInfo.InvariantCulture)
                    + " (" + string.Join(", ", pair.Value.ToArray()) + ")";
            }
            return null;
        }

        public static int ReportSequence(IList<Row> rows, string code)
        {
            string key = (code ?? "").Trim();
            if (key.Length == 0 || rows == null)
                return 0;
            int own = 0;
            int mapped = 0;
            foreach (Row row in rows)
            {
                if (row == null || row.ReportSort <= 0)
                    continue;
                if (string.Equals((row.Code ?? "").Trim(), key, StringComparison.OrdinalIgnoreCase))
                {
                    if (own == 0 || row.ReportSort < own)
                        own = row.ReportSort;
                    continue;
                }
                if (string.Equals((row.BudgetField ?? "").Trim(), key, StringComparison.OrdinalIgnoreCase)
                    || string.Equals((row.ActualField ?? "").Trim(), key, StringComparison.OrdinalIgnoreCase))
                {
                    if (mapped == 0 || row.ReportSort < mapped)
                        mapped = row.ReportSort;
                }
            }
            return own > 0 ? own : mapped;
        }

        public static bool CostCode(string code, IList<Row> rows)
        {
            string text = (code ?? "").Trim();
            if (text.Length == 0 || rows == null)
                return false;
            foreach (Row row in rows)
            {
                if (row != null && row.CostCenter && string.Equals((row.Code ?? "").Trim(), text, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>Kapak raporunun kendi formülü. Toplam Formülü sekmesindeki hesaplama kullanılmaz.</summary>
        public static string DefaultFormula(string code)
        {
            switch (Fold(code))
            {
                case "GGTOP": return "GELIR";
                case "GGKG": return "GGTOP/TONAJ";
                case "SFKG": return "(GGTOP-GL13)/TONAJ";
                case "NETGELIR": return "GELIR_TOP-GD01-GD02-GD09";
                case "NETKG": return "(GGTOP-GL13-GD01-GD02)/TONAJ";
                case "DVKG": return "SFKG/KUR";
                case "GDTOP": return "GDXX";
                case "GCTOP": return "KPXX+GÇ33+GÇ34+GD01+GD02+GD09";
                case "GCKG": return "GÇTOP/TONAJ";
                case "AHKG": return "(GÇTOP-KP038)/TONAJ";
                case "EBKG": return "(GÇTOP-KP038-GÇ33)/TONAJ";
                case "DGKG": return "EBKG/KUR";
                case "KAR": return "GGTOP-GÇTOP";
                case "AHKAR": return "GGTOP-(GÇTOP-KP038)";
                case "EBITDA": return "AHKAR+GÇ33+GÇ34+GD03+GD09-GL13";
                case "EBDVZ": return "EBITDA/KUR";
                case "EBORAN": return "EBITDA/NETGELIR*100";
                default: return "";
            }
        }

        /// <summary>Amortisman tutarı kapak alanında KP038 satırındadır. GÇ32 bu raporda boş kalır.</summary>
        static string CoverAmortization(string code, string formula)
        {
            switch (Fold(code))
            {
                case "AHKG":
                case "EBKG":
                case "AHKAR":
                    if (string.IsNullOrWhiteSpace(formula))
                        return DefaultFormula(code);
                    return formula.Replace("GÇ32", "KP038").Replace("GC32", "KP038");
                case "EBORAN":
                    if (string.IsNullOrWhiteSpace(formula) || OldEboran(formula))
                        return DefaultFormula(code);
                    return formula;
                default:
                    return formula ?? "";
            }
        }

        static bool OldEboran(string formula)
        {
            string text = (formula ?? "").Replace(" ", "").Replace("−", "-").Replace("–", "-").Replace("—", "-");
            return text.Equals("EBITDA/GGTOP*100", StringComparison.OrdinalIgnoreCase);
        }

        static string Fold(string code)
        {
            return (code ?? "").Trim().Replace('Ç', 'C').Replace('ç', 'C');
        }

        public static List<Row> Catalog()
        {
            List<Row> rows = new List<Row>();
            void Add(string marker, string code, string name)
            {
                int sequence = rows.Count + 1;
                string lineCode = code ?? "";
                rows.Add(new Row
                {
                    Sort = sequence * 10,
                    ReportSort = sequence,
                    Marker = marker ?? "",
                    Code = lineCode,
                    Name = name ?? "",
                    Formula = DefaultFormula(lineCode)
                });
            }
            Add("Hizmet", "Aylık Yıkama KG", "Aylık Yıkama Kg");
            Add("Döviz", "EUR", "Kur");
            Add("Gelirler", "", "");
            Add("", "GL01", "Yıkama Geliri");
            Add("", "GL02", "Kuru Temizleme Geliri");
            Add("", "GL03", "Dış Çamaşırhane Gelirleri");
            Add("", "GL04", "Tekstil Kiralama Geliri");
            Add("", "GL05", "Nakliye Gelirleri");
            Add("", "GL06", "Tekstil Satış Geliri");
            Add("", "GL07", "Özel Yıkama Gelirleri");
            Add("", "GL08", "Diğer Hizmet Gelirleri");
            Add("", "GL09", "Yemek Satış Gelirleri");
            Add("", "GL10", "Soğuk Hava Depo Kira Gel.");
            Add("", "GL11", "Diğer Satış Gelirleri");
            Add("", "GL12", "Prim Gelirleri");
            Add("", "GL13", "64+67 Diğ.Faal.Olan Gel");
            Add("", "GL14", "Kur Farkı-646");
            Add("", "GL15", "Olağandışı Gelir Ve Karlar-679");
            Add("", "GGTOP", "Gelirler Toplamı");
            Add("", "GGKG", "Brüt Gelir Kg");
            Add("", "SFKG", "Satış Fiyat Kg");
            Add("", "NETGELIR", "Net Gelir");
            Add("", "NETKG", "Net Gelir Kg");
            Add("", "DVKG", "Döviz Gelir");
            Add("Giderler", "", "");
            Add("GD01", "GD01", "Satıştan İadeler");
            Add("GD02", "GD02", "Satış İskontoları");
            Add("GD03", "GD03", "Yemek Satış Maliyeti");
            Add("GD04", "GD04", "Satılan Malın Maliyeti");
            Add("GD05", "GD05", "Hizmet Maliy.(Yık+K.Tem+Tek.+Art.Dış Çam)");
            Add("GD06", "GD06", "Soğuk Hava Deposu Maliyeti");
            Add("GD07", "GD07", "Pazarlama Satış Ve Dağ.Gid.");
            Add("GD08", "GD08", "Yönetim Giderleri");
            Add("GD09", "GD09", "65+66+68 Diğ.Faal.Olan Giderler");
            Add("GD10", "GD10", "Finansman Giderleri");
            Add("GD11", "GD11", "Kur Farkı");
            Add("GD12", "GD12", "Döviz Faiz Giderleri");
            Add("", "GDTOP", "Gd-Giderler Toplamı");
            Add("GÇ00", "GÇ00", "İlk Madde Malzeme");
            Add("MASRAFYERİ", "190", "190-Deterjan");
            Add("MASRAFYERİ", "191", "191-K.Temiz Det");
            Add("MASRAFYERİ", "192", "192-Naylon");
            Add("MASRAFYERİ", "193", "193-Kazan Kimyasal");
            Add("MASRAFYERİ", "194", "194-Su Kimyasal");
            Add("MASRAFYERİ", "195", "195-Tuz");
            Add("MASRAFYERİ", "196", "196-Arıtma Kimyasalı");
            Add("MASRAFYERİ", "197", "197-Su Maliyeti");
            Add("MASRAFYERİ", "198", "198-Atıksu Maliyeti");
            Add("GÇ01", "GÇ01", "Personel-1");
            Add("MASRAFYERİ", "101", "101-Normal Mesai");
            Add("MASRAFYERİ", "102", "102-İkramiye Prim");
            Add("MASRAFYERİ", "103", "103-Fazla Mesai");
            Add("MASRAFYERİ", "104", "104-Sosyal Yardım");
            Add("MASRAFYERİ", "105", "105-Ssk İşsizlik");
            Add("MASRAFYERİ", "106", "106-Kıdem Tazminatı");
            Add("MASRAFYERİ", "107", "107-İhbar Tazminatı");
            Add("MASRAFYERİ", "108", "108-Doğum Ve Ölüm");
            Add("MASRAFYERİ", "109", "109-Harcırah");
            Add("MASRAFYERİ", "110", "110-Ulaşım");
            Add("MASRAFYERİ", "111", "111-Servis");
            Add("MASRAFYERİ", "112", "112-Yemek");
            Add("MASRAFYERİ", "113", "113-Giyim");
            Add("MASRAFYERİ", "114", "114-Eğitim Harcamaları");
            Add("MASRAFYERİ", "115", "115-Sağlık");
            Add("MASRAFYERİ", "116", "116-Per.Hizmet");
            Add("MASRAFYERİ", "117", "117-Stajyer Giderleri");
            Add("MASRAFYERİ", "118", "118-Dış Personel");
            Add("GÇ02", "GÇ02", "Enerji");
            Add("MASRAFYERİ", "201", "201-Elektrik");
            Add("MASRAFYERİ", "202", "202-Lng Doğalgaz");
            Add("MASRAFYERİ", "203", "203-Arıtma-Elektrik");
            Add("MASRAFYERİ", "204", "204-Su Maliyeti");
            Add("MASRAFYERİ", "205", "205-Kazan Elektrik");
            Add("GÇ03", "GÇ03", "Nakliye");
            Add("MASRAFYERİ", "3", "3-Nakliye");
            Add("GÇ04", "GÇ04", "Haberleşme");
            Add("MASRAFYERİ", "401", "401-Haberleşme");
            Add("MASRAFYERİ", "402", "402-Özel İletişim");
            Add("GÇ05", "GÇ05", "Büro Giderleri");
            Add("MASRAFYERİ", "5", "5-Büro Giderleri");
            Add("GÇ06", "GÇ06", "Bakım Onarım Giderleri");
            Add("MASRAFYERİ", "601", "601-Bina Bakım");
            Add("MASRAFYERİ", "602", "602-Yeraltı Ve Yerüstü");
            Add("MASRAFYERİ", "604", "604-Demirbaş Bakım Onarım");
            Add("MASRAFYERİ", "605", "605-Diğer Bakım");
            Add("GÇ07", "GÇ07", "Çeşitli Malzeme Giderleri");
            Add("MASRAFYERİ", "701", "701-Sarf Malzeme");
            Add("MASRAFYERİ", "702", "702-Tem.Malz.Giderleri");
            Add("MASRAFYERİ", "703", "703-Diğer Çeşitli Giderler");
            Add("GÇ08", "GÇ08", "Sigortalar");
            Add("MASRAFYERİ", "801", "801-Bina Sigortaları");
            Add("MASRAFYERİ", "802", "802-Makine Tesis");
            Add("MASRAFYERİ", "803", "803-Araç Sigortaları");
            Add("MASRAFYERİ", "804", "804-Demirbaş Sigortaları");
            Add("MASRAFYERİ", "805", "805-Diğer Sigortalar");
            Add("GÇ09", "GÇ09", "Kiralama Gideri");
            Add("MASRAFYERİ", "9", "9-Kiralama Giderleri");
            Add("GÇ10", "GÇ10", "Seyahat Giderleri");
            Add("MASRAFYERİ", "10", "10-Seyahat Giderleri");
            Add("GÇ11", "GÇ11", "Yiyecek İçecek Giderleri");
            Add("MASRAFYERİ", "11", "11-Yiyecek İçecek Giderleri");
            Add("GÇ12", "GÇ12", "Temsil Ağırlama");
            Add("MASRAFYERİ", "121", "121-Temsil Ağırlama");
            Add("MASRAFYERİ", "122", "122-Tem.Ağ.Kkeg");
            Add("GÇ13", "GÇ13", "Araç Giderleri");
            Add("MASRAFYERİ", "131", "131-Diğer Araç Bakım");
            Add("MASRAFYERİ", "132", "132-Taşıma Araçları Bakım");
            Add("MASRAFYERİ", "133", "133-Binek Araç Akaryakıt");
            Add("MASRAFYERİ", "134", "134-Taşıma Araçları Akaryakıt");
            Add("MASRAFYERİ", "135", "135-Araç Diğer Giderleri");
            Add("MASRAFYERİ", "136", "136-Diğer Araçlar Akaryakıt");
            Add("MASRAFYERİ", "137", "137-Servis Araç Akaryakıt");
            Add("GÇ14", "GÇ14", "Bilgi İşlem");
            Add("MASRAFYERİ", "14", "14-Bilgi İşlem");
            Add("GÇ15", "GÇ15", "Reklam Ve Tanıtım Giderleri");
            Add("MASRAFYERİ", "151", "151-Spons Kkedg");
            Add("MASRAFYERİ", "152", "152-Promosyon");
            Add("MASRAFYERİ", "153", "153-Tanıtım");
            Add("MASRAFYERİ", "154", "154-Tanıtım Kkeg");
            Add("MASRAFYERİ", "155", "155-Memnuniyet");
            Add("GÇ16", "GÇ16", "Diğer Çeşitli Giderler");
            Add("MASRAFYERİ", "161", "161-Danışmanlık");
            Add("MASRAFYERİ", "162", "162-Noter");
            Add("MASRAFYERİ", "163", "163-Avukatlık");
            Add("MASRAFYERİ", "168", "168-Banka Masrafları");
            Add("MASRAFYERİ", "169", "169-Ulaşım");
            Add("MASRAFYERİ", "170", "170-Tescil Plaka");
            Add("MASRAFYERİ", "172", "172-Diğer Çeşitli Giderler");
            Add("MASRAFYERİ", "173", "173-Geri Dönüşüm");
            Add("GÇ17", "GÇ17", "Dışarda Yaptırılan");
            Add("MASRAFYERİ", "17", "17-Dışarda Yaptırılan");
            Add("GÇ30", "GÇ30", "Vergi Resim Ve Harçlar");
            Add("MASRAFYERİ", "301", "301-Mtv Kkeg");
            Add("MASRAFYERİ", "302", "302-Mtv");
            Add("MASRAFYERİ", "399", "399-Diğ.Vergi Harçlar");
            Add("GÇ31", "GÇ31", "Kanunen Kabul Edilmeyen Giderler");
            Add("MASRAFYERİ", "311", "311-Kan.Kab.Edilmeyen Giderler");
            Add("MASRAFYERİ", "312", "312-Geri Dönüşüm");
            Add("MASRAFYERİ", "313", "313-Özel İşlem");
            Add("MASRAFYERİ", "314", "314-Binek Araç Yakıt K.K.E.G. Ve Kdv'Si");
            Add("MASRAFYERİ", "316", "316-Kur.Bak.Kap.");
            Add("MASRAFYERİ", "317", "317-Bağış Ve Yardımlar");
            Add("MASRAFYERİ", "318", "318-Binek Araç Diğer K.K.E.G. Ve Kdv'Si");
            Add("GÇ32", "GÇ32", "Amortismanlar");
            Add("MASRAFYERİ", "32", "32-Amortismanlar");
            Add("GÇ33", "GÇ33", "Fınansman Gıderlerı");
            Add("MASRAFYERİ", "1", "Genel Proje");
            Add("GÇ34", "GÇ34", "Kur Farkı");
            Add("", "GÇTOP", "Giderler Toplamı");
            Add("", "GÇKG", "Kg Başına Genel Maliyet");
            Add("", "AHKG", "Amortisman Hariç Kg");
            Add("", "EBKG", "E Bitda Kg");
            Add("", "DGKG", "Döviz Gider/Kg Başına");
            Add("", "KAR", "Kar");
            Add("", "AHKAR", "Amortisman Hariç Kar-Zarar");
            Add("", "EBITDA", "E Bitda");
            Add("", "EBDVZ", "E Bitda Döviz");
            Add("", "EBORAN", "E Bitda Oran");
            foreach (Row row in rows)
            {
                if (row == null || !string.Equals(row.Code, "NETGELIR", StringComparison.OrdinalIgnoreCase))
                    continue;
                row.ReportSort = 35;
                row.Group = "Toplam";
            }

            return rows;
        }

        static decimal AmountOf(IDictionary<string, decimal> amounts, string code)
        {
            if (amounts == null || string.IsNullOrWhiteSpace(code))
                return 0m;
            string key = code.Trim();
            decimal exact;
            if (amounts.TryGetValue(key, out exact))
                return exact;
            string bare = Bare(key);
            decimal total = 0m;
            bool found = false;
            foreach (KeyValuePair<string, decimal> pair in amounts)
            {
                string other = (pair.Key ?? "").Trim();
                if (string.Equals(other, key, StringComparison.OrdinalIgnoreCase)
                    || (bare.Length > 0 && string.Equals(Bare(other), bare, StringComparison.OrdinalIgnoreCase)))
                {
                    total += pair.Value;
                    found = true;
                }
            }
            return found ? total : 0m;
        }

        static string Bare(string code)
        {
            string bare = (code ?? "").Trim().TrimStart('0');
            return bare.Length == 0 ? "0" : bare;
        }

        static string Text(string value)
        {
            return (value ?? "").Trim();
        }

        static string Cell(DataRow row, string column)
        {
            if (row == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return "";
            return Convert.ToString(row[column]).Trim();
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

        static bool Flag(string value)
        {
            string text = Text(value);
            return text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
        }

        static bool Flag(DataRow row, string column)
        {
            if (row == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return false;
            object value = row[column];
            if (value is bool bit)
                return bit;
            return Flag(Convert.ToString(value));
        }
    }
}
