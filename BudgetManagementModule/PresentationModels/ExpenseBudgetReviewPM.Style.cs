using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using ClosedXML.Excel;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.SystemServices;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gider bütçesi. Dört alt rapor aynı okumayı kullanır.</summary>

    public sealed partial class ExpenseBudgetReviewPM : BudgetPMBase
    {
        static Style RowStyle()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" ");
            sb.Append("xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" ");
            sb.Append("xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" ");
            sb.Append("TargetType=\"{x:Type dxg:RowControl}\"><Style.Triggers>");
            foreach (ReportSectionPaint.Section section in ReportSectionPaint.Load(BudgetDb.CompanyId))
                Field(sb, "Section", section.Key, section.Back, section.Fore, section.Bold, false);
            Look(sb, "Over", "#FECACA", null, false, false);
            Look(sb, "Under", "#BBF7D0", null, false, false);
            Look(sb, "Unbudgeted", "#FDE68A", null, false, false);
            Look(sb, "Zero", "#E2E8F0", null, false, false);
            Look(sb, "Actual", "#ECFDF5", null, false, true);
            sb.Append("</Style.Triggers></Style>");
            return (Style)XamlReader.Parse(sb.ToString());
        }

        static void Look(StringBuilder sb, string key, string back, string fore, bool bold, bool italic)
        {
            Field(sb, "Look", key, back, fore, bold, italic);
        }

        static void Field(StringBuilder sb, string field, string key, string back, string fore, bool bold, bool italic)
        {
            sb.Append("<DataTrigger Binding=\"{Binding Row.").Append(field).Append("}\" Value=\"").Append(key).Append("\">");
            sb.Append("<Setter Property=\"Background\" Value=\"").Append(back).Append("\"/>");
            if (fore != null)
                sb.Append("<Setter Property=\"Foreground\" Value=\"").Append(fore).Append("\"/>");
            if (bold)
                sb.Append("<Setter Property=\"FontWeight\" Value=\"Bold\"/>");
            if (italic)
                sb.Append("<Setter Property=\"FontStyle\" Value=\"Italic\"/>");
            sb.Append("</DataTrigger>");
        }

        sealed class Col
        {
            public readonly string Field;
            public readonly string Caption;
            public readonly double Width;
            public readonly bool Amount;
            public readonly string Back;
            public Col(string field, string caption, double width, bool amount, string back)
            {
                Field = field;
                Caption = caption;
                Width = width;
                Amount = amount;
                Back = back;
            }
        }
    }
}
