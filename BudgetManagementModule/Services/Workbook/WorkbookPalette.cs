using System.Collections.Generic;
using BudgetManagementModule.Services;

namespace BudgetManagementModule.Services.Workbook
{
    public enum WorkbookTheme
    {
        Cover,
        Variance,
        Place,
        MainGroup,
        Tonaj,
        Compare
    }

    public sealed class RowLook
    {
        public RowLook(string back, string fore = null, string weight = null, bool italic = false)
        {
            Back = back;
            Fore = fore;
            Weight = weight;
            Italic = italic;
        }

        public string Back { get; }
        public string Fore { get; }
        /// <summary>"SemiBold", "Bold" veya boş.</summary>
        public string Weight { get; }
        public bool Italic { get; }
        public bool IsBold => Weight == "Bold" || Weight == "SemiBold";
    }

    /// <summary>Sayfa temalarına göre satır tipi ve ton renkleri (ekran, Excel ve önizleme ortak).</summary>
    public static class WorkbookPalette
    {
        public const string Grid = "#CBD5E1";
        public const string CoverGrid = "#FDBA74";

        static readonly Dictionary<string, RowLook> CoverKinds = new Dictionary<string, RowLook>
        {
            { WorkbookKinds.Detail, new RowLook("#FFF7ED") },
            { WorkbookKinds.Meta, new RowLook("#FED7AA", null, "SemiBold") },
            { WorkbookKinds.Header, new RowLook("#1D4ED8", "#FFFFFF", "Bold") },
            { WorkbookKinds.Total, new RowLook("#93C5FD", null, "Bold") },
            { WorkbookKinds.Ratio, new RowLook("#FEF08A", null, "SemiBold") },
            { WorkbookKinds.Reel, new RowLook("#ECFDF5", null, null, true) }
        };

        static readonly Dictionary<string, RowLook> VarianceKinds = new Dictionary<string, RowLook>
        {
            { WorkbookKinds.Total, new RowLook("#DBEAFE", null, "Bold") },
            { WorkbookKinds.Reel, new RowLook("#ECFDF5", null, null, true) }
        };

        static readonly Dictionary<string, RowLook> VarianceTones = new Dictionary<string, RowLook>
        {
            { WorkbookTones.Over, new RowLook("#FECACA") },
            { WorkbookTones.Under, new RowLook("#BBF7D0") },
            { WorkbookTones.Unbudgeted, new RowLook("#FDE68A") },
            { WorkbookTones.Zero, new RowLook("#E2E8F0") }
        };

        static readonly Dictionary<string, RowLook> PlaceKinds = new Dictionary<string, RowLook>
        {
            { WorkbookKinds.Reel, new RowLook("#ECFDF5", null, null, true) },
            { WorkbookKinds.Group, new RowLook("#E8EEF4", "#0F172A", "Bold") },
            { WorkbookKinds.GroupTotal, new RowLook("#DBEAFE", null, "Bold") },
            { WorkbookKinds.Place, new RowLook("#1E3A5F", "#FFFFFF", "Bold") },
            { WorkbookKinds.Grand, new RowLook("#0F2744", "#FFFFFF", "Bold") }
        };

        static readonly Dictionary<string, RowLook> MainGroupKinds = new Dictionary<string, RowLook>
        {
            { WorkbookKinds.Group, new RowLook("#E8EEF4", null, "Bold") },
            { WorkbookKinds.Total, new RowLook("#DBEAFE", null, "Bold") },
            { WorkbookKinds.Reel, new RowLook("#ECFDF5", null, null, true) }
        };

        static readonly Dictionary<string, RowLook> TonajKinds = new Dictionary<string, RowLook>
        {
            { WorkbookKinds.Section, new RowLook("#9A3412", "#FFFFFF", "Bold") },
            { WorkbookKinds.Total, new RowLook("#BFDBFE", null, "Bold") },
            { WorkbookKinds.Reel, new RowLook("#ECFDF5") }
        };

