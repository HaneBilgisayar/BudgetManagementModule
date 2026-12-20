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
    }
}
