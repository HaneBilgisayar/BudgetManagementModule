using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using ClosedXML.Excel;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public sealed class GroupExcelCard
    {
        public int Row { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public short BudgetType { get; set; }
        public string TypeName { get; set; } = "";
        public bool SideSet { get; set; }
        public bool Income { get; set; }
        public int? IncomeOrder { get; set; }
        public int? ExpenseOrder { get; set; }
        public string WorkplaceCode { get; set; } = "";
        public int WorkplaceId { get; set; }
        public string Explanation { get; set; } = "";
        public bool InUse { get; set; } = true;
        public int RecId { get; set; }
        public string Status { get; set; } = "";

        public bool Ready => Status == GroupExcelImportService.NewCard || Status == GroupExcelImportService.UpdateCard;
    }

    public sealed class GroupExcelCoverLine
    {
        public int Row { get; set; }
        public int Sort { get; set; }
        public string Code { get; set; } = "";
        public string Report { get; set; } = "";
        public string Line { get; set; } = "";
        public int RecId { get; set; }
        public string Status { get; set; } = "";

        public bool Ready => Status == GroupExcelImportService.NewCard || Status == GroupExcelImportService.UpdateCard;
    }

    public sealed class GroupExcelFile
    {
        public string Error { get; set; }
        public bool GroupSheet { get; set; }
        public bool CoverSheet { get; set; }
        public string GroupError { get; set; }
        public string CoverError { get; set; }
        public List<GroupExcelCard> Groups { get; } = new List<GroupExcelCard>();
        public List<GroupExcelCoverLine> Cover { get; } = new List<GroupExcelCoverLine>();
    }

    /// <summary>
    /// Bütçe grup kartı ve bütçe kapak kartı. Sayfa adı aranmaz; kolon başlığına göre okunur.
    /// Grup kartı, bütçe tipi dosyadaki kartı yazar.
    /// Kapak satırı sıra, kod, rapor ve satırdır. Kartın tipi Bütçe Kapak olur.
    /// </summary>
    public static class GroupExcelImportService
    {
        public const string NewCard = "Yeni";
        public const string UpdateCard = "Güncellenecek";
        public const string Written = "Yazıldı";

        const string GroupSheetName = "Grup Kartları";
        const string CoverSheetName = "Bütçe Kapak";

        static string T(string key)
        {
            return SLanguage.GetString(key);
        }

        public static GroupExcelFile Read(string path)
        {
            GroupExcelFile file = new GroupExcelFile();
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (XLWorkbook workbook = new XLWorkbook(stream))
                {
                    foreach (IXLWorksheet sheet in workbook.Worksheets)
                        ReadSheet(sheet, file);
                    if (!file.GroupSheet && !file.CoverSheet)
                    {
                        file.Error = T("Dosyada kod kolonu yok. İlk satırda sıra, kod ve rapor başlıkları olmalıdır.");
                        return file;
                    }
                }
                if (file.Error == null)
                    Recheck(file);
            }
            catch (Exception ex)
            {
                file.Error = ex.Message;
            }
            return file;
        }

        /// <summary>Ekranda değişen satırı yeniden okur. Eksik alan durur, tamamlanan satır yazılacak duruma geçer.</summary>
        public static void Recheck(GroupExcelFile file)
        {
            if (file == null)
                return;
            PrepareCards(file);
            Match(file);
            PrepareCover(file);
            MatchCover(file);
        }

        public static string Write(GroupExcelFile file)
        {
            if (file == null)
                return T("Önce Excel dosyası seçin.");
            List<GroupExcelCard> cards = file.Groups.Where(card => card.Ready).ToList();
            List<GroupExcelCard> coverCards = file.Cover.Where(line => line.Ready).Select(AsCoverCard).ToList();
            if (cards.Count == 0 && coverCards.Count == 0)
                return T("Yazılacak satır yok.");

            if (cards.Count > 0)
            {
                string error = WriteCards(cards);
                if (error != null)
                    return error;
                foreach (GroupExcelCard card in cards)
                    card.Status = Written;
            }
            if (coverCards.Count == 0)
                return null;
            string coverError = WriteCards(coverCards);
            if (coverError != null)
            {
                return cards.Count > 0
                    ? T("Grup kartları yazıldı. Kapak kartları yazılamadı.") + " " + coverError
                    : coverError;
            }
            foreach (GroupExcelCoverLine line in file.Cover)
            {
                if (line.Ready)
                    line.Status = Written;
            }
            return null;
        }

        public static void WriteTemplate(string path)
        {
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet groups = book.Worksheets.Add(GroupSheetName);
                WriteHeader(groups, "Grup Kodu", "Grup Adı", "Bütçe Tipi", "Gelir / Gider", "Gelir Sıra No", "Gider Sıra No", "İşyeri Kodu", "Açıklama", "Kullanımda");
                IXLWorksheet cover = book.Worksheets.Add(CoverSheetName);
                WriteHeader(cover, "Sıra", "Kod", "Rapor", "Satır");
                cover.Cell(2, 1).Value = 1;
                cover.Cell(2, 2).Value = "KP001";
                cover.Cell(2, 3).Value = "Yıkama Deterjan Giderleri";
                cover.Cell(3, 1).Value = 2;
                cover.Cell(3, 2).Value = "KP002";
                cover.Cell(3, 3).Value = "Kuru Temizleme Deterjan Giderleri";
                IXLWorksheet note = book.Worksheets.Add("Açıklama");
                string[] lines =
                {
                    "Sayfa adı serbesttir. Kolon başlığına göre okunur.",
                    "Grup kodu ve grup adı olan sayfa bütçe grup kartını yazar. Aynı şirket, iş yeri, bütçe tipi ve grup kodu varsa kart güncellenir. Dosyada olmayan kart durur.",
                    "Sıra, kod ve rapor kolonları kapak kartını yazar. Kartın bütçe tipi Bütçe Kapak olur. Aynı kod varsa kart güncellenir. Dosyada olmayan kapak kartı durur.",
                    "Rapor, raporda görünen başlıktır. Satır boş kalabilir; ekranda doldurulur.",
                    "Bütçe tipi: Satış Bütçesi, Muhasebe Bütçesi, Personel Bütçesi, Döviz Kuru Bütçesi, Sabit Kıymet, Bütçe Kapak, Diğer.",
                    "Gelir / Gider: Gelir veya Gider. Boşsa Gider. Gelir kartında gider sıra no, gider kartında gelir sıra no yazılmaz.",
                    "İşyeri kodu boşsa kart şirkete yazılır. Doluysa iş yeri kartındaki kod ile aynı olmalıdır."
                };
                for (int i = 0; i < lines.Length; i++)
                {
                    note.Cell(i + 1, 1).Value = lines[i];
                }
                note.Column(1).Width = 140;
                book.SaveAs(path);
            }
        }

        static void WriteHeader(IXLWorksheet sheet, params string[] captions)
        {
            for (int i = 0; i < captions.Length; i++)
            {
                IXLCell cell = sheet.Cell(1, i + 1);
                cell.Value = captions[i];
                cell.Style.Font.Bold = true;
            }
            sheet.SheetView.FreezeRows(1);
            sheet.Columns().AdjustToContents();
        }

        static void ReadSheet(IXLWorksheet sheet, GroupExcelFile file)
        {
            HeaderMap cover = FindHeader(sheet, CoverHeads, "Code") ?? FindHeader(sheet, CoverHeads, "Report");
            HeaderMap group = FindHeader(sheet, GroupHeads, "Name") ?? FindHeader(sheet, GroupHeads, "Code");
            bool coverSheet = cover != null && (cover.Columns.ContainsKey("Report") || cover.Columns.ContainsKey("Line") || cover.Columns.ContainsKey("Sort"));
            bool groupSheet = group != null && (group.Columns.ContainsKey("Name") || group.Columns.ContainsKey("Type") || group.Columns.ContainsKey("Side") || group.Columns.ContainsKey("Workplace") || group.Columns.ContainsKey("IncomeOrder") || group.Columns.ContainsKey("ExpenseOrder"));
            if (coverSheet && groupSheet)
            {
                if (cover.Columns.ContainsKey("Report"))
                    groupSheet = false;
                else
                    coverSheet = false;
            }
            if (coverSheet)
                ReadCover(sheet, file);
            else if (groupSheet)
                ReadGroups(sheet, file);
        }

        static void ReadGroups(IXLWorksheet sheet, GroupExcelFile file)
        {
            file.GroupSheet = true;
            HeaderMap header = FindHeader(sheet, GroupHeads, "Code") ?? FindHeader(sheet, GroupHeads, "Name");
            if (header == null)
            {
                file.GroupError = T("Grup kodu veya grup adı kolonu yok.");
                return;
            }
            int lastRow = sheet.LastRowUsed()?.RowNumber() ?? header.Row;
            for (int row = header.Row + 1; row <= lastRow; row++)
            {
                string code = CellCode(sheet, row, header, "Code");
                string name = CellText(sheet, row, header, "Name");
                string typeText = CellCode(sheet, row, header, "Type");
                string sideText = CellText(sheet, row, header, "Side");
                string incomeText = CellCode(sheet, row, header, "IncomeOrder");
                string expenseText = CellCode(sheet, row, header, "ExpenseOrder");
                string workplace = CellCode(sheet, row, header, "Workplace");
                string explanation = CellText(sheet, row, header, "Explanation");
                string inUseText = CellCode(sheet, row, header, "InUse");
                if (code.Length == 0 && name.Length == 0 && typeText.Length == 0 && workplace.Length == 0 && explanation.Length == 0)
                    continue;

                GroupExcelCard card = new GroupExcelCard
                {
                    Row = row,
                    Code = code.Trim(),
                    Name = name.Trim(),
                    WorkplaceCode = workplace.Trim(),
                    Explanation = explanation.Trim(),
                    InUse = true
                };
                if (TryType(typeText, out short budgetType))
                    card.BudgetType = budgetType;
                bool income = false;
                if (sideText.Trim().Length == 0 || TrySide(sideText, out income))
                {
                    card.SideSet = true;
                    card.Income = income;
                }
                if (TryOrder(incomeText, out int? incomeOrder))
                    card.IncomeOrder = incomeOrder;
                if (TryOrder(expenseText, out int? expenseOrder))
                    card.ExpenseOrder = expenseOrder;
                if (TryFlag(inUseText, true, out bool inUse))
                    card.InUse = inUse;
                file.Groups.Add(card);
            }
        }

        static void ReadCover(IXLWorksheet sheet, GroupExcelFile file)
        {
            file.CoverSheet = true;
            HeaderMap header = FindHeader(sheet, CoverHeads, "Code") ?? FindHeader(sheet, CoverHeads, "Report");
            if (header == null)
            {
                file.CoverError = T("Kod veya rapor kolonu yok.");
                return;
            }
            int lastRow = sheet.LastRowUsed()?.RowNumber() ?? header.Row;
            for (int row = header.Row + 1; row <= lastRow; row++)
            {
                string sortText = CellCode(sheet, row, header, "Sort");
                string code = CellCode(sheet, row, header, "Code").Trim();
                string report = CellText(sheet, row, header, "Report").Trim();
                string lineText = CellText(sheet, row, header, "Line").Trim();
                if (sortText.Length == 0 && code.Length == 0 && report.Length == 0 && lineText.Length == 0)
                    continue;
                GroupExcelCoverLine line = new GroupExcelCoverLine
                {
                    Row = row,
                    Code = code,
                    Report = report,
                    Line = lineText
                };
                if (TryOrder(sortText, out int? sort))
                    line.Sort = sort ?? 0;
                file.Cover.Add(line);
            }
        }

        static GroupExcelCard AsCoverCard(GroupExcelCoverLine line)
        {
            string report = (line.Report ?? string.Empty).Trim();
            string rowText = (line.Line ?? string.Empty).Trim();
            return new GroupExcelCard
            {
                Code = (line.Code ?? string.Empty).Trim(),
                Name = report.Length > 0 ? report : rowText,
                Explanation = report.Length > 0 ? rowText : string.Empty,
                BudgetType = BudgetManagementConsts.CoverBudgetType,
                SideSet = true,
                Income = false,
                ExpenseOrder = line.Sort > 0 ? line.Sort : (int?)null,
                InUse = true,
                RecId = line.RecId
            };
        }

        static void PrepareCards(GroupExcelFile file)
        {
            foreach (GroupExcelCard card in file.Groups)
            {
                card.RecId = 0;
                card.WorkplaceId = 0;
                card.Code = (card.Code ?? string.Empty).Trim();
                card.Name = (card.Name ?? string.Empty).Trim();
                card.WorkplaceCode = (card.WorkplaceCode ?? string.Empty).Trim();
                card.Explanation = (card.Explanation ?? string.Empty).Trim();
                if (card.SideSet)
                {
                    if (card.Income)
                        card.ExpenseOrder = null;
                    else
                        card.IncomeOrder = null;
                }
                card.Status = CardProblem(card) ?? string.Empty;
                if (card.Status.Length == 0 && card.BudgetType > 0)
                    card.TypeName = TypeName(card.BudgetType);
            }
        }

        static string CardProblem(GroupExcelCard card)
        {
            if (card.Code.Length == 0 || card.Name.Length == 0)
                return T("Grup kodu ve grup adı birlikte yazılır.");
            if (card.Code.Length > 100)
                return T("Grup kodu 100 karakteri aşamaz.");
            if (card.Name.Length > 1000)
                return T("Grup adı 1000 karakteri aşamaz.");
            if (card.Explanation.Length > 100)
                return T("Açıklama 100 karakteri aşamaz.");
            if (!KnownType(card.BudgetType))
                return T("Bütçe tipi seçin.");
            if (!card.SideSet)
                return T("Gelir / Gider seçin.");
            return null;
        }

        static bool KnownType(short type)
        {
            return type == BudgetManagementConsts.SalesBudgetType
                || type == BudgetManagementConsts.GLAccountBudgetType
                || type == BudgetManagementConsts.PersonnelBudgetType
                || type == BudgetManagementConsts.ForexBudgetType
                || type == BudgetManagementConsts.FixedAssetBudgetType
                || type == BudgetManagementConsts.CoverBudgetType
                || type == BudgetManagementConsts.OtherBudgetType;
        }

        static void PrepareCover(GroupExcelFile file)
        {
            if (!file.CoverSheet || file.Cover.Count == 0)
                return;
            file.CoverError = null;
            foreach (GroupExcelCoverLine line in file.Cover)
            {
                line.RecId = 0;
                line.Code = (line.Code ?? string.Empty).Trim();
                line.Report = (line.Report ?? string.Empty).Trim();
                line.Line = (line.Line ?? string.Empty).Trim();
                line.Status = CoverProblem(line) ?? string.Empty;
            }
            MarkCoverDuplicates(file.Cover);
        }

        static string CoverProblem(GroupExcelCoverLine line)
        {
            if (line.Code.Length == 0)
                return T("Kod yazın.");
            if (line.Code.Length > 100)
                return T("Kod 100 karakteri aşamaz.");
            if (line.Report.Length == 0 && line.Line.Length == 0)
                return T("Rapor yazın.");
            if (line.Report.Length > 1000)
                return T("Rapor 1000 karakteri aşamaz.");
            if (line.Report.Length > 0 && line.Line.Length > 100)
                return T("Satır 100 karakteri aşamaz.");
            if (line.Report.Length == 0 && line.Line.Length > 1000)
                return T("Satır 1000 karakteri aşamaz.");
            return null;
        }

        static void MarkCoverDuplicates(List<GroupExcelCoverLine> lines)
        {
            Dictionary<string, List<GroupExcelCoverLine>> groups = new Dictionary<string, List<GroupExcelCoverLine>>(StringComparer.OrdinalIgnoreCase);
            foreach (GroupExcelCoverLine line in lines)
            {
                if (line.Status.Length > 0 || line.Code.Length == 0)
                    continue;
                string key = CodeKey(line.Code);
                if (!groups.TryGetValue(key, out List<GroupExcelCoverLine> list))
                {
                    list = new List<GroupExcelCoverLine>();
                    groups[key] = list;
                }
                list.Add(line);
            }
            foreach (List<GroupExcelCoverLine> list in groups.Values)
            {
                if (list.Count < 2)
                    continue;
                foreach (GroupExcelCoverLine line in list)
                    line.Status = T("Aynı kod dosyada tekrarlı.");
            }
        }

        static void MatchCover(GroupExcelFile file)
        {
            if (!file.CoverSheet || file.Cover.Count == 0 || file.Cover.All(line => line.Status.Length > 0))
                return;
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                file.CoverError = T("Şirket seçili değil.");
                return;
            }
            file.CoverError = null;
            DataTable cards = BudgetDb.Query("GroupExcelCoverCards", @"
SELECT RecId, BudgetGroupCode, ISNULL(IsDeleted, 0) AS IsDeleted
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND BudgetType = @BudgetType AND ISNULL(WorkplaceId, 0) = 0",
                BudgetDb.Args("CompanyId", companyId, "BudgetType", BudgetManagementConsts.CoverBudgetType));
            Dictionary<string, List<CardHit>> existing = new Dictionary<string, List<CardHit>>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in cards.Rows)
            {
                string key = CodeKey(BudgetDb.Str(row["BudgetGroupCode"]));
                if (!existing.TryGetValue(key, out List<CardHit> list))
                {
                    list = new List<CardHit>();
                    existing[key] = list;
                }
                list.Add(new CardHit { RecId = BudgetDb.Int(row["RecId"]), Deleted = BudgetDb.Int(row["IsDeleted"]) != 0 });
            }
            foreach (GroupExcelCoverLine line in file.Cover)
            {
                if (line.Status.Length > 0)
                    continue;
                if (!existing.TryGetValue(CodeKey(line.Code), out List<CardHit> hits) || hits.Count == 0)
                {
                    line.Status = NewCard;
                    continue;
                }
                List<CardHit> live = hits.Where(hit => !hit.Deleted).ToList();
                if (live.Count > 1)
                {
                    line.Status = T("Veritabanında birden fazla kart var.");
                    continue;
                }
                line.RecId = live.Count == 1 ? live[0].RecId : hits[0].RecId;
                line.Status = UpdateCard;
            }
        }

        static void Match(GroupExcelFile file)
        {
            if (!file.GroupSheet || file.Groups.Count == 0)
                return;
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                file.GroupError = T("Şirket seçili değil.");
                return;
            }
            file.GroupError = null;

            Dictionary<string, List<int>> places = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            DataTable workplaces = BudgetDb.Query("GroupExcelWorkplace", @"
SELECT RecId, WorkplaceCode
FROM Erp_Workplace WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0", BudgetDb.Args("CompanyId", companyId));
            foreach (DataRow row in workplaces.Rows)
            {
                string key = CodeKey(BudgetDb.Str(row["WorkplaceCode"]));
                if (key.Length == 0)
                    continue;
                if (!places.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>();
                    places[key] = list;
                }
                list.Add(BudgetDb.Int(row["RecId"]));
            }

            foreach (GroupExcelCard card in file.Groups)
            {
                if (card.Status.Length > 0 || card.WorkplaceCode.Length == 0)
                    continue;
                if (!TryPlace(places, card.WorkplaceCode, out int workplaceId, out string error))
                    card.Status = error;
                else
                    card.WorkplaceId = workplaceId;
            }

            MarkDuplicates(file.Groups);

            DataTable cards = BudgetDb.Query("GroupExcelCards", @"
SELECT RecId, WorkplaceId, BudgetType, BudgetGroupCode, ISNULL(IsDeleted, 0) AS IsDeleted
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId", BudgetDb.Args("CompanyId", companyId));
            Dictionary<string, List<CardHit>> existing = new Dictionary<string, List<CardHit>>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in cards.Rows)
            {
                int workplaceId = BudgetDb.Int(row["WorkplaceId"]);
                string key = CardKey(workplaceId, BudgetDb.Int(row["BudgetType"]), BudgetDb.Str(row["BudgetGroupCode"]));
                if (!existing.TryGetValue(key, out List<CardHit> list))
                {
                    list = new List<CardHit>();
                    existing[key] = list;
                }
                list.Add(new CardHit { RecId = BudgetDb.Int(row["RecId"]), Deleted = BudgetDb.Int(row["IsDeleted"]) != 0 });
            }

            foreach (GroupExcelCard card in file.Groups)
            {
                if (card.Status.Length > 0)
                    continue;
                string key = CardKey(card.WorkplaceId, card.BudgetType, card.Code);
                if (!existing.TryGetValue(key, out List<CardHit> hits) || hits.Count == 0)
                {
                    card.Status = NewCard;
                    continue;
                }
                List<CardHit> live = hits.Where(hit => !hit.Deleted).ToList();
                if (live.Count > 1)
                {
                    card.Status = T("Veritabanında birden fazla kart var.");
                    continue;
                }
                card.RecId = live.Count == 1 ? live[0].RecId : hits[0].RecId;
                card.Status = UpdateCard;
            }
        }

        static void MarkDuplicates(List<GroupExcelCard> cards)
        {
            Dictionary<string, List<GroupExcelCard>> groups = new Dictionary<string, List<GroupExcelCard>>(StringComparer.OrdinalIgnoreCase);
            foreach (GroupExcelCard card in cards)
            {
                if (card.Status.Length > 0)
                    continue;
                string key = CardKey(card.WorkplaceId, card.BudgetType, card.Code);
                if (!groups.TryGetValue(key, out List<GroupExcelCard> list))
                {
                    list = new List<GroupExcelCard>();
                    groups[key] = list;
                }
                list.Add(card);
            }
            foreach (List<GroupExcelCard> list in groups.Values)
            {
                if (list.Count < 2)
                    continue;
                foreach (GroupExcelCard card in list)
                    card.Status = T("Aynı kart dosyada tekrarlı.");
            }
        }

        static bool TryPlace(Dictionary<string, List<int>> places, string code, out int workplaceId, out string error)
        {
            workplaceId = 0;
            error = null;
            string key = CodeKey(code);
            if (!places.TryGetValue(key, out List<int> list))
            {
                string loose = Loose(key);
                list = places.Where(item => Loose(item.Key) == loose).SelectMany(item => item.Value).Distinct().ToList();
            }
            if (list.Count == 0)
            {
                error = T("İş yeri kodu yok.") + " " + code;
                return false;
            }
            if (list.Count > 1)
            {
                error = T("İş yeri kodu birden fazla.") + " " + code;
                return false;
            }
            workplaceId = list[0];
            return true;
        }

        static string WriteCards(List<GroupExcelCard> cards)
        {
            int companyId = BudgetDb.CompanyId;
            int userId = BudgetDb.UserId;
            if (companyId <= 0)
                return T("Şirket seçili değil.");
            StringBuilder sql = new StringBuilder();
            foreach (GroupExcelCard card in cards)
            {
                int? income = card.Income ? card.IncomeOrder : null;
                int? expense = card.Income ? null : card.ExpenseOrder;
                if (card.RecId > 0)
                {
                    sql.Append("UPDATE Erp_BudgetMainGroup SET BudgetGroupName = ").Append(BudgetSql.Literal(card.Name));
                    sql.Append(", Explanation = ").Append(BudgetSql.Literal(card.Explanation));
                    sql.Append(", CDType = ").Append(card.Income ? "0" : "1");
                    sql.Append(", InUse = ").Append(card.InUse ? "1" : "0");
                    sql.Append(", IncomeOrderNo = ").Append(SqlInt(income));
                    sql.Append(", ExpenseOrderNo = ").Append(SqlInt(expense));
                    sql.Append(", IsDeleted = 0, DeletedAt = NULL, DeletedBy = NULL, UpdatedAt = GETDATE(), UpdatedBy = ").Append(userId.ToString(CultureInfo.InvariantCulture));
                    sql.Append(" WHERE RecId = ").Append(card.RecId.ToString(CultureInfo.InvariantCulture));
                    sql.Append(" AND CompanyId = ").Append(companyId.ToString(CultureInfo.InvariantCulture)).AppendLine(";");
                }
                else
                {
                    sql.Append("INSERT INTO Erp_BudgetMainGroup (CompanyId, WorkplaceId, BudgetType, BudgetGroupCode, BudgetGroupName, Explanation, CDType, InUse, IncomeOrderNo, ExpenseOrderNo, InsertedAt, InsertedBy, IsDeleted) VALUES (");
                    sql.Append(companyId.ToString(CultureInfo.InvariantCulture)).Append(", ");
                    sql.Append(card.WorkplaceId > 0 ? card.WorkplaceId.ToString(CultureInfo.InvariantCulture) : "NULL").Append(", ");
                    sql.Append(card.BudgetType.ToString(CultureInfo.InvariantCulture)).Append(", ");
                    sql.Append(BudgetSql.Literal(card.Code)).Append(", ");
                    sql.Append(BudgetSql.Literal(card.Name)).Append(", ");
                    sql.Append(BudgetSql.Literal(card.Explanation)).Append(", ");
                    sql.Append(card.Income ? "0" : "1").Append(", ");
                    sql.Append(card.InUse ? "1" : "0").Append(", ");
                    sql.Append(SqlInt(income)).Append(", ");
                    sql.Append(SqlInt(expense));
                    sql.Append(", GETDATE(), ").Append(userId.ToString(CultureInfo.InvariantCulture)).AppendLine(", 0);");
                }
            }
            return BudgetDb.Execute(sql.ToString());
        }

        static string SqlInt(int? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "NULL";
        }

        sealed class CardHit
        {
            public int RecId;
            public bool Deleted;
        }

        sealed class HeaderMap
        {
            public int Row;
            public Dictionary<string, int> Columns = new Dictionary<string, int>();
        }

        static readonly Dictionary<string, string> GroupHeads = new Dictionary<string, string>
        {
            { "GRUPKODU", "Code" },
            { "KOD", "Code" },
            { "GRUPADI", "Name" },
            { "ADI", "Name" },
            { "BUTCETIPI", "Type" },
            { "TIP", "Type" },
            { "GELIRGIDER", "Side" },
            { "GELIRSIRANO", "IncomeOrder" },
            { "GELIRSIRA", "IncomeOrder" },
            { "GIDERSIRANO", "ExpenseOrder" },
            { "GIDERSIRA", "ExpenseOrder" },
            { "ISYERIKODU", "Workplace" },
            { "ISYERI", "Workplace" },
            { "ACIKLAMA", "Explanation" },
            { "KULLANIMDA", "InUse" },
            { "KULLANIM", "InUse" }
        };

        static readonly Dictionary<string, string> CoverHeads = new Dictionary<string, string>
        {
            { "SIRA", "Sort" },
            { "SIRANO", "Sort" },
            { "KOD", "Code" },
            { "RAPOR", "Report" },
            { "RAPORSATIR", "Report" },
            { "RAPORSATIRI", "Report" },
            { "SATIR", "Line" }
        };

        static HeaderMap FindHeader(IXLWorksheet sheet, Dictionary<string, string> names, string required)
        {
            int lastRow = Math.Min(sheet.LastRowUsed()?.RowNumber() ?? 1, 8);
            int lastColumn = Math.Min(sheet.LastColumnUsed()?.ColumnNumber() ?? 1, 30);
            HeaderMap best = null;
            for (int row = 1; row <= lastRow; row++)
            {
                HeaderMap map = new HeaderMap { Row = row };
                for (int column = 1; column <= lastColumn; column++)
                {
                    string key = Head(ExcelCells.Text(sheet.Cell(row, column)));
                    if (key.Length == 0 || !names.TryGetValue(key, out string field) || map.Columns.ContainsKey(field))
                        continue;
                    map.Columns[field] = column;
                }
                if (!map.Columns.ContainsKey(required))
                    continue;
                if (best == null || map.Columns.Count > best.Columns.Count)
                    best = map;
            }
            return best;
        }

        static string CellText(IXLWorksheet sheet, int row, HeaderMap header, string field)
        {
            return header.Columns.TryGetValue(field, out int column) ? ExcelCells.Text(sheet.Cell(row, column)) : string.Empty;
        }

        static string CellCode(IXLWorksheet sheet, int row, HeaderMap header, string field)
        {
            return header.Columns.TryGetValue(field, out int column) ? ExcelCells.Code(sheet.Cell(row, column)) : string.Empty;
        }

        static bool TryType(string text, out short type)
        {
            switch (Head(text))
            {
                case "1":
                case "SATIS":
                case "SATISBUTCESI":
                    type = BudgetManagementConsts.SalesBudgetType;
                    return true;
                case "2":
                case "MUHASEBE":
                case "MUHASEBEBUTCESI":
                    type = BudgetManagementConsts.GLAccountBudgetType;
                    return true;
                case "5":
                case "PERSONEL":
                case "PERSONELBUTCESI":
                    type = BudgetManagementConsts.PersonnelBudgetType;
                    return true;
                case "10":
                case "DOVIZ":
                case "DOVIZKURU":
                case "DOVIZKURUBUTCESI":
                    type = BudgetManagementConsts.ForexBudgetType;
                    return true;
                case "33":
                case "SABITKIYMET":
                case "SABITKIYMETBUTCESI":
                case "SABITKIYMETBUTCETANIMLARI":
                    type = BudgetManagementConsts.FixedAssetBudgetType;
                    return true;
                case "50":
                case "KAPAK":
                case "BUTCEKAPAK":
                    type = BudgetManagementConsts.CoverBudgetType;
                    return true;
                case "99":
                case "DIGER":
                    type = BudgetManagementConsts.OtherBudgetType;
                    return true;
                default:
                    type = 0;
                    return false;
            }
        }

        public static string TypeName(short type)
        {
            if (type == BudgetManagementConsts.SalesBudgetType)
                return T("Satış Bütçesi");
            if (type == BudgetManagementConsts.GLAccountBudgetType)
                return T("Muhasebe Bütçesi");
            if (type == BudgetManagementConsts.PersonnelBudgetType)
                return T("Personel Bütçesi");
            if (type == BudgetManagementConsts.ForexBudgetType)
                return T("Döviz Kuru Bütçesi");
            if (type == BudgetManagementConsts.FixedAssetBudgetType)
                return T("Sabit Kıymet");
            if (type == BudgetManagementConsts.CoverBudgetType)
                return T("Bütçe Kapak");
            if (type == BudgetManagementConsts.OtherBudgetType)
                return T("Diğer");
            return type.ToString(CultureInfo.InvariantCulture);
        }

        static bool TrySide(string text, out bool income)
        {
            income = false;
            if (text.Trim().Length == 0 || Head(text) == "GIDER" || Head(text) == "1")
                return true;
            if (Head(text) == "GELIR" || Head(text) == "0")
            {
                income = true;
                return true;
            }
            return false;
        }

        static bool TryOrder(string text, out int? order)
        {
            order = null;
            if (text.Trim().Length == 0)
                return true;
            if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
                && !int.TryParse(text.Trim(), NumberStyles.Integer, BudgetManagementConsts.Turkish, out number))
                return false;
            if (number < 0)
                return false;
            if (number > 0)
                order = number;
            return true;
        }

        static bool TryFlag(string text, bool fallback, out bool value)
        {
            value = fallback;
            if (text.Trim().Length == 0)
                return true;
            switch (Head(text))
            {
                case "EVET":
                case "E":
                case "1":
                case "VAR":
                case "TRUE":
                    value = true;
                    return true;
                case "HAYIR":
                case "H":
                case "0":
                case "YOK":
                case "FALSE":
                    value = false;
                    return true;
                default:
                    return false;
            }
        }

        static string CardKey(int workplaceId, int budgetType, string code)
        {
            return workplaceId.ToString(CultureInfo.InvariantCulture) + "|" + budgetType.ToString(CultureInfo.InvariantCulture) + "|" + CodeKey(code);
        }

        static string CodeKey(string code)
        {
            return (code ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish);
        }

        static string Loose(string key)
        {
            string trimmed = (key ?? string.Empty).TrimStart('0');
            return trimmed.Length == 0 ? "0" : trimmed;
        }

        static string Head(string value)
        {
            string key = ExcelCells.Key(value);
            StringBuilder text = new StringBuilder(key.Length);
            foreach (char character in key)
            {
                if (char.IsLetterOrDigit(character))
                    text.Append(character);
            }
            return text.ToString();
        }
    }
}
