using BudgetManagementModule.Common;
using BudgetManagementModule.Parameters;
using BudgetManagementModule.Services;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Localization;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DevExpress.Data.Filtering;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        void OnCoverFieldGridLoaded(object sender, RoutedEventArgs e)
        {
            AllowCostCode(sender as LiveGridControl);
            BindCoverFieldColumns();
        }

        static void AllowCostCode(LiveGridControl grid)
        {
            if (grid?.Columns == null)
                return;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null || column.FieldName != "ActualField")
                    continue;
                ComboBoxEditSettings combo = column.EditSettings as ComboBoxEditSettings;
                if (combo != null)
                    combo.IsTextEditable = true;
            }
        }

        void OnCoverFieldShowingEditor(object sender, ShowingEditorEventArgs e)
        {
            LiveGridControl grid = FCtrl("CoverFieldGrid") as LiveGridControl;
            DataRowView item = grid == null ? null : grid.GetRow(e.RowHandle) as DataRowView;
            if (item == null)
                return;
            if (LockedOf(item.Row))
            {
                e.Cancel = true;
                return;
            }
            if (e.Column != null && e.Column.FieldName == "ReportTitle" && !CostField(item.Row))
                e.Cancel = true;
            if (e.Column != null && e.Column.FieldName == "Formula" && CoverFieldMap.DefaultFormula(Cell(item.Row, "Code")).Length == 0)
                e.Cancel = true;
            if (e.Cancel || e.Column == null)
                return;
            if (e.Column.FieldName != "BudgetField" && e.Column.FieldName != "ActualField")
                return;
        }

        void OnCoverFieldShownEditor(object sender, EditorEventArgs e)
        {
            TableView view = sender as TableView;
            if (view == null || e == null || e.Column == null)
                return;
            if (e.Column.FieldName != "BudgetField" && e.Column.FieldName != "ActualField")
                return;
            BindCoverEditor(view, e.Column);
            PopupBaseEdit popup = view.ActiveEditor as PopupBaseEdit;
            if (popup == null)
                return;
            popup.PopupOpening -= OnCoverPopupOpening;
            popup.PopupOpening += OnCoverPopupOpening;
        }

        void OnCoverPopupOpening(object sender, OpenPopupEventArgs e)
        {
            LiveGridControl grid = FCtrl("CoverFieldGrid") as LiveGridControl;
            if (grid == null)
                return;
            BindCoverEditor(grid.View as TableView, grid.CurrentColumn as GridColumn);
        }

        void BindCoverEditor(TableView view, GridColumn column)
        {
            if (view == null || column == null || view.ActiveEditor == null)
                return;
            if (column.FieldName != "BudgetField" && column.FieldName != "ActualField")
                return;
            LiveGridControl grid = FCtrl("CoverFieldGrid") as LiveGridControl;
            DataRowView item = grid == null ? null : grid.GetRow(view.FocusedRowHandle) as DataRowView;
            if (item == null)
                return;
            string group = NormalizeGroup(Cell(item.Row, "Group"));
            LookUpEditBase lookup = view.ActiveEditor as LookUpEditBase;
            if (lookup == null)
                return;
            DataTable choices = CoverChoiceTable(column.FieldName == "ActualField" ? "ActualCoverFieldList" : "BudgetCoverFieldList");
            if (choices != null && !ReferenceEquals(lookup.ItemsSource, choices))
            {
                object current = lookup.EditValue;
                lookup.ItemsSource = choices;
                lookup.DisplayMember = "Display";
                lookup.ValueMember = "Value";
                lookup.EditValue = current;
            }
            lookup.FilterCriteria = group.Length == 0
                ? CriteriaOperator.Parse("[Value] = ''")
                : CriteriaOperator.Parse("[Group] = ? Or [Value] = ''", group);
        }

        void OnCoverFieldHiddenEditor(object sender, EditorEventArgs e)
        {
            RestoreCoverChoices(e == null ? null : e.Column);
        }

        void OnCoverFieldValueChanged(object sender, CellValueChangedEventArgs e)
        {
            if (_applyingReportCards || _shiftingReportSort || e.Column == null)
                return;
            if (e.Column.FieldName == "ReportSort")
            {
                ShiftReportSort(e);
                return;
            }
            if (e.Column.FieldName == "Group")
            {
                LiveGridControl fields = FCtrl("CoverFieldGrid") as LiveGridControl;
                DataRowView groupRow = fields == null ? null : fields.GetRow(e.RowHandle) as DataRowView;
                if (groupRow == null)
                    return;
                string group = Convert.ToString(e.Value) ?? "";
                KeepCoverChoice(groupRow.Row, "BudgetField", group);
                KeepCoverChoice(groupRow.Row, "ActualField", group);
                return;
            }
            if (e.Column.FieldName == "BudgetField")
            {
                OfferReportCard(e.RowHandle);
                return;
            }
            if (e.Column.FieldName != "ActualField")
                return;
            LiveGridControl grid = FCtrl("CoverFieldGrid") as LiveGridControl;
            DataRowView item = grid == null ? null : grid.GetRow(e.RowHandle) as DataRowView;
            if (grid == null || item == null || !CostField(item.Row))
                return;
            TableView view = sender as TableView;
            GridColumn title = null;
            foreach (GridColumn column in grid.Columns)
            {
                if (column != null && column.FieldName == "ReportTitle")
                    title = column;
            }
            if (view == null || title == null)
                return;
            int handle = e.RowHandle;
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                view.FocusedRowHandle = handle;
                grid.CurrentColumn = title;
                view.ShowEditor();
            }), DispatcherPriority.Input);
        }

        bool _shiftingReportSort;

        void ShiftReportSort(CellValueChangedEventArgs e)
        {
            int next = Whole(e.Value);
            if (next <= 0 || next == Whole(e.OldValue) || _coverFields == null)
                return;
            LiveGridControl grid = FCtrl("CoverFieldGrid") as LiveGridControl;
            DataRowView item = grid == null ? null : grid.GetRow(e.RowHandle) as DataRowView;
            DataRow current = item == null ? null : item.Row;
            if (current == null)
                return;
            bool taken = false;
            foreach (DataRow row in CurrentRows(_coverFields))
            {
                if (row == current)
                    continue;
                if (Whole(row["ReportSort"]) == next)
                    taken = true;
            }
            if (!taken)
                return;
            _shiftingReportSort = true;
            try
            {
                foreach (DataRow row in CurrentRows(_coverFields))
                {
                    if (row == current)
                        continue;
                    int sort = Whole(row["ReportSort"]);
                    if (sort >= next)
                        row["ReportSort"] = sort + 1;
                }
            }
            finally
            {
                _shiftingReportSort = false;
            }
        }

        static int Whole(object value)
        {
            if (value == null || value == DBNull.Value)
                return 0;
            if (value is int)
                return (int)value;
            if (value is short)
                return (short)value;
            if (value is long)
                return (int)(long)value;
            if (value is decimal)
                return (int)(decimal)value;
            if (value is double)
                return (int)(double)value;
            int number;
            return int.TryParse(Convert.ToString(value), out number) ? number : 0;
        }

        bool CostField(DataRow row)
        {
            string field = Cell(row, "ActualField");
            if (field.Length == 0 || _coverFields == null)
                return false;
            foreach (DataRow other in CurrentRows(_coverFields))
            {
                if (string.Equals(Cell(other, "Marker"), "MASRAFYERİ", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Cell(other, "Code"), field, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        void PreviewCoverFields()
        {
            LiveGridControl fields = FCtrl("CoverFieldGrid") as LiveGridControl;
            TableView open = fields == null ? null : fields.View as TableView;
            if (open != null)
            {
                open.CommitEditing();
                open.CloseEditor();
            }
            string error = ValidateCoverRows();
            if (string.IsNullOrEmpty(error))
                error = ValidateCoverFields();
            if (string.IsNullOrEmpty(error))
                error = CoverRowTitle.Validate(_coverTitles);
            if (!string.IsNullOrEmpty(error))
            {
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                return;
            }
            bool actual = CoverFieldPreviewMode == 1;
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            int year = BudgetSettings.WorkingYear;
            string note;
            DataTable table;
            try
            {
                DataTable cover = actual ? _actualCover : _budgetCover;
                table = CoverFieldPreview.Build(companyId, year, actual, CoverRowXml.FromTable(cover), CoverFieldMap.FromTable(_coverFields), CoverRowTitle.FromTable(_coverTitles), out note);
            }
            catch (Exception ex)
            {
                SysMng.ActWndMng.ShowMsg(ex.Message, ConstantStr.Warning);
                return;
            }
            string heading = actual ? "FİİLİ KAPAK" : "BÜTÇE KAPAK";
            string company = CoverCompanyName();
            string banner = BudgetTitle.Words(string.IsNullOrEmpty(company)
                ? year + " " + heading
                : year + " " + company + " " + heading);
            LiveGridControl grid = new LiveGridControl
            {
                AutoGenerateColumns = AutoGenerateColumnsMode.None,
                ItemsSource = table.DefaultView,
                ShowBorder = false,
                AllowNewRow = false,
                AllowDeleteRow = false,
                EnableSaveLayout = false
            };
            TableView view = new TableView
            {
                AllowEditing = false,
                ShowGroupPanel = false,
                NavigationStyle = GridViewNavigationStyle.Row,
                ShowColumnHeaders = true
            };
            grid.View = view;
            AddCoverColumn(grid, "Sira", "Sıra", 70, true);
            AddCoverColumn(grid, "Kod", "Kod", 110, true);
            AddCoverColumn(grid, "Kalem", "Kalem", 240, true);
            for (int month = 1; month <= 12; month++)
                AddCoverColumn(grid, "M" + month.ToString(System.Globalization.CultureInfo.InvariantCulture), CoverFieldPreview.MonthCaption(month), 110, false);
            AddCoverColumn(grid, "Total", "Toplam", 120, false);
            BudgetScreenGrid.Apply(grid, false);

            Grid panel = new Grid { Margin = new Thickness(6, 4, 6, 6) };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock title = new TextBlock
            {
                Text = banner,
                FontWeight = FontWeights.Bold,
                FontSize = 16,
                Margin = new Thickness(0, 0, 0, 4),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(title, 0);
            Grid.SetRow(grid, 1);
            TextBlock caption = new TextBlock
            {
                Text = note,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(caption, 2);
            panel.Children.Add(title);
            panel.Children.Add(grid);
            panel.Children.Add(caption);
            Window window = new Window
            {
                Title = banner,
                Width = 1280,
                Height = 720,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = panel
            };
            if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow != window)
                window.Owner = Application.Current.MainWindow;
            window.ShowDialog();
        }

        static void AddCoverColumn(LiveGridControl grid, string field, string caption, double width, bool frozen)
        {
            grid.Columns.Add(new GridColumn
            {
                FieldName = field,
                Header = caption,
                Width = new GridColumnWidth(width),
                AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                ReadOnly = true,
                Fixed = frozen ? FixedStyle.Left : FixedStyle.None
            });
        }

        static string CoverCompanyName()
        {
            object company = BudgetDb.Session?.ActiveCompany;
            if (company == null)
                return "";
            System.Reflection.PropertyInfo property = company.GetType().GetProperty("CompanyName")
                ?? company.GetType().GetProperty("Name");
            string name = property?.GetValue(company) as string;
            return string.IsNullOrWhiteSpace(name) ? "" : name.Trim();
        }

        void LoadCoverRows()
        {
            string budgetError;
            string actualError;
            _budgetCover = CoverRowXml.Table(CoverRowXml.Open(BudgetManagementParameters.BudgetCoverRowXml, "Bütçe Kapak", out budgetError));
            _actualCover = CoverRowXml.Table(CoverRowXml.Open(BudgetManagementParameters.ActualCoverRowXml, "Fiili Kapak", out actualError));
            if (!string.IsNullOrEmpty(budgetError))
                SysMng.ActWndMng.ShowMsg(budgetError, ConstantStr.Warning);
            if (!string.IsNullOrEmpty(actualError))
                SysMng.ActWndMng.ShowMsg(actualError, ConstantStr.Warning);
            WatchCoverFields(_budgetCover);
            WatchCoverFields(_actualCover);
            RefreshCoverFieldLookups();
        }

        void WatchCoverFields(DataTable table)
        {
            if (table == null)
                return;
            table.ColumnChanged += OnCoverFieldSourceChanged;
            table.RowDeleted += OnCoverFieldSourceChanged;
        }

        bool _coverLookupQueued;

        void OnCoverFieldSourceChanged(object sender, EventArgs e)
        {
            if (_coverLookupQueued)
                return;
            _coverLookupQueued = true;
            Dispatcher dispatcher = Application.Current == null ? null : Application.Current.Dispatcher;
            if (dispatcher == null)
            {
                _coverLookupQueued = false;
                RefreshCoverFieldLookups();
                return;
            }
            dispatcher.BeginInvoke(new Action(() =>
            {
                _coverLookupQueued = false;
                RefreshCoverFieldLookups();
            }), DispatcherPriority.Background);
        }

        void RefreshCoverFieldLookups()
        {
            EnsureCoverFieldGroupList();
            SetCoverFieldLookup("BudgetCoverFieldList", _coverTitles, false, "Title", null);
            SetCoverFieldLookup("ActualCoverFieldList", _actualCover, true, "Name", _coverTitles);
            BindCoverFieldColumns();
        }

        void BindCoverFieldColumns()
        {
            LiveGridControl grid = FCtrl("CoverFieldGrid") as LiveGridControl;
            if (grid == null || grid.Columns == null)
                return;
            foreach (GridColumn column in grid.Columns)
                RestoreCoverChoices(column);
        }

        void FillEmptyGroups()
        {
            if (_coverFields == null)
                return;
            foreach (DataRow row in CurrentRows(_coverFields))
            {
                if (Cell(row, "Group").Length > 0)
                    continue;
                row["Group"] = DefaultCoverGroup(row);
            }
        }

        static string DefaultCoverGroup(DataRow row)
        {
            string code = Cell(row, "Code");
            if (code.Length > 0)
                return CoverListGroup(code, Cell(row, "Name"));
            string marker = Cell(row, "Marker");
            if (string.Equals(marker, "Gelirler", StringComparison.OrdinalIgnoreCase))
                return "Gelir";
            if (string.Equals(marker, "Giderler", StringComparison.OrdinalIgnoreCase))
                return "Gider";
            if (string.Equals(marker, "Hizmet", StringComparison.OrdinalIgnoreCase) || string.Equals(marker, "Döviz", StringComparison.OrdinalIgnoreCase))
                return "Baslik";
            return "";
        }

        void KeepCoverChoice(DataRow row, string field, string group)
        {
            group = NormalizeGroup(group);
            string code = Cell(row, field);
            if (CoverChoiceInGroup(field, code, group))
                return;
            row[field] = "";
        }

        void LoadCoverFields()
        {
            string error;
            _coverFields = CoverFieldMap.Table(CoverFieldMap.Open(BudgetManagementParameters.CoverFieldMapXml, out error));
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
            FillEmptyGroups();
            if (_coverFields != null)
                _coverFields.AcceptChanges();
            ApplyCostCenterReportCards();
            OnPropertyChanged(nameof(CoverFieldView));
            RefreshCoverFieldLookups();
        }

        string ValidateCoverFields()
        {
            List<string> budget = CoverCodes(_budgetCover);
            List<string> actual = CoverCodes(_actualCover);
            foreach (string code in CoverTitleCodes())
            {
                budget.Add(code);
                actual.Add(code);
            }
            foreach (string code in StatementCodes())
            {
                budget.Add(code);
                actual.Add(code);
            }
            foreach (string code in FormulaCodes())
            {
                budget.Add(code);
                actual.Add(code);
            }
            return CoverFieldMap.Validate(_coverFields, budget, actual);
        }

        void CopyBudgetCoverFields()
        {
            LiveGridControl fields = FCtrl("CoverFieldGrid") as LiveGridControl;
            TableView view = fields == null ? null : fields.View as TableView;
            if (view != null)
            {
                view.CommitEditing();
                view.CloseEditor();
            }
            if (_coverFields == null)
                return;
            int copied = 0;
            int locked = 0;
            foreach (DataRow row in CurrentRows(_coverFields))
            {
                string budget = Cell(row, "BudgetField");
                if (budget.Length == 0)
                    continue;
                if (LockedOf(row))
                {
                    locked++;
                    continue;
                }
                if (string.Equals(Cell(row, "ActualField"), budget, StringComparison.OrdinalIgnoreCase))
                    continue;
                row["ActualField"] = budget;
                copied++;
            }
            string message = copied.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + SLanguage.GetString("satırın bütçe kapak alanı fiili alana yazıldı.");
            if (locked > 0)
                message += " " + locked.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + SLanguage.GetString("kilitli satır durdu.");
            if (copied == 0 && locked == 0)
                message = SLanguage.GetString("Kopyalanacak dolu bütçe kapak alanı yok.");
            SysMng.ActWndMng.ShowMsg(message, ConstantStr.Warning);
        }

        void StoreCoverFields()
        {
            if (BudgetManagementParameters == null)
                return;
            BudgetManagementParameters.CoverFieldMapXml = CoverFieldMap.Write(CoverFieldMap.FromTable(_coverFields));
        }

        static List<string> CoverCodes(DataTable table)
        {
            List<string> codes = new List<string>();
            foreach (DataRow row in CurrentRows(table))
            {
                string code = Cell(row, "Code");
                if (code.Length > 0)
                    codes.Add(code);
            }
            return codes;
        }

        string ValidateCoverRows()
        {
            string error = CoverRowXml.Validate(_budgetCover, "Bütçe Kapak");
            if (!string.IsNullOrEmpty(error))
                return error;
            return CoverRowXml.Validate(_actualCover, "Fiili Kapak");
        }

        void StoreCoverRows()
        {
            if (BudgetManagementParameters == null)
                return;
            BudgetManagementParameters.BudgetCoverRowXml = CoverRowXml.Write(CoverRowXml.FromTable(_budgetCover), CoverRowXml.Budget);
            BudgetManagementParameters.ActualCoverRowXml = CoverRowXml.Write(CoverRowXml.FromTable(_actualCover), CoverRowXml.Actual);
        }

        string ReplaceBudgetCoverParameter()
        {
            if (BudgetManagementParameters == null)
                return null;
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            string label = BudgetManagementParameters.FieldLabel(28) ?? "Bütçe Kapak Satır Tanımı";
            return BudgetDb.Execute(@"
DELETE FROM Erp_Parameter
 WHERE PrmGroup = @Group AND PrmId = 28
   AND ((@Company IS NULL AND CompanyId IS NULL) OR (@Company IS NOT NULL AND (CompanyId = @Company OR CompanyId IS NULL)));
INSERT INTO Erp_Parameter (PrmGroup, PrmId, CompanyId, WorkplaceId, PrmValue, Explanation, IsDeleted, InsertedAt)
VALUES (@Group, 28, @Company, NULL, @Value, @Explanation, 0, GETDATE());",
                BudgetDb.Args(
                    "Group", (int)Modules.ExternalModule37,
                    "Company", BudgetDb.DbValue(companyId),
                    "Value", BudgetManagementParameters.BudgetCoverRowXml ?? "",
                    "Explanation", SLanguage.GetString(label)));
        }
    }
}
