using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>
    /// Gider Yerleri Bazında Genel Giderler. Gider yeri = proje. Kaynak gider satırlarıdır (6 dışı hesaplar); fiili anahtar başına bir kez sayılır.
    /// Alt sekmeler: "Toplam" (GENEL GİDERLER TOPLAMI) ve kod sırasıyla gider yerleri. Sekme içi: yer başlığı, ana grup, detay, grup toplamı.
    /// Başlık ve grup toplamları süzgeçten geçen detayların toplamıdır. Excel'de her sekme ayrı sayfadır, fiili alt satırları yazılmaz.
    /// </summary>
    public sealed class PlacePage : IWorkbookPage
    {
        const string CostCenterField = "CostCenterCode";
        const string AccountCodeField = "AccountCode";
        const string AccountNameField = "AccountName";
        const string PrefixField = "AccountPrefix";
        const string CostCenterNameField = "CostCenterName";

        public string Key => "expenseplace";

        public string Title => WorkbookMath.T("Gider Yerleri Bazında Genel Giderler");

        public WorkbookSpan DefaultSpan => WorkbookSpan.Yearly;

        public WorkbookFeatures Features => WorkbookFeatures.Layout | WorkbookFeatures.RowFilters;

        public WorkbookTheme Theme => WorkbookTheme.Place;

        sealed class Detail
        {
            public string GroupLabel;
            public string GroupSort;
            public string CostCenterCode;
            public string CostCenterName;
            public string AccountCode;
            public string AccountName;
            public int AccountId;
            public readonly decimal[] Budget = new decimal[13];
            public readonly decimal[] Actual = new decimal[13];
        }

        sealed class Place
        {
            public string Key;
            public string Code;
            public string Title;
            public List<BudgetLine> Lines;
        }

        /// <summary>
        /// Hesap öneki: tire varsa ilk 6 karakter. İki boşluklu kodda ikinci parça "03" ise "93" yazılır (birleşim en çok 6 karakter).
        /// Rakam sayısı 5'ten azsa ilk 6 karakter; değilse ilk 3 hane, tire, sonraki 2 hane ("03" yine "93").
        /// </summary>
        public static string AccountPrefix(string code)
        {
            code = (code ?? string.Empty).Trim();
            if (code.Length == 0)
                return string.Empty;
            if (code.IndexOf('-') >= 0)
                return Left(code, 6);
            string[] parts = code.Split(new[] { "  " }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
                return Left(parts[0].Trim() + Ninety(parts[1].Trim()), 6);
            string digits = new string(code.Where(char.IsDigit).ToArray());
            if (digits.Length < 5)
                return Left(code, 6);
            return digits.Substring(0, 3) + "-" + Ninety(digits.Substring(3, 2));
        }

        static string Ninety(string part)
        {
            return part == "03" ? "93" : part;
        }

        static string Left(string text, int length)
        {
            return text.Length <= length ? text : text.Substring(0, length);
        }

        static decimal Sum(decimal[] months, bool[] use)
        {
            return WorkbookMath.Sum(months, use);
        }

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            List<BudgetLine> lines = BudgetLineSource.Expense(context).Where(l => use[l.Month]).ToList();

            List<Place> places = lines.GroupBy(l => l.ProjectId)
                .Select(g =>
                {
                    BudgetLine first = g.First();
                    string title = first.ProjectCode.Length > 0 ? first.ProjectCode : first.ProjectName.Length > 0 ? first.ProjectName : WorkbookMath.T("(kodsuz)");
                    return new Place { Key = g.Key.ToString(CultureInfo.InvariantCulture), Code = first.ProjectCode, Title = title, Lines = g.ToList() };
                })
                .Where(p => Details(p.Lines, state, use).Count > 0)
                .OrderBy(p => p.Code, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();

            string selected = !string.IsNullOrEmpty(state.SubTab) && places.Any(p => p.Key == state.SubTab) ? state.SubTab : string.Empty;
            Place place = places.FirstOrDefault(p => p.Key == selected);
            WorkbookResult result = place == null
                ? BuildTab(lines, Title, WorkbookKinds.Grand, WorkbookMath.T("GENEL GİDERLER TOPLAMI"), context, false)
                : BuildTab(place.Lines, Title + " - " + place.Title, WorkbookKinds.Place, place.Title, context, false);

            result.SubTabs.Add(new WorkbookSubTab(string.Empty, WorkbookMath.T("Toplam")));
            foreach (Place p in places)
                result.SubTabs.Add(new WorkbookSubTab(p.Key, p.Title));
            result.SubTab = selected;

            result.ExcelName = WorkbookMath.T("Gider yerleri genel giderler") + ".xlsx";
            result.ExcelSkipReel = true;
            result.ExcelSheets = new List<WorkbookResult> { BuildTab(lines, WorkbookMath.T("Toplam"), WorkbookKinds.Grand, WorkbookMath.T("GENEL GİDERLER TOPLAMI"), context, true) };
            foreach (Place p in places)
                result.ExcelSheets.Add(BuildTab(p.Lines, p.Title, WorkbookKinds.Place, p.Title, context, true));
            foreach (WorkbookResult sheet in result.ExcelSheets)
                sheet.ExcelSkipReel = true;
            return result;
        }

        static List<Detail> Details(IEnumerable<BudgetLine> lines, WorkbookState state, bool[] use)
        {
            Dictionary<string, Detail> map = new Dictionary<string, Detail>(StringComparer.Ordinal);
            foreach (BudgetLine line in lines)
            {
                string key = line.CostCenterId.ToString(CultureInfo.InvariantCulture) + "|" + line.AccountId.ToString(CultureInfo.InvariantCulture);
                if (!map.TryGetValue(key, out Detail detail))
                {
                    detail = new Detail
                    {
                        GroupLabel = line.GroupName.Length == 0 ? WorkbookMath.T("Grupsuz") : line.GroupDisplay,
                        GroupSort = (line.GroupCode.Length == 0 ? "zzz" : line.GroupCode) + "|" + line.GroupName,
                        CostCenterCode = line.CostCenterCode,
                        CostCenterName = line.CostCenterName,
                        AccountCode = line.AccountCode,
                        AccountName = line.AccountName,
                        AccountId = line.AccountId
                    };
                    map.Add(key, detail);
                }
                detail.Budget[line.Month] += line.Budget;
                detail.Actual[line.Month] += line.Actual;
            }
            return map.Values.Where(d => state.Keep(Sum(d.Budget, use), Sum(d.Actual, use))).ToList();
        }

        WorkbookResult BuildTab(List<BudgetLine> lines, string title, string headKind, string headLabel, WorkbookContext context, bool excel)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            bool beside = excel || state.Beside;
            int[] months = excel ? Enumerable.Range(1, 12).ToArray() : state.ColumnMonths.ToArray();

            WorkbookTable t = new WorkbookTable(this, title);
            t.Text(CostCenterField, "Masraf Yeri", 90);
            t.Text(AccountCodeField, "Hesap Kodu", 110);
            t.Text(AccountNameField, "Hesap Adı", 260);
            t.Text(PrefixField, "Hesap Öneki", 80);
            t.Text(CostCenterNameField, "Masraf Yeri Adı", 180);
            foreach (int m in months)
            {
                string month = WorkbookMath.ShortMonth(context.Year, m);
                t.Number("B" + WorkbookMath.Mm(m), month + " " + WorkbookMath.T("Bütçe"), WorkbookFormats.Money2);
                if (beside)
                    t.Number("A" + WorkbookMath.Mm(m), month + " " + WorkbookMath.T("Fiili"), WorkbookFormats.Money2).IsActual = true;
            }
            t.Number("BT", WorkbookMath.T("Toplam Bütçe"), WorkbookFormats.Money2, 120).Bold = true;
            if (beside)
            {
                WorkbookColumn actualTotal = t.Number("AT", WorkbookMath.T("Toplam Fiili"), WorkbookFormats.Money2, 120);
                actualTotal.Bold = true;
                actualTotal.IsActual = true;
            }

            List<Detail> details = Details(lines, state, use);
            Action<DataRow, decimal[], decimal[]> amounts = (row, budget, actual) =>
            {
                foreach (int m in months)
                {
                    row["B" + WorkbookMath.Mm(m)] = budget[m];
                    if (beside)
                        row["A" + WorkbookMath.Mm(m)] = actual[m];
                }
                row["BT"] = Sum(budget, use);
                if (beside)
                    row["AT"] = Sum(actual, use);
            };
            Func<IEnumerable<Detail>, Func<Detail, decimal[]>, decimal[]> total = (rows, pick) =>
            {
                decimal[] sum = new decimal[13];
                foreach (Detail d in rows)
                    WorkbookMath.Add(sum, pick(d));
                return sum;
            };

            DataRow head = t.Add(headKind, WorkbookFormats.Money2, null, "head");
            head[AccountNameField] = headLabel;
            amounts(head, total(details, d => d.Budget), total(details, d => d.Actual));

            foreach (IGrouping<string, Detail> group in details.GroupBy(d => d.GroupSort).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                string label = group.First().GroupLabel;
                t.Add(WorkbookKinds.Group, WorkbookFormats.Money2, null, "group:" + group.Key)[AccountNameField] = label;
                foreach (Detail detail in group.OrderBy(d => d.CostCenterCode, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.AccountCode, StringComparer.OrdinalIgnoreCase))
                {
                    DataRow row = t.Add(WorkbookKinds.Detail, WorkbookFormats.Money2, null, null, detail.AccountId);
                    row[CostCenterField] = detail.CostCenterCode;
                    row[AccountCodeField] = detail.AccountCode;
                    row[AccountNameField] = detail.AccountName;
                    row[PrefixField] = AccountPrefix(detail.AccountCode);
                    row[CostCenterNameField] = detail.CostCenterName;
                    amounts(row, detail.Budget, detail.Actual);
                    if (!beside && Sum(detail.Actual, use) != 0m)
                    {
                        DataRow reel = t.Add(WorkbookKinds.Reel, WorkbookFormats.Money2, null, null, detail.AccountId);
                        reel[AccountNameField] = WorkbookMath.T("Fiili");
                        amounts(reel, detail.Actual, detail.Actual);
                    }
                }
                DataRow groupTotal = t.Add(WorkbookKinds.GroupTotal, WorkbookFormats.Money2, null, "total:" + group.Key);
                groupTotal[AccountNameField] = label + " " + WorkbookMath.T("Toplamı");
                amounts(groupTotal, total(group, d => d.Budget), total(group, d => d.Actual));
            }
            return t.Result;
        }
    }
}
