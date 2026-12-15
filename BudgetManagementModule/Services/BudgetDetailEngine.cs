using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe Detay Raporu. Üç şekil aynı satır iskeletini kullanır.
    /// GDTOP ve GÇTOP, parametredeki toplam formüllerinden gelir.
    /// Kullanımdaki her GL, GD ve GÇ kartı satırdır. İşlem yoksa tutar sıfır yazılır.
    /// GL ve GD yalnız 6 ile başlayan hesaplardan gelir. GÇ yalnız 7 ile başlayan hesaplardan gelir.
    /// Fiili GÇ ve GD, borç eksi alacaktır. Eksi net eksi yazılır. Mutlak değer alınmaz.
    /// 6800 Yemekhane şirket toplamına girmez. Seçili proje sekmesi kendi satırını okur.
    /// E Bitda Kg, (GÇTOP − GÇ32 − GÇ33) / Aylık Yıkama KG. Finansman GÇ33, kur farkı GÇ34'tür.
    /// </summary>
    public static partial class BudgetDetailEngine
    {
        public const string ShapeGroup = "Bütçe Ana Grup";
        public const string ShapeCost = "Masraf Merkezi";
        public const string ShapeAccount = "Muhasebe Hesap";
        public const string ViewActual = "Fiili";
        public const string ViewBudget = "Bütçe";
        public const string ViewBoth = "Bütçe-Fiili";

        static readonly string[] MonthNames =
        {
            "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };
        static readonly string[] GdInTotal =
        {
            BudgetManagementConsts.GroupGd01,
            BudgetManagementConsts.GroupGd02,
            BudgetManagementConsts.GroupGd03,
            BudgetManagementConsts.GroupGd09
        };

        public sealed class Options
        {
            public string Shape = ShapeGroup;
            public string ValueMode = ViewActual;
            public string Period = "Aylık";
            public bool HideZero = true;
            public bool[] Months;

            public Options()
            {
                Months = new bool[13];
                for (int month = 1; month <= 12; month++)
                    Months[month] = true;
            }
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public double Width;
            public bool Amount;
            public bool Sapma;
            public bool Frozen;
        }

        public sealed class CalcRow
        {
            public int No;
            public string Code;
            public string Label;
            public string Text;
        }

        public sealed class Page
        {
            public DataTable Grid;
            public List<Column> Columns = new List<Column>();
            public List<CalcRow> Calculation = new List<CalcRow>();
            public string Status = "";
        }

        public sealed class Book
        {
            public int Year;
            public bool ActualReady;
            public decimal[] TonajBudget = new decimal[13];
            public decimal[] TonajActual = new decimal[13];
            public decimal[] KurBudget = new decimal[13];
            public decimal[] KurActual = new decimal[13];
            internal List<Card> Cards = new List<Card>();
            internal List<Fact> Income = new List<Fact>();
            internal List<Fact> Expense = new List<Fact>();
            internal List<Fact> Contra = new List<Fact>();
            internal Dictionary<string, decimal[]> GdBudget = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            internal Dictionary<string, decimal[]> GdActual = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            internal Dictionary<string, string> GdName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            internal bool ProjectsKnown;
            internal List<string> ProjectCodes = new List<string>();
            internal Dictionary<string, List<Fact>> ExpenseByProject = new Dictionary<string, List<Fact>>(StringComparer.OrdinalIgnoreCase);
        }

        internal sealed class Card
        {
            public string Code;
            public string Name;
            public int ExpenseOrder;
        }

        internal sealed class Fact
        {
            public string Group = "";
            public string GroupName = "";
            public string Account = "";
            public string AccountName = "";
            public string Cost = "";
            public string CostName = "";
            public int Order = int.MaxValue;
            public decimal[] Budget = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        sealed class Line
        {
            public string LineCode = "";
            public string Marker = "";
            public string Code = "";
            public string Label = "";
            public string Account = "";
            public string Kind = "";
            public string Format = "Money";
            public bool Skeleton;
            public decimal[] Budget = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }
    }
}
