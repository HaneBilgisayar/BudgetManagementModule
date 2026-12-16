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
                        ActualField = Text(reader.GetAttribute("Actual"))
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
            table.Columns["Marker"].DefaultValue = "";
            table.Columns["Code"].DefaultValue = "";
            table.Columns["Name"].DefaultValue = "";
            table.Columns["BudgetField"].DefaultValue = "";
            table.Columns["ActualField"].DefaultValue = "";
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
                    ActualField = Cell(data, "ActualField")
                });
            }
            return rows;
        }

        public static string Validate(DataTable table, ICollection<string> budgetCodes, ICollection<string> actualCodes)
        {
            HashSet<string> budget = new HashSet<string>(budgetCodes ?? new string[0], StringComparer.OrdinalIgnoreCase);
            HashSet<string> actual = new HashSet<string>(actualCodes ?? new string[0], StringComparer.OrdinalIgnoreCase);
            foreach (Row row in FromTable(table))
            {
                string label = row.Code.Length == 0 ? row.Name : row.Code;
                if (row.BudgetField.Length > 0 && !budget.Contains(row.BudgetField))
                    return "Bütçe Alan, Bütçe Kapak satırlarında yok: " + label + " / " + row.BudgetField;
                if (row.ActualField.Length > 0 && !actual.Contains(row.ActualField))
                    return "Kapak Alan, Fiili Kapak satırlarında yok: " + label + " / " + row.ActualField;
            }
            return null;
        }

        public static List<Row> Catalog()
        {
            List<Row> rows = new List<Row>();
            void Add(string marker, string code, string name)
            {
                rows.Add(new Row
                {
                    Sort = (rows.Count + 1) * 10,
                    Marker = marker ?? "",
                    Code = code ?? "",
                    Name = name ?? ""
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

            return rows;
        }

        static decimal AmountOf(IDictionary<string, decimal> amounts, string code)
        {
            if (amounts == null || string.IsNullOrWhiteSpace(code))
                return 0m;
            decimal amount;
            if (amounts.TryGetValue(code, out amount))
                return amount;
            foreach (KeyValuePair<string, decimal> pair in amounts)
            {
                if (string.Equals((pair.Key ?? "").Trim(), code.Trim(), StringComparison.OrdinalIgnoreCase))
                    return pair.Value;
            }
            return 0m;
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
    }
}
