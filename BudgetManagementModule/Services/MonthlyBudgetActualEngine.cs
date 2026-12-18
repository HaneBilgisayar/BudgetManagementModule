using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe Raporu satırını seçili ay ve Ocak’tan o aya kadar olan dönem olarak yan yana koyar.
    /// Ay ve sekme fişi yeniden okumaz.
    /// </summary>
    public static class MonthlyBudgetActualEngine
    {
        public const string Menu = "Aylık Karşılaştırma Bütçe Fiili Raporu";
        public const string Cafeteria = BudgetManagementConsts.CanteenProjectCode;
        public const string ShapeGroup = "Grup Kodu";
        public const string ShapeCost = "Masraf yeri";
        public const string ShapeAccount = "Muhasebe Hesap";

        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static readonly HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "KUR", "HIZMET", "PAZARLAMA", "YONETIM", "FINANS_780",
            "SATIS_KG", "NET_KG", "FX_GELIR", "GIDER_KG", "AMORT_HARIC_KG",
            "EBITDA_EUR", "EBITDA_PCT", "YEMEK_MAL", "SMM"
        };

        static readonly (string Code, string Name)[] Known =
        {
            ("6100", "Yönetim"),
            ("6200", "Yıkama"),
            ("6300", "Kuru Temizleme"),
            ("6400", "Dış Çamaşırhane"),
            ("6500", "Üretim Destek"),
            ("6600", "Arıtma"),
            ("6700", "Satış Pazarlama"),
            (Cafeteria, "Yemekhane"),
            ("6900", "Genel Yönetim")
        };

        public static readonly string[] Yonetim = { "6100", "6900" };
        public static readonly string[] Uretim = { "6200", "6300", "6400", "6500", "6600" };
        public static readonly string[] Satis = { "6700" };

        public sealed class Tab
        {
            public string Key { get; set; }
            public string Header { get; set; }
            public string ToolTip { get; set; }
            public string[] Codes { get; set; }
            public bool IsGroup => Codes == null;
        }

        public sealed class Line
        {
            public string GroupCode;
            public string DetailCode;
            public string Label;
            public string Look;
            public string Fill;
            public bool Bold;
            public string Kind;
            public string MonthBudget;
            public string MonthActual;
            public string MonthVariance;
            public string MonthRate;
            public string PeriodBudget;
            public string PeriodActual;
            public string PeriodVariance;
            public string PeriodRate;
            public decimal? MonthBudgetValue;
            public decimal? MonthActualValue;
            public decimal? MonthVarianceValue;
            public decimal? MonthRateValue;
            public decimal? PeriodBudgetValue;
            public decimal? PeriodActualValue;
            public decimal? PeriodVarianceValue;
            public decimal? PeriodRateValue;
            public bool MonthBudgetDown;
            public bool MonthActualDown;
            public bool MonthVarianceDown;
            public bool MonthRateDown;
            public bool PeriodBudgetDown;
            public bool PeriodActualDown;
            public bool PeriodVarianceDown;
            public bool PeriodRateDown;
        }

        public static IReadOnlyList<Tab> Tabs(IEnumerable<string> lineCodes, IReadOnlyDictionary<string, string> names)
        {
            List<Tab> pages = new List<Tab>
            {
                new Tab { Key = "", Header = "Grup", ToolTip = "Şirket raporu" },
                new Tab { Key = "yonetim", Header = "Yönetim", Codes = Yonetim, ToolTip = string.Join(", ", Yonetim) },
                new Tab { Key = "uretim", Header = "Üretim", Codes = Uretim, ToolTip = string.Join(", ", Uretim) },
                new Tab { Key = "satis", Header = "Satış Pazarlama", Codes = Satis, ToolTip = string.Join(", ", Satis) }
            };

            SortedSet<string> codes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string code, string _) in Known)
                codes.Add(code);
            if (lineCodes != null)
            {
                foreach (string code in lineCodes)
                {
                    string trimmed = (code ?? string.Empty).Trim();
                    if (trimmed.Length > 0)
                        codes.Add(trimmed);
                }
            }

            foreach (string code in codes)
            {
                string name = NameOf(code, names);
                string header = name.Length == 0 ? code : code + " " + name;
                pages.Add(new Tab { Key = code, Header = header, Codes = new[] { code }, ToolTip = header });
            }
            return pages;
        }

        public static Dictionary<string, string> ProjectNames(int companyId)
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (companyId <= 0)
                return names;
            DataTable table = BudgetDb.Query("AylikPrj", @"
SELECT ISNULL(ProjectCode,N'') Code, ISNULL(ProjectName,N'') Name
FROM Erp_Project WITH (NOLOCK)
WHERE CompanyId=@C AND ISNULL(IsDeleted,0)=0", BudgetDb.Args("C", companyId));
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                string name = BudgetDb.Str(row["Name"]).Trim();
                if (code.Length > 0 && name.Length > 0)
                    names[code] = name;
            }
            return names;
        }

        public static string NormalizeShape(string shape)
        {
            if (shape == ShapeCost || shape == ShapeAccount)
                return shape;
            return ShapeGroup;
        }

        public static string DetailShape(string shape)
        {
            shape = NormalizeShape(shape);
            if (shape == ShapeCost)
                return BudgetDetailEngine.ShapeCost;
            if (shape == ShapeAccount)
                return BudgetDetailEngine.ShapeAccount;
            return BudgetDetailEngine.ShapeGroup;
        }

        public static IReadOnlyList<Line> Compose(BudgetReportRunResult source, int month, string shape, bool companySheet, bool hideQuiet, bool rateOnCurrent = false)
        {
            List<Line> lines = new List<Line>();
            if (source == null || source.Rows == null)
                return lines;
            if (month < 1 || month > 12)
                month = 1;

            List<BudgetReportResultRow> shown = source.Rows
                .Where(row => BudgetReportEngine.ShowsOnGrid(row, source.ShowCostCenter))
                .Where(row => !IsGap(row))
                .Where(row => !Hidden.Contains(row.LineCode ?? string.Empty))
                .Where(row => companySheet || !CompanyOnly(row.LineCode))
                .ToList();

            Dictionary<string, Quad> raw = new Dictionary<string, Quad>(StringComparer.OrdinalIgnoreCase);
            foreach (BudgetReportResultRow row in shown)
            {
                if (string.IsNullOrWhiteSpace(row.LineCode))
                    continue;
                Quad measured = Measure(row, month);
                if (raw.TryGetValue(row.LineCode, out Quad existing))
                    raw[row.LineCode] = new Quad(
                        existing.MonthBudget + measured.MonthBudget,
                        existing.MonthActual + measured.MonthActual,
                        existing.PeriodBudget + measured.PeriodBudget,
                        existing.PeriodActual + measured.PeriodActual);
                else
                    raw[row.LineCode] = measured;
            }

            foreach (BudgetReportResultRow row in shown)
            {
                Quad quad = Measure(row, month);
                if (TryRatio(row.LineCode, raw, out Quad ratio))
                    quad = ratio;
                if (hideQuiet && BothSidesQuiet(row, quad))
                    continue;
                lines.Add(Paint(row, quad, NormalizeShape(shape), rateOnCurrent));
            }
            return lines;
        }

        public static string Title(int year, int month, string tabHeader, bool group)
        {
            string title = year.ToString(CultureInfo.InvariantCulture) + " " + Menu + " — " + BudgetManagementConsts.MonthName(month);
            if (!group && !string.IsNullOrWhiteSpace(tabHeader))
                title += " · " + tabHeader.Trim();
            return title;
        }

        public static string PeriodCaption(int month)
        {
            string name = BudgetManagementConsts.MonthName(month);
            return month <= 1 ? name : "Ocak–" + name;
        }

        static string NameOf(string code, IReadOnlyDictionary<string, string> names)
        {
            if (names != null && names.TryGetValue(code, out string found) && found.Trim().Length > 0)
                return found.Trim();
            foreach ((string known, string name) in Known)
            {
                if (known.Equals(code, StringComparison.OrdinalIgnoreCase))
                    return name;
            }
            return string.Empty;
        }

        static bool CompanyOnly(string lineCode)
        {
            string code = lineCode ?? "";
            if (code.Equals("TONAJ", StringComparison.OrdinalIgnoreCase)
                || code.Equals("GELIR_HDR", StringComparison.OrdinalIgnoreCase)
                || code.Equals("GELIR_TOP", StringComparison.OrdinalIgnoreCase)
                || code.Equals("BRUT_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("SATIS_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("NET_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("FX_GELIR", StringComparison.OrdinalIgnoreCase)
                || code.Equals("GIDER_HDR", StringComparison.OrdinalIgnoreCase)
                || code.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase)
                || code.Equals("GIDER_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("AMORT_HARIC_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("EBITDA_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("FX_GIDER_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("KAR", StringComparison.OrdinalIgnoreCase)
                || code.Equals("KAR_AMORT", StringComparison.OrdinalIgnoreCase)
                || code.Equals("EBITDA", StringComparison.OrdinalIgnoreCase)
                || code.Equals("EBITDA_EUR", StringComparison.OrdinalIgnoreCase)
                || code.Equals("EBITDA_PCT", StringComparison.OrdinalIgnoreCase))
                return true;
            return code.StartsWith("I:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GD:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("IADE:", StringComparison.OrdinalIgnoreCase);
        }

        static bool BothSidesQuiet(BudgetReportResultRow row, Quad quad)
        {
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase))
                return false;
            return quad.MonthBudget == 0m && quad.MonthActual == 0m
                && quad.PeriodBudget == 0m && quad.PeriodActual == 0m;
        }

        static bool IsGap(BudgetReportResultRow row)
        {
            string code = row.LineCode ?? string.Empty;
            if (code.StartsWith("GAP", StringComparison.OrdinalIgnoreCase))
                return true;
            string label = (row.Label ?? string.Empty).Trim();
            return label == "·" || label == "-";
        }

        static Quad Measure(BudgetReportResultRow row, int month)
        {
            decimal monthBudget = row.Months[month];
            decimal monthActual = row.ActualMonths[month];
            if (Averages(row))
                return new Quad(monthBudget, monthActual, Average(row.Months, month), Average(row.ActualMonths, month));

            decimal periodBudget = 0m;
            decimal periodActual = 0m;
            for (int index = 1; index <= month; index++)
            {
                periodBudget += row.Months[index];
                periodActual += row.ActualMonths[index];
            }
            return new Quad(monthBudget, monthActual, periodBudget, periodActual);
        }

        static bool Averages(BudgetReportResultRow row)
        {
            string kind = row.ValueKind ?? string.Empty;
            if (string.Equals(kind, BudgetReportValueKinds.Rate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.PerKg, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase))
                return true;
            return string.Equals(row.YearRule, BudgetReportYearRules.AverageNonZero, StringComparison.OrdinalIgnoreCase);
        }

        static decimal Average(decimal[] months, int through)
        {
            decimal sum = 0m;
            int count = 0;
            for (int index = 1; index <= through; index++)
            {
                if (months[index] == 0m)
                    continue;
                sum += months[index];
                count++;
            }
            return count == 0 ? 0m : sum / count;
        }

        static bool TryRatio(string code, IReadOnlyDictionary<string, Quad> raw, out Quad quad)
        {
            quad = default;
            if (string.IsNullOrWhiteSpace(code))
                return false;
            string key = code.ToUpperInvariant();
            if (key != "BRUT_KG" && key != "EBITDA_KG")
                return false;
            string[] parts = key == "BRUT_KG"
                ? new[] { "GELIR_TOP", "TONAJ" }
                : new[] { "GIDER_TOP", "AMORTISMAN", "FINANS", "KUR_FARK", "TONAJ" };
            foreach (string part in parts)
            {
                if (!raw.ContainsKey(part))
                    return false;
            }

            if (key == "BRUT_KG")
            {
                quad = new Quad(
                    Div(Side(raw, "GELIR_TOP", true, false), Side(raw, "TONAJ", true, false)),
                    Div(Side(raw, "GELIR_TOP", true, true), Side(raw, "TONAJ", true, true)),
                    Div(Side(raw, "GELIR_TOP", false, false), Side(raw, "TONAJ", false, false)),
                    Div(Side(raw, "GELIR_TOP", false, true), Side(raw, "TONAJ", false, true)));
                return true;
            }

            quad = new Quad(
                Div(EbitdaCost(raw, true, false), Side(raw, "TONAJ", true, false)),
                Div(EbitdaCost(raw, true, true), Side(raw, "TONAJ", true, true)),
                Div(EbitdaCost(raw, false, false), Side(raw, "TONAJ", false, false)),
                Div(EbitdaCost(raw, false, true), Side(raw, "TONAJ", false, true)));
            return true;
        }

        static decimal Side(IReadOnlyDictionary<string, Quad> raw, string code, bool month, bool actual)
        {
            Quad quad = raw[code];
            if (month)
                return actual ? quad.MonthActual : quad.MonthBudget;
            return actual ? quad.PeriodActual : quad.PeriodBudget;
        }

        static decimal EbitdaCost(IReadOnlyDictionary<string, Quad> raw, bool month, bool actual)
        {
            return Side(raw, "GIDER_TOP", month, actual)
                - Side(raw, "AMORTISMAN", month, actual)
                - Side(raw, "FINANS", month, actual)
                - Side(raw, "KUR_FARK", month, actual);
        }

        static decimal Div(decimal left, decimal right) => right == 0m ? 0m : left / right;

        static Line Paint(BudgetReportResultRow row, Quad quad, string shape, bool rateOnCurrent)
        {
            bool header = string.Equals(row.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase);
            bool monthShown = !header && (quad.MonthBudget != 0m || quad.MonthActual != 0m);
            bool periodShown = !header && (quad.PeriodBudget != 0m || quad.PeriodActual != 0m);
            decimal monthGap = quad.MonthActual - quad.MonthBudget;
            decimal periodGap = quad.PeriodActual - quad.PeriodBudget;
            decimal monthBase = rateOnCurrent ? quad.MonthActual : quad.MonthBudget;
            decimal periodBase = rateOnCurrent ? quad.PeriodActual : quad.PeriodBudget;
            string look = LookOf(row);
            string label = string.IsNullOrWhiteSpace(row.Label) ? row.LineCode : row.Label;
            if (IsBreakdown(row.LineCode))
                label = "    " + label;
            string detail = "";
            if (shape == ShapeCost)
                detail = row.CostCenter ?? "";
            else if (shape == ShapeAccount)
                detail = row.Account ?? "";
            return new Line
            {
                GroupCode = row.MainGroupCode ?? "",
                DetailCode = detail,
                Label = label,
                Look = look,
                Fill = FillOf(look),
                Bold = header || BoldKind(row),
                Kind = row.ValueKind,
                MonthBudget = Text(quad.MonthBudget, row.ValueKind, monthShown),
                MonthActual = Text(quad.MonthActual, row.ValueKind, monthShown),
                MonthVariance = Text(monthGap, row.ValueKind, monthShown),
                MonthRate = RateOf(monthGap, monthBase, monthShown),
                PeriodBudget = Text(quad.PeriodBudget, row.ValueKind, periodShown),
                PeriodActual = Text(quad.PeriodActual, row.ValueKind, periodShown),
                PeriodVariance = Text(periodGap, row.ValueKind, periodShown),
                PeriodRate = RateOf(periodGap, periodBase, periodShown),
                MonthBudgetValue = monthShown ? quad.MonthBudget : (decimal?)null,
                MonthActualValue = monthShown ? quad.MonthActual : (decimal?)null,
                MonthVarianceValue = monthShown ? monthGap : (decimal?)null,
                MonthRateValue = RatioOf(monthGap, monthBase, monthShown),
                PeriodBudgetValue = periodShown ? quad.PeriodBudget : (decimal?)null,
                PeriodActualValue = periodShown ? quad.PeriodActual : (decimal?)null,
                PeriodVarianceValue = periodShown ? periodGap : (decimal?)null,
                PeriodRateValue = RatioOf(periodGap, periodBase, periodShown),
                MonthBudgetDown = monthShown && quad.MonthBudget < 0m,
                MonthActualDown = monthShown && quad.MonthActual < 0m,
                MonthVarianceDown = monthShown && monthGap < 0m,
                MonthRateDown = monthShown && monthBase != 0m && monthGap / monthBase < 0m,
                PeriodBudgetDown = periodShown && quad.PeriodBudget < 0m,
                PeriodActualDown = periodShown && quad.PeriodActual < 0m,
                PeriodVarianceDown = periodShown && periodGap < 0m,
                PeriodRateDown = periodShown && periodBase != 0m && periodGap / periodBase < 0m
            };
        }

        static bool IsBreakdown(string lineCode)
        {
            if (string.IsNullOrEmpty(lineCode))
                return false;
            if (lineCode.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("D:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("IADE:", StringComparison.OrdinalIgnoreCase))
                return true;
            return lineCode.StartsWith("I:", StringComparison.OrdinalIgnoreCase)
                && !lineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                && !lineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase);
        }

        static bool BoldKind(BudgetReportResultRow row)
        {
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Total, StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(row.Section, BudgetReportSections.Sonuc, StringComparison.OrdinalIgnoreCase))
                return true;
            string kind = row.ValueKind ?? string.Empty;
            return string.Equals(kind, BudgetReportValueKinds.PerKg, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.Rate, StringComparison.OrdinalIgnoreCase);
        }

        static string LookOf(BudgetReportResultRow row)
        {
            switch ((row.LineCode ?? string.Empty).ToUpperInvariant())
            {
                case "GELIR_HDR":
                case "GELIR_TOP":
                    return "Gelir";
                case "GIDER_HDR":
                    return "GiderBaslik";
                case "GIDER_TOP":
                    return "GiderToplam";
                case "KAR":
                    return "Kar";
                case "KAR_AMORT":
                    return "KarAmort";
                case "EBITDA":
                    return "Ebitda";
                case "BRUT_KG":
                case "EBITDA_KG":
                    return "Kg";
                case "TONAJ":
                    return "Tonaj";
            }

            if (string.Equals(row.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase))
                return "Baslik";
            if (string.Equals(row.LineKind, BudgetReportLineKinds.Total, StringComparison.OrdinalIgnoreCase))
                return "Toplam";
            if (string.Equals(row.ValueKind, BudgetReportValueKinds.PerKg, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ValueKind, BudgetReportValueKinds.Rate, StringComparison.OrdinalIgnoreCase))
                return "Kg";
            if (string.Equals(row.Section, BudgetReportSections.Sonuc, StringComparison.OrdinalIgnoreCase))
                return "Kar";
            string code = row.LineCode ?? "";
            if (code.StartsWith("C:", StringComparison.OrdinalIgnoreCase))
                return "Masraf";
            if (code.StartsWith("D:", StringComparison.OrdinalIgnoreCase))
                return "Hesap";
            if (IsGroupLine(code))
                return string.Equals(row.Section, BudgetReportSections.Gider, StringComparison.OrdinalIgnoreCase)
                    ? "GrupGider"
                    : "GrupGelir";
            if (string.Equals(row.Section, BudgetReportSections.Gider, StringComparison.OrdinalIgnoreCase))
                return "Gider";
            return "GelirSatir";
        }

        static bool IsGroupLine(string lineCode)
        {
            return lineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase);
        }

        static string FillOf(string look)
        {
            switch (look)
            {
                case "Gelir": return "#FDBA74";
                case "GiderBaslik": return "#F9A8D4";
                case "GiderToplam": return "#4ADE80";
                case "Kar": return "#86EFAC";
                case "KarAmort": return "#BBF7D0";
                case "Ebitda": return "#7DD3FC";
                case "Kg": return "#FBCFE8";
                case "Baslik": return "#FDE047";
                case "Toplam": return "#93C5FD";
                case "GelirSatir": return "#E8F4FC";
                case "GrupGelir": return "#BFDBFE";
                case "GrupGider": return "#FDE68A";
                case "Masraf": return "#E0E7FF";
                case "Hesap": return "#F3E8FF";
                default: return "#FFFFFF";
            }
        }

        static string Text(decimal value, string format, bool show)
        {
            if (!show)
                return string.Empty;
            string spec = "N2";
            if (string.Equals(format, BudgetReportValueKinds.Quantity, StringComparison.OrdinalIgnoreCase))
                spec = "N0";
            else if (string.Equals(format, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase)
                || string.Equals(format, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase))
                spec = "N3";
            return value.ToString(spec, Tr);
        }

        static string RateOf(decimal gap, decimal basis, bool show)
        {
            if (!show)
                return string.Empty;
            if (basis == 0m)
                return "—";
            return (gap / basis).ToString("P1", Tr);
        }

        static decimal? RatioOf(decimal gap, decimal basis, bool show)
        {
            if (!show || basis == 0m)
                return null;
            return gap / basis;
        }

        readonly struct Quad
        {
            public readonly decimal MonthBudget;
            public readonly decimal MonthActual;
            public readonly decimal PeriodBudget;
            public readonly decimal PeriodActual;

            public Quad(decimal monthBudget, decimal monthActual, decimal periodBudget, decimal periodActual)
            {
                MonthBudget = monthBudget;
                MonthActual = monthActual;
                PeriodBudget = periodBudget;
                PeriodActual = periodActual;
            }
        }
    }
}
