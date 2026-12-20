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
        public sealed class Asset
        {
            public string Code = "";
            public string Name = "";
            public DateTime? Start;
            public DateTime? End;
            public DateTime? Sold;
            public decimal Purchase;
            public string AccumulatedAccount = "";
            public string ExpenseAccount = "";
            public string ExpenseName = "";
            public string ProjectCode = "";
            public string ProjectName = "";
            public int? DepreciationYear;
            public int? Period;
            public decimal Rate;
            public decimal CurrentValue;
            public decimal PeriodAmount;
            public decimal Prior;
            public decimal Annual;
            public decimal Accumulated;
            public bool EndsIn(int year) { return End.HasValue && End.Value.Year >= 1901 && End.Value.Year == year; }
        }

        public sealed class ReportAsset
        {
            public string Code = "";
            public string Name = "";
            public decimal Rate;
            public decimal CurrentValue;
            public decimal Annual;
            public DateTime? Start;
            public DateTime? End;
            public bool EndsIn(int year) { return End.HasValue && End.Value.Year >= 1901 && End.Value.Year == year; }
        }

        public sealed class ShareLine
        {
            public string Distribution = "";
            public string Source = "";
            public string SourceName = "";
            public string StartText = "";
            public string EndText = "";
            public string Target = "";
            public string TargetName = "";
            public string CostCenter = "";
            public string Project = "";
            public string ProjectName = "";
            public decimal Rate;
        }

        public sealed class ForexLine
        {
            public string Code = "";
            public string Name = "";
            public string PurchaseDate = "";
            public decimal Purchase;
            public string EndDate = "";
            public string Kind = "";
            public decimal PurchaseRate;
            public decimal PurchaseForex;
            public decimal CurrentValue;
            public decimal TodayRate;
            public decimal TodayForex;
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public bool Amount;
            public bool Frozen;
            public double Width = 110;
        }

        public sealed class Line
        {
            public string Look = "";
            public bool Count = true;
            public Dictionary<string, string> Values = new Dictionary<string, string>();
            public Dictionary<string, decimal> Numbers = new Dictionary<string, decimal>();
            public decimal[] Amounts = new decimal[13];
        }

        public sealed class Page
        {
            public string Key = "";
            public string Title = "";
            public string Note = "";
            public bool HasFooter = true;
            public string FooterField = "Name";
            public string FooterText = "TOPLAM";
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        public sealed class Raw
        {
            public string Note = "";
            public List<Asset> Depreciation = new List<Asset>();
            public List<ReportAsset> Report = new List<ReportAsset>();
            public List<Line> Budget = new List<Line>();
            public List<ShareLine> Shares = new List<ShareLine>();
            public string ShareNote = "";
            public List<ForexLine> Forex = new List<ForexLine>();
        }

        public sealed class Result
        {
            public List<Page> Pages = new List<Page>();
            public Page Distribution = new Page();
        }

        public sealed class ReceiptLine
        {
            public string Account = "";
            public string Project = "";
            public int Month;
            public decimal Amount;
        }

    }
}
