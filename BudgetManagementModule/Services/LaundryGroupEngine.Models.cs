using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Laundry Grup. Üç parçayı ayrı okur, aynı grup kodunda birleştirir.
    /// Seçenekler okunmuş satırı yeniden okumaz. Rapor kutusu yeniden okur.
    /// </summary>

    public static partial class LaundryGroupEngine
    {
        public sealed class Part
        {
            public string AccountFrom;
            public string AccountTo;
            public string[] Projects;
            public string Header;
            public string Foot;
        }

        public static readonly Part[] Parts =
        {
            new Part { AccountFrom = "770", AccountTo = "780", Projects = new[] { "6100", "6900" }, Header = "ANT-YÖNETİM BÜTÇE", Foot = "ANT-YÖNETİM" },
            new Part { AccountFrom = "740", AccountTo = "750", Projects = new[] { "6200", "6300", "6400", "6500", "6600" }, Header = "ANT-HİZMET 740 BÜTÇE", Foot = "ANT-HİZMET MALİYET TOPLAMI" },
            new Part { AccountFrom = "760", AccountTo = "770", Projects = new[] { "6700" }, Header = "ANT-SATIŞ BÜTÇE", Foot = "ANT-SATIŞ" }
        };

        public static readonly string[] ProjectOrder =
        {
            "6100", "6200", "6300", "6400", "6500", "6600", "6700", "6900"
        };

        public sealed class Line
        {
            public string ProjectCode = string.Empty;
            public string GroupCode = string.Empty;
            public string GroupName = string.Empty;
            public string CostCode = string.Empty;
            public string CostName = string.Empty;
            public string AccountCode = string.Empty;
            public string AccountName = string.Empty;
            public readonly decimal[] Budget = new decimal[13];
            public readonly decimal[] Actual = new decimal[13];
        }

        public sealed class Slot
        {
            public string Code = string.Empty;
            public string Name = string.Empty;
            public int Order = int.MaxValue;
        }

        public sealed class DataSet
        {
            public bool PlaceShape;
            public List<Line> Lines = new List<Line>();
            public List<Line> Income = new List<Line>();
            public List<Line> ExpenseGroups = new List<Line>();
            public List<Slot> IncomeSlots = new List<Slot>();
            public List<Slot> ExpenseSlots = new List<Slot>();
            public List<Slot> MainGroups = new List<Slot>();
            public List<Line> Places = new List<Line>();
            public Dictionary<string, string> ProjectNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public sealed class Options
        {
            public bool Beside = true;
            public bool HideZeroBudget;
            public bool HideZeroActual;
            public bool HideIdle;
            public bool OmitAccount = true;
            public string Period = "Yıllık";
            public readonly bool[] MonthOn = new bool[13];
        }

        public sealed class Sheet
        {
            public string Key { get; set; } = string.Empty;
            public string Header { get; set; } = string.Empty;
            public string ToolTip { get; set; } = string.Empty;
            public DataTable Body { get; set; }
            public DataTable Foot { get; set; }
        }
    }
}
