using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetDetailEngine
    {
        public static Page Present(Book book, Options options)
        {
            if (book == null)
                book = new Book();
            if (options == null)
                options = new Options();
            string shape = NormalizeShape(options.Shape);
            int[] columns = ColumnMonths(options);
            int[] window = WindowMonths(options);
            Page page = new Page();
            if (options.Period == "Dönemsel" && window.Length == 0)
            {
                page.Grid = new DataTable("BudgetDetail");
                page.Status = "Ay seçilmedi.";
                return page;
            }

            List<Line> lines = BuildLines(book, shape);
            ApplyFormulas(lines);
            if (options.HideZero)
                lines = lines.Where(line => !IsHiddenDetail(line)).ToList();
            page.Calculation = Calculation(lines);
            page.Columns = ColumnsOf(shape, columns, options.CompareActual);
            page.Grid = Grid(lines, page.Columns, columns, window);
            string view = options.CompareActual ? "Fiili - Bütçe" : ViewBudget;
            page.Status = book.Year + " " + shape + " · " + view + " · " + options.Period
                + " · " + lines.Count.ToString(CultureInfo.InvariantCulture) + " satır.";
            return page;
        }

        static List<Line> BuildLines(Book book, string shape)
        {
            bool ana = shape == ShapeGroup;
            bool hesap = shape == ShapeAccount;
            List<Line> rows = new List<Line>();
            rows.Add(TonajLine(book, ana));
            rows.Add(KurLine(book, ana));
            rows.Add(Header("GELIR_HDR", "GELİRLER"));
            WriteIncome(rows, book, !hesap);
            rows.Add(Money("GELIR_TOP", "GGTOP", "GELİRLER TOPLAMI", SumIncome(book, false), SumIncome(book, true)));
            rows.Add(Formula("BRUT_KG", "GGKG", "Brüt Gelir Kg", "PerKg"));
            rows.Add(Formula("SATIS_KG", "SFKG", "Satış Fiyat Kg", "PerKg"));
            rows.Add(Formula("NET_GELIR", "NETGELIR", "Net Gelir", "Money"));
            rows.Add(Formula("NET_KG", "NETKG", "Net Gelir Kg", "PerKg"));
            rows.Add(Formula("FX_GELIR", "DVKG", "Döviz Gelir", "Fx"));
            rows.Add(Header("GIDER_HDR", "GİDERLER"));
            WriteGd(rows, book, ana);
            WriteContra(rows, book);
            rows.Add(Formula("GIDER_TOP", "GDTOP", "GD-GİDERLER TOPLAMI", "Money"));
            WriteGc(rows, book, shape, ana);
            rows.Add(Formula("GIDER_TOP_ALT", "GÇTOP", "GİDERLER TOPLAMI", "Money"));
            rows.Add(Formula("GIDER_KG", "GÇKG", "Kg başına genel maliyet", "PerKg"));
            rows.Add(Formula("AMORT_HARIC_KG", "AHKG", "Amortisman hariç kg", "PerKg"));
            rows.Add(Formula("EBITDA_KG", "EBKG", "E Bitda Kg", "PerKg"));
            rows.Add(Formula("FX_GIDER_KG", "DGKG", "Döviz Gider/Kg Başına", "Fx"));
            rows.Add(Formula("KAR", "KAR", "Kar", "Money"));
            rows.Add(Formula("KAR_AMORT", "AHKAR", "Amortisman Hariç Kar-Zarar", "Money"));
            rows.Add(Formula("EBITDA", "EBITDA", "E Bitda", "Money"));
            rows.Add(Formula("EBITDA_EUR", "EBDVZ", "E Bitda Döviz", "Fx"));
            rows.Add(Formula("EBITDA_PCT", "EBORAN", "E Bitda Oran", "Percent"));
            foreach (Line line in rows)
                line.Label = TitleLabel(line.Label);
            return rows;
        }

        static string TitleLabel(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return text ?? "";
            CultureInfo turkish = CultureInfo.GetCultureInfo("tr-TR");
            string lower = text.Trim().ToLower(turkish);
            StringBuilder built = new StringBuilder(lower.Length);
            bool word = true;
            foreach (char character in lower)
            {
                if (char.IsLetter(character))
                {
                    built.Append(word ? char.ToUpper(character, turkish) : character);
                    word = false;
                }
                else
                {
                    built.Append(character);
                    word = true;
                }
            }
            return built.ToString();
        }

        static void WriteIncome(List<Line> rows, Book book, bool collapse)
        {
            List<Fact> facts = book.Income
                .Where(fact => IsGlOrGd(fact.Group))
                .OrderBy(fact => IncomeKey(fact.Group), StringComparer.Ordinal)
                .ThenBy(fact => BudgetCdTypeRules.Digits(fact.Account), StringComparer.Ordinal)
                .ToList();
            Dictionary<string, List<Fact>> byGroup = IndexByGroup(facts);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> keys = new List<string>(byGroup.Count);
            foreach (Fact fact in facts)
            {
                if (seen.Add(fact.Group))
                    keys.Add(fact.Group);
            }
            foreach (Card card in book.Cards)
            {
                if (!card.Code.StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (seen.Add(card.Code))
                    keys.Add(card.Code);
            }
            keys.Sort((left, right) => string.Compare(IncomeKey(left), IncomeKey(right), StringComparison.Ordinal));
            foreach (string key in keys)
            {
                List<Fact> members;
                if (!byGroup.TryGetValue(key, out members))
                    members = new List<Fact>();
                string name = GroupTitle(key, members, book);
                bool any = members.Any(fact => HasAmount(fact.Budget) || HasAmount(fact.Actual));
                bool groupRow = collapse || members.Count != 1 || !any;
                if (groupRow)
                {
                    decimal[] budget = new decimal[13];
                    decimal[] actual = new decimal[13];
                    foreach (Fact fact in members)
                    {
                        Add(budget, fact.Budget);
                        Add(actual, fact.Actual);
                    }
                    rows.Add(GroupLine(members.Count == 0 ? "I:G:" + key : "I:T:" + key, "", key, name, budget, actual));
                }
                if (collapse || members.Count == 0 || (members.Count == 1 && !any))
                    continue;
                foreach (Fact fact in members)
                    rows.Add(AccountIncome(fact));
            }
        }

        static void WriteGd(List<Line> rows, Book book, bool ana)
        {
            HashSet<string> codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Card card in book.Cards)
            {
                if (card.Code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                    codes.Add(Norm(card.Code));
            }
            foreach (string code in book.GdBudget.Keys)
                codes.Add(Norm(code));
            foreach (string code in book.GdActual.Keys)
                codes.Add(Norm(code));
            List<string> ordered = new List<string>(codes.Count);
            foreach (string code in codes)
            {
                if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                    ordered.Add(code);
            }
            ordered.Sort((left, right) => string.Compare(NumberKey(left), NumberKey(right), StringComparison.Ordinal));
            foreach (string code in ordered)
            {
                string name = "";
                book.GdName.TryGetValue(code, out name);
                if (string.IsNullOrEmpty(name))
                    name = CardName(book, code);
                if (string.IsNullOrEmpty(name))
                    name = code;
                decimal[] budget = Bag(book.GdBudget, code);
                decimal[] actual = Bag(book.GdActual, code);
                string marker = ana ? "" : code;
                string shown = ana ? code : "";
                rows.Add(GroupLine("GD:" + code, marker, shown, name, budget, actual));
            }
        }

        static void WriteContra(List<Line> rows, Book book)
        {
            foreach (Fact fact in book.Contra.OrderBy(item => BudgetCdTypeRules.Digits(item.Account), StringComparer.Ordinal))
            {
                Line line = new Line
                {
                    LineCode = "IADE:" + BudgetCdTypeRules.Digits(fact.Account),
                    Marker = "GELİR",
                    Code = fact.Account,
                    Label = fact.AccountName.Length == 0 ? fact.Account : fact.AccountName,
                    Account = fact.Account,
                    Kind = "Detail",
                    Format = "Money"
                };
                CopyMonths(line, fact.Budget, fact.Actual);
                rows.Add(line);
            }
        }

        static void WriteGc(List<Line> rows, Book book, string shape, bool ana)
        {
            List<string> groups = GcGroups(book);
            Dictionary<string, List<Fact>> byGroup = IndexByGroup(book.Expense);
            foreach (string code in groups)
            {
                List<Fact> members;
                if (!byGroup.TryGetValue(code, out members))
                    members = new List<Fact>();
                decimal[] budget = new decimal[13];
                decimal[] actual = new decimal[13];
                foreach (Fact fact in members)
                {
                    Add(budget, fact.Budget);
                    Add(actual, fact.Actual);
                }
                string name = CardName(book, code);
                if (name.Length == 0 && members.Count > 0)
                    name = members[0].GroupName;
                if (name.Length == 0)
                    name = code;
                string marker = ana ? "" : code;
                string shown = ana ? code : "";
                rows.Add(GroupLine("G:" + code, marker, shown, name, budget, actual));
                if (shape == ShapeCost)
                    WriteCosts(rows, members);
                else if (shape == ShapeAccount)
                    WriteAccounts(rows, members);
            }
        }

        static void WriteCosts(List<Line> rows, List<Fact> members)
        {
            foreach (IGrouping<string, Fact> group in members
                .GroupBy(fact => fact.Cost ?? "", StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Min(fact => fact.Order))
                .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                Fact sample = group.OrderBy(fact => fact.Order).First();
                decimal[] budget = new decimal[13];
                decimal[] actual = new decimal[13];
                foreach (Fact fact in group)
                {
                    Add(budget, fact.Budget);
                    Add(actual, fact.Actual);
                }
                string code = sample.Cost ?? "";
                Line line = new Line
                {
                    LineCode = "C:" + sample.Group + "|" + code,
                    Marker = "MASRAFYERİ",
                    Code = code,
                    Label = sample.CostName.Length == 0 ? code : sample.CostName,
                    Kind = "Masraf",
                    Format = "Money"
                };
                CopyMonths(line, budget, actual);
                rows.Add(line);
            }
        }

        static void WriteAccounts(List<Line> rows, List<Fact> members)
        {
            foreach (Fact fact in members
                .Where(fact => !BudgetCdTypeRules.Digits(fact.Account).StartsWith("780", StringComparison.Ordinal))
                .OrderBy(fact => BudgetCdTypeRules.Digits(fact.Cost), StringComparer.Ordinal)
                .ThenBy(fact => fact.Cost, StringComparer.OrdinalIgnoreCase)
                .ThenBy(fact => BudgetCdTypeRules.Digits(fact.Account), StringComparer.Ordinal)
                .ThenBy(fact => fact.Account, StringComparer.OrdinalIgnoreCase))
            {
                Line line = new Line
                {
                    LineCode = "D:" + fact.Group + "|" + fact.Cost + "|" + BudgetCdTypeRules.Digits(fact.Account),
                    Marker = "MASRAFYERİ",
                    Code = fact.Cost,
                    Label = fact.AccountName.Length == 0 ? fact.Account : fact.AccountName,
                    Account = fact.Account,
                    Kind = "Hesap",
                    Format = "Money"
                };
                CopyMonths(line, fact.Budget, fact.Actual);
                rows.Add(line);
            }
        }

        static void ApplyFormulas(List<Line> rows)
        {
            List<BudgetReportFormulas.Spec> specs = BudgetReportFormulas.Load(BudgetDb.CompanyId);
            if (specs != null && specs.Count > 0)
            {
                List<BudgetReportFormulas.Slot> slots = new List<BudgetReportFormulas.Slot>(rows.Count);
                foreach (Line line in rows)
                {
                    slots.Add(new BudgetReportFormulas.Slot
                    {
                        LineCode = line.LineCode,
                        Code = FormulaToken(line),
                        Kind = line.Kind,
                        Format = line.Format,
                        Budget = line.Budget,
                        Actual = line.Actual
                    });
                }
                BudgetReportFormulas.Apply(slots, specs);
                return;
            }
            ApplyBuiltIn(rows);
        }

        static string FormulaToken(Line line)
        {
            if (line == null)
                return "";
            string fromLine = TokenFromLine(line.LineCode);
            if (fromLine.Length > 0)
                return fromLine;
            if (!string.IsNullOrEmpty(line.Code))
                return line.Code;
            string marker = GroupOfCode(line.Marker);
            if (marker.StartsWith("GL", StringComparison.OrdinalIgnoreCase)
                || marker.StartsWith("GD", StringComparison.OrdinalIgnoreCase)
                || marker.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                return marker;
            return "";
        }

        static string TokenFromLine(string lineCode)
        {
            if (string.IsNullOrEmpty(lineCode))
                return "";
            string raw = null;
            if (lineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase))
                raw = lineCode.Substring(3);
            else if (lineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                raw = lineCode.Substring(2);
            else if (lineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase))
                raw = lineCode.Substring(4);
            if (string.IsNullOrEmpty(raw))
                return "";
            string group = GroupOfCode(raw);
            return group.Length > 0 ? group : raw;
        }

        static void ApplyBuiltIn(List<Line> rows)
        {
            decimal[] gelir = MonthsOf(Find(rows, "GELIR_TOP"), false);
            decimal[] gelirA = MonthsOf(Find(rows, "GELIR_TOP"), true);
            decimal[] gd = SumGroups(rows, true);
            decimal[] gdA = SumGroups(rows, true, true);
            decimal[] gc = SumGroups(rows, false);
            decimal[] gcA = SumGroups(rows, false, true);
            Set(rows, "GIDER_TOP", gd, gdA);
            Set(rows, "GIDER_TOP_ALT", gc, gcA);
            decimal[] amort = Read(rows, BudgetManagementConsts.AmortizationGroupCode, false);
            decimal[] amortA = Read(rows, BudgetManagementConsts.AmortizationGroupCode, true);
            decimal[] gd01 = Read(rows, BudgetManagementConsts.GroupGd01, false);
            decimal[] gd01A = Read(rows, BudgetManagementConsts.GroupGd01, true);
            decimal[] gd02 = Read(rows, BudgetManagementConsts.GroupGd02, false);
            decimal[] gd02A = Read(rows, BudgetManagementConsts.GroupGd02, true);
            decimal[] gd03 = Read(rows, BudgetManagementConsts.GroupGd03, false);
            decimal[] gd03A = Read(rows, BudgetManagementConsts.GroupGd03, true);
            decimal[] gc33 = Read(rows, BudgetManagementConsts.FinanceGroupCode, false);
            decimal[] gc33A = Read(rows, BudgetManagementConsts.FinanceGroupCode, true);
            decimal[] gc34 = Read(rows, BudgetManagementConsts.ForexDiffGroupCode, false);
            decimal[] gc34A = Read(rows, BudgetManagementConsts.ForexDiffGroupCode, true);
            decimal[] gd09 = Read(rows, BudgetManagementConsts.GroupGd09, false);
            decimal[] gd09A = Read(rows, BudgetManagementConsts.GroupGd09, true);
            decimal[] gl13 = Read(rows, BudgetManagementConsts.GroupGl13, false);
            decimal[] gl13A = Read(rows, BudgetManagementConsts.GroupGl13, true);
            decimal[] kg = MonthsOf(Find(rows, "TONAJ"), false);
            decimal[] kgA = MonthsOf(Find(rows, "TONAJ"), true);
            decimal[] kur = MonthsOf(Find(rows, "KUR"), false);
            decimal[] kurA = MonthsOf(Find(rows, "KUR"), true);
            decimal[] satis = new decimal[13];
            decimal[] satisA = new decimal[13];
            decimal[] netGelir = new decimal[13];
            decimal[] netGelirA = new decimal[13];
            decimal[] net = new decimal[13];
            decimal[] netA = new decimal[13];
            decimal[] kar = new decimal[13];
            decimal[] karA = new decimal[13];
            decimal[] ahkar = new decimal[13];
            decimal[] ahkarA = new decimal[13];
            decimal[] ebitda = new decimal[13];
            decimal[] ebitdaA = new decimal[13];
            for (int month = 1; month <= 12; month++)
            {
                satis[month] = gelir[month] - gl13[month];
                satisA[month] = gelirA[month] - gl13A[month];
                netGelir[month] = gelir[month] - gd01[month] - gd02[month] - gd09[month];
                netGelirA[month] = gelirA[month] - gd01A[month] - gd02A[month] - gd09A[month];
                net[month] = satis[month] - gd01[month] - gd02[month];
                netA[month] = satisA[month] - gd01A[month] - gd02A[month];
                kar[month] = gelir[month] - gc[month];
                karA[month] = gelirA[month] - gcA[month];
                ahkar[month] = gelir[month] - (gc[month] - amort[month]);
                ahkarA[month] = gelirA[month] - (gcA[month] - amortA[month]);
                ebitda[month] = ahkar[month] + gc33[month] + gc34[month] + gd03[month] + gd09[month] - gl13[month];
                ebitdaA[month] = ahkarA[month] + gc33A[month] + gc34A[month] + gd03A[month] + gd09A[month] - gl13A[month];
            }
            Set(rows, "KAR", kar, karA);
            Set(rows, "KAR_AMORT", ahkar, ahkarA);
            Set(rows, "EBITDA", ebitda, ebitdaA);
            Set(rows, "BRUT_KG", Per(gelir, kg), Per(gelirA, kgA));
            Set(rows, "SATIS_KG", Per(satis, kg), Per(satisA, kgA));
            Set(rows, "NET_GELIR", netGelir, netGelirA);
            Set(rows, "NET_KG", Per(net, kg), Per(netA, kgA));
            Set(rows, "GIDER_KG", Per(gc, kg), Per(gcA, kgA));
            decimal[] amortHaric = new decimal[13];
            decimal[] amortHaricA = new decimal[13];
            decimal[] ebitdaKg = new decimal[13];
            decimal[] ebitdaKgA = new decimal[13];
            for (int month = 1; month <= 12; month++)
            {
                amortHaric[month] = gc[month] - amort[month];
                amortHaricA[month] = gcA[month] - amortA[month];
                ebitdaKg[month] = amortHaric[month] - gc33[month];
                ebitdaKgA[month] = amortHaricA[month] - gc33A[month];
            }
            Set(rows, "AMORT_HARIC_KG", Per(amortHaric, kg), Per(amortHaricA, kgA));
            Set(rows, "EBITDA_KG", Per(ebitdaKg, kg), Per(ebitdaKgA, kgA));
            Set(rows, "FX_GIDER_KG", Per(MonthsOf(Find(rows, "EBITDA_KG"), false), kur), Per(MonthsOf(Find(rows, "EBITDA_KG"), true), kurA));
            Set(rows, "FX_GELIR", Per(MonthsOf(Find(rows, "SATIS_KG"), false), kur), Per(MonthsOf(Find(rows, "SATIS_KG"), true), kurA));
            Set(rows, "EBITDA_EUR", Per(ebitda, kur), Per(ebitdaA, kurA));
            Set(rows, "EBITDA_PCT", Percent(ebitda, netGelir), Percent(ebitdaA, netGelirA));
        }

        static decimal[] SumIncome(Book book, bool actual)
        {
            decimal[] total = new decimal[13];
            foreach (Fact fact in book.Income)
            {
                if (!KeepIncome(fact.Account) || !IsGlOrGd(fact.Group))
                    continue;
                Add(total, actual ? fact.Actual : fact.Budget);
            }
            return total;
        }

        static decimal[] SumGroups(List<Line> rows, bool gdOnly)
        {
            return SumGroups(rows, gdOnly, false);
        }

        static decimal[] SumGroups(List<Line> rows, bool gdOnly, bool actual)
        {
            decimal[] total = new decimal[13];
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Line line in rows)
            {
                string code = SumKey(line);
                if (code.Length == 0 || !seen.Add(code))
                    continue;
                bool gd = code.StartsWith("GD", StringComparison.OrdinalIgnoreCase);
                bool gc = code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase);
                if (gdOnly)
                {
                    if (!gd)
                        continue;
                }
                else if (!gc && Array.IndexOf(GdInTotal, code) < 0)
                    continue;
                Add(total, actual ? line.Actual : line.Budget);
            }
            return total;
        }

        static string SumKey(Line line)
        {
            if (line == null)
                return "";
            if (line.LineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase))
                return Norm(line.LineCode.Substring(3));
            if (line.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                return Norm(line.LineCode.Substring(2));
            return "";
        }

        static List<string> GcGroups(Book book)
        {
            HashSet<string> codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Card card in book.Cards)
            {
                string code = Norm(card.Code);
                if (code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                    codes.Add(code);
            }
            foreach (Fact fact in book.Expense)
                codes.Add(fact.Group);
            List<string> list = new List<string>(codes.Count);
            foreach (string code in codes)
                list.Add(code);
            list.Sort((left, right) =>
            {
                int order = string.Compare(NumberKey(left), NumberKey(right), StringComparison.Ordinal);
                if (order != 0)
                    return order;
                return string.Compare(Norm(left), Norm(right), StringComparison.Ordinal);
            });
            return list;
        }

        static bool IsHiddenDetail(Line line)
        {
            if (line.Skeleton || line.Kind == "Header" || line.Kind == "Total" || line.Kind == "Ratio" || line.Kind == "Result")
                return false;
            if (line.LineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                return false;
            bool detail = line.LineCode.StartsWith("I:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("D:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("IADE:", StringComparison.OrdinalIgnoreCase);
            if (!detail)
                return false;
            return !HasAmount(line.Budget) && !HasAmount(line.Actual);
        }

        static List<CalcRow> Calculation(List<Line> rows)
        {
            List<CalcRow> list = new List<CalcRow>(rows.Count);
            List<string> gl = new List<string>();
            List<string> gd = new List<string>();
            List<string> gc = new List<string>();
            int no = 1;
            foreach (Line line in rows)
            {
                string code = Short(line);
                if (line.Kind == "Group")
                    Remember(code, gl, gd, gc);
                string text = FormulaText(line, gl, gd, gc);
                if (text.Length == 0 && line.Kind == "Header")
                    text = "Başlık";
                else if (text.Length == 0 && code.Length > 0)
                    text = code;
                list.Add(new CalcRow
                {
                    No = no++,
                    Code = code,
                    Label = line.Label,
                    Text = text
                });
            }
            return list;
        }

        static string FormulaText(Line line, List<string> gl, List<string> gd, List<string> gc)
        {
            string stored = BudgetReportFormulas.Text(line.LineCode);
            if (stored.Length > 0)
                return stored;
            if (line.LineCode.Equals("GELIR_TOP", StringComparison.OrdinalIgnoreCase))
                return gl.Count == 0 ? "GL" : string.Join(" + ", gl);
            if (line.LineCode.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase))
                return gd.Count == 0 ? "GD" : string.Join(" + ", gd);
            if (line.LineCode.Equals("GIDER_TOP_ALT", StringComparison.OrdinalIgnoreCase))
                return ExpenseFormula(gc, gd);
            switch (line.LineCode)
            {
                case "TONAJ": return "Aylık Yıkama KG";
                case "KUR": return "KUR";
                case "BRUT_KG": return "GGTOP / Aylık Yıkama KG";
                case "SATIS_KG": return "(GGTOP − GL13) / Aylık Yıkama KG";
                case "NET_GELIR": return "GELIR_TOP − GD01 − GD02 − GD09";
                case "NET_KG": return "(GGTOP − GL13 − GD01 − GD02) / Aylık Yıkama KG";
                case "FX_GELIR": return "SFKG / KUR";
                case "GIDER_KG": return "GÇTOP / Aylık Yıkama KG";
                case "AMORT_HARIC_KG": return "(GÇTOP − GÇ32) / Aylık Yıkama KG";
                case "EBITDA_KG": return "(GÇTOP − GÇ32 − GÇ33) / Aylık Yıkama KG";
                case "FX_GIDER_KG": return "EBKG / KUR";
                case "KAR": return "GGTOP − GÇTOP";
                case "KAR_AMORT": return "GGTOP-(GÇTOP-GÇ32)";
                case "EBITDA": return "AHKAR + GÇ33 + GÇ34 + GD03 + GD09 − GL13";
                case "EBITDA_EUR": return "EBITDA / KUR";
                case "EBITDA_PCT": return "EBITDA / NETGELIR * 100";
                default: return "";
            }
        }

        static string ExpenseFormula(List<string> gc, List<string> gd)
        {
            List<string> parts = new List<string>(gc);
            foreach (string code in GdInTotal)
            {
                if (gd.Any(item => item.Equals(code, StringComparison.OrdinalIgnoreCase)))
                    parts.Add(code);
            }
            if (parts.Count == 0)
                return "GÇ + GD01 + GD02 + GD03 + GD09";
            return string.Join(" + ", parts);
        }

        static string Short(Line line)
        {
            if (line.LineCode.Equals("TONAJ", StringComparison.OrdinalIgnoreCase))
                return "Aylık Yıkama KG";
            if (line.LineCode.Equals("KUR", StringComparison.OrdinalIgnoreCase))
                return "KUR";
            if (line.LineCode.Equals("GELIR_TOP", StringComparison.OrdinalIgnoreCase))
                return "GGTOP";
            if (line.LineCode.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase))
                return "GDTOP";
            if (line.LineCode.Equals("GIDER_TOP_ALT", StringComparison.OrdinalIgnoreCase))
                return "GÇTOP";
            string result = ResultCode(line.LineCode);
            if (result.Length > 0)
                return result;
            if (line.Kind == "Header")
                return "";
            string group = GroupOf(line);
            if (group.Length > 0 && (line.Kind == "Group" || line.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase) || line.LineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase) || line.LineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase) || line.LineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase)))
                return group;
            if (line.Account.Length > 0)
                return line.Account;
            if (line.Code.Length > 0 && GroupOfCode(line.Code).Length == 0)
                return line.Code;
            if (group.Length > 0)
                return group;
            return line.Marker ?? "";
        }

        static string ResultCode(string line)
        {
            switch (line)
            {
                case "BRUT_KG": return "GGKG";
                case "SATIS_KG": return "SFKG";
                case "NET_GELIR": return "NETGELIR";
                case "NET_KG": return "NETKG";
                case "FX_GELIR": return "DVKG";
                case "GIDER_KG": return "GÇKG";
                case "AMORT_HARIC_KG": return "AHKG";
                case "EBITDA_KG": return "EBKG";
                case "FX_GIDER_KG": return "DGKG";
                case "KAR": return "KAR";
                case "KAR_AMORT": return "AHKAR";
                case "EBITDA": return "EBITDA";
                case "EBITDA_EUR": return "EBDVZ";
                case "EBITDA_PCT": return "EBORAN";
                default: return "";
            }
        }

        static string GroupOf(Line line)
        {
            string code = GroupOfCode(line.Code);
            if (code.Length > 0)
                return code;
            code = GroupOfCode(line.Marker);
            if (code.Length > 0)
                return code;
            int cut = line.LineCode.LastIndexOf(':');
            if (cut >= 0 && cut < line.LineCode.Length - 1)
                return GroupOfCode(line.LineCode.Substring(cut + 1));
            return "";
        }

        static void Remember(string code, List<string> gl, List<string> gd, List<string> gc)
        {
            if (code.StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                Once(gl, code);
            else if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                Once(gd, code);
            else if (code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                Once(gc, code);
        }

        static void Once(List<string> list, string code)
        {
            if (list.Any(item => item.Equals(code, StringComparison.OrdinalIgnoreCase)))
                return;
            list.Add(code);
        }

        static Dictionary<string, List<Fact>> IndexByGroup(List<Fact> facts)
        {
            Dictionary<string, List<Fact>> map = new Dictionary<string, List<Fact>>(StringComparer.OrdinalIgnoreCase);
            if (facts == null)
                return map;
            foreach (Fact fact in facts)
            {
                string group = fact.Group ?? "";
                List<Fact> list;
                if (!map.TryGetValue(group, out list))
                {
                    list = new List<Fact>();
                    map[group] = list;
                }
                list.Add(fact);
            }
            return map;
        }
    }
}
