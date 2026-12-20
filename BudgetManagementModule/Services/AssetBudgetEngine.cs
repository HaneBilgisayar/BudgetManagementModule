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
        public const string Menu = "Sabit Kıymet Bütçe";
        const int MaxYears = 50;
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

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
    }
}
