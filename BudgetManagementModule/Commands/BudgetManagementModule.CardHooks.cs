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
    }
}
