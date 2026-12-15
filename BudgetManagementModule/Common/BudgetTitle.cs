using System.Globalization;
using System.Text;

namespace BudgetManagementModule.Common
{
    /// <summary>
    /// Rapor adında her kelimenin ilk harfi büyük, sonrası küçüktür. Türkçe İ/ı korunur.
    /// </summary>
    public static class BudgetTitle
    {
        public static string Words(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text ?? string.Empty;
            CultureInfo turkish = BudgetManagementConsts.Turkish;
            StringBuilder line = new StringBuilder(text.Length);
            bool capital = true;
            foreach (char character in text)
            {
                if (!char.IsLetter(character))
                {
                    line.Append(character);
                    capital = true;
                    continue;
                }
                line.Append(capital ? char.ToUpper(character, turkish) : char.ToLower(character, turkish));
                capital = false;
            }
            return line.ToString();
        }
    }
}
