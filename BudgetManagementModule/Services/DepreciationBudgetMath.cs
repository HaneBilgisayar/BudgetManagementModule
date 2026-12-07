using System;

namespace BudgetManagementModule.Services
{
    /// <summary>Yıllık amortismanın seçilen yıla aylık dağıtımı. Ayrı tablo açılmaz.</summary>
    public static class DepreciationBudgetMath
    {
        public static decimal[] Months(decimal annual, DateTime? start, DateTime? end, DateTime? sold, int year)
        {
            decimal[] months = new decimal[13];
            annual = decimal.Round(annual, 2, MidpointRounding.AwayFromZero);
            if (annual == 0m)
                return months;

            int first = 1;
            int last = 12;
            if (IsReal(start) && start.Value.Year > year)
                return months;
            if (IsReal(start) && start.Value.Year == year)
                first = start.Value.Month;

            if (IsReal(end) && end.Value.Year < year)
                return months;
            if (IsReal(end) && end.Value.Year == year)
                last = Math.Min(last, end.Value.Month);

            if (IsReal(sold) && sold.Value.Year < year)
                return months;
            if (IsReal(sold) && sold.Value.Year == year)
                last = Math.Min(last, sold.Value.Month);

            if (first > last)
                return months;

            int count = last - first + 1;
            decimal share = decimal.Round(annual / 12m, 2, MidpointRounding.AwayFromZero);
            decimal target = decimal.Round(annual * count / 12m, 2, MidpointRounding.AwayFromZero);
            decimal running = 0m;
            for (int month = first; month < last; month++)
            {
                months[month] = share;
                running += share;
            }
            months[last] = target - running;
            return months;
        }

        public static string Verify()
        {
            decimal[] full = Months(1200m, new DateTime(2020, 1, 1), null, null, 2026);
            if (full[1] != 100m || full[11] != 100m || full[12] != 100m || Sum(full) != 1200m)
                return "Yıl boyu açık kıymet 12 x 100 olmalı.";

            decimal[] june = Months(1200m, new DateTime(2026, 6, 1), null, null, 2026);
            if (june[1] != 0m || june[5] != 0m || june[6] != 100m || june[11] != 100m)
                return "Haziran başlangıcında Ocak-Mayıs sıfır olmalı.";
            if (Sum(june) != decimal.Round(1200m * 7m / 12m, 2, MidpointRounding.AwayFromZero))
                return "Haziran başlangıcının dönem toplamı tutmuyor.";

            decimal[] sold = Months(1200m, new DateTime(2020, 1, 1), null, new DateTime(2026, 3, 15), 2026);
            if (sold[3] == 0m || sold[4] != 0m || sold[12] != 0m)
                return "Mart satışında Nisan-Aralık sıfır olmalı.";
            return null;
        }

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            for (int i = 1; i <= 12; i++)
                total += months[i];
            return total;
        }

        static bool IsReal(DateTime? value)
        {
            return value.HasValue && value.Value.Year > 1900;
        }
    }
}
