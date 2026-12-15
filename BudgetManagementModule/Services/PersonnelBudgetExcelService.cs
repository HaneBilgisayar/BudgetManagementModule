using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BudgetManagementModule.Common;
using ClosedXML.Excel;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public sealed class PersonnelExcelLine
    {
        public int Row;
        public string ExcelName = string.Empty;
        public int LineId;
        public string Code = string.Empty;
        public string Name = string.Empty;
        public int[] Pax = new int[13];
        public string Status = string.Empty;
        public bool Matched => LineId > 0;
    }

    public sealed class PersonnelExcelResult
    {
        public string Error;
        public int Year;
        public bool ByProject;
        public List<PersonnelExcelLine> Lines = new List<PersonnelExcelLine>();
        public List<PersonnelCard> Cards = new List<PersonnelCard>();
    }

    public sealed class PersonnelCard
    {
        public int Id;
        public string Code = string.Empty;
        public string Name = string.Empty;
        public string Display => Code.Length == 0 ? Name : Code + " - " + Name;
    }

    /// <summary>
    /// Personel bütçe Excel aktarımı. İlk sayfa: ad kolonu ve 12 ay tarih başlığı.
    /// Örnek başlık "BÜTÇE / PROJE". TOPLAM satırı yazılmaz.
    /// </summary>
    public static class PersonnelBudgetExcelService
    {
        public static PersonnelExcelResult Read(string path, bool byProject)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (XLWorkbook workbook = new XLWorkbook(stream))
                {
                    IXLWorksheet sheet = workbook.Worksheets.FirstOrDefault();
                    if (sheet == null)
                        return new PersonnelExcelResult { Error = T("Sayfa yok.") };
                    PersonnelExcelResult result = ReadSheet(sheet, byProject);
                    if (result.Error == null)
                        Match(result);
                    return result;
                }
            }
            catch (Exception ex)
            {
                return new PersonnelExcelResult { Error = ex.Message };
            }
        }

        static string T(string key)
        {
            return SLanguage.GetString(key);
        }

        sealed class Header
        {
            public int NameColumn;
            public int DataRow;
            public int Year;
            public int[] MonthColumns = new int[13];
        }

        static PersonnelExcelResult ReadSheet(IXLWorksheet sheet, bool byProject)
        {
            Header header = FindHeader(sheet);
            if (header == null)
                return new PersonnelExcelResult { Error = T("Başlık bulunamadı. Ad kolonu BÜTÇE / PROJE, yanındaki başlıklar ay tarihidir.") };

            PersonnelExcelResult result = new PersonnelExcelResult { Year = header.Year, ByProject = byProject };
            int lastRow = sheet.LastRowUsed()?.RowNumber() ?? header.DataRow;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int row = header.DataRow; row <= lastRow; row++)
            {
                string name = ExcelCells.Code(sheet.Cell(row, header.NameColumn));
                if (name.Length == 0)
                    continue;
                if (IsTotal(name))
                    continue;
                PersonnelExcelLine line = new PersonnelExcelLine { Row = row, ExcelName = name };
                for (int month = 1; month <= 12; month++)
                    line.Pax[month] = People(sheet.Cell(row, header.MonthColumns[month]));
                string key = Fold(name);
                if (!seen.Add(key))
                    line.Status = T("Dosyada tekrar");
                result.Lines.Add(line);
            }
            if (result.Lines.Count == 0)
                result.Error = T("Aktarılacak satır yok.");
            return result;
        }

        static Header FindHeader(IXLWorksheet sheet)
        {
            int lastRow = Math.Min(sheet.LastRowUsed()?.RowNumber() ?? 1, 20);
            int lastColumn = Math.Min(sheet.LastColumnUsed()?.ColumnNumber() ?? 1, 30);
            for (int row = 1; row <= lastRow; row++)
            {
                for (int column = 1; column <= lastColumn; column++)
                {
                    if (!IsNameHeader(ExcelCells.Text(sheet.Cell(row, column))))
                        continue;
                    Header header = Months(sheet, row, column, lastColumn);
                    if (header == null && row < lastRow)
                        header = Months(sheet, row + 1, column, lastColumn);
                    if (header == null)
                        continue;
                    header.NameColumn = column;
                    header.DataRow = header.DataRow + 1;
                    return header;
                }
            }
            return null;
        }

        static Header Months(IXLWorksheet sheet, int row, int nameColumn, int lastColumn)
        {
            Dictionary<int, int> months = new Dictionary<int, int>();
            int year = 0;
            for (int column = 1; column <= lastColumn; column++)
            {
                if (column == nameColumn)
                    continue;
                if (!ExcelCells.TryMonth(sheet.Cell(row, column), out DateTime date))
                    continue;
                if (year == 0)
                    year = date.Year;
                if (date.Year != year || months.ContainsKey(date.Month))
                    continue;
                months[date.Month] = column;
            }
            if (year == 0 || !Enumerable.Range(1, 12).All(months.ContainsKey))
                return null;
            Header header = new Header { Year = year, DataRow = row };
            for (int month = 1; month <= 12; month++)
                header.MonthColumns[month] = months[month];
            return header;
        }

        static bool IsNameHeader(string text)
        {
            string key = ExcelCells.Key(text);
            if (key.Length == 0)
                return false;
            return key.Contains("PROJE") || key.Contains("DEPARTMAN");
        }

        static bool IsTotal(string name)
        {
            return string.Equals(ExcelCells.Key(name), "TOPLAM", StringComparison.Ordinal);
        }

        static int People(IXLCell cell)
        {
            decimal value = ExcelCells.Number(cell);
            if (value < 0)
                value = 0;
            if (value > int.MaxValue)
                value = int.MaxValue;
            return (int)decimal.Round(value, 0, MidpointRounding.AwayFromZero);
        }

        static void Match(PersonnelExcelResult result)
        {
            result.Cards = Cards(result.ByProject);
            Dictionary<string, List<PersonnelCard>> cards = Index(result.Cards);
            HashSet<int> used = new HashSet<int>();
            foreach (PersonnelExcelLine line in result.Lines)
            {
                if (line.Status.Length > 0)
                    continue;
                if (!cards.TryGetValue(Fold(line.ExcelName), out List<PersonnelCard> found) || found.Count == 0)
                {
                    line.Status = result.ByProject ? T("Proje kartı yok") : T("Departman kartı yok");
                    continue;
                }
                if (found.Count > 1)
                {
                    line.Status = T("Birden fazla kart");
                    continue;
                }
                if (!used.Add(found[0].Id))
                {
                    line.Status = T("Bu kart başka satırda");
                    continue;
                }
                line.LineId = found[0].Id;
                line.Code = found[0].Code;
                line.Name = found[0].Name;
                line.Status = T("Eşleşti");
            }
        }

        public static List<PersonnelCard> Cards(bool byProject)
        {
            List<PersonnelCard> list = new List<PersonnelCard>();
            System.Data.DataTable table = byProject ? BudgetLookupData.Projects() : BudgetLookupData.Departments();
            string codeColumn = byProject ? "ProjectCode" : "DepartmentCode";
            string nameColumn = byProject ? "ProjectName" : "DepartmentName";
            foreach (System.Data.DataRow row in table.Rows)
            {
                PersonnelCard card = new PersonnelCard
                {
                    Id = BudgetDb.Int(row["RecId"]),
                    Code = BudgetDb.Str(row[codeColumn]),
                    Name = BudgetDb.Str(row[nameColumn])
                };
                if (card.Id <= 0 || (card.Code.Length == 0 && card.Name.Length == 0))
                    continue;
                if (IsTotal(card.Name) || string.Equals(card.Code, "DEP.019", StringComparison.OrdinalIgnoreCase))
                    continue;
                list.Add(card);
            }
            return list;
        }

        static Dictionary<string, List<PersonnelCard>> Index(List<PersonnelCard> cards)
        {
            Dictionary<string, List<PersonnelCard>> map = new Dictionary<string, List<PersonnelCard>>(StringComparer.OrdinalIgnoreCase);
            foreach (PersonnelCard card in cards)
            {
                Add(map, card.Code, card);
                Add(map, card.Name, card);
            }
            return map;
        }

        static void Add(Dictionary<string, List<PersonnelCard>> map, string value, PersonnelCard card)
        {
            string key = Fold(value);
            if (key.Length == 0)
                return;
            if (!map.TryGetValue(key, out List<PersonnelCard> list))
            {
                list = new List<PersonnelCard>();
                map[key] = list;
            }
            if (!list.Exists(item => item.Id == card.Id))
                list.Add(card);
        }

        static string Fold(string value)
        {
            string text = ExcelCells.Normalize(value);
            if (text.Length == 0)
                return string.Empty;
            bool digits = true;
            foreach (char ch in text)
            {
                if (ch < '0' || ch > '9')
                {
                    digits = false;
                    break;
                }
            }
            if (!digits)
                return text;
            string trimmed = text.TrimStart('0');
            return trimmed.Length == 0 ? "0" : trimmed;
        }
    }
}
