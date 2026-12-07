using BudgetManagementModule.Models;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;
using System.Windows.Input;

namespace BudgetManagementModule.WorkList
{
    public class BudgetMainGroupList : ReportBase
    {
        public override bool CacheResults => true;

        public BudgetMainGroupList(IContainerExtension container)
            : base(container)
        {
            Name = BudgetMainGroupBO.ListName;
            Title = SLanguage.GetString("Bütçe Ana Grup Tanımları");
            WorkMode = ReportWorkMode.WorkList;
        }

        public override void Init()
        {
            InitBegin();

            Statement statement = new Statement(BudgetMainGroupBO.TableName);
            statement.AddTable(BudgetMainGroupBO.TableName, "erp_budgetmaingroup");
            statement.SetBaseTable("erp_budgetmaingroup");
            statement.LoadAllFields();
            statement.AddCol("RecId", "erp_budgetmaingroup", "RecId", false);
            statement.AddColMandatory("BudgetGroupCode", "erp_budgetmaingroup", SLanguage.GetString("Grup Kodu"));
            statement.AddColMandatory("BudgetGroupName", "erp_budgetmaingroup", SLanguage.GetString("Grup Adı"));
            statement.AddCol("BudgetType", "erp_budgetmaingroup", SLanguage.GetString("Bütçe Tipi"));
            statement.AddCol("CDType", "erp_budgetmaingroup", SLanguage.GetString("Gelir / Gider"));
            statement.AddCol("IncomeOrderNo", "erp_budgetmaingroup", SLanguage.GetString("Gelir Sıra No"));
            statement.AddCol("ExpenseOrderNo", "erp_budgetmaingroup", SLanguage.GetString("Gider Sıra No"));
            statement.AddCol("Explanation", "erp_budgetmaingroup", SLanguage.GetString("Açıklama"));
            statement.AddColMandatory("InUse", "erp_budgetmaingroup", SLanguage.GetString("Kullanımda"));
            statement.AddMandatoryFilters(activeSession);
            statement.OrderBy("erp_budgetmaingroup", "BudgetGroupCode", OrderByDirection.Ascending);

            AddStatement(statement);
            InitEnd();
        }

        public override object GetResultFieldValue(int row)
        {
            if (!Data.Tables[0].Columns.Contains(GetResultFieldName())) return null;
            return Data.Tables[0].DefaultView[row][GetResultFieldName()];
        }

        public override MenuItemPM GetCommands()
        {
            if (WorkMode == ReportWorkMode.ChoseList || WorkMode == ReportWorkMode.TransferList)
                return base.GetCommands();

            RootMenu = new MenuItemPM();
            SeparatorCmd = new MenuItemPM("-", "");

            short module = (short)Modules.ExternalModule37;
            short sec = (short)BudgetManagementModuleSecurityItems.BudgetMainGroup;
            short sub = (short)BudgetManagementModuleSecuritySubItems.None;
            string title = SLanguage.GetString("Bütçe Ana Grup");

            PmParam openPm = new PmParam("BudgetMainGroupPM", "BOCardContext");
            openPm.Name = "BudgetMainGroupPM";
            BoParam openBo = new BoParam();
            openBo.ValRefs["ActiveRecordId"] = GetActiveRefId;
            openBo.LogicalModuleId = module;

            OpenCmd = new MenuItemPM("Değiştir", "CmdGeneralOpen");
            OpenCmd.MenuItemCommandParam = CardParam(openPm, openBo, title, "RecId", module, sec, sub);
            OpenCmd.ShortcutKey = Key.F4;
            OpenCmd.ShortcutKeyModifier = ModifierKeys.Shift;
            RootMenu.Children.Add(OpenCmd);

            PmParam newPm = new PmParam("BudgetMainGroupPM", "BOCardContext");
            newPm.Name = "BudgetMainGroupPM";
            BoParam newBo = new BoParam();
            newBo.LogicalModuleId = module;

            NewCmd = new MenuItemPM("Yeni", "CmdGeneralOpen");
            NewCmd.MenuItemCommandParam = CardParam(newPm, newBo, title, string.Empty, module, sec, sub);
            NewCmd.ShortcutKey = Key.F4;
            RootMenu.Children.Add(NewCmd);

            MenuItemPM deleteCmd = new MenuItemPM("Sil", "Delete");
            deleteCmd.MenuItemCommandParam = CardParam(string.Empty, string.Empty, title, "RecId", module, sec, sub);
            deleteCmd.ShortcutKey = Key.F6;
            RootMenu.Children.Add(deleteCmd);

            MenuItemPM copyCmd = new MenuItemPM("Kopyalama", "CopyToOtherCompanyCommand");
            copyCmd.MenuItemCommandParam = CardParam(string.Empty, string.Empty, title, "RecId", module, sec, sub);
            copyCmd.ShortcutKey = Key.F8;
            RootMenu.Children.Add(copyCmd);

            return RootMenu;
        }

        static SysCommandParam CardParam(PmParam pmParam, BoParam boParam, string title, string refField, short module, short sec, short sub)
        {
            SysCommandParam param = new SysCommandParam("BudgetMainGroupCard", "BudgetMainGroupPM", pmParam, "BudgetMainGroupBO", boParam, title, refField);
            param.logicalModuleID = module;
            param.moduleID = module;
            param.secID = sec;
            param.subsecID = sub;
            return param;
        }

        static SysCommandParam CardParam(string pmParam, string boParam, string title, string refField, short module, short sec, short sub)
        {
            SysCommandParam param = new SysCommandParam("BudgetMainGroupCard", "BudgetMainGroupPM", pmParam, "BudgetMainGroupBO", boParam, title, refField);
            param.logicalModuleID = module;
            param.moduleID = module;
            param.secID = sec;
            param.subsecID = sub;
            return param;
        }
    }
}
