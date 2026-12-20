using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using BudgetManagementModule.BoExtensions;
using BudgetManagementModule.Common;
using BudgetManagementModule.Models;
using BudgetManagementModule.WorkList;
using BudgetManagementModule.PresentationModels;
using Sentez.Common.ModuleBase;
using LiveCore.Desktop.Common;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common;
using Sentez.Common.Commands;
using Sentez.Common.PresentationModels;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Common.Utilities;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;

namespace Sentez.BudgetManagementModule
{

    public partial class BudgetManagementModule
    {
        static void SalesBudgetPm_CustomViewLoaded(object sender, RoutedEventArgs e)
        {
            ScheduleSalesLineColumns(sender as PMBase);
        }

        static readonly HashSet<int> SalesLineColumnsApplied = new HashSet<int>();

        static readonly string[] SalesLineHeaders =
        {
            "Cari Hesap Kodu",
            "Cari Hesap Adı",
            "Başlangıç Tarihi",
            "Bitiş Tarihi",
            "Hizmet Kodu",
            "Hizmet Adı",
            "Açıklama",
            "Kategori",
            "Satıcı Kodu",
            "Birim",
            "Miktar",
            "Fiyat",
            "Tutar"
        };

        static void ScheduleSalesLineColumns(PMBase pm)
        {
            FrameworkElement view = (pm as PMDesktop)?.ActiveViewControl;
            if (view == null)
                return;
            view.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => ApplySalesLineColumns(pm)));
            view.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => ApplySalesLineColumns(pm)));
        }

        static void ApplySalesLineColumns(PMBase pm)
        {
            try
            {
                if (pm == null || !(pm.ActiveBO is BusinessObjectBase bo) || bo.BaseTable != "Erp_Budget")
                    return;
                if (ReadBudgetType(bo) != BudgetManagementConsts.SalesBudgetType)
                    return;
                FrameworkElement root = (pm as PMDesktop)?.ActiveViewControl;
                object grid = root == null ? null : FindItemGrid(root, 0);
                if (grid == null)
                    return;
                int gridKey = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(grid);
                if (SalesLineColumnsApplied.Contains(gridKey))
                    return;

                object columns = grid.GetType().GetProperty("Columns")?.GetValue(grid);
                System.Collections.IList list = columns as System.Collections.IList;
                if (list == null || list.Count == 0)
                    return;

                List<object> items = new List<object>();
                foreach (object column in list)
                    items.Add(column);

                int[] chosen = new int[SalesLineHeaders.Length];
                for (int i = 0; i < chosen.Length; i++)
                    chosen[i] = -1;
                for (int i = 0; i < items.Count; i++)
                {
                    int slot = SalesHeaderSlot(ColumnHeader(items[i]));
                    if (slot >= 0 && chosen[slot] < 0)
                        chosen[slot] = i;
                }
                if (chosen[11] < 0)
                    chosen[11] = FindHeader(items, chosen, "Birim Fiyat");
                if (chosen[7] < 0)
                    chosen[7] = FindHeader(items, chosen, "Kategori Kodu");
                if (chosen.All(index => index < 0))
                    return;

                HashSet<int> keep = new HashSet<int>();
                int visible = 0;
                for (int slot = 0; slot < chosen.Length; slot++)
                {
                    if (chosen[slot] < 0)
                        continue;
                    keep.Add(chosen[slot]);
                    SetColumnVisible(items[chosen[slot]], true, visible);
                    visible++;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    if (keep.Contains(i))
                        continue;
                    if (string.IsNullOrWhiteSpace(ColumnHeader(items[i])) && string.IsNullOrWhiteSpace(ColumnField(items[i])))
                        continue;
                    SetColumnVisible(items[i], false, 0);
                }
                SalesLineColumnsApplied.Add(gridKey);
            }
            catch (Exception ex)
            {
                TraceCardHook("ApplySalesLineColumns", ex);
            }
        }

        static short ReadBudgetType(BusinessObjectBase bo)
        {
            try
            {
                if (bo?.CurrentRow?.Row == null || bo.CurrentRow.Row.IsNull("BudgetType"))
                    return 0;
                return Convert.ToInt16(bo.CurrentRow.Row["BudgetType"]);
            }
            catch (Exception ex)
            {
                TraceCardHook("ReadBudgetType", ex);
                return 0;
            }
        }

        static int SalesHeaderSlot(string header)
        {
            if (string.IsNullOrWhiteSpace(header))
                return -1;
            for (int i = 0; i < SalesLineHeaders.Length; i++)
            {
                if (string.Equals(header, SalesLineHeaders[i], StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            if (header.StartsWith("Başlangıç", StringComparison.OrdinalIgnoreCase))
                return 2;
            if (header.StartsWith("Bitiş", StringComparison.OrdinalIgnoreCase))
                return 3;
            return -1;
        }

        static int FindHeader(List<object> items, int[] chosen, string header)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (Array.IndexOf(chosen, i) >= 0)
                    continue;
                if (string.Equals(ColumnHeader(items[i]), header, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        static string ColumnHeader(object column)
        {
            object header = column?.GetType().GetProperty("Header")?.GetValue(column);
            if (header == null)
                return "";
            if (header is string text)
                return text.Trim();
            object content = header.GetType().GetProperty("Content")?.GetValue(header);
            return Convert.ToString(content ?? header).Trim();
        }

        static string ColumnField(object column)
        {
            return Convert.ToString(column?.GetType().GetProperty("FieldName")?.GetValue(column)).Trim();
        }

        static void SetColumnVisible(object column, bool visible, int visibleIndex)
        {
            System.Reflection.PropertyInfo shown = column.GetType().GetProperty("Visible");
            if (shown != null && shown.CanWrite)
                shown.SetValue(column, visible);
            if (!visible)
                return;
            System.Reflection.PropertyInfo index = column.GetType().GetProperty("VisibleIndex");
            if (index != null && index.CanWrite)
                index.SetValue(column, visibleIndex);
        }
    }
}
