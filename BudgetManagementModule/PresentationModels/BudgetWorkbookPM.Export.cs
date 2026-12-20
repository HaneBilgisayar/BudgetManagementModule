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
        sealed class PrintValueConverter : IMultiValueConverter
        {
            readonly Func<DataRowView, string, object> _convert;

            public PrintValueConverter(Func<DataRowView, string, object> convert)
            {
                _convert = convert;
            }

            public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            {
                DataRowView row = values.Length > 0 ? values[0] as DataRowView : null;
                string field = values.Length > 1 ? values[1] as string : null;
                return _convert(row, field) ?? DependencyProperty.UnsetValue;
            }

            public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            {
                throw new NotSupportedException();
            }
        }

        static Brush BrushOf(string hex)
        {
            Brush brush = (Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }

        static MultiBinding PrintBinding(Func<DataRowView, string, object> convert)
        {
            MultiBinding binding = new MultiBinding { Converter = new PrintValueConverter(convert) };
            binding.Bindings.Add(new Binding("RowData.Row"));
            binding.Bindings.Add(new Binding("Column.FieldName"));
            return binding;
        }

        Style PrintStyle(TableView view, WorkbookResult result)
        {
            Style baseStyle = view.TryFindResource(new TableViewThemeKeyExtension { ResourceKey = TableViewThemeKeys.DefaultPrintCellStyle }) as Style;
            Style style = baseStyle == null ? new Style(typeof(TextEdit)) : new Style(typeof(TextEdit), baseStyle);
            WorkbookTheme theme = result.Page.Theme;
            Dictionary<DataRow, bool> stripes = new Dictionary<DataRow, bool>();
            int detail = 0;
            foreach (DataRow row in result.Table.Rows)
            {
                bool isDetail = BudgetDb.Str(row[WorkbookTable.KindColumn]) == WorkbookKinds.Detail;
                stripes[row] = isDetail && detail % 2 == 1;
                if (isDetail)
                    detail++;
            }
            Dictionary<string, WorkbookColumn> columns = result.Columns.ToDictionary(c => c.Field, StringComparer.Ordinal);

            style.Setters.Add(new Setter(Control.BackgroundProperty, PrintBinding((row, field) =>
            {
                if (row == null)
                    return null;
                string kind = BudgetDb.Str(row[WorkbookTable.KindColumn]);
                columns.TryGetValue(field ?? string.Empty, out WorkbookColumn column);
                if (theme == WorkbookTheme.Cover)
                    return BrushOf(WorkbookPalette.CoverPrintBack(kind, column?.IsActual == true, stripes.TryGetValue(row.Row, out bool stripe) && stripe));
                RowLook look = WorkbookPalette.Look(theme, kind, BudgetDb.Str(row[WorkbookTable.ToneColumn]));
                if (look != null)
                    return BrushOf(look.Back);
                if (!string.IsNullOrEmpty(column?.CellBack))
                    return BrushOf(column.CellBack);
                return BrushOf(stripes.TryGetValue(row.Row, out bool band) && band ? "#F5F8FB" : "#FFFFFF");
            })));
            style.Setters.Add(new Setter(Control.ForegroundProperty, PrintBinding((row, field) =>
            {
                if (row == null)
                    return null;
                string kind = BudgetDb.Str(row[WorkbookTable.KindColumn]);
                if (theme == WorkbookTheme.Cover)
                    return BrushOf("#1E293B");
                RowLook look = WorkbookPalette.Look(theme, kind, BudgetDb.Str(row[WorkbookTable.ToneColumn]));
                return BrushOf(string.IsNullOrEmpty(look?.Fore) ? "#1E293B" : look.Fore);
            })));
            style.Setters.Add(new Setter(Control.FontWeightProperty, PrintBinding((row, field) =>
            {
                if (row == null)
                    return null;
                string kind = BudgetDb.Str(row[WorkbookTable.KindColumn]);
                bool bold = theme == WorkbookTheme.Cover
                    ? WorkbookPalette.CoverPrintBold(kind)
                    : WorkbookPalette.Look(theme, kind, BudgetDb.Str(row[WorkbookTable.ToneColumn]))?.IsBold == true;
                return bold ? FontWeights.Bold : FontWeights.Normal;
            })));
            return style;
        }

        void Preview()
        {
            if (_current == null)
                return;
            GridControl grid = FCtrl<GridControl>(GridName);
            if (!(grid?.View is TableView view))
                return;
            try
            {
                view.PrintCellStyle = PrintStyle(view, _current);
            }
            catch
            {
                view.ClearValue(TableView.PrintCellStyleProperty);
            }
            view.ShowPrintPreview(ActiveViewControl, _current.Title, _current.Title + " - " + Subtitle(State));
        }

        void ExportExcel()
        {
            if (_selectedPage == null)
                return;
            bool all = Confirm(Text("Tüm sayfalar Excel'e aktarılsın mı? Hayır seçilirse yalnız açık sayfa aktarılır."));
            string fileName = all || _current == null
                ? Text("Bütçe Rapor Kitabı") + " " + Year.ToString(CultureInfo.InvariantCulture) + ".xlsx"
                : _current.ExcelName ?? _current.Title + " " + Year.ToString(CultureInfo.InvariantCulture) + ".xlsx";
            List<WorkbookResult> results = new List<WorkbookResult>();
            try
            {
                if (all)
                {
                    foreach (IWorkbookPage page in Pages)
                    {
                        WorkbookContext context = Context(page);
                        if (!context.State.NoMonthSelected)
                            results.Add(page.Build(context));
                    }
                }
                else if (_current != null)
                    results.Add(_current);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }

            string path = ExcelWrite.Prepare(fileName);
            string error = BudgetWorkbookExcel.Save(path, results, r => Subtitle(StateOf(r.Page)));
            if (error != null)
            {
                Warn(error);
                return;
            }
            ExcelWrite.Show(path);
        }

    }
}