        static readonly Dictionary<string, RowLook> TonajTones = new Dictionary<string, RowLook>
        {
            { WorkbookTones.OnlyActual, new RowLook("#FFEDD5") },
            { WorkbookTones.OnlyBudget, new RowLook("#E0E7FF") }
        };

        static readonly Dictionary<string, RowLook> Empty = new Dictionary<string, RowLook>();

        public static IReadOnlyDictionary<string, RowLook> Kinds(WorkbookTheme theme)
        {
            switch (theme)
            {
                case WorkbookTheme.Cover:
                    return CoverKinds;
                case WorkbookTheme.Variance:
                    return VarianceKinds;
                case WorkbookTheme.Place:
                    return PlaceKinds;
                case WorkbookTheme.MainGroup:
                    return MainGroupKinds;
                case WorkbookTheme.Tonaj:
                    return TonajKinds;
                default:
                    return Empty;
            }
        }

        public static IReadOnlyDictionary<string, RowLook> Tones(WorkbookTheme theme)
        {
            switch (theme)
            {
                case WorkbookTheme.Variance:
                    return VarianceTones;
                case WorkbookTheme.Tonaj:
                    return TonajTones;
                default:
                    return Empty;
            }
        }

        /// <summary>Satırın görünümü: tip rengi varsa o, yoksa ton rengi; ikisi de yoksa null.</summary>
        public static RowLook Look(WorkbookTheme theme, string kind, string tone)
        {
            RowLook variance = VarianceLook(tone);
            if (variance != null)
                return variance;
            ReportSectionPaint.Section section = ReportSectionPaint.Color(tone, BudgetManagementModule.Common.BudgetDb.CompanyId);
            if (section != null)
                return new RowLook(section.Back, section.Fore, section.Bold ? "Bold" : null);
            if (!string.IsNullOrEmpty(tone) && Tones(theme).TryGetValue(tone, out RowLook look))
                return look;
            if (!string.IsNullOrEmpty(kind) && Kinds(theme).TryGetValue(kind, out look))
                return look;
            return null;
        }

        static RowLook VarianceLook(string tone)
        {
            if (tone == WorkbookTones.Over)
                return new RowLook("#FECACA");
            if (tone == WorkbookTones.Under)
                return new RowLook("#BBF7D0");
            if (tone == WorkbookTones.Unbudgeted)
                return new RowLook("#FDE68A");
            if (tone == WorkbookTones.Zero)
                return new RowLook("#E2E8F0");
            return null;
        }

        /// <summary>Kolon başlığı zemini: tüm temalarda koyu lacivert (#0F2744).</summary>
        public static string HeaderBack(WorkbookTheme theme)
        {
            return "#0F2744";
        }

        /// <summary>Kolon başlığı yazısı: tüm temalarda beyaz.</summary>
        public static string HeaderFore(WorkbookTheme theme)
        {
            return "#FFFFFF";
        }

        /// <summary>Kapak önizleme zemini: tip ve kolonun bütçe/fiili oluşuna göre. Detail satırları şeritli boyanır.</summary>
        public static string CoverPrintBack(string kind, bool actualColumn, bool stripe)
        {
            switch (kind)
            {
                case WorkbookKinds.Header:
                    return actualColumn ? "#D3E6DC" : "#D6E4F2";
                case WorkbookKinds.Total:
                    return actualColumn ? "#C6DED4" : "#C9D8EC";
                case WorkbookKinds.Meta:
                    return actualColumn ? "#E4ECD8" : "#F4E6CE";
                case WorkbookKinds.Ratio:
                    return actualColumn ? "#E6EFD4" : "#F6F0CC";
                case WorkbookKinds.Reel:
                    return actualColumn ? "#D4E8DE" : "#E3F0E8";
                default:
                    if (stripe)
                        return actualColumn ? "#EAF3EE" : "#F5F8FB";
                    return actualColumn ? "#F2F7F4" : "#FFFFFF";
            }
        }

        public static bool CoverPrintBold(string kind)
        {
            return kind == WorkbookKinds.Header || kind == WorkbookKinds.Total || kind == WorkbookKinds.Meta;
        }
    }
}
