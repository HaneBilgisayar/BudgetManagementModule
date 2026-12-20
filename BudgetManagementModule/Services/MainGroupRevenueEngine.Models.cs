using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>008 Ana grup geliri. Görünüm ve dönem fişi yeniden okumaz.</summary>

    public static partial class MainGroupRevenueEngine
    {
        public sealed class Fact
        {
            public string GroupCode;
            public string GroupName;
            public int Order = int.MaxValue;
            public string AccountCode;
            public string AccountName;
            public decimal[] Months = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        public sealed class GroupDef
        {
            public string Code;
            public string Name;
            public int Order = int.MaxValue;
        }

        public sealed class ServiceKg
        {
            public string Code;
            public string Name;
            public decimal[] Months = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        public sealed class Source
        {
            public int Year;
            public List<Fact> Facts = new List<Fact>();
            public List<GroupDef> Groups = new List<GroupDef>();
            public List<ServiceKg> Services = new List<ServiceKg>();
            public decimal[] Kur = new decimal[13];
            public decimal[] ActualKur = new decimal[13];
            public string Note = "";
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public double Width;
            public bool Frozen;
            public bool Amount;
        }

        public sealed class Line
        {
            public string Look;
            public Dictionary<string, string> Values = new Dictionary<string, string>();
        }

        public sealed class Page
        {
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
            public string Note = "";
        }
    }
}
