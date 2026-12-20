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
using System.Text;
using System.Windows.Controls;
using System.Windows.Media;
using DevExpress.Xpf.Editors;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        void LoadParameters()
        {
            LoadActualTonnageServices();
            var parameters = SysMng.Instance.getSession().ParamService.GetParameterClass<BudgetManagementParameters>();
            if (parameters == null)
                return;

            parameters.Load(ParameterCompanyId, null, null, SysMng.Instance.getSession().dbInfo.Connection);
            if (_hooked != null)
                _hooked.PropertyChanged -= OnParameterChanged;
            _hooked = parameters;
            _hooked.PropertyChanged += OnParameterChanged;
            if (parameters.WorkingYear < 2000 || parameters.WorkingYear > 2100)
                parameters.WorkingYear = DateTime.Today.Year;
            if (parameters.PersonnelBudgetEntryMode != 1 && parameters.PersonnelBudgetEntryMode != 2)
                parameters.PersonnelBudgetEntryMode = 1;
            BudgetManagementParameters = parameters;
            LoadActualTonnageUnits();
            LoadSectionColors();
            LoadReceiptSeries();
            LoadFormulas();
            LoadCoverTitles();
            LoadCoverRows();
            LoadCoverFields();
        }

        void LoadReceiptSeries()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            List<BudgetReceiptSeries.Row> loaded = BudgetReceiptSeries.Load(companyId);
            for (int i = 0; i < loaded.Count && i < ReceiptSeries.Count; i++)
            {
                ReceiptSeries[i].ParameterId = loaded[i].ParameterId;
                ReceiptSeries[i].BudgetType = loaded[i].BudgetType;
                ReceiptSeries[i].Title = loaded[i].Title;
                ReceiptSeries[i].Series = loaded[i].Series;
            }
        }

        void LoadSectionColors()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            List<ReportSectionPaint.Section> loaded = ReportSectionPaint.Load(companyId);
            for (int i = 0; i < loaded.Count && i < SectionColors.Count; i++)
            {
                SectionColors[i].ParameterId = loaded[i].ParameterId;
                SectionColors[i].Title = loaded[i].Title;
                SectionColors[i].Back = loaded[i].Back;
                SectionColors[i].Fore = loaded[i].Fore;
            }
        }

        void OnParameterChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "ActualTonnageServiceCode")
                LoadActualTonnageUnits();
        }

        void LoadActualTonnageUnits()
        {
            string serviceCode = BudgetManagementParameters?.ActualTonnageServiceCode ?? string.Empty;
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            _actualTonnageUnits = BudgetDb.Query("ActualTonnageUnitList", @"
SELECT CAST(ui.RecId AS INT) AS UnitItemId,
       ISNULL(us.SetCode, N'') + N' - ' + ISNULL(ui.UnitCode, N'') + N' - ' + ISNULL(ui.UnitName, N'') AS Display
FROM Erp_Service s WITH (NOLOCK)
INNER JOIN Erp_ServiceUnitItemSize z WITH (NOLOCK) ON z.ServiceId = s.RecId AND ISNULL(z.IsDeleted, 0) = 0 AND ISNULL(z.InUse, 1) = 1
INNER JOIN Meta_UnitSetItem ui WITH (NOLOCK) ON ui.RecId = z.UnitItemId
INNER JOIN Meta_UnitSet us WITH (NOLOCK) ON us.RecId = ui.UnitSetId AND ISNULL(us.IsDeleted, 0) = 0
WHERE s.CompanyId = @CompanyId
  AND ISNULL(s.IsDeleted, 0) = 0
  AND s.ServiceCode = @ServiceCode
ORDER BY us.SetCode, ui.UnitCode", BudgetDb.Args("CompanyId", companyId, "ServiceCode", serviceCode.Trim()));
            OnPropertyChanged("ActualTonnageUnits");
            if (BudgetManagementParameters == null)
                return;
            int selected = BudgetManagementParameters.ActualTonnageUnitItemId;
            bool found = false;
            foreach (DataRow row in _actualTonnageUnits.Rows)
            {
                if (BudgetDb.Int(row["UnitItemId"]) == selected)
                {
                    found = true;
                    break;
                }
            }
            if (!found && selected != 0)
                BudgetManagementParameters.ActualTonnageUnitItemId = 0;
        }

        void LoadActualTonnageServices()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            _actualTonnageServices = BudgetDb.Query("ActualTonnageServiceList", @"
SELECT s.ServiceCode,
       ISNULL(s.ServiceCode, N'') + N' - ' + ISNULL(s.ServiceName, N'') AS Display
FROM Erp_Service s WITH (NOLOCK)
WHERE s.CompanyId = @CompanyId
  AND ISNULL(s.IsDeleted, 0) = 0
  AND LTRIM(RTRIM(ISNULL(s.SpecialCode, N''))) IN (N'Bütçe', N'Budget')
ORDER BY s.ServiceCode", BudgetDb.Args("CompanyId", companyId));
            OnPropertyChanged("ActualTonnageServices");
        }

        void OnSaveParametersCommand(ISysCommandParam arg)
        {
            if (!TrySaveParameters())
                return;
            SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Parametreler kaydedildi."), ConstantStr.Information);
        }

        bool TrySaveParameters()
        {
            TabControl focusedTab = FCtrl("TabGenel") as TabControl;
            if (focusedTab != null) focusedTab.Focus();

            if (BudgetManagementParameters == null)
                return false;
            string typeError = ValidateFieldTypes();
            if (!string.IsNullOrEmpty(typeError))
            {
                SysMng.ActWndMng.ShowMsg(typeError, ConstantStr.Warning);
                return false;
            }
            string formulaError = ValidateFormulas();
            if (!string.IsNullOrEmpty(formulaError))
            {
                SysMng.ActWndMng.ShowMsg(formulaError, ConstantStr.Warning);
                return false;
            }
            string coverError = ValidateCoverRows();
            if (!string.IsNullOrEmpty(coverError))
            {
                SysMng.ActWndMng.ShowMsg(coverError, ConstantStr.Warning);
                return false;
            }
            string fieldError = ValidateCoverFields();
            if (!string.IsNullOrEmpty(fieldError))
            {
                SysMng.ActWndMng.ShowMsg(fieldError, ConstantStr.Warning);
                return false;
            }
            if (!StoreCoverTitles())
                return false;

            if (BudgetManagementParameters.PersonnelBudgetEntryMode != 1 && BudgetManagementParameters.PersonnelBudgetEntryMode != 2)
                BudgetManagementParameters.PersonnelBudgetEntryMode = 1;

            foreach (ReceiptSeriesRow row in ReceiptSeries)
            {
                if (row.ParameterId == 10)
                    BudgetManagementParameters.IncomeBudgetSeries = row.Series;
                else if (row.ParameterId == 11)
                    BudgetManagementParameters.ExpenseBudgetSeries = row.Series;
            }
            StoreCoverRows();
            StoreCoverFields();
            BudgetManagementParameters.Save(ParameterCompanyId, null, null, SysMng.Instance.getSession().dbInfo.Connection);
            string replaced = ReplaceBudgetCoverParameter();
            if (!string.IsNullOrEmpty(replaced))
            {
                SysMng.ActWndMng.ShowMsg(replaced, ConstantStr.Warning);
                return false;
            }
            WriteFieldExplanations();
            SaveSectionColors();
            SaveReceiptSeries();
            if (!SaveFormulas())
                return false;
            return true;
        }

        string ValidateFieldTypes()
        {
            string editor = EditorTypeError("WorkingYearEdit", "Çalışma Yılı");
            if (editor != null)
                return editor;
            editor = EditorTypeError("ReceiptTypeEdit", "Fatura Tonaj Fiş Tipi");
            if (editor != null)
                return editor;
            editor = EditorTypeError("TradingGroupEdit", "Fatura Tonaj Cari Ticari Grup No");
            if (editor != null)
                return editor;

            BudgetManagementParameters parameters = BudgetManagementParameters;
            int year = parameters.WorkingYear;
            if (year != 0 && (year < 2000 || year > 2100))
                return SLanguage.GetString("Çalışma yılı 0 veya 2000 ile 2100 arasında bir sayı olmalı. 0 bugünün yılıdır.");
            if (parameters.InvoiceTonnageReceiptType < 0)
                return SLanguage.GetString("Fatura Tonaj Fiş Tipi sayı olmalı.");
            if (parameters.InvoiceTonnageTradingGroupId < 0)
                return SLanguage.GetString("Fatura Tonaj Cari Ticari Grup No sayı olmalı.");
            if (!DigitsOnly(parameters.IncomeAccountPrefix))
                return SLanguage.GetString("Gelir Bütçe Hesap Öneki yalnız rakam olmalı.");
            string expense = ExpensePrefixError(parameters.ExpenseAccountPrefixes);
            if (expense != null)
                return expense;
            if (!ColumnName(parameters.InvoiceLineKgColumn))
                return SLanguage.GetString("Fatura Satırı Kg Kolonu harf ile başlar; harf, rakam ve alt çizgi kullanılır.");
            return null;
        }

        string EditorTypeError(string name, string label)
        {
            LiveTextEdit edit = FCtrl(name) as LiveTextEdit;
            if (edit == null)
                return null;
            System.Reflection.MethodInfo method = edit.GetType().GetMethod("DoValidate", Type.EmptyTypes);
            if (method == null)
                return null;
            object ok = method.Invoke(edit, null);
            if (ok is bool valid && !valid)
                return SLanguage.GetString(label) + " " + SLanguage.GetString("sayı olmalı.");
            return null;
        }

        static bool DigitsOnly(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return true;
            foreach (char character in text.Trim())
            {
                if (character < '0' || character > '9')
                    return false;
            }
            return true;
        }

        static string ExpensePrefixError(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            string[] parts = text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return SLanguage.GetString("Gider Bütçe Hesap Önekleri üç haneli 7xx sayılardır.");
            foreach (string part in parts)
            {
                string token = part.Trim();
                int prefix;
                if (token.Length != 3 || !int.TryParse(token, out prefix) || prefix < 700 || prefix > 799)
                    return SLanguage.GetString("Gider Bütçe Hesap Önekleri üç haneli 7xx sayılardır. Örnek: 710,720,730");
            }
            return null;
        }

        static bool ColumnName(string text)
        {
            string value = (text ?? string.Empty).Trim();
            if (value.Length == 0 || value.Length > 40)
                return value.Length == 0;
            if (!(char.IsLetter(value[0]) || value[0] == '_'))
                return false;
            for (int i = 1; i < value.Length; i++)
            {
                char character = value[i];
                if (!(char.IsLetterOrDigit(character) || character == '_'))
                    return false;
            }
            return true;
        }

        void SaveReceiptSeries()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            List<BudgetReceiptSeries.Row> rows = new List<BudgetReceiptSeries.Row>();
            foreach (ReceiptSeriesRow row in ReceiptSeries)
            {
                rows.Add(new BudgetReceiptSeries.Row
                {
                    ParameterId = row.ParameterId,
                    BudgetType = row.BudgetType,
                    Title = row.Title,
                    Series = row.Series
                });
            }
            string error = BudgetReceiptSeries.SaveCompany(companyId, rows);
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
        }

        void SaveSectionColors()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            bool repaired = false;
            List<ReportSectionPaint.Section> rows = new List<ReportSectionPaint.Section>();
            foreach (SectionColorRow row in SectionColors)
            {
                ReportSectionPaint.Section catalog = null;
                foreach (ReportSectionPaint.Section section in ReportSectionPaint.Catalog)
                {
                    if (section.ParameterId == row.ParameterId)
                        catalog = section;
                }
                if (catalog == null)
                    continue;
                if (ReportSectionPaint.ColorOf(row.Back) == null)
                {
                    row.Back = catalog.Back;
                    repaired = true;
                }
                if (ReportSectionPaint.ColorOf(row.Fore) == null)
                {
                    row.Fore = catalog.Fore;
                    repaired = true;
                }
                rows.Add(new ReportSectionPaint.Section
                {
                    ParameterId = row.ParameterId,
                    Back = row.Back,
                    Fore = row.Fore
                });
            }
            if (repaired)
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Bozuk renk kataloğun öndeğerine alındı. Renk # ile başlar ve altı hanedir."), ConstantStr.Warning);
            string error = ReportSectionPaint.SaveCompany(companyId, rows);
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
        }

        void WriteFieldExplanations()
        {
            Dictionary<string, object> args = new Dictionary<string, object>();
            args["PrmGroup"] = (int)Modules.ExternalModule37;
            args["CompanyId"] = (object)ParameterCompanyId ?? System.DBNull.Value;

            StringBuilder sql = new StringBuilder();
            sql.AppendLine("UPDATE Erp_Parameter");
            sql.AppendLine("SET Explanation = CASE PrmId");
            for (int id = 1; id <= 30; id++)
            {
                string label = BudgetManagementParameters.FieldLabel(id);
                if (label == null)
                    continue;
                sql.AppendLine("WHEN " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + " THEN @L" + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                args["L" + id.ToString(System.Globalization.CultureInfo.InvariantCulture)] = SLanguage.GetString(label);
            }
            sql.AppendLine("ELSE Explanation END");
            sql.AppendLine("WHERE PrmGroup = @PrmGroup");
            sql.AppendLine("  AND ISNULL(IsDeleted, 0) = 0");
            sql.AppendLine("  AND WorkplaceId IS NULL");
            sql.AppendLine("  AND ((@CompanyId IS NULL AND CompanyId IS NULL) OR CompanyId = @CompanyId);");

            string error = BudgetDb.Execute(sql.ToString(), args);
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
        }
    }
}
