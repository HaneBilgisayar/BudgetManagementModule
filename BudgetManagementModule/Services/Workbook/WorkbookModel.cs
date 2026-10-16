using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services.Workbook
{
    public enum WorkbookSpan
    {
        Yearly = 0,
        Monthly = 1,
        Seasonal = 2
    }

    /// <summary>Veri gösterim şekli. Satır: fiili bütçe satırının altında ayrı satır. Sütun: fiili aynı satırda yan kolonda.</summary>
    public enum WorkbookLayout
    {
        Row = 0,
        Column = 1
    }

    [Flags]
    public enum WorkbookFeatures
    {
        None = 0,
        ActualButton = 1,
        Layout = 2,
        RowFilters = 4,
        BalanceFilter = 8,
        AccountMenu = 16,
        ExpenseEntry = 32,
        IncomeEntry = 64,
        AccountToggles = 128,
        Measures = 256,
        CompareType = 512,
        Editable = 1024
    }

    /// <summary>Satır tipleri. Kapak: Meta, Header, Detail, Total, Ratio, Reel. Diğer sayfalar ayrıca Group, GroupTotal, Place, Grand, Section kullanır.</summary>
    public static class WorkbookKinds
    {
        public const string Detail = "Detail";
        public const string Meta = "Meta";
        public const string Header = "Header";
        public const string Total = "Total";
        public const string Ratio = "Ratio";
        public const string Reel = "Reel";
        public const string Group = "Group";
        public const string GroupTotal = "GroupTotal";
        public const string Place = "Place";
        public const string Grand = "Grand";
        public const string Section = "Section";
    }

    /// <summary>Bütçe ile fiili karşılaştırma tonu (satır zemini).</summary>
    public static class WorkbookTones
    {
        public const string Over = "Over";
        public const string Under = "Under";
        public const string Unbudgeted = "Unbudgeted";
        public const string Zero = "Zero";
        public const string OnlyBudget = "OnlyBudget";
        public const string OnlyActual = "OnlyActual";

        public static string Of(decimal budget, decimal actual)
        {
            if (budget == 0m && actual == 0m)
                return Zero;
            if (budget == 0m)
                return Unbudgeted;
            if (actual > budget)
                return Over;
            if (actual < budget)
                return Under;
            return string.Empty;
        }
    }

    /// <summary>Sayı biçimleri (tr-TR). Money N0 ₺, Money2/PerKg N2 ₺, Rate N2, Fx/Ton N3, Qty N0, Price N4 ₺, Rate4 N4, P1/P2 yüzde.</summary>
    public static class WorkbookFormats
    {
        public const string Money = "Money";
        public const string Money2 = "Money2";
        public const string PerKg = "PerKg";
        public const string Rate = "Rate";
        public const string Fx = "Fx";
        public const string Qty = "Qty";
        public const string Ton = "Ton";
        public const string Price = "Price";
        public const string Rate4 = "Rate4";
        public const string P1 = "P1";
        public const string P2 = "P2";

        public const string Dash = "—";

        public static string Text(decimal value, string format)
        {
            CultureInfo tr = BudgetManagementConsts.Turkish;
            switch (format)
            {
                case Money:
                    return value.ToString("N0", tr) + " ₺";
                case Money2:
                case PerKg:
                    return value.ToString("N2", tr) + " ₺";
                case Rate:
                    return value.ToString("N2", tr);
                case Fx:
                case Ton:
                    return value.ToString("N3", tr);
                case Qty:
                    return value.ToString("N0", tr);
                case Price:
                    return value.ToString("N4", tr) + " ₺";
                case Rate4:
                    return value.ToString("N4", tr);
                case P1:
                    return value.ToString("P1", tr);
                case P2:
                    return value.ToString("P2", tr);
                default:
                    return value.ToString("N2", tr);
            }
        }

        public static string Excel(string format)
        {
            switch (format)
            {
                case Money:
                    return "#,##0 \"₺\"";
                case Money2:
                case PerKg:
                    return "#,##0.00 \"₺\"";
                case Rate:
                    return "#,##0.00";
                case Fx:
                case Ton:
                    return "#,##0.000";
                case Qty:
                    return "#,##0";
                case Price:
                    return "#,##0.0000 \"₺\"";
                case Rate4:
                    return "#,##0.0000";
                case P1:
                    return "0.0%";
                case P2:
                    return "0.00%";
                default:
                    return "#,##0.00";
            }
        }
    }

    /// <summary>Bir sekmenin kendi seçenekleri: dönem, gösterim, filtreler, alt sekme ve sayfaya özel aç-kapa değerleri.</summary>
    public sealed class WorkbookState
    {
        public WorkbookSpan Span;
        public WorkbookLayout Layout = WorkbookLayout.Column;
        public bool[] Months = WorkbookMath.AllMonths();
        public bool HideIdle = true;
        public bool HideZeroBudget;
        public bool HideZeroActual;
        public bool HideZeroBalance;
        public string SubTab;
        public bool ActualLoaded;
        public bool ShowMainGroup = true;
        public bool ShowCostCenter = true;
        public bool ShowAmount = true;
        public bool ShowQuantity = true;
        public bool ShowPrice = true;
        public int CompareType = BudgetManagementConsts.GLAccountBudgetType;
        public readonly HashSet<string> Collapsed = new HashSet<string>(StringComparer.Ordinal);

        public bool Beside => Layout == WorkbookLayout.Column;

        public bool HasMonthColumns => Span != WorkbookSpan.Yearly;

        /// <summary>Toplama giren aylar. Dönemselde Ocak'tan işaretli son aya kadar. İşaret yoksa boş. Yıllık ve aylıkta 1-12.</summary>
        public bool[] UsedMonths
        {
            get
            {
                if (Span != WorkbookSpan.Seasonal)
                    return WorkbookMath.AllMonths();
                int last = 0;
                for (int m = 1; m <= 12; m++)
                    if (Months[m])
                        last = m;
                bool[] window = new bool[13];
                for (int m = 1; m <= last; m++)
                    window[m] = true;
                return window;
            }
        }

        public bool NoMonthSelected => Span == WorkbookSpan.Seasonal && !Months.Skip(1).Any(m => m);

        /// <summary>Ekranda kolonu olan aylar. Dönemselde yalnız işaretliler. Yıllıkta kolon yok. Aylıkta 1-12.</summary>
        public IEnumerable<int> ColumnMonths
        {
            get
            {
                if (Span == WorkbookSpan.Yearly)
                    return Enumerable.Empty<int>();
                if (Span == WorkbookSpan.Seasonal)
                    return Enumerable.Range(1, 12).Where(m => Months[m]);
                return Enumerable.Range(1, 12);
            }
        }

        /// <summary>Ortak satır süzgeci: hareketsiz, bütçe 0 ve fiili 0 koşulları birlikte aranır.</summary>
        public bool Keep(decimal budget, decimal actual)
        {
            if ((HideIdle || HideZeroBalance) && budget == 0m && actual == 0m)
                return false;
            if (HideZeroBudget && budget == 0m)
                return false;
            if (HideZeroActual && actual == 0m)
                return false;
            return true;
        }
    }

    /// <summary>Sayfa kurulumunun girdisi. Cache yıl/şirket değişene veya Yenile'ye kadar veritabanı okumalarını saklar.</summary>
    public sealed class WorkbookContext
    {
        public int CompanyId;
        public int Year;
        public WorkbookState State;
        public Dictionary<string, object> Cache = new Dictionary<string, object>(StringComparer.Ordinal);

        public T Cached<T>(string key, Func<T> load) where T : class
        {
            if (Cache.TryGetValue(key, out object value) && value is T typed)
                return typed;
            T loaded = load();
            Cache[key] = loaded;
            return loaded;
        }
    }

    public sealed class WorkbookColumn
    {
        public string Field;
        public string Caption;
        public bool IsNumber;
        /// <summary>Boşsa satırın Format değeri kullanılır.</summary>
        public string Format;
        public double Width = 100;
        public bool Fixed;
        public bool Editable;
        public bool IsActual;
        public bool Bold;
        public string HeaderBack;
        public string HeaderFore;
        public string CellBack;
        /// <summary>Hücre boşken gösterilen metin (ör. bütçe 0 iken sapma için "—").</summary>
        public string NullText = string.Empty;
    }

    public sealed class WorkbookSubTab
    {
        public WorkbookSubTab(string key, string title)
        {
            Key = key;
            Title = title;
        }

        public string Key { get; }
        public string Title { get; }

        public override string ToString()
        {
            return Title;
        }
    }

    /// <summary>Gelir sekmesi dip şeridi satırı.</summary>
    public sealed class WorkbookFooterLine
    {
        public string Label { get; set; }
        public decimal Budget { get; set; }
        public decimal Actual { get; set; }
        public string Back { get; set; }
        public bool IsBold { get; set; }

        public string BudgetText => WorkbookFormats.Text(Budget, WorkbookFormats.Money2);
        public string ActualText => WorkbookFormats.Text(Actual, WorkbookFormats.Money2);
        public string DiffText => WorkbookFormats.Text(Actual - Budget, WorkbookFormats.Money2);
        public string RateText => Budget == 0m ? WorkbookFormats.Dash : WorkbookFormats.Text((Actual - Budget) / Budget, WorkbookFormats.P1);
        public string Weight => IsBold ? "Bold" : "Normal";
    }

    public sealed class WorkbookResult
    {
        public IWorkbookPage Page;
        public string Title;
        public DataTable Table;
        public List<WorkbookColumn> Columns = new List<WorkbookColumn>();
        public List<WorkbookSubTab> SubTabs = new List<WorkbookSubTab>();
        public string SubTab;
        public List<WorkbookFooterLine> Footer = new List<WorkbookFooterLine>();
        public string Note;
        public string ExcelName;
        /// <summary>Dolu ise Excel'e bu sayfalar ayrı ayrı yazılır (ör. her gider yeri bir sayfa).</summary>
        public List<WorkbookResult> ExcelSheets;
        public bool ExcelSkipReel;
    }

    /// <summary>Sonuç tablosunu ve kolon tanımlarını birlikte kurar. Her tabloda Kind, Tone, Format, RowKey ve AccountId gizli kolonları bulunur.</summary>
    public sealed class WorkbookTable
    {
        public const string KindColumn = "Kind";
        public const string ToneColumn = "Tone";
        public const string FormatColumn = "Format";
        public const string KeyColumn = "RowKey";
        public const string AccountColumn = "AccountId";

        public WorkbookTable(IWorkbookPage page, string title = null)
        {
            Result = new WorkbookResult { Page = page, Title = title ?? page.Title, Table = new DataTable(page.Key) };
            Table.Columns.Add(KindColumn, typeof(string));
            Table.Columns.Add(ToneColumn, typeof(string));
            Table.Columns.Add(FormatColumn, typeof(string));
            Table.Columns.Add(KeyColumn, typeof(string));
            Table.Columns.Add(AccountColumn, typeof(int));
        }

        public WorkbookResult Result { get; }

        public DataTable Table => Result.Table;

        public WorkbookColumn Text(string field, string caption, double width, bool fixedColumn = true)
        {
            Table.Columns.Add(field, typeof(string));
            WorkbookColumn column = new WorkbookColumn { Field = field, Caption = WorkbookMath.T(caption), Width = width, Fixed = fixedColumn };
            Result.Columns.Add(column);
            return column;
        }

        public WorkbookColumn Number(string field, string caption, string format = null, double width = 105)
        {
            Table.Columns.Add(field, typeof(decimal));
            WorkbookColumn column = new WorkbookColumn { Field = field, Caption = caption, IsNumber = true, Format = format, Width = width };
            Result.Columns.Add(column);
            return column;
        }

        public DataRow Add(string kind, string format = null, string tone = null, string key = null, int accountId = 0)
        {
            DataRow row = Table.NewRow();
            row[KindColumn] = kind;
            row[FormatColumn] = format ?? string.Empty;
            row[ToneColumn] = tone ?? string.Empty;
            row[KeyColumn] = key ?? string.Empty;
            row[AccountColumn] = accountId;
            Table.Rows.Add(row);
            return row;
        }
    }

    public static class WorkbookMath
    {
        public static string T(string text)
        {
            return SLanguage.GetString(text);
        }

        public static bool[] AllMonths()
        {
            bool[] months = new bool[13];
            for (int m = 1; m <= 12; m++)
                months[m] = true;
            return months;
        }

        public static string Mm(int month)
        {
            return month.ToString("00", CultureInfo.InvariantCulture);
        }

        public static string MonthName(int month)
        {
            return T(BudgetManagementConsts.MonthName(month));
        }

        /// <summary>"Oca.26" biçiminde kısa ay başlığı.</summary>
        public static string ShortMonth(int year, int month)
        {
            string name = BudgetManagementConsts.Turkish.DateTimeFormat.AbbreviatedMonthNames[month - 1];
            return name + "." + (year % 100).ToString("00", CultureInfo.InvariantCulture);
        }

        public static decimal Sum(decimal[] months, bool[] use)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                if (use[m])
                    total += months[m];
            return total;
        }

        public static decimal Divide(decimal numerator, decimal denominator)
        {
            return denominator == 0m ? 0m : numerator / denominator;
        }

        /// <summary>Sapma = (fiili − bütçe) / bütçe; bütçe 0 ise boş (ekranda "—").</summary>
        public static object Deviation(decimal budget, decimal actual)
        {
            return budget == 0m ? (object)DBNull.Value : (actual - budget) / budget;
        }

        public static string Display(string code, string name)
        {
            code = (code ?? string.Empty).Trim();
            name = (name ?? string.Empty).Trim();
            if (code.Length == 0)
                return name;
            if (name.Length == 0)
                return code;
            return code + "  " + name;
        }

        public static void Add(decimal[] target, decimal[] source)
        {
            for (int m = 1; m <= 12; m++)
                target[m] += source[m];
        }
    }
}
