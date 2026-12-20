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
        const string BudgetTabTag = "BudgetManagementModuleTab";
        const string DepartmentProjectTag = "BudgetManagementDepartmentProject";
        const string BudgetSideTag = "BudgetManagementBudgetSide";

        static void TraceCardHook(string step, Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("BudgetManagementModule." + step + ": " + ex);
        }

        void RegisterCardHooks()
        {
            BusinessObjectBase.AddCustomExtension("GLAccountBO", typeof(BudgetGroupCardExtension));
            BusinessObjectBase.AddCustomExtension("CostCenterBO", typeof(BudgetGroupCardExtension));
            BusinessObjectBase.AddCustomExtension("BudgetBO", typeof(BudgetItemRulesExtension));

            BusinessObjectBase.AddCustomInit("ServiceBO", ServiceBo_CustomInit);
            BusinessObjectBase.AddCustomInit("ProjectBO", ProjectBo_CustomInit);
            BusinessObjectBase.AddCustomInit("DepartmentBO", DepartmentBo_CustomInit);
            BusinessObjectBase.AddCustomInit("CostCenterBO", CostCenterBo_CustomInit);

            PMBase.AddCustomViewLoaded("GLAccountPM", (sender, e) => AddBudgetTab(sender as PMBase, "Erp_GLAccount", "BudgetGLAccountTabViewW", SLanguage.GetString("Bütçe")));
            PMBase.AddCustomViewLoaded("CurrentAccountPM", CurrentAccountPm_CustomViewLoaded);
            PMBase.AddCustomCommandExecutes("GLAccountPM", GLAccountPm_OnCommand);
            PMBase.AddCustomViewLoaded("CostCenterPM", (sender, e) => AddBudgetTab(sender as PMBase, "Erp_CostCenter", "BudgetCostCenterTabViewW", SLanguage.GetString("Bütçe")));
            PMBase.AddCustomViewLoaded("CardPM", DepartmentPm_CustomViewLoaded);
            PMBase.AddCustomViewLoaded("ServicePM", (sender, e) => AddBudgetTab(sender as PMBase, "Erp_Service", "BudgetServiceReportTabViewW", SLanguage.GetString("Bütçe")));
            PMBase.AddCustomViewLoaded("ProjectPM", (sender, e) => AddBudgetTab(sender as PMBase, "Erp_Project", "BudgetProjectReportTabViewW", SLanguage.GetString("Bütçe")));
            PMBase.AddCustomViewLoaded("BudgetPM", BudgetPm_CustomViewLoaded);
            ReportBase.AddCustomInitEnd("Erp_BudgetBudgetNoList", LedgerBudgetList_InitEnd);
            PMBase.AddCustomViewLoaded("SalesBudgetPM", SalesBudgetPm_CustomViewLoaded);
            PMBase.AddCustomCommandExecutes("BudgetMainGroupListEditScreen", BudgetMainGroupList_OnCommand);
            PMBase.AddCustomCommandExecutes("BudgetMainGroup", BudgetMainGroupList_OnCommand);
        }

        static void LedgerBudgetList_InitEnd(ReportBase report, PolicyParams parameters, bool isFirstExec)
        {
            if (parameters == null || !string.Equals(parameters.FieldName, "GLAccount", StringComparison.Ordinal))
                return;
            if (report?.statementList == null)
                return;

            string caption = SLanguage.GetString("Gelir / Gider");
            string income = SLanguage.GetString("Gelir").Replace("'", "''");
            string expense = SLanguage.GetString("Gider").Replace("'", "''");
            foreach (Statement statement in report.statementList)
            {
                if (statement?.columnList == null)
                    continue;
                if (!string.Equals(statement.BaseTable, "erp_budget", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (statement.columnList.Any(c => string.Equals(c.field1Name, "CDType", StringComparison.OrdinalIgnoreCase)))
                    continue;

                ColumnItem column = statement.AddColMandatory("CDType", "erp_budget", caption);
                if (column == null)
                    continue;
                column.Visible = true;
                column.Default = true;
                column.ComboLookup = BudgetLookups.CDTypeList;
                column.DisplayMember = "Display";
                column.ValueMember = "Value";
                column.Type = SqlDataType.String;
                column.Exp = SqlExpression.Raw(
                    "case erp_budget.CDType when 0 then N'" + income + "' when 1 then N'" + expense + "' else N'' end");

                int explanation = statement.columnList.FindIndex(c =>
                    string.Equals(c.field1Name, "Explanation", StringComparison.OrdinalIgnoreCase));
                if (explanation >= 0 && statement.columnList[statement.columnList.Count - 1] == column)
                {
                    statement.columnList.RemoveAt(statement.columnList.Count - 1);
                    statement.columnList.Insert(explanation + 1, column);
                }
            }
        }

        static void BudgetPm_CustomViewLoaded(object sender, RoutedEventArgs e)
        {
            PMBase pm = sender as PMBase;
            if (pm == null || !(pm.ActiveBO is BusinessObjectBase bo) || bo.BaseTable != "Erp_Budget")
                return;

            short budgetType = 0;
            try
            {
                if (bo.CurrentRow != null && bo.CurrentRow.Row != null && !bo.CurrentRow.Row.IsNull("BudgetType"))
                    budgetType = Convert.ToInt16(bo.CurrentRow.Row["BudgetType"]);
            }
            catch (Exception ex)
            {
                TraceCardHook("BudgetPm_CustomViewLoaded", ex);
                return;
            }
            ScheduleSalesLineColumns(pm);
            if (budgetType != 0 && budgetType != BudgetManagementConsts.GLAccountBudgetType)
                return;

            PMDesktop desktop = pm as PMDesktop;
            if (desktop != null)
            {
                desktop.EndingRestoreLayout -= BudgetPm_EndingRestoreLayout;
                desktop.EndingRestoreLayout += BudgetPm_EndingRestoreLayout;
            }
            FrameworkElement view = desktop?.ActiveViewControl;
            if (view == null)
                return;
            view.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => PlaceLedgerSide(pm)));
            view.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => PlaceLedgerSide(pm)));
        }

        static void BudgetPm_EndingRestoreLayout(object sender, EventArgs e)
        {
            PlaceLedgerSide(sender as PMBase);
        }

        static bool PlaceLedgerSide(PMBase pm)
        {
            if (ReadBudgetType(pm?.ActiveBO as BusinessObjectBase) != BudgetManagementConsts.GLAccountBudgetType)
                return false;
            AddBudgetTab(pm, "Erp_Budget", "BudgetLedgerSideTabViewW", SLanguage.GetString("Bütçe"));
            return PlaceBudgetSide(pm);
        }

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

        static bool PlaceBudgetSide(PMBase pm)
        {
            try
            {
                if (pm == null || !(pm.ActiveBO is BusinessObjectBase bo) || bo.BaseTable != "Erp_Budget")
                    return true;
                FrameworkElement root = (pm as PMDesktop)?.ActiveViewControl;
                if (root == null)
                    return false;

                if (pm.GetType().GetProperty("Lists")?.GetValue(pm) is LookupList lists)
                    BudgetLookups.Ensure(lists);

                bool headerDone = FindTaggedChild(root, BudgetSideTag) != null;
                if (!headerDone)
                    headerDone = PlaceBudgetSideHeader(pm, root);
                bool columnDone = PlaceBudgetSideColumn(root, pm);
                return headerDone && columnDone;
            }
            catch (Exception ex)
            {
                TraceCardHook("PlaceBudgetSide", ex);
                return false;
            }
        }

        static bool PlaceBudgetSideHeader(PMBase pm, FrameworkElement root)
        {
            Grid host = BudgetHeaderGrid(root);
            if (host == null)
                return false;

            PMDesktop desktop = pm as PMDesktop;
            var loaded = desktop == null ? null : desktop.LoadXamlRes("BudgetCdTypeHeaderViewW");
            if (!(loaded?._view is UserControl userControl))
                return false;

            userControl.DataContext = pm;
            userControl.Tag = BudgetSideTag;
            userControl.HorizontalAlignment = HorizontalAlignment.Left;
            userControl.VerticalAlignment = VerticalAlignment.Center;

            userControl.MinWidth = 280;
            userControl.MinHeight = 26;

            int row = RowOfText(host, "Geçerlilik");
            if (row < 0)
                row = RowOfText(host, "Gecerlilik");
            if (row < 0)
                row = 0;

            int columns = Math.Max(1, host.ColumnDefinitions.Count);
            bool[] taken = new bool[columns];
            foreach (UIElement child in host.Children)
            {
                if (Grid.GetRow(child) != row)
                    continue;
                int start = Math.Max(0, Grid.GetColumn(child));
                int span = Math.Max(1, Grid.GetColumnSpan(child));
                for (int column = start; column < start + span && column < taken.Length; column++)
                    taken[column] = true;
            }
            int target = -1;
            for (int column = 0; column < taken.Length; column++)
            {
                if (!taken[column])
                {
                    target = column;
                    break;
                }
            }
            if (target < 0)
            {
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                target = host.ColumnDefinitions.Count - 1;
            }
            else if (target < host.ColumnDefinitions.Count && host.ColumnDefinitions[target].Width.IsStar)
            {
                host.ColumnDefinitions[target].Width = GridLength.Auto;
            }

            Grid.SetRow(userControl, row);
            Grid.SetColumn(userControl, target);
            Grid.SetColumnSpan(userControl, 1);
            host.Children.Add(userControl);
            return true;
        }

        static readonly HashSet<int> SideGridHooked = new HashSet<int>();

        static bool PlaceBudgetSideColumn(FrameworkElement root, PMBase pm)
        {
            object grid = FindItemGrid(root, 0);
            if (grid == null)
                return false;
            HookSideGrid(grid);
            if (RevealSideColumn(grid))
                return true;

            System.Reflection.PropertyInfo definitionsProperty = grid.GetType().GetProperty("ColumnDefinitions");
            object columns = definitionsProperty == null ? null : definitionsProperty.GetValue(grid);
            System.Collections.IList list = columns as System.Collections.IList;
            if (list != null)
            {
                int explanation = -1;
                bool defined = false;
                for (int i = 0; i < list.Count; i++)
                {
                    string name = Convert.ToString(list[i].GetType().GetProperty("ColumnName")?.GetValue(list[i]));
                    if (string.Equals(name, "CDType", StringComparison.OrdinalIgnoreCase))
                    {
                        defined = true;
                        break;
                    }
                    if (explanation < 0 && string.Equals(name, "Explanation", StringComparison.OrdinalIgnoreCase))
                        explanation = i;
                }

                if (!defined)
                {
                    ReceiptColumn column = new ReceiptColumn
                    {
                        ColumnName = "CDType",
                        Caption = SLanguage.GetString("Gelir / Gider"),
                        EditorType = Sentez.Data.MetaData.EditorType.ComboBox,
                        ComboLookup = BudgetLookups.CDTypeList,
                        ComboDisplayMember = "Display",
                        ComboValueMember = "Value",
                        Width = 120
                    };

                    int insertAt = explanation >= 0 ? explanation : list.Count;
                    System.Reflection.MethodInfo insert = list.GetType().GetMethod("Insert");
                    if (insert != null)
                        insert.Invoke(list, new object[] { insertAt, column });
                    else
                        list.Add(column);
                }

                System.Reflection.MethodInfo apply = grid.GetType().GetMethods().FirstOrDefault(m =>
                    m.Name == "ApplyReceiptColumnDefinitions" && m.GetParameters().Length == 0);
                if (apply != null)
                    apply.Invoke(grid, null);
            }

            if (RevealSideColumn(grid))
                return true;
            GridControl control = grid as GridControl;
            return control != null && AddSideGridColumn(control, pm);
        }

        static void HookSideGrid(object grid)
        {
            if (grid == null || !SideGridHooked.Add(RuntimeHelpers.GetHashCode(grid)))
                return;
            System.Reflection.EventInfo restore = grid.GetType().GetEvent("EndingRestoreLayout");
            if (restore == null)
                return;
            try
            {
                System.Reflection.MethodInfo method = typeof(BudgetManagementModule).GetMethod(
                    nameof(OnSideGridRestored),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                restore.AddEventHandler(grid, Delegate.CreateDelegate(restore.EventHandlerType, method));
            }
            catch (Exception ex)
            {
                TraceCardHook("HookSideGrid", ex);
            }
        }

        static void OnSideGridRestored(object sender, EventArgs e)
        {
            FrameworkElement grid = sender as FrameworkElement;
            if (grid == null)
                return;
            PlaceBudgetSideColumn(grid, grid.DataContext as PMBase);
        }

        static bool RevealSideColumn(object grid)
        {
            GridControl control = grid as GridControl;
            if (control == null)
                return false;
            GridColumn side = null;
            GridColumn explanation = null;
            foreach (GridColumn column in control.Columns)
            {
                if (column == null)
                    continue;
                if (string.Equals(column.FieldName, "CDType", StringComparison.OrdinalIgnoreCase))
                    side = column;
                else if (explanation == null && IsExplanationColumn(column))
                    explanation = column;
            }
            if (side == null)
                return false;
            side.Visible = true;
            side.Header = SLanguage.GetString("Gelir / Gider");
            side.Width = 120;
            if (explanation != null && explanation.VisibleIndex >= 0)
                side.VisibleIndex = explanation.VisibleIndex;
            return side.Visible;
        }

        static bool AddSideGridColumn(GridControl control, PMBase pm)
        {
            GridColumn explanation = null;
            foreach (GridColumn column in control.Columns)
            {
                if (column != null && IsExplanationColumn(column))
                {
                    explanation = column;
                    break;
                }
            }
            GridColumn side = new GridColumn
            {
                FieldName = "CDType",
                Header = SLanguage.GetString("Gelir / Gider"),
                Visible = true,
                Width = 120
            };
            ComboBoxEditSettings settings = new ComboBoxEditSettings
            {
                DisplayMember = "Display",
                ValueMember = "Value",
                IsTextEditable = false
            };
            if (pm?.GetType().GetProperty("Lists")?.GetValue(pm) is LookupList lists && lists.Contains(BudgetLookups.CDTypeList))
                settings.ItemsSource = lists[BudgetLookups.CDTypeList];
            side.EditSettings = settings;
            int at = explanation == null ? control.Columns.Count : control.Columns.IndexOf(explanation);
            if (at < 0)
                at = control.Columns.Count;
            control.Columns.Insert(at, side);
            if (explanation != null && explanation.VisibleIndex >= 0)
                side.VisibleIndex = explanation.VisibleIndex;
            return side.Visible;
        }

        static bool IsExplanationColumn(GridColumn column)
        {
            if (string.Equals(column.FieldName, "Explanation", StringComparison.OrdinalIgnoreCase))
                return true;
            string header = Convert.ToString(column.Header);
            return !string.IsNullOrEmpty(header)
                && (header.IndexOf("Açıklama", StringComparison.CurrentCultureIgnoreCase) >= 0
                    || header.IndexOf("Aciklama", StringComparison.CurrentCultureIgnoreCase) >= 0);
        }

        static object FindItemGrid(DependencyObject node, int depth)
        {
            if (node == null || depth > 30)
                return null;
            if (node is FrameworkElement element)
            {
                System.Reflection.PropertyInfo table = element.GetType().GetProperty("TableName");
                if (table != null && string.Equals(Convert.ToString(table.GetValue(element)), "Erp_BudgetItem", StringComparison.OrdinalIgnoreCase))
                    return element;
            }
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                object found = FindItemGrid(VisualTreeHelper.GetChild(node, i), depth + 1);
                if (found != null)
                    return found;
            }
            if (node is ContentControl content && content.Content is DependencyObject logical)
            {
                object found = FindItemGrid(logical, depth + 1);
                if (found != null)
                    return found;
            }
            return null;
        }

        static Grid BudgetHeaderGrid(DependencyObject root)
        {
            Dictionary<Grid, int> score = new Dictionary<Grid, int>();
            ScoreHeaderGrids(root, score, 0);
            Grid best = null;
            int bestScore = 0;
            foreach (KeyValuePair<Grid, int> pair in score)
            {
                if (pair.Value > bestScore)
                {
                    best = pair.Key;
                    bestScore = pair.Value;
                }
            }
            return bestScore >= 2 ? best : null;
        }

        static void ScoreHeaderGrids(DependencyObject node, Dictionary<Grid, int> score, int depth)
        {
            if (node == null || depth > 30)
                return;
            LiveLabel label = node as LiveLabel;
            if (label != null)
            {
                int point = HeaderLabelScore(label.Content as string ?? Convert.ToString(label.Content));
                Grid grid = point == 0 ? null : ParentFieldGrid(label);
                if (grid != null)
                {
                    int current;
                    score.TryGetValue(grid, out current);
                    score[grid] = current + point;
                }
            }
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
                ScoreHeaderGrids(VisualTreeHelper.GetChild(node, i), score, depth + 1);
            if (node is ContentControl content && content.Content is DependencyObject logical)
                ScoreHeaderGrids(logical, score, depth + 1);
        }

        static int HeaderLabelScore(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0;
            if (text.IndexOf("Bütçe No", StringComparison.CurrentCultureIgnoreCase) >= 0
                || text.IndexOf("Butce No", StringComparison.CurrentCultureIgnoreCase) >= 0)
                return 4;
            if (text.IndexOf("Masraf", StringComparison.CurrentCultureIgnoreCase) >= 0)
                return 3;
            if (text.IndexOf("Geçerlilik", StringComparison.CurrentCultureIgnoreCase) >= 0
                || text.IndexOf("Gecerlilik", StringComparison.CurrentCultureIgnoreCase) >= 0)
                return 3;
            if (text.IndexOf("Döviz", StringComparison.CurrentCultureIgnoreCase) >= 0
                || text.IndexOf("Doviz", StringComparison.CurrentCultureIgnoreCase) >= 0)
                return 2;
            if (text.IndexOf("Özel", StringComparison.CurrentCultureIgnoreCase) >= 0
                || text.IndexOf("Ozel", StringComparison.CurrentCultureIgnoreCase) >= 0)
                return 2;
            if (text.IndexOf("Açıklama", StringComparison.CurrentCultureIgnoreCase) >= 0
                || text.IndexOf("Aciklama", StringComparison.CurrentCultureIgnoreCase) >= 0)
                return 1;
            return 0;
        }

        static Grid ParentFieldGrid(DependencyObject node)
        {
            for (int i = 0; node != null && i < 8; i++)
            {
                if (node is Grid grid && (grid.RowDefinitions.Count >= 2 || GridUsesRows(grid)))
                    return grid;
                DependencyObject parent = null;
                try
                {
                    parent = System.Windows.LogicalTreeHelper.GetParent(node);
                }
                catch (Exception ex)
                {
                    TraceCardHook("ParentFieldGrid.Logical", ex);
                }
                if (parent == null)
                {
                    try
                    {
                        parent = VisualTreeHelper.GetParent(node);
                    }
                    catch (Exception ex)
                    {
                        TraceCardHook("ParentFieldGrid.Visual", ex);
                    }
                }
                node = parent;
            }
            return null;
        }

        static bool GridUsesRows(Grid grid)
        {
            foreach (UIElement child in grid.Children)
            {
                if (Grid.GetRow(child) > 0)
                    return true;
            }
            return false;
        }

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

        /// <summary>
        /// Hesap kartındaki UD_ButceEtiket bigint'tir ve Meta_DataFieldValue.RecId tutar.
        /// Hazır liste seçimde CodeValue (ör. GÇ00) döndürür; satıra yazılınca biçim hatası oluşur.
        /// </summary>
        static bool GLAccountPm_OnCommand(PMBase pm, PmParam parameter, ISysCommandParam commandParam)
        {
            if (commandParam == null || !string.Equals(commandParam.cmdName, "ListCommand", StringComparison.OrdinalIgnoreCase))
                return false;
            PMDesktop desktop = pm as PMDesktop;
            BusinessObjectBase bo = pm?.ActiveBO as BusinessObjectBase;
            if (desktop == null || bo == null)
                return false;

            string field;
            try
            {
                field = desktop.GetFocusedField();
            }
            catch (Exception ex)
            {
                TraceCardHook("GLAccountPm_OnCommand", ex);
                return false;
            }
            if (!string.Equals(field, "UD_ButceEtiket", StringComparison.OrdinalIgnoreCase))
                return false;

            DataRow row = bo.CurrentRow?.Row;
            if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("UD_ButceEtiket"))
                return false;
            Type columnType = row.Table.Columns["UD_ButceEtiket"].DataType;
            if (columnType != typeof(long) && columnType != typeof(int) && columnType != typeof(short))
                return false;

            PolicyParams policy = new PolicyParams
            {
                FieldName = "Erp_GLAccount#UD_ButceEtiket",
                ResultFieldName = "RecId",
                PmName = pm.PmName,
                ActiveBO = bo
            };
            pm.sysMng.ActWndMng.ShowReport(
                "Meta_DataFieldValueCodeValueList",
                true,
                result => WriteBudgetTag(bo, columnType, result),
                new DlgArgs("UD_ButceEtiket"),
                null,
                policy,
                "WorkListW",
                ReportWorkMode.ChoseList);
            return true;
        }

        static void WriteBudgetTag(BusinessObjectBase bo, Type columnType, DlgArgs result)
        {
            if (result?.DlgReturnValue == null || result.DlgReturnValue == DBNull.Value)
                return;
            DataRow row = bo?.CurrentRow?.Row;
            if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("UD_ButceEtiket"))
                return;

            long id;
            object returned = result.DlgReturnValue;
            if (returned is long || returned is int || returned is short)
                id = Convert.ToInt64(returned);
            else if (!long.TryParse(Convert.ToString(returned), out id) || id <= 0)
                id = BudgetTagId(Convert.ToString(returned));
            if (id <= 0)
                return;

            if (columnType == typeof(int))
                row["UD_ButceEtiket"] = Convert.ToInt32(id);
            else if (columnType == typeof(short))
                row["UD_ButceEtiket"] = Convert.ToInt16(id);
            else
                row["UD_ButceEtiket"] = id;
        }

        static long BudgetTagId(string code)
        {
            code = (code ?? string.Empty).Trim();
            if (code.Length == 0)
                return 0;
            object value = BudgetDb.Scalar(
                @"SELECT TOP 1 v.RecId
FROM Meta_DataFieldValue v WITH (NOLOCK)
INNER JOIN Meta_DataField f WITH (NOLOCK) ON f.RecId = v.FieldId
WHERE f.TableName = N'Erp_GLAccount' AND f.FieldName = N'UD_ButceEtiket' AND v.CodeValue = @Code",
                BudgetDb.Args("Code", code));
            long id;
            return value != null && long.TryParse(Convert.ToString(value), out id) ? id : 0;
        }

        static void WireCostCenterBudget(PMBase pm, UserControl view)
        {
            BusinessObjectBase bo = pm?.ActiveBO as BusinessObjectBase;
            if (view == null || bo == null)
                return;
            WireCostCenterPick(pm, bo, view, "BudgetGroupCodeEdit", "BudgetGroupPickButton", "BudgetGroupNameLabel", "BudgetGroupId", BudgetGroupPickList.ListName, false);
            WireCostCenterPick(pm, bo, view, "BudgetReportCodeEdit", "BudgetReportPickButton", "BudgetReportNameLabel", "BudgetReportId", BudgetReportCardPickList.ListName, true);
        }

        static void WireCostCenterPick(PMBase pm, BusinessObjectBase bo, UserControl view, string codeName, string buttonName, string labelName, string idColumn, string listName, bool coverOnly)
        {
            LiveTextEdit codeEdit = LogicalTreeHelper.FindLogicalNode(view, codeName) as LiveTextEdit;
            LiveButton pickButton = LogicalTreeHelper.FindLogicalNode(view, buttonName) as LiveButton;
            LiveLabel nameLabel = LogicalTreeHelper.FindLogicalNode(view, labelName) as LiveLabel;
            if (codeEdit == null || pickButton == null || nameLabel == null)
                return;

            bool refreshing = false;

            long ReadId()
            {
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains(idColumn) || row.IsNull(idColumn))
                    return 0;
                long id;
                return long.TryParse(Convert.ToString(row[idColumn]), out id) ? id : 0;
            }

            void Show(long groupId)
            {
                refreshing = true;
                try
                {
                    if (groupId <= 0)
                    {
                        codeEdit.Text = string.Empty;
                        nameLabel.Content = string.Empty;
                        return;
                    }
                    DataTable table = BudgetDb.Query("BudgetGroupById",
                        "SELECT TOP 1 BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0",
                        BudgetDb.Args("RecId", groupId));
                    if (table.Rows.Count == 0)
                    {
                        codeEdit.Text = string.Empty;
                        nameLabel.Content = string.Empty;
                        return;
                    }
                    codeEdit.Text = Convert.ToString(table.Rows[0]["BudgetGroupCode"]).Trim();
                    nameLabel.Content = Convert.ToString(table.Rows[0]["BudgetGroupName"]).Trim();
                }
                finally
                {
                    refreshing = false;
                }
            }

            void Write(long groupId, string code, string name)
            {
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains(idColumn))
                    return;
                if (groupId <= 0)
                    row[idColumn] = DBNull.Value;
                else if (row.Table.Columns[idColumn].DataType == typeof(int))
                    row[idColumn] = Convert.ToInt32(groupId);
                else if (row.Table.Columns[idColumn].DataType == typeof(short))
                    row[idColumn] = Convert.ToInt16(groupId);
                else
                    row[idColumn] = groupId;
                refreshing = true;
                try
                {
                    codeEdit.Text = code ?? string.Empty;
                    nameLabel.Content = name ?? string.Empty;
                }
                finally
                {
                    refreshing = false;
                }
            }

            DataTable FindByCode(string code)
            {
                short budgetType = coverOnly ? BudgetManagementConsts.CoverBudgetType : BudgetManagementConsts.GLAccountBudgetType;
                string sql = "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND BudgetGroupCode = @Code AND BudgetType = @BudgetType";
                return BudgetDb.Query("BudgetGroupByCode", sql, BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Code", code, "BudgetType", budgetType));
            }

            void Apply(string code, string name, long groupId)
            {
                if (groupId <= 0)
                    return;
                Write(groupId, code, name);
            }

            void OpenList()
            {
                if (pm.sysMng?.ActWndMng == null || bo.CurrentRow?.Row == null)
                    return;
                pm.sysMng.ActWndMng.ShowReport(
                    listName,
                    true,
                    result =>
                    {
                        string returned = Convert.ToString(result?.DlgReturnValue).Trim();
                        if (returned.Length == 0)
                            return;
                        DataTable found = FindByCode(returned);
                        if (found.Rows.Count == 0)
                        {
                            long id;
                            if (!long.TryParse(returned, out id) || id <= 0)
                                return;
                            short budgetType = coverOnly ? BudgetManagementConsts.CoverBudgetType : BudgetManagementConsts.GLAccountBudgetType;
                            DataTable byId = BudgetDb.Query("BudgetGroupById",
                                "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0 AND BudgetType = @BudgetType",
                                BudgetDb.Args("RecId", id, "BudgetType", budgetType));
                            if (byId.Rows.Count == 0)
                                return;
                            found = byId;
                        }
                        Apply(Convert.ToString(found.Rows[0]["BudgetGroupCode"]).Trim(), Convert.ToString(found.Rows[0]["BudgetGroupName"]).Trim(), Convert.ToInt64(found.Rows[0]["RecId"]));
                    },
                    new DlgArgs("BudgetGroupCode"),
                    null,
                    new PolicyParams(),
                    "WorkListW",
                    ReportWorkMode.ChoseList);
            }

            void ApplyTypedCode()
            {
                if (refreshing)
                    return;
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains(idColumn))
                    return;
                string code = (codeEdit.Text ?? string.Empty).Trim();
                if (code.Length == 0)
                {
                    Write(0, string.Empty, string.Empty);
                    return;
                }
                DataTable found = FindByCode(code);
                if (found.Rows.Count == 0)
                {
                    Show(ReadId());
                    return;
                }
                Apply(Convert.ToString(found.Rows[0]["BudgetGroupCode"]).Trim(), Convert.ToString(found.Rows[0]["BudgetGroupName"]).Trim(), Convert.ToInt64(found.Rows[0]["RecId"]));
            }

            pickButton.Click += (sender, e) => OpenList();
            codeEdit.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key != Key.F9 && e.Key != Key.F10)
                    return;
                e.Handled = true;
                OpenList();
            };
            codeEdit.LostFocus += (sender, e) => ApplyTypedCode();
            if (bo is INotifyPropertyChanged notify)
            {
                notify.PropertyChanged += (sender, e) =>
                {
                    if (e.PropertyName == "CurrentRow")
                        Show(ReadId());
                };
            }
            Show(ReadId());
        }

        static void WireGLAccountGroup(PMBase pm, UserControl view)
        {
            LiveTextEdit codeEdit = LogicalTreeHelper.FindLogicalNode(view, "BudgetGroupCodeEdit") as LiveTextEdit;
            LiveButton pickButton = LogicalTreeHelper.FindLogicalNode(view, "BudgetGroupPickButton") as LiveButton;
            LiveLabel nameLabel = LogicalTreeHelper.FindLogicalNode(view, "BudgetGroupNameLabel") as LiveLabel;
            BusinessObjectBase bo = pm?.ActiveBO as BusinessObjectBase;
            if (codeEdit == null || pickButton == null || nameLabel == null || bo == null)
                return;

            bool refreshing = false;

            void ShowGroup(int groupId)
            {
                refreshing = true;
                try
                {
                    if (groupId <= 0)
                    {
                        codeEdit.Text = string.Empty;
                        nameLabel.Content = string.Empty;
                        return;
                    }
                    DataTable table = BudgetDb.Query("BudgetGroupById",
                        "SELECT TOP 1 BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0",
                        BudgetDb.Args("RecId", groupId));
                    if (table.Rows.Count == 0)
                    {
                        codeEdit.Text = string.Empty;
                        nameLabel.Content = string.Empty;
                        return;
                    }
                    codeEdit.Text = Convert.ToString(table.Rows[0]["BudgetGroupCode"]).Trim();
                    nameLabel.Content = Convert.ToString(table.Rows[0]["BudgetGroupName"]).Trim();
                }
                finally
                {
                    refreshing = false;
                }
            }

            int GroupId()
            {
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("BudgetGroupId") || row.IsNull("BudgetGroupId"))
                    return 0;
                int id;
                return int.TryParse(Convert.ToString(row["BudgetGroupId"]), out id) ? id : 0;
            }

            void WriteGroup(int groupId, string code, string name)
            {
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("BudgetGroupId"))
                    return;
                row["BudgetGroupId"] = groupId <= 0 ? (object)DBNull.Value : groupId;
                refreshing = true;
                try
                {
                    codeEdit.Text = code ?? string.Empty;
                    nameLabel.Content = name ?? string.Empty;
                }
                finally
                {
                    refreshing = false;
                }
            }

            void OpenList()
            {
                if (pm.sysMng?.ActWndMng == null || bo.CurrentRow?.Row == null)
                    return;
                pm.sysMng.ActWndMng.ShowReport(
                    BudgetGroupPickList.ListName,
                    true,
                    result =>
                    {
                        string returned = Convert.ToString(result?.DlgReturnValue).Trim();
                        if (returned.Length == 0)
                            return;
                        DataTable table = BudgetDb.Query("BudgetGroupByCode",
                            "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND BudgetGroupCode = @Code AND BudgetType = @BudgetType",
                            BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Code", returned, "BudgetType", BudgetManagementConsts.GLAccountBudgetType));
                        if (table.Rows.Count == 0)
                        {
                            int id;
                            if (!int.TryParse(returned, out id) || id <= 0)
                                return;
                            table = BudgetDb.Query("BudgetGroupById",
                                "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0 AND BudgetType = @BudgetType",
                                BudgetDb.Args("RecId", id, "BudgetType", BudgetManagementConsts.GLAccountBudgetType));
                            if (table.Rows.Count == 0)
                                return;
                        }
                        WriteGroup(Convert.ToInt32(table.Rows[0]["RecId"]), Convert.ToString(table.Rows[0]["BudgetGroupCode"]).Trim(), Convert.ToString(table.Rows[0]["BudgetGroupName"]).Trim());
                    },
                    new DlgArgs("BudgetGroupCode"),
                    null,
                    new PolicyParams(),
                    "WorkListW",
                    ReportWorkMode.ChoseList);
            }

            void ApplyTypedCode()
            {
                if (refreshing)
                    return;
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("BudgetGroupId"))
                    return;
                string code = (codeEdit.Text ?? string.Empty).Trim();
                if (code.Length == 0)
                {
                    WriteGroup(0, string.Empty, string.Empty);
                    return;
                }
                DataTable found = BudgetDb.Query("BudgetGroupByCode",
                    "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND BudgetGroupCode = @Code AND BudgetType = @BudgetType",
                    BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Code", code, "BudgetType", BudgetManagementConsts.GLAccountBudgetType));
                if (found.Rows.Count == 0)
                {
                    ShowGroup(GroupId());
                    return;
                }
                WriteGroup(Convert.ToInt32(found.Rows[0]["RecId"]), Convert.ToString(found.Rows[0]["BudgetGroupCode"]).Trim(), Convert.ToString(found.Rows[0]["BudgetGroupName"]).Trim());
            }

            pickButton.Click += (sender, e) => OpenList();
            codeEdit.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key != Key.F10)
                    return;
                e.Handled = true;
                OpenList();
            };
            codeEdit.LostFocus += (sender, e) => ApplyTypedCode();
            if (bo is INotifyPropertyChanged notify)
            {
                notify.PropertyChanged += (sender, e) =>
                {
                    if (e.PropertyName == "CurrentRow")
                        ShowGroup(GroupId());
                };
            }
            ShowGroup(GroupId());
        }

        static bool BudgetMainGroupList_OnCommand(PMBase pm, PmParam parameter, ISysCommandParam commandParam)
        {
            if (pm is BudgetMainGroupPM || commandParam == null)
                return false;
            if (!string.Equals(commandParam.cmdName, "NewRecordCommand", StringComparison.OrdinalIgnoreCase))
                return false;
            DropBlankGroupRow(pm.ActiveBO as BusinessObjectBase);
            OpenBudgetMainGroupCard(0);
            DropBlankGroupRow(pm.ActiveBO as BusinessObjectBase);
            ReloadGroupList(pm);
            return true;
        }

        static void OpenBudgetMainGroupCard(int id)
        {
            short module = (short)Modules.ExternalModule37;
            BoParam boParam = new BoParam { LogicalModuleId = module };
            PmParam pmParam = new PmParam("BudgetMainGroupPM", "BOCardContext") { Name = "BudgetMainGroupPM" };
            if (id > 0)
            {
                boParam.ActiveRecordId = id;
                pmParam.Tag = id;
                pmParam.Tag2 = id;
                pmParam.itemID = id;
            }
            SysCommandParam param = new SysCommandParam(
                "BudgetMainGroupCard",
                "BudgetMainGroupPM",
                pmParam,
                "BudgetMainGroupBO",
                boParam,
                SLanguage.GetString("Bütçe Ana Grup"),
                id > 0 ? "RecId" : string.Empty)
            {
                logicalModuleID = module,
                moduleID = module,
                secID = (short)BudgetManagementModuleSecurityItems.BudgetMainGroup,
                subsecID = (short)BudgetManagementModuleSecuritySubItems.None
            };
            if (id > 0)
                param.itemID = id;
            SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
        }

        static void DropBlankGroupRow(BusinessObjectBase bo)
        {
            DataRow row = bo?.CurrentRow?.Row;
            if (row == null || row.RowState != DataRowState.Added)
                return;
            if (row.Table.Columns.Contains("BudgetGroupCode") && !row.IsNull("BudgetGroupCode")
                && !string.IsNullOrWhiteSpace(Convert.ToString(row["BudgetGroupCode"])))
                return;
            row.RejectChanges();
        }

        static void ReloadGroupList(PMBase pm)
        {
            BusinessObjectBase bo = pm?.ActiveBO as BusinessObjectBase;
            if (bo == null)
                return;
            try
            {
                System.Reflection.MethodInfo method = null;
                foreach (System.Reflection.MethodInfo candidate in bo.GetType().GetMethods())
                {
                    if (candidate.Name == "GetAll" && candidate.GetParameters().Length == 0)
                    {
                        method = candidate;
                        break;
                    }
                }
                if (method != null)
                    method.Invoke(bo, null);
            }
            catch (Exception ex)
            {
                TraceCardHook("ReloadGroupList", ex);
            }
            (pm as PMDesktop)?.FCtrl<LiveGridControl>("gridBudgetMainGroup")?.RefreshData();
        }
    }
}
