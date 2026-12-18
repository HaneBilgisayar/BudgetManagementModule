using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using Sentez.Localization;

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

    public sealed class BudgetReportMemoryReport
    {
        public string ReportCode;
        public byte ReportLevel = BudgetReportLevels.Genel;
        public string SourceReportCode;
        public bool InUse = true;
        public List<BudgetReportMemoryLine> Lines = new List<BudgetReportMemoryLine>();
    }

    public sealed class BudgetReportMemoryLine
    {
        public string LineCode;
        public string Label;
        public string Section;
        public int SortOrder;
        public string LineKind = BudgetReportLineKinds.Detail;
        public string ExpandMode = BudgetReportExpandModes.None;
        public string ValueKind = BudgetReportValueKinds.Amount;
        public string YearRule = BudgetReportYearRules.Sum;
        public string Marker;
        public string Role;
        public bool IncludeInTotal = true;
        public bool InUse = true;
        public List<BudgetReportMemorySource> Sources = new List<BudgetReportMemorySource>();
    }

    public sealed class BudgetReportMemorySource
    {
        public short Sign = 1;
        public string SourceKind;
        public short? BudgetType;
        public byte? CdType;
        public string AccountPrefix;
        public byte? AccountSide;
        public string RefLineCode;
        public string Formula;
        public List<KeyValuePair<string, string>> Members = new List<KeyValuePair<string, string>>();
    }

    public sealed class BudgetReportMemoryFact
    {
        public short BudgetType;
        public byte? CdType;
        public int Month;
        public decimal Value;
        public string ServiceCode;
        public string ServiceName;
        public string ServiceReportCardCode;
        public string ServiceReportCardName;
        public string AccountCode;
        public string AccountName;
        public string AccountGroupCode;
        public string AccountGroupName;
        public byte? AccountSide;
        public string CostCenterCode;
        public string CostCenterName;
        public string MainGroupCode;
        public string MainGroupName;
        public string CostReportCardCode;
        public string CostReportCardName;
        public string ForexCode;
    }
}
