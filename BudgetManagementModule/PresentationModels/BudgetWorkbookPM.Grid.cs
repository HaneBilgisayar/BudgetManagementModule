using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using DevExpress.Utils;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using DevExpress.Xpf.Grid.Themes;
using Microsoft.Win32;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{

    public partial class BudgetWorkbookPM : BudgetPMBase
    {
        static string Xaml(string body)
        {
            return "<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
                   "xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" " + body + "</Style>";
        }

        static void AppendSetters(StringBuilder sb, RowLook look, bool withBack = true)
        {
            if (withBack && !string.IsNullOrEmpty(look.Back))
                sb.Append("<Setter Property=\"Background\" Value=\"").Append(look.Back).Append("\"/>");
            if (!string.IsNullOrEmpty(look.Fore))
                sb.Append("<Setter Property=\"Foreground\" Value=\"").Append(look.Fore).Append("\"/>");
            if (!string.IsNullOrEmpty(look.Weight))
                sb.Append("<Setter Property=\"FontWeight\" Value=\"").Append(look.Weight).Append("\"/>");
            if (look.Italic)
                sb.Append("<Setter Property=\"FontStyle\" Value=\"Italic\"/>");
        }

        static void AppendTriggers(StringBuilder sb, WorkbookTheme theme, string prefix)
        {
            foreach (KeyValuePair<string, RowLook> tone in WorkbookPalette.Tones(theme))
            {
                sb.Append("<DataTrigger Binding=\"{Binding ").Append(prefix).Append("Tone}\" Value=\"").Append(tone.Key).Append("\">");
                AppendSetters(sb, tone.Value);
                sb.Append("</DataTrigger>");
            }
            foreach (KeyValuePair<string, RowLook> kind in WorkbookPalette.Kinds(theme))
            {
                sb.Append("<DataTrigger Binding=\"{Binding ").Append(prefix).Append("Kind}\" Value=\"").Append(kind.Key).Append("\">");
                AppendSetters(sb, kind.Value);
                sb.Append("</DataTrigger>");
            }
        }

        static Style RowStyle(WorkbookTheme theme)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("TargetType=\"{x:Type dxg:RowControl}\"><Style.Triggers>");
            AppendTriggers(sb, theme, "Row.");
            sb.Append("</Style.Triggers>");
            return (Style)XamlReader.Parse(Xaml(sb.ToString()));
        }

        /// <summary>Özellik hedef tipte varsa yazılır. FontWeight ekli özelliktir; XAML ayrıştırıcısı LightweightCellEditor üzerinde onu kuramıyordu.</summary>
        static bool CanSet(Type target, DependencyProperty property)
        {
            if (target == null || property == null || property.OwnerType == null)
                return false;
            if (property.OwnerType.IsAssignableFrom(target))
                return true;
            return property.OwnerType.GetMethod("Get" + property.Name, new[] { typeof(DependencyObject) }) != null;
        }

        static void Set(SetterBaseCollection setters, Type target, DependencyProperty property, object value)
        {
            if (value != null && CanSet(target, property))
                setters.Add(new Setter(property, value));
        }

        static void SetLook(SetterBaseCollection setters, Type target, RowLook look)
        {
            if (!string.IsNullOrEmpty(look.Back))
                Set(setters, target, Control.BackgroundProperty, BrushOf(look.Back));
            if (!string.IsNullOrEmpty(look.Fore))
                Set(setters, target, TextElement.ForegroundProperty, BrushOf(look.Fore));
            if (look.Weight == "Bold")
                Set(setters, target, TextElement.FontWeightProperty, FontWeights.Bold);
            else if (look.Weight == "SemiBold")
                Set(setters, target, TextElement.FontWeightProperty, FontWeights.SemiBold);
            if (look.Italic)
                Set(setters, target, TextElement.FontStyleProperty, FontStyles.Italic);
        }

        static void AddLookTriggers(Style style, WorkbookTheme theme, string prefix)
        {
            Type target = style.TargetType;
            foreach (KeyValuePair<string, RowLook> tone in WorkbookPalette.Tones(theme))
            {
                DataTrigger trigger = new DataTrigger { Binding = new Binding(prefix + "Tone"), Value = tone.Key };
                SetLook(trigger.Setters, target, tone.Value);
                if (trigger.Setters.Count > 0)
                    style.Triggers.Add(trigger);
            }
            foreach (KeyValuePair<string, RowLook> kind in WorkbookPalette.Kinds(theme))
            {
                DataTrigger trigger = new DataTrigger { Binding = new Binding(prefix + "Kind"), Value = kind.Key };
                SetLook(trigger.Setters, target, kind.Value);
                if (trigger.Setters.Count > 0)
                    style.Triggers.Add(trigger);
            }
        }

        static Style CellStyle(WorkbookTheme theme, WorkbookColumn column)
        {
            Type target = typeof(LightweightCellEditor);
            Style style = new Style(target);
            if (!string.IsNullOrEmpty(column.CellBack))
                Set(style.Setters, target, Control.BackgroundProperty, BrushOf(column.CellBack));
            if (column.Bold)
                Set(style.Setters, target, TextElement.FontWeightProperty, FontWeights.Bold);
            if (!string.IsNullOrEmpty(column.CellBack))
                AddLookTriggers(style, theme, "RowData.Row.");
            return style;
        }

        /// <summary>
        /// Başlık metni string kalır (alan adı bozulmasın). Renk DataTemplate içinde sabit yazıyla verilir; Binding kullanılmaz.
        /// </summary>
        static DataTemplate HeaderTemplate(string caption, string back, string fore)
        {
            Brush backBrush = BrushOf(string.IsNullOrEmpty(back) ? WorkbookPalette.HeaderBack(WorkbookTheme.Cover) : back);
            Brush foreBrush = BrushOf(string.IsNullOrEmpty(fore) ? WorkbookPalette.HeaderFore(WorkbookTheme.Cover) : fore);

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, backBrush);
            border.SetValue(Border.PaddingProperty, new Thickness(4, 3, 4, 3));
            border.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);

            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetValue(TextBlock.TextProperty, caption ?? string.Empty);
            text.SetValue(TextBlock.ForegroundProperty, foreBrush);
            text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            text.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
            text.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            border.AppendChild(text);
            return new DataTemplate { VisualTree = border };
        }

        void BindGrid(WorkbookResult result)
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null)
                return;

            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                _columns = new Dictionary<string, WorkbookColumn>(StringComparer.Ordinal);
                if (result == null)
                    return;

                WorkbookTheme theme = result.Page.Theme;
                bool editable = result.Page is IWorkbookEditor;
                if (grid.View is TableView view)
                {
                    view.RowStyle = RowStyle(theme);
                    view.AllowEditing = editable;
                }
                grid.ContextMenu = (result.Page.Features & WorkbookFeatures.AccountMenu) == WorkbookFeatures.AccountMenu ? BuildContextMenu() : null;

                bool freeze = result.Columns.Count(c => c.IsNumber) > 4;
                string headerBack = WorkbookPalette.HeaderBack(theme);
                string headerFore = WorkbookPalette.HeaderFore(theme);
                foreach (WorkbookColumn column in result.Columns)
                {
                    _columns[column.Field] = column;
                    string colBack = column.HeaderBack ?? headerBack;
                    string colFore = column.HeaderFore ?? headerFore;
                    GridColumn gridColumn = new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        AllowSorting = DefaultBoolean.False,
                        AllowColumnFiltering = DefaultBoolean.False,
                        ReadOnly = !column.Editable,
                        Fixed = column.Fixed && freeze ? FixedStyle.Left : FixedStyle.None
                    };
                    if (column.IsNumber)
                        gridColumn.EditSettings = new TextEditSettings { HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right };
                    try
                    {
                        if (!string.IsNullOrEmpty(column.CellBack) || column.Bold)
                            gridColumn.CellStyle = CellStyle(theme, column);
                        gridColumn.HeaderTemplate = HeaderTemplate(column.Caption, colBack, colFore);
                    }
                    catch (Exception ex)
                    {
                        StatusText = Text("Kolon başlık stili kurulamadı.") + " " + column.Caption + ": " + ex.Message;
                    }
                    grid.Columns.Add(gridColumn);
                }
                BudgetGridMenu.Bind(grid, result.Table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        DataRow GridRow(int listSourceIndex)
        {
            DataView view = _current?.Table.DefaultView;
            return view != null && listSourceIndex >= 0 && listSourceIndex < view.Count ? view[listSourceIndex].Row : null;
        }

        static readonly HashSet<string> LabelOnlyKinds = new HashSet<string> { WorkbookKinds.Header, WorkbookKinds.Section, WorkbookKinds.Place, WorkbookKinds.Grand };

        void Grid_CustomColumnDisplayText(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (_current == null || e.Column == null || !_columns.TryGetValue(e.Column.FieldName, out WorkbookColumn column) || !column.IsNumber)
                return;
            DataRow row = GridRow(e.ListSourceIndex);
            if (e.Value == null || e.Value == DBNull.Value)
            {
                string kind = row == null ? string.Empty : BudgetDb.Str(row[WorkbookTable.KindColumn]);
                e.DisplayText = LabelOnlyKinds.Contains(kind) ? string.Empty : column.NullText;
                return;
            }
            if (!(e.Value is decimal value))
                return;
            string format = column.Format;
            if (string.IsNullOrEmpty(format) && row != null)
                format = BudgetDb.Str(row[WorkbookTable.FormatColumn]);
            e.DisplayText = WorkbookFormats.Text(value, format);
        }

        DataRow FocusedRow()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            return (grid?.CurrentItem as DataRowView)?.Row;
        }

        void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            GridControl grid = sender as GridControl;
            if (!(grid?.View is TableView view))
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit != null && hit.InRow)
                view.FocusedRowHandle = hit.RowHandle;
        }

        void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(_selectedPage is IWorkbookToggle toggle))
                return;
            DataRow row = FocusedRow();
            if (row != null && toggle.Toggle(Context(_selectedPage), row))
                Show();
        }

        void View_ShowingEditor(object sender, ShowingEditorEventArgs e)
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            DataRow row = (grid?.GetRow(e.RowHandle) as DataRowView)?.Row;
            e.Cancel = !(_selectedPage is IWorkbookEditor editor) || row == null || e.Column == null || !editor.CanEdit(Context(_selectedPage), row, e.Column.FieldName);
        }

        void View_CellValueChanged(object sender, CellValueChangedEventArgs e)
        {
            if (!(_selectedPage is IWorkbookEditor editor) || e.Column == null)
                return;
            GridControl grid = FCtrl<GridControl>(GridName);
            DataRow row = (grid?.GetRow(e.RowHandle) as DataRowView)?.Row;
            if (row == null)
                return;
            decimal value;
            try
            {
                value = e.Value == null || e.Value == DBNull.Value ? 0m : Convert.ToDecimal(e.Value, BudgetManagementConsts.Turkish);
            }
            catch
            {
                Warn(Text("Geçerli bir tutar girin."));
                Show();
                return;
            }
            string error = editor.Save(Context(_selectedPage), row, e.Column.FieldName, value);
            if (error != null)
                Warn(error);
            Application.Current?.Dispatcher.BeginInvoke(new Action(Show));
        }

    }
}
