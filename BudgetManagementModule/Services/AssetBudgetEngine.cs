using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Sabit kıymet bütçesinin tek ekranı. İki kart listesi okunur, listeler birleştirilmez.
    /// Yıllık tutar on iki aya eşit bölünür. Aralık kuruş farkını alır. Fiş yazılmaz.
    /// </summary>
    public static class AssetBudgetEngine
    {
        public const string Menu = "Sabit Kıymet Bütçe";
        const int MaxYears = 50;
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public sealed class Asset
        {
            public string Code = "";
            public string Name = "";
            public DateTime? Start;
            public DateTime? End;
            public DateTime? Sold;
            public decimal Purchase;
            public string AccumulatedAccount = "";
            public string ExpenseAccount = "";
            public string ExpenseName = "";
            public string ProjectCode = "";
            public string ProjectName = "";
            public int? DepreciationYear;
            public int? Period;
            public decimal Rate;
            public decimal CurrentValue;
            public decimal PeriodAmount;
            public decimal Prior;
            public decimal Annual;
            public decimal Accumulated;
            public bool EndsIn(int year) { return End.HasValue && End.Value.Year >= 1901 && End.Value.Year == year; }
        }

        public sealed class ReportAsset
        {
            public string Code = "";
            public string Name = "";
            public decimal Rate;
            public decimal CurrentValue;
            public decimal Annual;
            public DateTime? Start;
            public DateTime? End;
            public bool EndsIn(int year) { return End.HasValue && End.Value.Year >= 1901 && End.Value.Year == year; }
        }

        public sealed class ShareLine
        {
            public string Distribution = "";
            public string Source = "";
            public string SourceName = "";
            public string StartText = "";
            public string EndText = "";
            public string Target = "";
            public string TargetName = "";
            public string CostCenter = "";
            public string Project = "";
            public string ProjectName = "";
            public decimal Rate;
        }

        public sealed class ForexLine
        {
            public string Code = "";
            public string Name = "";
            public string PurchaseDate = "";
            public decimal Purchase;
            public string EndDate = "";
            public string Kind = "";
            public decimal PurchaseRate;
            public decimal PurchaseForex;
            public decimal CurrentValue;
            public decimal TodayRate;
            public decimal TodayForex;
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public bool Amount;
            public bool Frozen;
            public double Width = 110;
        }

        public sealed class Line
        {
            public string Look = "";
            public bool Count = true;
            public Dictionary<string, string> Values = new Dictionary<string, string>();
            public Dictionary<string, decimal> Numbers = new Dictionary<string, decimal>();
            public decimal[] Amounts = new decimal[13];
        }

        public sealed class Page
        {
            public string Key = "";
            public string Title = "";
            public string Note = "";
            public bool HasFooter = true;
            public string FooterField = "Name";
            public string FooterText = "TOPLAM";
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        public sealed class Raw
        {
            public string Note = "";
            public List<Asset> Depreciation = new List<Asset>();
            public List<ReportAsset> Report = new List<ReportAsset>();
            public List<Line> Budget = new List<Line>();
            public List<ShareLine> Shares = new List<ShareLine>();
            public string ShareNote = "";
            public List<ForexLine> Forex = new List<ForexLine>();
        }

        public sealed class Result
        {
            public List<Page> Pages = new List<Page>();
            public Page Distribution = new Page();
        }

        public static bool TryRate(string text, out decimal? rate, out string error)
        {
            rate = null;
            string trimmed = (text ?? "").Trim().Replace("%", "").Replace(" ", "");
            if (trimmed.Length == 0)
            {
                error = "";
                return true;
            }
            CultureInfo culture = trimmed.IndexOf(',') >= 0 ? Tr : CultureInfo.InvariantCulture;
            decimal value;
            if (!decimal.TryParse(trimmed, NumberStyles.Number, culture, out value))
            {
                error = "Değerleme oranı sayı olarak yazılsın. Örnek: 25,49";
                return false;
            }
            if (value < 0m || value > 1000m)
            {
                error = "Değerleme oranı 0 ile 1000 arasında yazılsın.";
                return false;
            }
            error = "";
            rate = value == 0m ? (decimal?)null : value;
            return true;
        }

        public static Raw Load(int companyId, int year)
        {
            Raw raw = new Raw();
            if (companyId <= 0)
            {
                raw.Note = "Şirket seçili değil.";
                return raw;
            }
            raw.Depreciation = DepreciationOf(companyId, year);
            raw.Report = ReportOf(companyId, year);
            raw.Budget = BudgetOf(companyId, year);
            try
            {
                raw.Shares = SharesOf(companyId, out string note);
                raw.ShareNote = note;
            }
            catch (Exception ex)
            {
                raw.ShareNote = ex.Message;
            }
            try
            {
                raw.Forex = ForexOf(companyId);
            }
            catch (Exception ex)
            {
                raw.Note = ex.Message;
            }
            return raw;
        }

        public sealed class ReceiptLine
        {
            public string Account = "";
            public string Project = "";
            public int Month;
            public decimal Amount;
        }

        /// <summary>Seçili yılın amortisman planı. Dağıtım varsa hedef proje ve hesap. 812 gösterim satırı yok.</summary>
        public static List<ReceiptLine> ReceiptLines(Raw raw, int year, decimal? rate, bool shared)
        {
            int applied;
            int kept;
            List<Asset> assets = ScaleDepreciation(raw == null ? null : raw.Depreciation, year, rate, out applied, out kept);
            List<ShareLine> shares = shared && raw != null && raw.Shares != null ? raw.Shares : new List<ShareLine>();
            List<ReceiptLine> list = new List<ReceiptLine>();
            foreach (Line line in DistributedBudget(assets, shares, year))
            {
                if (!line.Count)
                    continue;
                string account = Value(line, "Code").Trim();
                if (account.Length == 0)
                    continue;
                string project = Value(line, "Project").Trim();
                for (int month = 1; month <= 12; month++)
                {
                    decimal amount = decimal.Round(line.Amounts[month], 2, MidpointRounding.AwayFromZero);
                    if (amount == 0m)
                        continue;
                    list.Add(new ReceiptLine { Account = account, Project = project, Month = month, Amount = amount });
                }
            }
            return list;
        }

        public static Result Build(Raw raw, int year, decimal? rate, bool shared)
        {
            raw = raw ?? new Raw();
            int applied;
            int kept;
            List<Asset> depreciation = ScaleDepreciation(raw.Depreciation, year, rate, out applied, out kept);
            List<ReportAsset> report = ScaleReport(raw.Report, year, rate);
            string reval = rate.HasValue && rate.Value > 0m ? RevaluationNote(rate.Value, applied, kept, year) : "";
            string depreciationNote = DepreciationNote(depreciation, year, reval);
            List<ShareLine> shares = raw.Shares ?? new List<ShareLine>();
            Result result = new Result();
            result.Pages.Add(BudgetPage(raw.Budget, depreciation, shares, year, shared, reval));
            result.Pages.Add(DetailPage(depreciation, year, depreciationNote));
            result.Pages.Add(AccountPage(depreciation, shares, year, shared, depreciationNote));
            result.Pages.Add(PlacePage(depreciation, shares, year, shared, depreciationNote));
            result.Pages.Add(LifePage(depreciation, year, depreciationNote));
            foreach (Page page in GroupPages(report, year, reval))
                result.Pages.Add(page);
            result.Pages.Add(EndingPage(report, year, reval));
            result.Pages.Add(ForexPage(raw.Forex));
            result.Distribution = SharePage(shares, raw.ShareNote);
            return result;
        }

        static string DepreciationNote(List<Asset> assets, int year, string reval)
        {
            if (assets.Count == 0)
                return year.ToString(CultureInfo.InvariantCulture) + " için amortismanı süren sabit kıymet yok." + reval;
            int accounts = assets.Select(asset => asset.ExpenseAccount.Trim()).Distinct(StringComparer.Ordinal).Count();
            int places = assets.Select(asset => asset.ProjectCode.Trim()).Distinct(StringComparer.Ordinal).Count();
            List<int> years = assets.Where(asset => asset.DepreciationYear.HasValue).Select(asset => asset.DepreciationYear.Value).Distinct().OrderBy(value => value).ToList();
            string source = years.Count == 0 ? "amortisman satırı yok" : "kaynak " + years[0].ToString(CultureInfo.InvariantCulture);
            return assets.Count.ToString(Tr) + " sabit kıymet · " + accounts.ToString(Tr) + " gider hesabı · " + places.ToString(Tr) + " gider yeri · " + source + " · yıllık tutar " + year.ToString(CultureInfo.InvariantCulture) + " içinde on iki aya eşit bölündü." + reval;
        }

        static string RevaluationNote(decimal rate, int applied, int kept, int year)
        {
            string coefficient = (1m + rate / 100m).ToString("0.#####", Tr);
            string rateText = rate.ToString("0.##", Tr);
            return " Değerleme oranı %" + rateText + ", katsayı " + coefficient + ". " + applied.ToString(Tr) + " kıymetin kasa değeri, yıllık ve aylık amortismanı güncellendi. Başlangıcı " + (year - 1).ToString(CultureInfo.InvariantCulture) + " ve sonrası ile arsa ve yapılmakta olan yatırım kart tutarında kaldı (" + kept.ToString(Tr) + ").";
        }

        static bool Applies(DateTime? start, string code, int year)
        {
            if (year < 1902 || !Real(start))
                return false;
            if (start.Value.Year >= year - 1)
                return false;
            string prefix = Prefix(code);
            return prefix != "250" && prefix != "258";
        }

        static decimal Scale(decimal amount, decimal rate)
        {
            return decimal.Round(amount * (1m + rate / 100m), 2, MidpointRounding.AwayFromZero);
        }

        static List<Asset> ScaleDepreciation(List<Asset> source, int year, decimal? rate, out int applied, out int kept)
        {
            applied = 0;
            List<Asset> list = new List<Asset>();
            foreach (Asset asset in source ?? new List<Asset>())
            {
                Asset copy = Copy(asset);
                if (rate.HasValue && rate.Value > 0m && Applies(asset.Start, asset.Code, year))
                {
                    applied++;
                    copy.CurrentValue = Scale(asset.CurrentValue, rate.Value);
                    copy.Annual = Scale(asset.Annual, rate.Value);
                }
                list.Add(copy);
            }
            kept = list.Count - applied;
            return list;
        }

        static List<ReportAsset> ScaleReport(List<ReportAsset> source, int year, decimal? rate)
        {
            List<ReportAsset> list = new List<ReportAsset>();
            foreach (ReportAsset asset in source ?? new List<ReportAsset>())
            {
                ReportAsset copy = new ReportAsset
                {
                    Code = asset.Code,
                    Name = asset.Name,
                    Rate = asset.Rate,
                    CurrentValue = asset.CurrentValue,
                    Annual = asset.Annual,
                    Start = asset.Start,
                    End = asset.End
                };
                if (rate.HasValue && rate.Value > 0m && Applies(asset.Start, asset.Code, year))
                {
                    copy.CurrentValue = Scale(asset.CurrentValue, rate.Value);
                    copy.Annual = Scale(asset.Annual, rate.Value);
                }
                list.Add(copy);
            }
            return list;
        }

        static Asset Copy(Asset asset)
        {
            return new Asset
            {
                Code = asset.Code,
                Name = asset.Name,
                Start = asset.Start,
                End = asset.End,
                Sold = asset.Sold,
                Purchase = asset.Purchase,
                AccumulatedAccount = asset.AccumulatedAccount,
                ExpenseAccount = asset.ExpenseAccount,
                ExpenseName = asset.ExpenseName,
                ProjectCode = asset.ProjectCode,
                ProjectName = asset.ProjectName,
                DepreciationYear = asset.DepreciationYear,
                Period = asset.Period,
                Rate = asset.Rate,
                CurrentValue = asset.CurrentValue,
                PeriodAmount = asset.PeriodAmount,
                Prior = asset.Prior,
                Annual = asset.Annual,
                Accumulated = asset.Accumulated
            };
        }

        static decimal[] Spread(decimal annual)
        {
            decimal[] months = new decimal[13];
            annual = decimal.Round(annual, 2, MidpointRounding.AwayFromZero);
            if (annual == 0m)
                return months;
            decimal share = decimal.Round(annual / 12m, 2, MidpointRounding.AwayFromZero);
            decimal running = 0m;
            for (int month = 1; month <= 11; month++)
            {
                months[month] = share;
                running += share;
            }
            months[12] = annual - running;
            return months;
        }

        static decimal[] MonthsOf(decimal annual, DateTime? start, DateTime? end, DateTime? sold, int year)
        {
            if (Real(start) && start.Value.Year > year)
                return new decimal[13];
            if (Real(end) && end.Value.Year < year)
                return new decimal[13];
            if (Real(sold) && sold.Value.Year < year)
                return new decimal[13];
            return Spread(annual);
        }

        static Page BudgetPage(List<Line> voucher, List<Asset> assets, List<ShareLine> shares, int year, bool shared, string reval)
        {
            Page page = new Page { Key = "budget", Title = "Bütçe", FooterField = "ProjectName" };
            page.Columns.Add(Col("Project", "Proje", false, true, 120));
            page.Columns.Add(Col("ProjectName", "Proje Adı", false, true, 220));
            page.Columns.Add(Col("Code", "Hesap Kodu", false, true, 140));
            for (int month = 1; month <= 12; month++)
                page.Columns.Add(Col("M" + month.ToString("00", CultureInfo.InvariantCulture), BudgetManagementConsts.MonthName(month), true, false, 110));
            page.Columns.Add(Col("Total", "Toplam", true, false, 120));
            List<Line> body = shared ? DistributedBudget(assets, shares, year) : CopyLines(voucher);
            List<Line> extra = Source812(assets, year, shared);
            decimal total = 0m;
            decimal sourceTotal = 0m;
            int counted = 0;
            foreach (Line line in body)
            {
                page.Lines.Add(line);
                if (!line.Count)
                    continue;
                counted++;
                total += Sum(line.Amounts);
            }
            foreach (Line line in extra)
            {
                page.Lines.Add(line);
                sourceTotal += Sum(line.Amounts);
            }
            string sourceText = extra.Count == 0
                ? ""
                : shared
                    ? " 812 hesap " + extra.Count.ToString(Tr) + " satır, aylık bakiye 0."
                    : " 812 hesap " + extra.Count.ToString(Tr) + " satır, toplam " + Money(sourceTotal) + ".";
            page.Note = shared
                ? year.ToString(CultureInfo.InvariantCulture) + " · Gider dağılımı hesaplandı. " + counted.ToString(Tr) + " satır, toplam " + Money(total) + "." + sourceText + reval
                : counted == 0
                    ? year.ToString(CultureInfo.InvariantCulture) + " · Masraf yeri 32 için bütçe tipi 2 satırı yok." + sourceText + reval
                    : year.ToString(CultureInfo.InvariantCulture) + " · Masraf yeri 32, bütçe tipi 2. " + counted.ToString(Tr) + " satır, toplam " + Money(total) + "." + sourceText + reval;
            page.HasFooter = page.Lines.Count > 0;
            return page;
        }

        static List<Line> DistributedBudget(List<Asset> assets, List<ShareLine> shares, int year)
        {
            Dictionary<string, List<ShareLine>> parts = Parts(shares);
            Dictionary<string, Line> map = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
            foreach (Asset asset in assets)
            {
                decimal[] months = MonthsOf(asset.Annual, asset.Start, asset.End, asset.Sold, year);
                if (Sum(months) == 0m)
                    continue;
                string account = (asset.ExpenseAccount ?? "").Trim();
                List<ShareLine> lines;
                if (!parts.TryGetValue(Compact(account), out lines) || lines.Count == 0 || lines.All(line => line.Rate == 0m))
                {
                    MergeBudget(map, asset.ProjectCode.Trim(), asset.ProjectName.Trim(), account, months, false);
                    continue;
                }
                decimal[][] split = Split(months, lines.Select(line => line.Rate).ToArray());
                for (int i = 0; i < lines.Count; i++)
                {
                    string project = lines[i].Project.Length > 0 ? lines[i].Project : asset.ProjectCode.Trim();
                    string projectName = lines[i].ProjectName.Length > 0 ? lines[i].ProjectName : asset.ProjectName.Trim();
                    string target = lines[i].Target.Length > 0 ? lines[i].Target : account;
                    MergeBudget(map, project, projectName, target, split[i], true);
                }
            }
            return map.Values.OrderBy(line => Value(line, "Project"), StringComparer.OrdinalIgnoreCase).ThenBy(line => Value(line, "Code"), StringComparer.OrdinalIgnoreCase).ToList();
        }

        static void MergeBudget(Dictionary<string, Line> map, string project, string projectName, string account, decimal[] months, bool share)
        {
            string key = project + "\u001f" + account;
            Line line;
            if (!map.TryGetValue(key, out line))
            {
                line = new Line { Look = share ? "Share" : "Detail", Count = true };
                line.Values["Project"] = project ?? "";
                line.Values["ProjectName"] = projectName ?? "";
                line.Values["Code"] = account ?? "";
                map[key] = line;
            }
            else if (share)
                line.Look = "Share";
            if (line.Values["ProjectName"].Length == 0 && (projectName ?? "").Length > 0)
                line.Values["ProjectName"] = projectName;
            Add(line.Amounts, months);
            WriteMonths(line);
        }

        static List<Line> Source812(List<Asset> assets, int year, bool clear)
        {
            Dictionary<string, Line> map = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
            foreach (Asset asset in assets)
            {
                string account = (asset.ExpenseAccount ?? "").Trim();
                if (!Compact(account).StartsWith("812", StringComparison.Ordinal))
                    continue;
                decimal[] months = MonthsOf(asset.Annual, asset.Start, asset.End, asset.Sold, year);
                if (Sum(months) == 0m)
                    continue;
                string project = (asset.ProjectCode ?? "").Trim();
                string projectName = (asset.ProjectName ?? "").Trim();
                string key = project + "\u001f" + account;
                Line line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new Line { Look = "Detail", Count = false };
                    line.Values["Project"] = project;
                    line.Values["ProjectName"] = projectName.Length > 0 ? projectName : (asset.ExpenseName ?? "").Trim();
                    line.Values["Code"] = account;
                    map[key] = line;
                }
                else if (line.Values["ProjectName"].Length == 0 && projectName.Length > 0)
                    line.Values["ProjectName"] = projectName;
                if (!clear)
                    Add(line.Amounts, months);
            }
            foreach (Line line in map.Values)
            {
                if (clear)
                    WriteZero(line);
                else
                    WriteMonths(line);
            }
            return map.Values.OrderBy(line => Value(line, "Code"), StringComparer.OrdinalIgnoreCase).ToList();
        }

        static void WriteZero(Line line)
        {
            for (int month = 1; month <= 12; month++)
            {
                string field = "M" + month.ToString("00", CultureInfo.InvariantCulture);
                line.Amounts[month] = 0m;
                line.Numbers[field] = 0m;
                line.Values[field] = Money(0m);
            }
            line.Numbers["Total"] = 0m;
            line.Values["Total"] = Money(0m);
        }

        static List<Line> CopyLines(List<Line> source)
        {
            List<Line> list = new List<Line>();
            foreach (Line line in source ?? new List<Line>())
            {
                Line copy = new Line { Look = line.Look, Count = line.Count, Amounts = (decimal[])line.Amounts.Clone() };
                foreach (KeyValuePair<string, string> pair in line.Values)
                    copy.Values[pair.Key] = pair.Value;
                foreach (KeyValuePair<string, decimal> pair in line.Numbers)
                    copy.Numbers[pair.Key] = pair.Value;
                list.Add(copy);
            }
            return list;
        }

        static Page DetailPage(List<Asset> assets, int year, string note)
        {
            Page page = new Page { Key = "report", Title = "Amortisman Raporu", Note = note, FooterField = "Name" };
            string[] headers = { "Sabit kıymet kodu", "Sabit kıymet adı", "Başlangıç", "Bitiş", "Alım fiyatı", "Faydalı Ömür", "Kalan Ömür", "Amortisman", "Gider", "Gider yeri", "Amortisman yılı", "Dönem", "Oran", "Net değer", "Dönem amortismanı", "Önceki dönemler", "Yıllık amortisman", "Birikmiş amortisman" };
            string[] fields = { "Code", "Name", "Start", "End", "Purchase", "Life", "Remain", "AccumAccount", "Expense", "Project", "Year", "Period", "Rate", "Value", "PeriodAmount", "Prior", "Annual", "Accumulated" };
            bool[] amounts = { false, false, false, false, true, false, false, false, false, false, false, false, false, true, true, true, true, true };
            for (int i = 0; i < fields.Length; i++)
                page.Columns.Add(Col(fields[i], headers[i], amounts[i], i < 2, i == 1 ? 220 : 120));
            foreach (Asset asset in assets)
            {
                Line line = new Line { Look = asset.EndsIn(year) ? "End" : "Detail" };
                line.Values["Code"] = asset.Code;
                line.Values["Name"] = asset.Name;
                line.Values["Start"] = Day(asset.Start);
                line.Values["End"] = Day(asset.End);
                Put(line, "Purchase", asset.Purchase);
                line.Values["Life"] = Years(Life(asset.Start, asset.End));
                line.Values["Remain"] = Years(Remain(asset.Start, asset.End, year));
                line.Values["AccumAccount"] = asset.AccumulatedAccount;
                line.Values["Expense"] = asset.ExpenseAccount;
                line.Values["Project"] = asset.ProjectCode;
                line.Values["Year"] = asset.DepreciationYear.HasValue ? asset.DepreciationYear.Value.ToString(CultureInfo.InvariantCulture) : "";
                line.Values["Period"] = asset.Period.HasValue ? asset.Period.Value.ToString(CultureInfo.InvariantCulture) : "";
                line.Values["Rate"] = asset.DepreciationYear.HasValue ? asset.Rate.ToString("0.##", Tr) + " %" : "";
                Put(line, "Value", asset.CurrentValue);
                Put(line, "PeriodAmount", asset.PeriodAmount);
                Put(line, "Prior", asset.Prior);
                Put(line, "Annual", asset.Annual);
                Put(line, "Accumulated", asset.Accumulated);
                page.Lines.Add(line);
            }
            page.HasFooter = page.Lines.Count > 0;
            return page;
        }

        static Page AccountPage(List<Asset> assets, List<ShareLine> shares, int year, bool shared, string note)
        {
            Page page = MonthSheet("account", "Gider Hesabı", "Gider hesabı", "Hesap adı", assets, year, asset => asset.ExpenseAccount, asset => asset.ExpenseName, "Hesapsız", note);
            if (shared)
                InsertAccountShares(page.Lines, shares);
            page.HasFooter = page.Lines.Count > 0;
            return page;
        }

        static Page PlacePage(List<Asset> assets, List<ShareLine> shares, int year, bool shared, string note)
        {
            Page page = MonthSheet("place", "Gider Yeri", "Proje kodu", "Gider yeri", assets, year, asset => asset.ProjectCode, asset => asset.ProjectName, "Projesiz", note);
            if (shared)
                ApplyPlaceShares(page, assets, shares, year);
            page.HasFooter = page.Lines.Count > 0;
            return page;
        }

        static Page MonthSheet(string key, string title, string codeCaption, string nameCaption, List<Asset> assets, int year, Func<Asset, string> codeOf, Func<Asset, string> nameOf, string missing, string note)
        {
            Page page = new Page { Key = key, Title = title, Note = note, FooterField = "Name" };
            page.Columns.Add(Col("Code", codeCaption, false, true, 140));
            page.Columns.Add(Col("Name", nameCaption, false, true, 220));
            for (int month = 1; month <= 12; month++)
                page.Columns.Add(Col("M" + month.ToString("00", CultureInfo.InvariantCulture), BudgetManagementConsts.MonthName(month) + " " + year.ToString(CultureInfo.InvariantCulture), true, false, 120));
            page.Columns.Add(Col("Total", "Toplam", true, false, 120));
            foreach (IGrouping<string, Asset> group in assets.GroupBy(asset => (codeOf(asset) ?? "").Trim()).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                Line line = new Line { Look = "Detail" };
                line.Values["Code"] = group.Key;
                line.Values["Name"] = group.Select(nameOf).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? "";
                if (group.Key.Length == 0)
                    line.Values["Name"] = missing;
                foreach (Asset asset in group)
                    Add(line.Amounts, MonthsOf(asset.Annual, asset.Start, asset.End, asset.Sold, year));
                WriteMonths(line);
                page.Lines.Add(line);
            }
            return page;
        }

        static void InsertAccountShares(List<Line> rows, List<ShareLine> shares)
        {
            Dictionary<string, List<ShareLine>> parts = Parts(shares);
            for (int index = rows.Count - 1; index >= 0; index--)
            {
                Line parent = rows[index];
                List<ShareLine> lines;
                if (!parts.TryGetValue(Compact(Value(parent, "Code")), out lines) || lines.Count == 0 || lines.All(line => line.Rate == 0m))
                    continue;
                decimal[][] split = Split(parent.Amounts, lines.Select(line => line.Rate).ToArray());
                parent.Amounts = new decimal[13];
                parent.Numbers.Clear();
                WriteMonths(parent);
                for (int line = lines.Count - 1; line >= 0; line--)
                {
                    string name = lines[line].TargetName ?? "";
                    if ((lines[line].Project ?? "").Length > 0)
                        name = name.Length == 0 ? lines[line].Project : name + " · " + lines[line].Project;
                    Line child = new Line { Look = "Share", Amounts = split[line] };
                    child.Values["Code"] = lines[line].Target ?? "";
                    child.Values["Name"] = name;
                    WriteMonths(child);
                    rows.Insert(index + 1, child);
                }
            }
        }

        /// <summary>
        /// Gider yeri sayfası proje kodunda tek satır tutar. Dağıtım kalemi proje kodu taşıyorsa tutar o satıra eklenir.
        /// Proje kodu boşsa hesap veya masraf yeri proje kodu gibi yazılmaz; tutar kaynak projede kalır.
        /// </summary>
        static void ApplyPlaceShares(Page page, List<Asset> assets, List<ShareLine> shares, int year)
        {
            Dictionary<string, List<ShareLine>> parts = Parts(shares);
            Dictionary<string, Line> map = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
            foreach (Line row in page.Lines)
            {
                string key = Compact(Value(row, "Code"));
                Line existing;
                if (!map.TryGetValue(key, out existing))
                {
                    map[key] = row;
                    continue;
                }
                Add(existing.Amounts, row.Amounts);
                if (Value(existing, "Name").Length == 0 && Value(row, "Name").Length > 0)
                    existing.Values["Name"] = Value(row, "Name");
            }
            foreach (Asset asset in assets)
            {
                decimal[] months = MonthsOf(asset.Annual, asset.Start, asset.End, asset.Sold, year);
                if (Sum(months) == 0m)
                    continue;
                List<ShareLine> lines;
                if (!parts.TryGetValue(Compact(asset.ExpenseAccount), out lines) || lines.Count == 0 || lines.All(line => line.Rate == 0m))
                    continue;
                decimal[][] split = Split(months, lines.Select(line => line.Rate).ToArray());
                decimal[] moved = new decimal[13];
                for (int i = 0; i < lines.Count; i++)
                {
                    string project = (lines[i].Project ?? "").Trim();
                    if (project.Length == 0 || Sum(split[i]) == 0m)
                        continue;
                    string key = Compact(project);
                    Line target;
                    if (!map.TryGetValue(key, out target))
                    {
                        target = new Line { Look = "Share" };
                        target.Values["Code"] = project;
                        target.Values["Name"] = (lines[i].ProjectName ?? "").Trim();
                        map[key] = target;
                    }
                    else
                        target.Look = "Share";
                    string projectName = (lines[i].ProjectName ?? "").Trim();
                    if (Value(target, "Name").Length == 0 && projectName.Length > 0)
                        target.Values["Name"] = projectName;
                    Add(target.Amounts, split[i]);
                    Add(moved, split[i]);
                }
                Line source;
                if (Sum(moved) == 0m || !map.TryGetValue(Compact(asset.ProjectCode), out source))
                    continue;
                for (int month = 1; month <= 12; month++)
                    source.Amounts[month] -= moved[month];
            }
            List<Line> list = new List<Line>();
            foreach (Line line in map.Values.OrderBy(item => Value(item, "Code"), StringComparer.OrdinalIgnoreCase))
            {
                if (Sum(line.Amounts) == 0m)
                    continue;
                line.Numbers.Clear();
                WriteMonths(line);
                list.Add(line);
            }
            page.Lines = list;
        }

        static Page LifePage(List<Asset> assets, int year, string note)
        {
            Page page = new Page { Key = "life", Title = "Yıllık Amortisman", FooterField = "Year", FooterText = "**" };
            int open = 0;
            int last = year;
            bool beyond = false;
            List<Asset> usable = new List<Asset>();
            foreach (Asset asset in assets)
            {
                if (asset.Annual == 0m)
                    continue;
                int? stop = LastYear(asset);
                if (!stop.HasValue)
                {
                    open++;
                    continue;
                }
                if (stop.Value < year)
                    continue;
                usable.Add(asset);
                if (stop.Value > last)
                    last = stop.Value;
            }
            if (last > year + MaxYears - 1)
            {
                last = year + MaxYears - 1;
                beyond = true;
            }
            List<IGrouping<string, Asset>> groups = usable.Where(asset => Overlaps(asset, year, last)).GroupBy(asset => Prefix(asset.Code)).OrderBy(group => group.Key, StringComparer.Ordinal).ToList();
            page.Columns.Add(Col("Year", "Yıl", false, true, 80));
            foreach (IGrouping<string, Asset> group in groups)
                page.Columns.Add(Col("A" + group.Key, group.Key + " " + GroupName(group.Key), true, false, 150));
            page.Columns.Add(Col("Total", "Toplam", true, false, 120));
            page.Columns.Add(Col("Monthly", "Aylık amortisman", true, false, 150));
            if (groups.Count == 0)
            {
                page.HasFooter = false;
                page.Note = beyond
                    ? "Bitiş yılları " + MaxYears.ToString(CultureInfo.InvariantCulture) + " yılın ötesinde kaldı."
                    : open > 0
                        ? "Başlangıç ve bitiş tarihi olan sabit kıymet yok. Tarihi eksik " + open.ToString(Tr) + " kıymet tabloya girmez."
                        : "Başlangıç ve bitiş tarihi olan sabit kıymet yok.";
                return page;
            }
            for (int cursor = year; cursor <= last; cursor++)
            {
                Line line = new Line { Look = "Detail" };
                line.Values["Year"] = cursor.ToString(CultureInfo.InvariantCulture);
                decimal row = 0m;
                foreach (IGrouping<string, Asset> group in groups)
                {
                    decimal sum = 0m;
                    foreach (Asset asset in group)
                        sum += Sum(MonthsOf(asset.Annual, asset.Start, asset.End, asset.Sold, cursor));
                    Put(line, "A" + group.Key, sum);
                    row += sum;
                }
                Put(line, "Total", row);
                Put(line, "Monthly", row / 12m);
                page.Lines.Add(line);
            }
            string span = year == last ? year.ToString(CultureInfo.InvariantCulture) : year.ToString(CultureInfo.InvariantCulture) + "–" + last.ToString(CultureInfo.InvariantCulture);
            page.Note = note + " " + groups.Count.ToString(Tr) + " ana hesap · satırlar " + span + ". Hücre, o hesapta o yıl duran kıymetlerin amortismanıdır.";
            if (open > 0)
                page.Note += " Tarihi eksik " + open.ToString(Tr) + " kıymet tabloya girmez.";
            if (beyond)
                page.Note += " Satırlar " + MaxYears.ToString(CultureInfo.InvariantCulture) + " yıl ile sınırlandı.";
            page.HasFooter = page.Lines.Count > 0;
            return page;
        }

        static List<Page> GroupPages(List<ReportAsset> assets, int year, string reval)
        {
            List<Page> pages = new List<Page>();
            if (assets.Count == 0)
                return pages;
            var groups = assets.GroupBy(asset => Prefix(asset.Code)).OrderBy(group => group.Key, StringComparer.Ordinal).ToList();
            Page total = GroupColumns("total", "Toplam");
            total.Note = year.ToString(CultureInfo.InvariantCulture) + " rapor. " + assets.Count.ToString(Tr) + " kıymet." + reval;
            foreach (var group in groups)
            {
                decimal value = group.Sum(asset => asset.CurrentValue);
                decimal annual = group.Sum(asset => asset.Annual);
                Line line = new Line { Look = "Group" };
                line.Values["Code"] = group.Key;
                line.Values["Name"] = GroupName(group.Key);
                Put(line, "Value", value);
                Put(line, "Annual", annual);
                WriteSpread(line, annual);
                total.Lines.Add(line);
            }
            total.HasFooter = total.Lines.Count > 0;
            pages.Add(total);
            foreach (var group in groups)
            {
                string name = GroupName(group.Key);
                Page page = GroupColumns(group.Key, group.Key + " " + name);
                page.Note = total.Note;
                foreach (ReportAsset asset in group.OrderBy(item => item.Code, StringComparer.Ordinal))
                {
                    Line line = new Line { Look = asset.EndsIn(year) ? "End" : "Detail" };
                    line.Values["Code"] = asset.Code;
                    line.Values["Name"] = asset.Name;
                    line.Values["Rate"] = asset.Rate.ToString("0.##", Tr) + " %";
                    line.Values["Start"] = Day(asset.Start);
                    line.Values["End"] = Day(asset.End);
                    line.Values["Life"] = Years(Life(asset.Start, asset.End));
                    line.Values["Remain"] = Years(Remain(asset.Start, asset.End, year));
                    Put(line, "Value", asset.CurrentValue);
                    Put(line, "Annual", asset.Annual);
                    WriteSpread(line, asset.Annual);
                    page.Lines.Add(line);
                }
                page.HasFooter = page.Lines.Count > 0;
                pages.Add(page);
            }
            return pages;
        }

        static Page GroupColumns(string key, string title)
        {
            Page page = new Page { Key = key, Title = title, FooterField = "Name" };
            page.Columns.Add(Col("Code", "Kod", false, true, 140));
            page.Columns.Add(Col("Name", "Sabit kıymet", false, true, 240));
            page.Columns.Add(Col("Rate", "Oran", false, false, 80));
            page.Columns.Add(Col("Start", "Başlangıç", false, false, 110));
            page.Columns.Add(Col("End", "Bitiş", false, false, 110));
            page.Columns.Add(Col("Life", "Faydalı ömür", false, false, 110));
            page.Columns.Add(Col("Remain", "Kalan ömür", false, false, 110));
            page.Columns.Add(Col("Value", "Güncel değer", true, false, 130));
            page.Columns.Add(Col("Annual", "Yıllık amortisman", true, false, 140));
            for (int month = 1; month <= 12; month++)
                page.Columns.Add(Col("M" + month.ToString("00", CultureInfo.InvariantCulture), BudgetManagementConsts.MonthName(month), true, false, 110));
            page.Columns.Add(Col("Total", "Toplam", true, false, 120));
            return page;
        }

        static Page EndingPage(List<ReportAsset> assets, int year, string reval)
        {
            Page page = new Page { Key = "ending", Title = "Bitiş Tarihine Göre", FooterField = "Year", FooterText = "**" };
            int open = 0;
            int last = year;
            bool beyond = false;
            foreach (ReportAsset asset in assets)
            {
                if (!Real(asset.End))
                {
                    open++;
                    continue;
                }
                if (asset.End.Value.Year < year)
                    continue;
                if (asset.End.Value.Year > last)
                    last = asset.End.Value.Year;
            }
            if (last > year + MaxYears - 1)
            {
                last = year + MaxYears - 1;
                beyond = true;
            }
            List<IGrouping<string, ReportAsset>> groups = assets.Where(asset => Real(asset.End) && asset.End.Value.Year >= year && asset.End.Value.Year <= last)
                .GroupBy(asset => Prefix(asset.Code)).OrderBy(group => group.Key, StringComparer.Ordinal).ToList();
            page.Columns.Add(Col("Year", "Yıl", false, true, 80));
            foreach (IGrouping<string, ReportAsset> group in groups)
                page.Columns.Add(Col("A" + group.Key, group.Key + " " + GroupName(group.Key), true, false, 160));
            page.Columns.Add(Col("Total", "Toplam", true, false, 120));
            if (groups.Count > 0)
            {
                for (int cursor = year; cursor <= last; cursor++)
                {
                    Line line = new Line { Look = "Detail" };
                    line.Values["Year"] = cursor.ToString(CultureInfo.InvariantCulture);
                    decimal row = 0m;
                    foreach (IGrouping<string, ReportAsset> group in groups)
                    {
                        decimal sum = group.Where(asset => asset.End.Value.Year == cursor).Sum(asset => asset.Annual);
                        Put(line, "A" + group.Key, sum);
                        row += sum;
                    }
                    Put(line, "Total", row);
                    page.Lines.Add(line);
                }
            }
            page.Note = "";
            if (beyond)
                page.Note = "Yıl penceresi " + MaxYears.ToString(CultureInfo.InvariantCulture) + " yılda kesildi.";
            if (open > 0)
                page.Note = (page.Note + " Bitiş tarihi olmayan " + open.ToString(Tr) + " kıymet girmedi.").Trim();
            page.Note = (page.Note + reval).Trim();
            page.HasFooter = page.Lines.Count > 0;
            return page;
        }

        static Page ForexPage(List<ForexLine> rows)
        {
            Page page = new Page { Key = "forex", Title = "Döviz Değerleme", HasFooter = false };
            page.Columns.Add(Col("Code", "Sabit kıymet kodu", false, true, 150));
            page.Columns.Add(Col("Name", "Sabit kıymet adı", false, true, 240));
            page.Columns.Add(Col("PurchaseDate", "Alış tarihi", false, false, 110));
            page.Columns.Add(Col("Purchase", "Alış tutarı", true, false, 130));
            page.Columns.Add(Col("End", "Amortisman bitiş", false, false, 130));
            page.Columns.Add(Col("Kind", "İşlem", false, false, 160));
            page.Columns.Add(Col("PurchaseRate", "Alım kuru", true, false, 110));
            page.Columns.Add(Col("PurchaseForex", "Alım döviz tutarı", true, false, 150));
            page.Columns.Add(Col("Value", "Değerleme sonrası", true, false, 150));
            page.Columns.Add(Col("TodayRate", "Bugün kuru", true, false, 110));
            page.Columns.Add(Col("TodayForex", "Bugün döviz tutarı", true, false, 150));
            foreach (ForexLine row in rows ?? new List<ForexLine>())
            {
                Line line = new Line { Look = "Detail" };
                line.Values["Code"] = row.Code;
                line.Values["Name"] = row.Name;
                line.Values["PurchaseDate"] = row.PurchaseDate;
                line.Values["End"] = row.EndDate;
                line.Values["Kind"] = row.Kind;
                Put(line, "Purchase", row.Purchase);
                PutRate(line, "PurchaseRate", row.PurchaseRate);
                PutEuro(line, "PurchaseForex", row.PurchaseForex);
                Put(line, "Value", row.CurrentValue);
                PutRate(line, "TodayRate", row.TodayRate);
                PutEuro(line, "TodayForex", row.TodayForex);
                page.Lines.Add(line);
            }
            if (page.Lines.Count == 0)
                page.Note = "Satılmamış kıymet için döviz değerleme satırı yok.";
            else
            {
                decimal purchase = rows.Sum(row => row.Purchase);
                decimal current = rows.Sum(row => row.CurrentValue);
                decimal buy = rows.Sum(row => row.PurchaseForex);
                decimal today = rows.Sum(row => row.TodayForex);
                page.Note = page.Lines.Count.ToString(Tr) + " kıymet. Alış " + Money(purchase) + ". Kayıt değeri " + Money(current) + ". Alım dövizi " + Euro(buy) + ". Bugünkü döviz " + Euro(today) + ".";
            }
            return page;
        }

        static Page SharePage(List<ShareLine> shares, string note)
        {
            Page page = new Page { Key = "share", Title = "Ortak Gider Dağılım Tablosu", Note = note ?? "", HasFooter = false };
            page.Columns.Add(Col("Sira", "Sıra", false, true, 56));
            page.Columns.Add(Col("Dist", "Dağıtım", false, true, 140));
            page.Columns.Add(Col("Source", "Kaynak hesap", false, true, 130));
            page.Columns.Add(Col("SourceName", "Kaynak adı", false, false, 220));
            page.Columns.Add(Col("Start", "Başlangıç", false, false, 110));
            page.Columns.Add(Col("End", "Bitiş", false, false, 110));
            page.Columns.Add(Col("Target", "Hedef hesap", false, false, 140));
            page.Columns.Add(Col("TargetName", "Hedef adı", false, false, 220));
            page.Columns.Add(Col("Cost", "Masraf yeri", false, false, 100));
            page.Columns.Add(Col("Project", "Proje", false, false, 90));
            page.Columns.Add(Col("ProjectName", "Proje adı", false, false, 160));
            page.Columns.Add(Col("Rate", "Oran", true, false, 100));
            string key = "";
            int no = 0;
            foreach (ShareLine row in shares ?? new List<ShareLine>())
            {
                string next = (row.Distribution ?? "") + "\u001f" + (row.Source ?? "");
                if (!string.Equals(next, key, StringComparison.Ordinal))
                {
                    key = next;
                    no = 0;
                    Line header = new Line { Look = "Navy" };
                    header.Values["Dist"] = row.Distribution ?? "";
                    header.Values["Source"] = row.Source ?? "";
                    header.Values["SourceName"] = row.SourceName ?? "";
                    header.Values["Start"] = row.StartText ?? "";
                    header.Values["End"] = row.EndText ?? "";
                    page.Lines.Add(header);
                }
                no++;
                Line child = new Line { Look = "Detail" };
                child.Values["Sira"] = no.ToString(CultureInfo.InvariantCulture);
                child.Values["Target"] = row.Target ?? "";
                child.Values["TargetName"] = row.TargetName ?? "";
                child.Values["Cost"] = row.CostCenter ?? "";
                child.Values["Project"] = row.Project ?? "";
                child.Values["ProjectName"] = row.ProjectName ?? "";
                child.Values["Rate"] = row.Rate.ToString("0.########", Tr);
                page.Lines.Add(child);
            }
            return page;
        }

        static List<Asset> DepreciationOf(int companyId, int year)
        {
            bool dimension = HasColumn("Erp_GLAccountDimension", "ProjectId");
            bool project = !dimension && HasColumn("Erp_GLAccount", "UD_Project");
            bool usage = !dimension && !project && HasColumn("Erp_Inventory", "UD_KullanimYeri");
            string projectSql = dimension || project || usage ? "ISNULL(Proje.ProjectCode, N'')" : "N''";
            string projectNameSql = dimension || project || usage ? "ISNULL(Proje.ProjectName, N'')" : "N''";
            string giderExtra = dimension ? ", G.RecId GLAccountId" : project ? ", G.UD_Project" : "";
            string projeApply = dimension
                ? @"OUTER APPLY (
    SELECT TOP (1) P.ProjectCode, P.ProjectName
    FROM Erp_GLAccountDimension D WITH (NOLOCK)
    INNER JOIN Erp_Project P WITH (NOLOCK) ON P.RecId = D.ProjectId AND P.CompanyId = @C AND ISNULL(P.IsDeleted, 0) = 0
    WHERE D.GLAccountId = Gider.GLAccountId AND ISNULL(D.IsDeleted, 0) = 0 AND ISNULL(D.InUse, 1) = 1 AND ISNULL(D.ProjectId, 0) <> 0
    ORDER BY CASE WHEN D.Type = 2 THEN 0 ELSE 1 END, D.RecId) Proje"
                : project
                ? @"OUTER APPLY (
    SELECT TOP (1) P.ProjectCode, P.ProjectName FROM Erp_Project P WITH (NOLOCK)
    WHERE P.CompanyId = @C AND LTRIM(RTRIM(P.ProjectCode)) = LTRIM(RTRIM(Gider.UD_Project)) AND ISNULL(P.IsDeleted, 0) = 0
    ORDER BY P.RecId) Proje"
                : usage
                ? @"OUTER APPLY (
    SELECT TOP (1) P.ProjectCode, P.ProjectName FROM Erp_Project P WITH (NOLOCK)
    WHERE P.CompanyId = I.CompanyId AND ISNULL(P.IsDeleted, 0) = 0
      AND LEN(LTRIM(RTRIM(ISNULL(I.UD_KullanimYeri, N'')))) >= 4
      AND LTRIM(RTRIM(ISNULL(I.UD_KullanimYeri, N''))) LIKE N'%[^0-9]%'
      AND (
            LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI = LTRIM(RTRIM(I.UD_KullanimYeri)) COLLATE Turkish_CI_AI
         OR LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI LIKE LTRIM(RTRIM(I.UD_KullanimYeri)) COLLATE Turkish_CI_AI + N'%'
         OR LTRIM(RTRIM(I.UD_KullanimYeri)) COLLATE Turkish_CI_AI LIKE LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI + N'%'
      )
    ORDER BY CASE WHEN LTRIM(RTRIM(P.ProjectName)) COLLATE Turkish_CI_AI = LTRIM(RTRIM(I.UD_KullanimYeri)) COLLATE Turkish_CI_AI THEN 0 ELSE 1 END,
             LEN(LTRIM(RTRIM(P.ProjectName))) DESC, P.RecId) Proje"
                : @"OUTER APPLY (SELECT CAST(N'' AS nvarchar(50)) ProjectCode, CAST(N'' AS nvarchar(200)) ProjectName) Proje";
            DataTable table = BudgetDb.Query("SabitAmortisman", @"
DECLARE @YearStart date = DATEFROMPARTS(@Y, 1, 1);
SELECT I.InventoryCode, ISNULL(I.InventoryName, N''), I.DepreciationStartDate, I.DepreciationEndDate, I.SoldDate,
       ISNULL(I.PurchaseAmount, 0), ISNULL(Amortisman.AccountCode, N''), ISNULL(Gider.AccountCode, N''), ISNULL(Gider.AccountName, N''),
       " + projectSql + @" ProjeKod, " + projectNameSql + @",
       D.DepreciationYear, D.Period, ISNULL(D.Rate, 0), ISNULL(D.CurrentValue, 0), ISNULL(D.CurrentDepreciationAmount, 0),
       ISNULL(D.PreviousDepreciationAmount, 0), ISNULL(D.CurrentYearDepreciationAmount, 0), ISNULL(D.TotalAccumulatedDepreciationAmount, 0)
FROM Erp_Inventory I WITH (NOLOCK)
OUTER APPLY (
    SELECT TOP (1) G.AccountCode FROM Erp_InventoryIA IA WITH (NOLOCK)
    INNER JOIN Erp_GLAccount G WITH (NOLOCK) ON G.RecId = IA.GLAccountId
    WHERE IA.InventoryId = I.RecId AND IA.TypeNo = 3 ORDER BY IA.RecId) Amortisman
OUTER APPLY (
    SELECT TOP (1) G.AccountCode, G.AccountName" + giderExtra + @"
    FROM Erp_InventoryIA IA WITH (NOLOCK)
    INNER JOIN Erp_GLAccount G WITH (NOLOCK) ON G.RecId = IA.GLAccountId
    WHERE IA.InventoryId = I.RecId AND IA.TypeNo = 2 ORDER BY IA.RecId) Gider
" + projeApply + @"
OUTER APPLY (
    SELECT TOP (1) d.DepreciationYear, d.Period, d.Rate, d.CurrentValue, d.CurrentDepreciationAmount,
           d.PreviousDepreciationAmount, d.CurrentYearDepreciationAmount, d.TotalAccumulatedDepreciationAmount
    FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
    WHERE d.InventoryId = I.RecId AND d.Type = 1 AND ISNULL(d.IsDeleted, 0) = 0 AND d.DepreciationYear <= @Y
    ORDER BY d.DepreciationYear DESC, d.Period DESC, d.RecId DESC) D
WHERE I.InventoryType = 2 AND I.CompanyId = @C AND ISNULL(I.IsDeleted, 0) = 0
  AND I.DepreciationStartDate >= '19010101' AND YEAR(I.DepreciationStartDate) <= @Y AND YEAR(I.DepreciationEndDate) >= @Y
  AND (I.SoldDate IS NULL OR I.SoldDate <= '19010101' OR I.SoldDate >= @YearStart)
ORDER BY I.InventoryCode",
                BudgetDb.Args("C", companyId, "Y", year));
            List<Asset> list = new List<Asset>();
            foreach (DataRow row in table.Rows)
            {
                list.Add(new Asset
                {
                    Code = BudgetDb.Str(row[0]).Trim(),
                    Name = BudgetDb.Str(row[1]).Trim(),
                    Start = DateOf(row[2]),
                    End = DateOf(row[3]),
                    Sold = DateOf(row[4]),
                    Purchase = BudgetDb.Dec(row[5]),
                    AccumulatedAccount = BudgetDb.Str(row[6]).Trim(),
                    ExpenseAccount = BudgetDb.Str(row[7]).Trim(),
                    ExpenseName = BudgetDb.Str(row[8]).Trim(),
                    ProjectCode = BudgetDb.Str(row[9]).Trim(),
                    ProjectName = BudgetDb.Str(row[10]).Trim(),
                    DepreciationYear = row[11] == DBNull.Value ? (int?)null : BudgetDb.Int(row[11]),
                    Period = row[12] == DBNull.Value ? (int?)null : BudgetDb.Int(row[12]),
                    Rate = BudgetDb.Dec(row[13]),
                    CurrentValue = BudgetDb.Dec(row[14]),
                    PeriodAmount = BudgetDb.Dec(row[15]),
                    Prior = BudgetDb.Dec(row[16]),
                    Annual = BudgetDb.Dec(row[17]),
                    Accumulated = BudgetDb.Dec(row[18])
                });
            }
            return list;
        }

        static List<ReportAsset> ReportOf(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("SabitRapor", @"
DECLARE @SourceYear int =
(
    SELECT MAX(d.DepreciationYear)
    FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
    INNER JOIN Erp_Inventory i WITH (NOLOCK) ON i.RecId = d.InventoryId
    WHERE i.CompanyId = @C AND i.InventoryType = 2 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(d.IsDeleted, 0) = 0 AND d.Type = 1 AND d.DepreciationYear <= @Y
);
;WITH lasty AS
(
    SELECT d.InventoryId, MAX(d.DepreciationYear) AS DepreciationYear
    FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
    INNER JOIN Erp_Inventory i WITH (NOLOCK) ON i.RecId = d.InventoryId
    WHERE i.CompanyId = @C AND i.InventoryType = 2 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(d.IsDeleted, 0) = 0 AND d.Type = 1 AND d.DepreciationYear <= @Y
    GROUP BY d.InventoryId
),
lastp AS
(
    SELECT d.InventoryId, lasty.DepreciationYear, MAX(d.Period) AS Period
    FROM Erp_FixedAssetDepreciation d WITH (NOLOCK)
    INNER JOIN lasty ON lasty.InventoryId = d.InventoryId AND lasty.DepreciationYear = d.DepreciationYear
    WHERE ISNULL(d.IsDeleted, 0) = 0 AND d.Type = 1
    GROUP BY d.InventoryId, lasty.DepreciationYear
)
SELECT i.InventoryCode, ISNULL(i.InventoryName, N''), ISNULL(d.Rate, ISNULL(i.DepreciationRate, 0)),
       ISNULL(d.CurrentValue, 0), ISNULL(d.CurrentYearDepreciationAmount, 0), i.DepreciationStartDate, i.DepreciationEndDate
FROM lastp
INNER JOIN Erp_FixedAssetDepreciation d WITH (NOLOCK)
    ON d.InventoryId = lastp.InventoryId AND d.DepreciationYear = lastp.DepreciationYear AND d.Period = lastp.Period
   AND d.Type = 1 AND ISNULL(d.IsDeleted, 0) = 0
INNER JOIN Erp_Inventory i WITH (NOLOCK) ON i.RecId = d.InventoryId
WHERE i.CompanyId = @C AND i.InventoryType = 2 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(d.CurrentYearDepreciationAmount, 0) <> 0
  AND i.DepreciationStartDate >= '19010101' AND YEAR(i.DepreciationStartDate) <= @Y
  AND (i.DepreciationEndDate IS NULL OR i.DepreciationEndDate < '19010101' OR YEAR(i.DepreciationEndDate) >= @Y)
  AND (lastp.DepreciationYear = @SourceYear OR YEAR(i.DepreciationEndDate) = @Y)
  AND (i.SoldDate IS NULL OR i.SoldDate < '19010101' OR i.SoldDate >= DATEFROMPARTS(@Y, 1, 1))
ORDER BY i.InventoryCode",
                BudgetDb.Args("C", companyId, "Y", year));
            List<ReportAsset> list = new List<ReportAsset>();
            foreach (DataRow row in table.Rows)
            {
                list.Add(new ReportAsset
                {
                    Code = BudgetDb.Str(row[0]).Trim(),
                    Name = BudgetDb.Str(row[1]).Trim(),
                    Rate = BudgetDb.Dec(row[2]),
                    CurrentValue = BudgetDb.Dec(row[3]),
                    Annual = BudgetDb.Dec(row[4]),
                    Start = DateOf(row[5]),
                    End = DateOf(row[6])
                });
            }
            return list;
        }

        static List<Line> BudgetOf(int companyId, int year)
        {
            bool ud = HasColumn("Erp_BudgetItem", "UD_ProjectCode");
            string projectExpr = ud ? "ISNULL(p.ProjectCode, ISNULL(i.UD_ProjectCode, N''))" : "ISNULL(p.ProjectCode, N'')";
            DataTable table = BudgetDb.Query("SabitButce", @"
SELECT ISNULL(g.BudgetGroupCode, N''), " + projectExpr + @",
       ISNULL(g.BudgetGroupName, N''), ISNULL(p.ProjectName, N''),
       ISNULL(a.AccountCode, N''), MONTH(i.StartDate), SUM(ISNULL(i.Amount, 0))
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = p.BudgetReportId AND g.CompanyId = b.CompanyId AND g.BudgetType = 100 AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @C AND b.BudgetType = 2
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND LTRIM(RTRIM(c.CostCenterCode)) NOT LIKE N'%[^0-9]%'
  AND LTRIM(RTRIM(c.CostCenterCode)) <> N''
  AND CAST(LTRIM(RTRIM(c.CostCenterCode)) AS int) = 32
GROUP BY ISNULL(g.BudgetGroupCode, N''), " + projectExpr + @", ISNULL(g.BudgetGroupName, N''), ISNULL(p.ProjectName, N''),
         ISNULL(a.AccountCode, N''), MONTH(i.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, Line> map = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row[5]);
                if (month < 1 || month > 12)
                    continue;
                string group = BudgetDb.Str(row[0]).Trim();
                string projectCode = BudgetDb.Str(row[1]).Trim();
                string groupName = BudgetDb.Str(row[2]).Trim();
                string projectName = BudgetDb.Str(row[3]).Trim();
                string project = group.Length > 0 ? group : projectCode;
                string name = group.Length > 0 && groupName.Length > 0 ? groupName : projectName;
                string account = BudgetDb.Str(row[4]);
                string key = project + "\u001f" + account;
                Line line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new Line { Look = "Detail" };
                    line.Values["Project"] = project;
                    line.Values["ProjectName"] = name;
                    line.Values["Code"] = account;
                    map[key] = line;
                }
                else if (Value(line, "ProjectName").Length == 0 && name.Length > 0)
                    line.Values["ProjectName"] = name;
                line.Amounts[month] += BudgetDb.Dec(row[6]);
            }
            List<Line> list = map.Values.OrderBy(line => Value(line, "Project"), StringComparer.OrdinalIgnoreCase).ThenBy(line => Value(line, "Code"), StringComparer.OrdinalIgnoreCase).ToList();
            foreach (Line line in list)
                WriteMonths(line);
            return list;
        }

        static List<ForexLine> ForexOf(int companyId)
        {
            DataTable table = BudgetDb.Query("SabitDoviz", @"
DECLARE @TodayRate decimal(28, 8) =
(
    SELECT TOP (1) r.Price FROM Meta_ForexRate r WITH (NOLOCK)
    WHERE r.RateDate <= CAST(GETDATE() AS date) AND r.ForexId = 1 AND r.RateId = 1
    ORDER BY r.RateDate DESC
);
WITH Source AS (
    SELECT I.RecId AS InventoryId, ISNULL(I.InventoryCode, N'') AS InventoryCode, ISNULL(I.InventoryName, N'') AS InventoryName,
           MAX(FE.ExpenseDate) AS PurchaseDate, SUM(ISNULL(FE.Amount, 0)) AS PurchaseCost, I.DepreciationEndDate, 2 AS FType
    FROM Erp_FixedAssetExpense FE WITH (NOLOCK)
    INNER JOIN Erp_Inventory I WITH (NOLOCK) ON I.RecId = FE.InventoryId
    WHERE I.CompanyId = @C AND (I.SoldDate IS NULL OR I.SoldDate <= '19000101')
    GROUP BY I.RecId, ISNULL(I.InventoryCode, N''), ISNULL(I.InventoryName, N''), I.DepreciationEndDate
    UNION ALL
    SELECT I.RecId, ISNULL(I.InventoryCode, N''), ISNULL(I.InventoryName, N''), I.PurchaseDate, ISNULL(I.PurchaseCost, 0), I.DepreciationEndDate, 1
    FROM Erp_Inventory I WITH (NOLOCK)
    WHERE I.CompanyId = @C AND I.InventoryType = 2 AND (I.SoldDate IS NULL OR I.SoldDate <= '19000101')
)
SELECT s.InventoryCode, s.InventoryName, s.PurchaseDate, s.PurchaseCost, s.DepreciationEndDate, s.FType,
       ISNULL(fx.Price, 0),
       CASE WHEN ISNULL(fx.Price, 0) = 0 THEN CAST(0 AS decimal(28, 8)) ELSE ROUND(s.PurchaseCost / fx.Price, 2) END,
       ISNULL(d.CurrentValue, 0), ISNULL(@TodayRate, 0),
       CASE WHEN ISNULL(@TodayRate, 0) = 0 THEN CAST(0 AS decimal(28, 8)) ELSE ROUND(ISNULL(d.CurrentValue, 0) / @TodayRate, 2) END
FROM Source s
CROSS APPLY (
    SELECT TOP (1) dep.CurrentValue FROM Erp_FixedAssetDepreciation dep WITH (NOLOCK)
    WHERE dep.InventoryId = s.InventoryId AND dep.Type = s.FType AND ISNULL(dep.IsDeleted, 0) = 0
    ORDER BY dep.DepreciationYear DESC, dep.Period DESC, dep.RecId DESC
) d
OUTER APPLY (
    SELECT TOP (1) r.Price FROM Meta_ForexRate r WITH (NOLOCK)
    WHERE r.RateDate <= s.PurchaseDate AND r.ForexId = 1 AND r.RateId = 1
    ORDER BY r.RateDate DESC
) fx
ORDER BY s.InventoryCode, s.FType",
                BudgetDb.Args("C", companyId));
            List<ForexLine> list = new List<ForexLine>();
            foreach (DataRow row in table.Rows)
            {
                int kind = BudgetDb.Int(row[5]);
                list.Add(new ForexLine
                {
                    Code = BudgetDb.Str(row[0]).Trim(),
                    Name = BudgetDb.Str(row[1]).Trim(),
                    PurchaseDate = Day(DateOf(row[2])),
                    Purchase = BudgetDb.Dec(row[3]),
                    EndDate = Day(DateOf(row[4])),
                    Kind = kind == 1 ? "Sabit Kıymet" : "Değer Arttıran Gider",
                    PurchaseRate = BudgetDb.Dec(row[6]),
                    PurchaseForex = BudgetDb.Dec(row[7]),
                    CurrentValue = BudgetDb.Dec(row[8]),
                    TodayRate = BudgetDb.Dec(row[9]),
                    TodayForex = BudgetDb.Dec(row[10])
                });
            }
            return list;
        }

        static List<ShareLine> SharesOf(int companyId, out string note)
        {
            DataTable table = BudgetDb.Query("SabitDagitim", @"
WITH Source AS (
    SELECT d.RecId, ISNULL(d.Code, N'') Kod, d.StartDate, d.EndDate, ISNULL(a.AccountCode, N'') SourceAccount, ISNULL(a.AccountName, N'') SourceName,
           ROW_NUMBER() OVER (PARTITION BY d.DebitAccountId ORDER BY d.EndDate DESC, d.RecId DESC) Pick
    FROM Erp_OzgorkeyGLExpenseDist d WITH (NOLOCK)
    INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = d.DebitAccountId
    WHERE d.CompanyId = @C AND ISNULL(d.IsDeleted, 0) = 0 AND ISNULL(d.InUse, 1) = 1
      AND ISNULL(a.IsDeleted, 0) = 0 AND REPLACE(ISNULL(a.AccountCode, N''), N' ', N'') LIKE N'812%'
)
SELECT s.Kod, s.SourceAccount, s.SourceName, s.StartDate, s.EndDate,
       ISNULL(t.AccountCode, N'') Hedef, ISNULL(t.AccountName, N'') HedefAd,
       ISNULL(c.CostCenterCode, N'') Masraf, ISNULL(p.ProjectCode, N'') Proje, ISNULL(p.ProjectName, N'') ProjeAd,
       ISNULL(i.Rate, 0) Oran
FROM Source s
INNER JOIN Erp_OzgorkeyGLExpenseDistItem i WITH (NOLOCK) ON i.DistId = s.RecId AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.InUse, 1) = 1
LEFT JOIN Erp_GLAccount t WITH (NOLOCK) ON t.RecId = i.CreditAccountId
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = i.ProjectId
WHERE s.Pick = 1
ORDER BY s.SourceAccount, i.RecId",
                BudgetDb.Args("C", companyId));
            List<ShareLine> list = new List<ShareLine>();
            List<string> ends = new List<string>();
            foreach (DataRow row in table.Rows)
            {
                string end = Day(DateOf(row["EndDate"]));
                if (end.Length > 0 && !ends.Contains(end))
                    ends.Add(end);
                list.Add(new ShareLine
                {
                    Distribution = BudgetDb.Str(row["Kod"]).Trim(),
                    Source = BudgetDb.Str(row["SourceAccount"]).Trim(),
                    SourceName = BudgetDb.Str(row["SourceName"]).Trim(),
                    StartText = Day(DateOf(row["StartDate"])),
                    EndText = end,
                    Target = BudgetDb.Str(row["Hedef"]).Trim(),
                    TargetName = BudgetDb.Str(row["HedefAd"]).Trim(),
                    CostCenter = BudgetDb.Str(row["Masraf"]).Trim(),
                    Project = BudgetDb.Str(row["Proje"]).Trim(),
                    ProjectName = BudgetDb.Str(row["ProjeAd"]).Trim(),
                    Rate = BudgetDb.Dec(row["Oran"])
                });
            }
            if (list.Count == 0)
                note = "812 hesap için dağıtım başlığı yok.";
            else if (ends.Count == 0)
                note = "Her 812 hesabın bitiş tarihi en büyük başlığı.";
            else
                note = "Her 812 hesabın bitiş tarihi en büyük başlığı. Bitiş " + string.Join(", ", ends.ToArray()) + ".";
            return list;
        }

        static Dictionary<string, List<ShareLine>> Parts(List<ShareLine> shares)
        {
            return (shares ?? new List<ShareLine>()).GroupBy(line => Compact(line.Source)).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        }

        static decimal[][] Split(decimal[] source, decimal[] rates)
        {
            decimal[][] result = new decimal[rates.Length][];
            for (int i = 0; i < rates.Length; i++)
                result[i] = new decimal[13];
            decimal weight = rates.Sum();
            if (weight == 0m || rates.Length == 0)
                return result;
            for (int month = 1; month <= 12; month++)
            {
                decimal running = 0m;
                for (int i = 0; i < rates.Length - 1; i++)
                {
                    decimal part = decimal.Round(source[month] * rates[i] / weight, 2, MidpointRounding.AwayFromZero);
                    result[i][month] = part;
                    running += part;
                }
                result[rates.Length - 1][month] = source[month] - running;
            }
            return result;
        }

        static void WriteMonths(Line line)
        {
            decimal total = 0m;
            for (int month = 1; month <= 12; month++)
            {
                total += line.Amounts[month];
                Put(line, "M" + month.ToString("00", CultureInfo.InvariantCulture), line.Amounts[month]);
            }
            Put(line, "Total", total);
        }

        static void WriteSpread(Line line, decimal annual)
        {
            line.Amounts = Spread(annual);
            WriteMonths(line);
        }

        static void Put(Line line, string field, decimal value)
        {
            line.Numbers[field] = value;
            line.Values[field] = value == 0m ? "" : Money(value);
        }

        static void PutEuro(Line line, string field, decimal value)
        {
            line.Numbers[field] = value;
            line.Values[field] = value == 0m ? "" : Euro(value);
        }

        static void PutRate(Line line, string field, decimal value)
        {
            line.Numbers[field] = value;
            line.Values[field] = value == 0m ? "" : value.ToString("N4", Tr);
        }

        static void Add(decimal[] target, decimal[] source)
        {
            for (int month = 1; month <= 12 && month < source.Length; month++)
                target[month] += source[month];
        }

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            for (int month = 1; month <= 12 && month < months.Length; month++)
                total += months[month];
            return total;
        }

        static bool Overlaps(Asset asset, int first, int last)
        {
            int? stop = LastYear(asset);
            if (!stop.HasValue || stop.Value < first)
                return false;
            return !Real(asset.Start) || asset.Start.Value.Year <= last;
        }

        static int? LastYear(Asset asset)
        {
            if (!Real(asset.Start) || !Real(asset.End) || asset.End.Value.Year < asset.Start.Value.Year)
                return null;
            int stop = asset.End.Value.Year;
            if (Real(asset.Sold) && asset.Sold.Value.Year < stop)
                stop = asset.Sold.Value.Year;
            return stop < asset.Start.Value.Year ? null : stop;
        }

        static int? Life(DateTime? start, DateTime? end)
        {
            if (!Real(start) || !Real(end) || end.Value.Year < start.Value.Year)
                return null;
            return end.Value.Year - start.Value.Year + 1;
        }

        static int? Remain(DateTime? start, DateTime? end, int year)
        {
            if (Life(start, end) == null || !Real(end) || year < 1901)
                return null;
            int remaining = end.Value.Year - year + 1;
            return remaining < 0 ? 0 : remaining;
        }

        static bool Real(DateTime? value) { return value.HasValue && value.Value.Year >= 1901; }
        static string Compact(string code) { return (code ?? "").Replace(" ", ""); }
        static string Value(Line line, string field)
        {
            string text;
            return line.Values.TryGetValue(field, out text) ? text : "";
        }
        static string Money(decimal value) { return value.ToString("N2", Tr); }
        static string Euro(decimal value) { return value.ToString("N2", Tr) + " €"; }
        static string Day(DateTime? value) { return value.HasValue && value.Value.Year >= 1901 ? value.Value.ToString("dd.MM.yyyy", Tr) : ""; }
        static string Years(int? years) { return years.HasValue ? years.Value.ToString(Tr) : ""; }
        static string Prefix(string code)
        {
            string trimmed = (code ?? "").Trim();
            int space = trimmed.IndexOf(' ');
            string head = space > 0 ? trimmed.Substring(0, space) : trimmed;
            return head.Length >= 3 ? head.Substring(0, 3) : head;
        }
        static string GroupName(string prefix)
        {
            switch (prefix)
            {
                case "250": return "Arazi Ve Arsalar";
                case "251": return "Yeraltı Ve Yerüstü Düzenleri";
                case "252": return "Binalar";
                case "253": return "Tesis, Makine Ve Cihazlar";
                case "254": return "Taşıtlar";
                case "255": return "Demirbaşlar";
                case "256": return "Diğer Maddi Duran Varlıklar";
                case "258": return "Yapılmakta Olan Yatırımlar";
                case "260": return "Haklar";
                case "261": return "Şerefiye";
                case "264": return "Özel Maliyetler";
                case "267": return "Diğer Maddi Olmayan Duran Varlıklar";
                default: return "Sabit Kıymet";
            }
        }
        static DateTime? DateOf(object value)
        {
            if (value == null || value == DBNull.Value)
                return null;
            DateTime date = Convert.ToDateTime(value);
            return date.Year < 1901 ? (DateTime?)null : date;
        }
        static bool HasColumn(string table, string column)
        {
            object value = BudgetDb.Scalar("SELECT COL_LENGTH(@T, @C)", BudgetDb.Args("T", table, "C", column));
            return value != null && value != DBNull.Value;
        }
        static Column Col(string field, string caption, bool amount, bool frozen, double width)
        {
            return new Column { Field = field, Caption = caption, Amount = amount, Frozen = frozen, Width = width };
        }
    }
}
