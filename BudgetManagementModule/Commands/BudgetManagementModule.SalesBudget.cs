using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Services;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.SBase;
using Sentez.Localization;
using MessageBoxResult = Sentez.Common.InformationMessages.MessageBoxResult;

namespace Sentez.BudgetManagementModule
{
    public partial class BudgetManagementModule
    {
        const string SalesBudgetPmName = "SalesBudgetPM";
        const string SalesBudgetListName = "Erp_BudgetBudgetNoList";

        void RegisterSalesBudgetCommands()
        {
            ISysCommand copyCommand = SysMng.Instance.RegisterCmd(moduleID, 3751, "BudgetSalesCopyCommand", SLanguage.GetString("Satış Bütçesini Kopyala"), OnSalesBudgetCopy, null);
            ISysCommand excelCommand = SysMng.Instance.RegisterCmd(moduleID, 3752, "BudgetSalesExcelCommand", SLanguage.GetString("Cari Hesap Bütçe Tonaj Transfer"), OnSalesBudgetExcel, null);

            foreach (string target in new[] { SalesBudgetPmName, SalesBudgetListName })
            {
                _sysMng.ExtraContextItems.Add(target, new MenuItemPM("Separator_BudgetManagementSales", ""));
                _sysMng.ExtraContextItems.Add(target, new MenuItemPM
                {
                    Name = "BudgetSalesCopyCommand",
                    Caption = SLanguage.GetString("Satış Bütçesini Kopyala"),
                    MenuItemCommand = copyCommand,
                    MenuItemCommandParam = new SysCommandParam()
                });
                _sysMng.ExtraContextItems.Add(target, new MenuItemPM
                {
                    Name = "BudgetSalesExcelCommand",
                    Caption = SLanguage.GetString("Cari Hesap Bütçe Tonaj Transfer"),
                    MenuItemCommand = excelCommand,
                    MenuItemCommandParam = new SysCommandParam()
                });
            }
        }

        static void ShowMessage(string message, string caption)
        {
            SysMng.Instance.ActWndMng.ShowMsg(message, caption);
        }

        void OnSalesBudgetCopy(ISysCommandParam param)
        {
            List<long> sources = new List<long>();
            IPMBase pm = param?.PmObj;
            bool fromCard = pm?.ActiveBO?.CurrentRow != null && pm.PmName == SalesBudgetPmName;

            if (fromCard)
            {
                if (pm.ActiveBO.IsNewRecord || pm.ActiveBO.Data.HasChanges())
                {
                    ShowMessage(SLanguage.GetString("Önce fişi kaydedin."), ConstantStr.Warning);
                    return;
                }
                sources.Add(Convert.ToInt64(pm.ActiveBO.CurrentRow.Row["RecId"], CultureInfo.InvariantCulture));
            }
            else if (param?.SelectedFields != null)
            {
                sources.AddRange(param.SelectedFields.Cast<object>().Select(v => Convert.ToInt64(v, CultureInfo.InvariantCulture)));
            }

            if (sources.Count == 0)
            {
                ShowMessage(SLanguage.GetString("Kopyalanacak satış bütçe fişi seçin."), ConstantStr.Warning);
                return;
            }
            if (SysMng.Instance.ActWndMng.ShowMsgYesNo(string.Format(SLanguage.GetString("{0} satış bütçe fişi yeni bütçe numarasıyla kopyalanacak. Devam edilsin mi?"), sources.Count), ConstantStr.Warning) != MessageBoxResult.Yes)
                return;

            List<string> lines = new List<string>();
            long lastId = 0;
            foreach (long sourceId in sources)
            {
                long newId = SalesBudgetCopyService.Copy(sourceId, out string newNo, out string error);
                if (error != null)
                {
                    ShowMessage(error, ConstantStr.Warning);
                    break;
                }
                lastId = newId;
                lines.Add(string.Format(SLanguage.GetString("Kopyalandı. Yeni bütçe no {0}."), newNo));
            }

            if (fromCard && lastId > 0)
                pm.ActiveBO.Get(lastId);
            if (lines.Count > 0)
                ShowMessage(string.Join(System.Environment.NewLine, lines), ConstantStr.Information);
        }

        void OnSalesBudgetExcel(ISysCommandParam param)
        {
            PmParam pmparam = new PmParam("SalesBudgetImportPM", "SalesBudgetImport")
            {
                ModuleID = moduleID,
                LogicalModuleID = moduleID,
                SecId = (short)BudgetManagementModuleSecurityItems.SalesExcelImport,
                SubSecId = 0
            };
            SysCommandParam sysParam = new SysCommandParam("SalesBudgetImportViewW", "SalesBudgetImportPM", pmparam, null, null, SLanguage.GetString("Cari Hesap Bütçe Tonaj Transfer"), null)
            {
                logicalModuleID = moduleID,
                moduleID = moduleID,
                secID = (short)BudgetManagementModuleSecurityItems.SalesExcelImport,
                subsecID = 0
            };
            _sysMng.OnCmdGeneralOpen(sysParam);
        }
    }
}
