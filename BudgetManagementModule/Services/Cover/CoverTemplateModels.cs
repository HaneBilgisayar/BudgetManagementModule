using System;
using System.Collections.Generic;
using System.Linq;

namespace BudgetManagementModule.Services
{
    public static class CoverReportCodes
    {
        public const string Icmal = "ICMAL";
        public const string Kapak = "KAPAK";
    }

    public static class CoverSections
    {
        public const string Ust = "Ust";
        public const string Gelir = "Gelir";
        public const string Gider = "Gider";
        public const string Alt = "Alt";
    }

    public static class CoverFormats
    {
        public const string Money = "Money";
        public const string Qty = "Qty";
        public const string Rate = "Rate";
        public const string PerKg = "PerKg";
        public const string Fx = "Fx";
    }

    public static class CoverSourceKinds
    {
        public const string None = "None";
        public const string GroupList = "GroupList";
        public const string Tonaj = "Tonaj";
        public const string Kur = "Kur";
        public const string SalesAmount = "SalesAmount";
        public const string Formula = "Formula";
        /// <summary>Kapak İcmal hizmet satırı: ANT-HİZMET 740 aylık toplamı (6800 dahil değil).</summary>
        public const string AntService = "AntService";
    }

    public static class CoverBudgetSides
    {
        public const string RevenueBudgetComparesi = "RevenueBudgetComparesi";
        public const string ExpenseBudgetReviewsi = "ExpenseBudgetReviewsi";
        public const string HerIkisi = "HerIkisi";
        public const string Yok = "Yok";
    }

    public static class CoverRoles
    {
        public const string Yok = "Yok";
        public const string DigerFaaliyet = "DigerFaaliyet";
        public const string Iade = "Iade";
        public const string Iskonto = "Iskonto";
        public const string Amortisman = "Amortisman";
        public const string Finansman = "Finansman";
    }

    public static class CoverYearRules
    {
        public const string Sum = "Sum";
        public const string AverageNonZero = "AverageNonZero";
        public const string Formula = "Formula";
    }

    public static class CoverTemplateKinds
    {
        public const string Header = "Header";
        public const string Detail = "Detail";
        public const string Accent = "Accent";
        public const string Total = "Total";
        public const string Ratio = "Ratio";
        public const string Result = "Result";
        public const string Meta = "Meta";
    }

    public sealed class CoverTemplateLine
    {
        public int RecId;
        public int CompanyId;
        public string ReportCode = string.Empty;
        public string LineCode = string.Empty;
        public string Label = string.Empty;
        public int SortOrder;
        public string Section = CoverSections.Ust;
        public string Kind = CoverTemplateKinds.Detail;
        public string Format = CoverFormats.Money;
        public string SourceKind = CoverSourceKinds.None;
        public string GroupCodes = string.Empty;
        public string BudgetSide = CoverBudgetSides.Yok;
        public string Role = CoverRoles.Yok;
        public string Formula = string.Empty;
        public string YearFormula = string.Empty;
        public string YearRule = CoverYearRules.Sum;
        public bool InUse = true;

        public IEnumerable<string> ParsedGroupCodes()
        {
            return (GroupCodes ?? string.Empty)
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.Trim())
                .Where(c => c.Length > 0);
        }
    }

    public sealed class CoverBuildResult
    {
        public List<CoverLine> Lines = new List<CoverLine>();
        public List<CoverLine> Unmapped = new List<CoverLine>();
        public string StatusNote = string.Empty;
        public string Error = string.Empty;
    }
}
