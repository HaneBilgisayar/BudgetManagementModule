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
