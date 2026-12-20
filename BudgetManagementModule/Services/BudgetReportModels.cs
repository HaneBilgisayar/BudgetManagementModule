using System.Collections.Generic;

namespace BudgetManagementModule.Services
{
    public sealed class BudgetReportRunOptions
    {
        public int CompanyId { get; set; }
        public int Year { get; set; }
        public string ReportCode { get; set; }
        public bool? ShowAccount { get; set; }
        public bool? ShowCostCenter { get; set; }
        public bool? GroupByReportCard { get; set; }

        /// <summary>Yanlışsa aynı şirket ve yıl için bellekteki tanım ve fiş kümesi kullanılır.</summary>
        public bool Reload { get; set; } = true;

        /// <summary>Aynı rapor tanımı güncel fiili kaynakla da çalışır; sonuç satırına aylık fiili yazılır.</summary>
        public bool IncludeActual { get; set; }
    }

    public sealed class BudgetReportResultRow
    {
        public string Marker { get; set; }
        /// <summary>Izgaradaki sıra. Tanım işareti (MasrafYeri, Gelir, Hizmet) burada durmaz.</summary>
        public int Sira { get; set; }
        public string LineCode { get; set; }
        public string Label { get; set; }
        public string Account { get; set; }
        public string CostCenter { get; set; }
        public string MainGroupCode { get; set; }
        public string MainGroupName { get; set; }
        public string Section { get; set; }
        public bool IncludeInTotal { get; set; }
        public string ValueKind { get; set; }
        public string YearRule { get; set; }
        public string Formula { get; set; }
        public string LineKind { get; set; }
        public string ExpandMode { get; set; }
        public decimal[] Months { get; } = new decimal[13]; // 1..12
        public decimal[] ActualMonths { get; } = new decimal[13];
        public decimal YearValue { get; set; }
        public decimal ActualYear { get; set; }
        public decimal? SharePct { get; set; }
        /// <summary>Satır Renklendirme anahtarı. Boşsa satır boyanmaz.</summary>
        public string Tone { get; set; }
    }

    public sealed class BudgetReportRunResult
    {
        public string Error { get; set; }
        public List<BudgetReportResultRow> Rows { get; } = new List<BudgetReportResultRow>();
        public bool ShowAccount { get; set; }
        public bool ShowCostCenter { get; set; }
        public bool GroupByReportCard { get; set; }
    }
}
