using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.PresentationModels;
using Sentez.Localization;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Windows;
using System.Windows.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        void PreviewFormulas()
        {
            string error = ValidateFormulas();
            if (!string.IsNullOrEmpty(error))
            {
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                return;
            }
            List<BudgetReportFormulas.Spec> specs = new List<BudgetReportFormulas.Spec>();
            foreach (DataRow row in CurrentFormulaRows())
            {
                string code = Cell(row, "Code");
                string formula = Cell(row, "Formula");
                if (code.Length == 0 && formula.Length == 0)
                    continue;
                int sort = 0;
                int.TryParse(Cell(row, "SortOrder"), out sort);
                specs.Add(new BudgetReportFormulas.Spec
                {
                    Code = code,
                    Name = Cell(row, "Name"),
                    Formula = formula,
                    YearRule = YearRuleOf(Cell(row, "YearRule")),
                    LineCode = Cell(row, "LineCode"),
                    SortOrder = sort
                });
            }
            specs.Sort((left, right) => left.SortOrder.CompareTo(right.SortOrder));
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            int year = BudgetSettings.WorkingYear;
            string note;
            DataTable table;
            try
            {
                table = BudgetDetailEngine.FormulaPreview(companyId, year, specs, out note);
            }
            catch (Exception ex)
            {
                SysMng.ActWndMng.ShowMsg(ex.Message, ConstantStr.Warning);
                return;
            }
            DataGrid grid = new DataGrid
            {
                ItemsSource = table.DefaultView,
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };
            grid.Columns.Add(new DataGridTextColumn { Header = "Sıra", Binding = new System.Windows.Data.Binding("Sira"), Width = 50 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Kod", Binding = new System.Windows.Data.Binding("Kod"), Width = 90 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Kalem", Binding = new System.Windows.Data.Binding("Kalem"), Width = 180 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Hesaplama", Binding = new System.Windows.Data.Binding("Formul"), Width = 280 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Bütçe", Binding = new System.Windows.Data.Binding("Butce"), Width = 120 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Fiili", Binding = new System.Windows.Data.Binding("Fiili"), Width = 120 });
            DockPanel panel = new DockPanel();
            TextBlock caption = new TextBlock { Text = note, Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(caption, Dock.Top);
            panel.Children.Add(caption);
            panel.Children.Add(grid);
            Window window = new Window
            {
                Title = "Hesaplama önizleme",
                Width = 920,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = panel
            };
            if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow != window)
                window.Owner = Application.Current.MainWindow;
            window.ShowDialog();
        }

        void LoadFormulas()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            _loadedFormulaCodes.Clear();
            _formulas = new DataTable();
            _formulas.Columns.Add("SortOrder", typeof(int));
            _formulas.Columns.Add("Code", typeof(string));
            _formulas.Columns.Add("Name", typeof(string));
            _formulas.Columns.Add("Description", typeof(string));
            _formulas.Columns.Add("Formula", typeof(string));
            _formulas.Columns.Add("YearRule", typeof(string));
            _formulas.Columns.Add("LineCode", typeof(string));
            _formulas.Columns.Add("Section", typeof(string));
            _formulas.Columns.Add("InUse", typeof(bool));
            _formulas.Columns.Add("Locked", typeof(bool));
            _formulas.Columns.Add("OriginalCode", typeof(string));
            _formulas.Columns["InUse"].DefaultValue = true;
            _formulas.Columns["Locked"].DefaultValue = false;
            _formulas.ColumnChanged += OnFormulaChanged;
            if (!BudgetReportFormulas.TableExists())
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; hesaplama formül tablosu (Erp_BudgetReportTotalFormula) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı."), ConstantStr.Warning);
            else if (companyId > 0)
            {
                string seeded = BudgetReportFormulaSeed.Apply(companyId, BudgetDb.UserId);
                if (!string.IsNullOrEmpty(seeded))
                    SysMng.ActWndMng.ShowMsg(seeded, ConstantStr.Warning);
                string missing = BudgetReportFormulaSeed.EnsureMissing(companyId, BudgetDb.UserId);
                if (!string.IsNullOrEmpty(missing))
                    SysMng.ActWndMng.ShowMsg(missing, ConstantStr.Warning);
                string eboran = BudgetReportFormulaSeed.RefreshEboran(companyId, BudgetDb.UserId);
                if (!string.IsNullOrEmpty(eboran))
                    SysMng.ActWndMng.ShowMsg(eboran, ConstantStr.Warning);
                DataTable loaded = BudgetDb.Query("ParameterFormulas", @"
SELECT Code, Name, Description, Formula, YearRule, LineCode, Section, ISNULL(InUse, 1) AS InUse, ISNULL(Locked, 0) AS Locked, ISNULL(SortOrder, 0) AS SortOrder
FROM Erp_BudgetReportTotalFormula WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
ORDER BY SortOrder, Code", BudgetDb.Args("C", companyId));
                foreach (DataRow source in loaded.Rows)
                {
                    DataRow row = _formulas.NewRow();
                    string code = BudgetDb.Str(source["Code"]).Trim();
                    row["SortOrder"] = BudgetDb.Int(source["SortOrder"]);
                    row["Code"] = code;
                    row["Name"] = BudgetDb.Str(source["Name"]).Trim();
                    row["Description"] = BudgetDb.Str(source["Description"]).Trim();
                    row["Formula"] = BudgetDb.Str(source["Formula"]).Trim();
                    row["YearRule"] = BudgetDb.Str(source["YearRule"]).Trim();
                    row["LineCode"] = BudgetDb.Str(source["LineCode"]).Trim();
                    row["Section"] = BudgetDb.Str(source["Section"]).Trim();
                    row["InUse"] = BudgetDb.Int(source["InUse"]) != 0;
                    row["Locked"] = source.Table.Columns.Contains("Locked") && BudgetDb.Int(source["Locked"]) != 0;
                    row["OriginalCode"] = code;
                    _formulas.Rows.Add(row);
                    if (code.Length > 0)
                        _loadedFormulaCodes.Add(code);
                }
            }
            _formulas.AcceptChanges();
            OnPropertyChanged(nameof(FormulaView));
            BindTotalTitles();
            EnsureRowRefs();
            RefreshCoverFieldLookups();
        }

        void LoadDefaultFormulas()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            if (companyId <= 0)
                return;
            if (!BudgetReportFormulas.TableExists())
            {
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; hesaplama formül tablosu (Erp_BudgetReportTotalFormula) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı."), ConstantStr.Warning);
                return;
            }
            if (BudgetReportFormulas.Count(companyId) > 0)
            {
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Formül kayıtları duruyor. Varsayılan yüklenmedi."), ConstantStr.Warning);
                return;
            }
            string seeded = BudgetReportFormulaSeed.Apply(companyId, BudgetDb.UserId);
            if (!string.IsNullOrEmpty(seeded))
            {
                SysMng.ActWndMng.ShowMsg(seeded, ConstantStr.Warning);
                return;
            }
            LoadFormulas();
        }

        string ValidateFormulas()
        {
            if (_formulas == null)
                return null;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool gelir = false;
            bool gd = false;
            bool gc = false;
            foreach (DataRow row in CurrentFormulaRows())
            {
                string code = Cell(row, "Code");
                string name = Cell(row, "Name");
                string line = Cell(row, "LineCode");
                string formula = Cell(row, "Formula");
                string description = Cell(row, "Description");
                string section = Cell(row, "Section");
                string year = YearRuleOf(Cell(row, "YearRule"));
                if (code.Length == 0 && name.Length == 0 && line.Length == 0 && formula.Length == 0 && description.Length == 0 && section.Length == 0)
                    continue;
                if (code.Length == 0 || name.Length == 0 || line.Length == 0 || formula.Length == 0)
                    return SLanguage.GetString("Hesaplama satırında kod, kalem, ızgara ve formül dolu olmalıdır.");
                if (year == null)
                    return SLanguage.GetString("Yıl kuralı Toplam, Yeniden Hesap veya Sıfır Hariç Ortalama olmalıdır.");
                if (!seen.Add(Fold(code)))
                    return SLanguage.GetString("Aynı hesaplama kodu iki satırda duramaz: ") + code;
                if (Fold(code) == "GGTOP") gelir = true;
                if (Fold(code) == "GDTOP") gd = true;
                if (Fold(code) == "GCTOP") gc = true;
            }
            if (_loadedFormulaCodes.Count > 0 && (!gelir || !gd || !gc))
                return SLanguage.GetString("GGTOP, GDTOP ve GÇTOP silinmez.");
            return null;
        }

        bool SaveFormulas()
        {
            if (_formulas == null)
                return true;
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            if (companyId <= 0)
                return true;
            if (!BudgetReportFormulas.TableExists())
                return true;

            HashSet<string> kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in CurrentFormulaRows())
            {
                string code = Cell(row, "Code");
                string name = Cell(row, "Name");
                string line = Cell(row, "LineCode");
                string formula = Cell(row, "Formula");
                string description = Cell(row, "Description");
                string section = Cell(row, "Section");
                if (code.Length == 0 && name.Length == 0 && line.Length == 0 && formula.Length == 0 && description.Length == 0 && section.Length == 0)
                    continue;
                string year = YearRuleOf(Cell(row, "YearRule"));
                int sort = 0;
                int.TryParse(Cell(row, "SortOrder"), out sort);
                string original = Cell(row, "OriginalCode");
                string key = original.Length > 0 ? original : code;
                Dictionary<string, object> args = BudgetDb.Args(
                    "C", companyId,
                    "Code", code,
                    "Key", key,
                    "Name", name,
                    "Description", description,
                    "Line", line,
                    "Formula", formula,
                    "Year", year,
                    "Section", section.Length == 0 ? "Formulas" : section,
                    "Sort", sort,
                    "InUse", Flag(row, "InUse") ? 1 : 0,
                    "Locked", LockedOf(row) ? 1 : 0,
                    "User", BudgetDb.UserId);
                string error = BudgetDb.Execute(@"
UPDATE Erp_BudgetReportTotalFormula
SET Code=@Code, Name=@Name, Description=@Description, LineCode=@Line, Formula=@Formula, YearRule=@Year, Section=@Section, SortOrder=@Sort, InUse=@InUse, Locked=@Locked, UpdatedAt=GETDATE(), UpdatedBy=@User
WHERE CompanyId=@C AND Code=@Key AND ISNULL(IsDeleted,0)=0;
IF @@ROWCOUNT = 0
INSERT INTO Erp_BudgetReportTotalFormula (CompanyId, Code, Name, Description, Formula, YearRule, LineCode, Section, SortOrder, InUse, Locked, InsertedAt, InsertedBy, IsDeleted)
VALUES (@C, @Code, @Name, @Description, @Formula, @Year, @Line, @Section, @Sort, @InUse, @Locked, GETDATE(), @User, 0);", args);
                if (!string.IsNullOrEmpty(error))
                {
                    SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                    return false;
                }
                Dictionary<string, object> totalArgs = BudgetDb.Args(
                    "C", companyId,
                    "Code", code,
                    "Key", key,
                    "Name", name,
                    "Description", description,
                    "Line", line,
                    "Formula", formula,
                    "Year", year,
                    "Section", section.Length == 0 ? "Formulas" : section,
                    "Sort", sort,
                    "Step", MirrorStep(code),
                    "Kind", MirrorKind(code, line),
                    "InUse", Flag(row, "InUse") ? 1 : 0,
                    "User", BudgetDb.UserId);
                string totalError = BudgetDb.Execute(@"
IF OBJECT_ID(N'Erp_BudgetReportTotal', N'U') IS NOT NULL
BEGIN
UPDATE Erp_BudgetReportTotal
SET Code=@Code, Name=@Name, Description=@Description, LineCode=@Line, Formula=@Formula, YearRule=@Year, Section=@Section, SortOrder=@Sort, Step=@Step, ValueKind=@Kind, InUse=@InUse, UpdatedAt=GETDATE(), UpdatedBy=@User
WHERE CompanyId=@C AND Code=@Key AND ISNULL(IsDeleted,0)=0;
IF @@ROWCOUNT = 0
INSERT INTO Erp_BudgetReportTotal (CompanyId, Code, Name, Description, Formula, Step, ParentCode, Section, ValueKind, SortOrder, YearRule, LineCode, InUse, InsertedAt, InsertedBy, IsDeleted)
VALUES (@C, @Code, @Name, @Description, @Formula, @Step, N'', @Section, @Kind, @Sort, @Year, @Line, @InUse, GETDATE(), @User, 0);
END", totalArgs);
                if (!string.IsNullOrEmpty(totalError))
                {
                    SysMng.ActWndMng.ShowMsg(totalError, ConstantStr.Warning);
                    return false;
                }
                kept.Add(code);
            }

            foreach (string old in _loadedFormulaCodes)
            {
                if (kept.Contains(old) || IsSystemCode(old))
                    continue;
                string error = BudgetDb.Execute(@"
UPDATE Erp_BudgetReportTotalFormula SET IsDeleted=1, DeletedAt=GETDATE(), DeletedBy=@User WHERE CompanyId=@C AND Code=@Code AND ISNULL(IsDeleted,0)=0;
IF OBJECT_ID(N'Erp_BudgetReportTotal', N'U') IS NOT NULL
UPDATE Erp_BudgetReportTotal SET IsDeleted=1, DeletedAt=GETDATE(), DeletedBy=@User WHERE CompanyId=@C AND Code=@Code AND Step IN (0, 4) AND ISNULL(IsDeleted,0)=0;
",
                    BudgetDb.Args("C", companyId, "Code", old, "User", BudgetDb.UserId));
                if (!string.IsNullOrEmpty(error))
                {
                    SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                    return false;
                }
            }
            LoadFormulas();
            return true;
        }

        static List<CoverRowXml.Row> _catalogFormulas;

        static List<CoverRowXml.Row> CatalogFormulas()
        {
            if (_catalogFormulas != null)
                return _catalogFormulas;
            _catalogFormulas = new List<CoverRowXml.Row>();
            foreach (CoverRowXml.Row line in CoverRowXml.Catalog())
            {
                if (line == null || !string.Equals(line.Kind, BudgetReportLineKinds.Formula, StringComparison.OrdinalIgnoreCase))
                    continue;
                _catalogFormulas.Add(line);
            }
            return _catalogFormulas;
        }

        static Dictionary<string, int> _formulaRank;

        static int FormulaRank(string code)
        {
            if (_formulaRank == null)
            {
                _formulaRank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int rank = 0;
                foreach (CoverRowXml.Row line in CatalogFormulas())
                {
                    if (line == null || line.Code.Length == 0 || _formulaRank.ContainsKey(line.Code))
                        continue;
                    _formulaRank.Add(line.Code, rank++);
                }
                foreach (BudgetReportFormulaSeed.Row line in BudgetReportFormulaSeed.Defaults)
                {
                    if (line == null || line.Code.Length == 0 || _formulaRank.ContainsKey(line.Code))
                        continue;
                    _formulaRank.Add(line.Code, rank++);
                }
            }
            int found;
            return _formulaRank.TryGetValue(code, out found) ? found : -1;
        }

        List<string> FormulaCodes()
        {
            List<string> codes = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_formulas != null)
            {
                foreach (DataRow row in CurrentRows(_formulas))
                {
                    string code = Cell(row, "Code");
                    if (code.Length > 0 && seen.Add(code))
                        codes.Add(code);
                }
            }
            foreach (CoverRowXml.Row line in CatalogFormulas())
            {
                if (line == null || string.IsNullOrEmpty(line.Code) || !seen.Add(line.Code))
                    continue;
                codes.Add(line.Code);
            }
            foreach (BudgetReportFormulaSeed.Row line in BudgetReportFormulaSeed.Defaults)
            {
                if (line == null || string.IsNullOrEmpty(line.Code) || !seen.Add(line.Code))
                    continue;
                codes.Add(line.Code);
            }
            return codes;
        }

        List<string> StatementCodes()
        {
            List<string> codes = new List<string>();
            if (_coverFields == null)
                return codes;
            foreach (DataRow row in CurrentRows(_coverFields))
            {
                string code = Cell(row, "Code");
                if (StatementLine(code, Cell(row, "Name")))
                    codes.Add(code);
            }
            return codes;
        }

        List<DataRow> CurrentFormulaRows()
        {
            return CurrentRows(_formulas);
        }
    }
}
