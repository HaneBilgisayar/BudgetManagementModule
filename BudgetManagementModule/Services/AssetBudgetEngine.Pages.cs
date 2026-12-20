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

    public static partial class AssetBudgetEngine
    {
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
    }
}
