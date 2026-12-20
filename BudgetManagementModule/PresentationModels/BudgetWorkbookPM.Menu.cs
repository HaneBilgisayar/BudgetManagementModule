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
        ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();
            MenuItem card = new MenuItem { Header = Text("Kart tanımı") };
            card.Click += (s, e) => OpenAccount(false);
            MenuItem extre = new MenuItem { Header = Text("Hesap ekstresi") };
            extre.Click += (s, e) => OpenAccount(true);
            menu.Items.Add(card);
            menu.Items.Add(extre);
            menu.Opened += (s, e) =>
            {
                bool enabled = AccountIdOf(FocusedRow()) > 0;
                card.IsEnabled = enabled;
                extre.IsEnabled = enabled;
                if (!enabled)
                    StatusText = Text("Kart ve ekstre için hesap satırı seçin.");
            };
            return menu;
        }

        static int AccountIdOf(DataRow row)
        {
            return row == null ? 0 : BudgetDb.Int(row[WorkbookTable.AccountColumn]);
        }

        void OpenAccount(bool extre)
        {
            int accountId = AccountIdOf(FocusedRow());
            if (accountId <= 0)
                return;
            try
            {
                if (extre)
                {
                    SysMng.Instance.SysCmdList["GLAccountExtreDetailCommand"].Execute(new SysCommandParam { itemID = accountId });
                    return;
                }
                short glModule = (short)Modules.GLModule;
                SysCommandParam param = new SysCommandParam("GLAccount", "GLAccountPM",
                    new PmParam("GLAccountPM", "BOCardContext") { Name = "GLAccountPM", Tag = accountId, Tag2 = accountId },
                    "GLAccountBO", new BoParam { ActiveRecordId = accountId, LogicalModuleId = glModule }, "", "")
                {
                    logicalModuleID = glModule,
                    moduleID = glModule,
                    secID = 1,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        void OpenScreen(string viewName, string pmName, string title, BudgetManagementModuleSecurityItems security)
        {
            try
            {
                short module = (short)Modules.ExternalModule37;
                SysCommandParam param = new SysCommandParam(viewName, pmName, "", "", "", Text(title), "")
                {
                    logicalModuleID = module,
                    moduleID = module,
                    secID = (short)security,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        void OpenSkeleton()
        {
            OpenScreen("IncomeBudgetViewW", "IncomeBudgetPM", "Muhasebe Gelir Bütçesi", BudgetManagementModuleSecurityItems.IncomeBudget);
            StatusText = Text("Gelir bütçesi iskeleti, açılan ekranda \"Kalemleri Hesapla\" ile oluşturulur.");
        }

    }
}
