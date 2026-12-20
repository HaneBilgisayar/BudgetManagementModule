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
        static void CostCenterBo_CustomInit(BusinessObjectBase bo, BoParam parameter)
        {
            if (bo?.Lookups?.LookUps == null)
                return;
            try
            {
                if (!bo.Lookups.LookUps.Any(p =>
                    string.Equals(p.FKTable, "Erp_CostCenter", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(p.FKColumn, "BudgetGroupId", StringComparison.OrdinalIgnoreCase)))
                {
                    bo.Lookups.AddLookUp("Erp_CostCenter", "BudgetGroupId", true, "Erp_BudgetMainGroup", "RecId", "BudgetGroupCode", "BudgetGroupName", "BudgetGroupName");
                    LookUpParameter groupLookup = bo.Lookups.LookUps.First(p =>
                        string.Equals(p.FKTable, "Erp_CostCenter", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(p.FKColumn, "BudgetGroupId", StringComparison.OrdinalIgnoreCase));
                    groupLookup.PkField = "RecId";
                }

                if (!bo.Lookups.LookUps.Any(p =>
                    string.Equals(p.FKTable, "Erp_CostCenter", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(p.FKColumn, "BudgetReportId", StringComparison.OrdinalIgnoreCase)))
                {
                    bo.Lookups.AddLookUp("Erp_CostCenter", "BudgetReportId", true, "Erp_BudgetMainGroup", "RecId", "BudgetReportCode", "BudgetGroupName", "BudgetReportName");
                    LookUpParameter reportLookup = bo.Lookups.LookUps.First(p =>
                        string.Equals(p.FKTable, "Erp_CostCenter", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(p.FKColumn, "BudgetReportId", StringComparison.OrdinalIgnoreCase));
                    reportLookup.PkField = "RecId";
                }
            }
            catch (Exception ex)
            {
                TraceCardHook("CostCenterBo_CustomInit", ex);
            }
        }

        static void ServiceBo_CustomInit(BusinessObjectBase bo, BoParam parameter)
        {
            if (bo?.Lookups?.LookUps == null)
                return;
            if (bo.Lookups.LookUps.Any(p =>
                string.Equals(p.FKTable, "Erp_Service", StringComparison.OrdinalIgnoreCase)
                && string.Equals(p.FKColumn, "BudgetReportId", StringComparison.OrdinalIgnoreCase)))
                return;
            bo.Lookups.AddLookUp("Erp_Service", "BudgetReportId", true, "Erp_BudgetMainGroup", "BudgetGroupCode", "BudgetGroupCode", "BudgetGroupName", "BudgetGroupName");
        }

        static void ProjectBo_CustomInit(BusinessObjectBase bo, BoParam parameter)
        {
            if (bo?.Lookups?.LookUps == null)
                return;
            if (bo.Lookups.LookUps.Any(p =>
                string.Equals(p.FKTable, "Erp_Project", StringComparison.OrdinalIgnoreCase)
                && string.Equals(p.FKColumn, "BudgetReportId", StringComparison.OrdinalIgnoreCase)))
                return;
            bo.Lookups.AddLookUp("Erp_Project", "BudgetReportId", true, "Erp_BudgetMainGroup", "BudgetGroupCode", "BudgetGroupCode", "BudgetGroupName", "BudgetGroupName");
        }

        static void DepartmentBo_CustomInit(BusinessObjectBase bo, BoParam parameter)
        {
            if (bo?.Lookups?.LookUps == null)
                return;
            if (bo.Lookups.LookUps.Any(p =>
                string.Equals(p.FKTable, "Erp_Department", StringComparison.OrdinalIgnoreCase)
                && string.Equals(p.FKColumn, "ProjectId", StringComparison.OrdinalIgnoreCase)))
                return;
            DataTable data = DepartmentTable(bo);
            if (data != null && !data.Columns.Contains("ProjectId"))
                return;
            try
            {
                bo.Lookups.AddLookUp("Erp_Department", "ProjectId", true, "Erp_Project", "ProjectCode", "ProjectCode", "ProjectName", "ProjectName");
            }
            catch (Exception ex)
            {
                TraceCardHook("DepartmentBo_CustomInit", ex);
            }
        }

        static void DepartmentPm_CustomViewLoaded(object sender, RoutedEventArgs e)
        {
            PMBase pm = sender as PMBase;
            AddBudgetTab(pm, "Erp_Department", "BudgetDepartmentTabViewW", SLanguage.GetString("Bütçe"));
            if (PlaceDepartmentProject(pm))
                return;
            FrameworkElement view = (pm as PMDesktop)?.ActiveViewControl;
            if (view == null)
                return;
            view.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => PlaceDepartmentProject(pm)));
        }

        static bool PlaceDepartmentProject(PMBase pm)
        {
            try
            {
                if (pm == null || !(pm.ActiveBO is BusinessObjectBase bo) || bo.BaseTable != "Erp_Department")
                    return true;

                FrameworkElement root = (pm as PMDesktop)?.ActiveViewControl;
                if (root != null && FindTaggedChild(root, DepartmentProjectTag) != null)
                    return true;

                DataTable table = DepartmentTable(bo);
                if (table != null && !table.Columns.Contains("ProjectId"))
                    return true;

                Grid host = DepartmentGenelGrid(pm);
                if (host == null)
                    return false;
                if (FindTaggedChild(host, DepartmentProjectTag) != null)
                    return true;

                if (pm.GetType().GetProperty("Lists")?.GetValue(pm) is LookupList lists)
                    BudgetLookups.Ensure(lists);

                var loaded = pm.container.Resolve<PMDesktop>().LoadXamlRes("DepartmentProjectViewW");
                if (!(loaded?._view is UserControl userControl))
                    return true;

                userControl.DataContext = pm;
                userControl.Tag = DepartmentProjectTag;

                int masraf = RowOfText(host, "Masraf");
                int insertAt = masraf >= 0 ? masraf + 1 : host.RowDefinitions.Count;
                foreach (UIElement child in host.Children)
                {
                    if (Grid.GetRow(child) >= insertAt)
                        Grid.SetRow(child, Grid.GetRow(child) + 1);
                }
                if (insertAt > host.RowDefinitions.Count)
                    insertAt = host.RowDefinitions.Count;
                host.RowDefinitions.Insert(insertAt, new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(userControl, insertAt);
                Grid.SetColumn(userControl, 0);
                Grid.SetColumnSpan(userControl, Math.Max(1, host.ColumnDefinitions.Count));
                host.Children.Add(userControl);
                return true;
            }
            catch (Exception ex)
            {
                TraceCardHook("PlaceDepartmentProject", ex);
                return false;
            }
        }

        static DataTable DepartmentTable(BusinessObjectBase bo)
        {
            try
            {
                if (bo?.Data != null && bo.Data.Tables.Contains("Erp_Department"))
                    return bo.Data.Tables["Erp_Department"];
            }
            catch (Exception ex)
            {
                TraceCardHook("DepartmentTable", ex);
            }
            return bo?.CurrentRow?.Row?.Table;
        }

        static Grid DepartmentGenelGrid(PMBase pm)
        {
            if (!(pm.FCtrl("GenelTab") is LiveTabControl tabs))
                return null;
            LiveTabItem genel = null;
            foreach (object item in tabs.Items)
            {
                LiveTabItem tab = item as LiveTabItem;
                if (tab == null)
                    continue;
                string header = Convert.ToString(tab.Header);
                if (header != null && header.IndexOf("Genel", StringComparison.CurrentCultureIgnoreCase) >= 0)
                {
                    genel = tab;
                    break;
                }
            }
            if (genel == null && tabs.Items.Count > 0)
                genel = tabs.Items[0] as LiveTabItem;
            return genel == null ? null : FirstGrid(genel.Content, 0);
        }

        static int RowOfText(Grid host, string text)
        {
            foreach (object child in host.Children)
            {
                ContentControl control = child as ContentControl;
                if (control == null)
                    continue;
                string value = control.Content as string ?? Convert.ToString(control.Content);
                if (!string.IsNullOrEmpty(value) && value.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0)
                    return Grid.GetRow(control);
            }
            return -1;
        }

        static Grid FirstGrid(object node, int depth)
        {
            if (node == null || depth > 12)
                return null;
            if (node is Grid grid && grid.RowDefinitions.Count > 0)
                return grid;
            if (node is ContentControl content)
            {
                Grid inner = FirstGrid(content.Content, depth + 1);
                if (inner != null)
                    return inner;
            }
            if (node is DependencyObject visual)
            {
                int count = VisualTreeHelper.GetChildrenCount(visual);
                for (int i = 0; i < count; i++)
                {
                    Grid inner = FirstGrid(VisualTreeHelper.GetChild(visual, i), depth + 1);
                    if (inner != null)
                        return inner;
                }
            }
            return null;
        }

        static FrameworkElement FindTaggedChild(DependencyObject root, object tag)
        {
            if (root == null)
                return null;
            var seen = new HashSet<DependencyObject>();
            var pending = new Stack<DependencyObject>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                DependencyObject node = pending.Pop();
                if (node == null || !seen.Add(node))
                    continue;
                if (node is FrameworkElement marked && Equals(marked.Tag, tag))
                    return marked;
                try
                {
                    int count = VisualTreeHelper.GetChildrenCount(node);
                    for (int i = count - 1; i >= 0; i--)
                        pending.Push(VisualTreeHelper.GetChild(node, i));
                }
                catch (Exception ex)
                {
                    TraceCardHook("FindTaggedChild.Visual", ex);
                }
                try
                {
                    if (node is ContentControl contentControl && contentControl.Content is DependencyObject content)
                        pending.Push(content);
                }
                catch (Exception ex)
                {
                    TraceCardHook("FindTaggedChild.Content", ex);
                }
            }
            return null;
        }

        static LiveTabControl FindLiveTabControl(DependencyObject root)
        {
            if (root == null)
                return null;
            if (root is LiveTabControl tab)
                return tab;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                LiveTabControl found = FindLiveTabControl(VisualTreeHelper.GetChild(root, i));
                if (found != null)
                    return found;
            }
            return null;
        }

        static bool addingCurrentAccountContractPage;

        static void CurrentAccountPm_CustomViewLoaded(object sender, RoutedEventArgs e)
        {
            PMBase pm = sender as PMBase;
            EnsureCurrentAccountContractPage(pm);
            FrameworkElement view = (pm as PMDesktop)?.ActiveViewControl;
            if (view == null)
                return;
            view.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => EnsureCurrentAccountContractPage(pm)));
        }

        static void EnsureCurrentAccountContractPage(PMBase pm)
        {
            if (addingCurrentAccountContractPage)
                return;
            addingCurrentAccountContractPage = true;
            try
            {
                AddBudgetTab(pm, "Erp_CurrentAccount", "BudgetCurrentAccountTabViewW", SLanguage.GetString("Sözleşme"));
                RemoveExtraContractPanels(pm);
            }
            finally
            {
                addingCurrentAccountContractPage = false;
            }
        }

        static void RemoveExtraContractPanels(PMBase pm)
        {
            LiveDocumentGroup documentGroup = pm?.FCtrl("GenelDocumentPanel") as LiveDocumentGroup;
            if (documentGroup == null)
                return;
            List<LiveDocumentPanel> panels = documentGroup.Items.OfType<LiveDocumentPanel>().Where(IsContractPanel).ToList();
            for (int i = 1; i < panels.Count; i++)
                documentGroup.Items.Remove(panels[i]);
        }

        static bool IsContractPanel(LiveDocumentPanel panel)
        {
            if (panel == null)
                return false;
            if (Equals(panel.Tag, BudgetTabTag))
                return true;
            if (string.Equals(panel.Name, "BudgetManagementPanel", StringComparison.Ordinal))
                return true;
            string caption = Convert.ToString(panel.Caption);
            return string.Equals(caption, "Sözleşme", StringComparison.CurrentCultureIgnoreCase)
                || string.Equals(caption, SLanguage.GetString("Sözleşme"), StringComparison.CurrentCultureIgnoreCase);
        }

        static void AddBudgetTab(PMBase pm, string baseTable, string viewName, string header)
        {
            if (pm == null || !(pm.ActiveBO is BusinessObjectBase bo) || bo.BaseTable != baseTable)
                return;

            LiveTabControl tabControl = pm.FCtrl("GenelTab") as LiveTabControl;
            LiveDocumentGroup documentGroup = null;
            if (tabControl == null)
                documentGroup = pm.FCtrl("GenelDocumentPanel") as LiveDocumentGroup;
            if (tabControl == null && documentGroup == null)
                tabControl = FindLiveTabControl((pm as PMDesktop)?.ActiveViewControl);
            if (tabControl == null && documentGroup == null)
                return;
            if (tabControl != null && tabControl.Items.OfType<LiveTabItem>().Any(i => Equals(i.Tag, BudgetTabTag)))
                return;
            if (documentGroup != null && documentGroup.Items.OfType<LiveDocumentPanel>().Any(IsContractPanel))
                return;

            if (pm.GetType().GetProperty("Lists")?.GetValue(pm) is LookupList lists)
                BudgetLookups.Ensure(lists);

            var view = pm.container.Resolve<PMDesktop>().LoadXamlRes(viewName);
            if (!(view?._view is UserControl userControl))
                return;

            userControl.DataContext = pm;
            if (documentGroup != null)
            {
                LiveDocumentPanel panel = new LiveDocumentPanel
                {
                    Caption = header,
                    Name = "BudgetManagementPanel",
                    Tag = BudgetTabTag,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Stretch,
                    Content = userControl
                };
                documentGroup.Items.Add(panel);
            }
            else
            {
                LiveTabItem item = new LiveTabItem { Header = header, Tag = BudgetTabTag };
                item.Content = userControl;
                tabControl.Items.Add(item);
            }
            if (viewName == "BudgetGLAccountTabViewW")
                WireGLAccountGroup(pm, userControl);
            if (viewName == "BudgetCostCenterTabViewW")
                WireCostCenterBudget(pm, userControl);
        }
    }
}
