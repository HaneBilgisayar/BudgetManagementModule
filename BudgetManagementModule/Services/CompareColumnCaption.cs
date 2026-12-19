using System.Globalization;

namespace BudgetManagementModule.Services
{
    /// <summary>Karşılaştırma kolon başlığı. Ay: yıl / ay / değer. Toplam: yıl / değer.</summary>
    public static class CompareColumnCaption
    {
        public const string Fiili = "Fiili";
        public const string Budget = "Bütçe";
        public const string Diff = "Fark";
        public const string Rate = "Oran";

        public static string Month(int year, string month, string value)
        {
            return YearText(year) + " / " + (month ?? string.Empty) + " / " + (value ?? string.Empty);
        }

        public static string Total(int year, string value)
        {
            return YearText(year) + " / " + (value ?? string.Empty);
        }

        public static string MonthGap(string month, string word)
        {
            return (month ?? string.Empty) + " / " + (word ?? string.Empty);
        }

        public static string YearGap(int year, string word)
        {
            return YearText(year) + " / " + (word ?? string.Empty);
        }

        static string YearText(int year)
        {
            return year.ToString(CultureInfo.InvariantCulture);
        }
    }
}
