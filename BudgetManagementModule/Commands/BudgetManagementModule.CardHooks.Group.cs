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
        static void WireGLAccountGroup(PMBase pm, UserControl view)
        {
            LiveTextEdit codeEdit = LogicalTreeHelper.FindLogicalNode(view, "BudgetGroupCodeEdit") as LiveTextEdit;
            LiveButton pickButton = LogicalTreeHelper.FindLogicalNode(view, "BudgetGroupPickButton") as LiveButton;
            LiveLabel nameLabel = LogicalTreeHelper.FindLogicalNode(view, "BudgetGroupNameLabel") as LiveLabel;
            BusinessObjectBase bo = pm?.ActiveBO as BusinessObjectBase;
            if (codeEdit == null || pickButton == null || nameLabel == null || bo == null)
                return;

            bool refreshing = false;

            void ShowGroup(int groupId)
            {
                refreshing = true;
                try
                {
                    if (groupId <= 0)
                    {
                        codeEdit.Text = string.Empty;
                        nameLabel.Content = string.Empty;
                        return;
                    }
                    DataTable table = BudgetDb.Query("BudgetGroupById",
                        "SELECT TOP 1 BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0",
                        BudgetDb.Args("RecId", groupId));
                    if (table.Rows.Count == 0)
                    {
                        codeEdit.Text = string.Empty;
                        nameLabel.Content = string.Empty;
                        return;
                    }
                    codeEdit.Text = Convert.ToString(table.Rows[0]["BudgetGroupCode"]).Trim();
                    nameLabel.Content = Convert.ToString(table.Rows[0]["BudgetGroupName"]).Trim();
                }
                finally
                {
                    refreshing = false;
                }
            }

            int GroupId()
            {
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("BudgetGroupId") || row.IsNull("BudgetGroupId"))
                    return 0;
                int id;
                return int.TryParse(Convert.ToString(row["BudgetGroupId"]), out id) ? id : 0;
            }

            void WriteGroup(int groupId, string code, string name)
            {
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("BudgetGroupId"))
                    return;
                row["BudgetGroupId"] = groupId <= 0 ? (object)DBNull.Value : groupId;
                refreshing = true;
                try
                {
                    codeEdit.Text = code ?? string.Empty;
                    nameLabel.Content = name ?? string.Empty;
                }
                finally
                {
                    refreshing = false;
                }
            }

            void OpenList()
            {
                if (pm.sysMng?.ActWndMng == null || bo.CurrentRow?.Row == null)
                    return;
                pm.sysMng.ActWndMng.ShowReport(
                    BudgetGroupPickList.ListName,
                    true,
                    result =>
                    {
                        string returned = Convert.ToString(result?.DlgReturnValue).Trim();
                        if (returned.Length == 0)
                            return;
                        DataTable table = BudgetDb.Query("BudgetGroupByCode",
                            "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND BudgetGroupCode = @Code AND BudgetType = @BudgetType",
                            BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Code", returned, "BudgetType", BudgetManagementConsts.GLAccountBudgetType));
                        if (table.Rows.Count == 0)
                        {
                            int id;
                            if (!int.TryParse(returned, out id) || id <= 0)
                                return;
                            table = BudgetDb.Query("BudgetGroupById",
                                "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0 AND BudgetType = @BudgetType",
                                BudgetDb.Args("RecId", id, "BudgetType", BudgetManagementConsts.GLAccountBudgetType));
                            if (table.Rows.Count == 0)
                                return;
                        }
                        WriteGroup(Convert.ToInt32(table.Rows[0]["RecId"]), Convert.ToString(table.Rows[0]["BudgetGroupCode"]).Trim(), Convert.ToString(table.Rows[0]["BudgetGroupName"]).Trim());
                    },
                    new DlgArgs("BudgetGroupCode"),
                    null,
                    new PolicyParams(),
                    "WorkListW",
                    ReportWorkMode.ChoseList);
            }

            void ApplyTypedCode()
            {
                if (refreshing)
                    return;
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("BudgetGroupId"))
                    return;
                string code = (codeEdit.Text ?? string.Empty).Trim();
                if (code.Length == 0)
                {
                    WriteGroup(0, string.Empty, string.Empty);
                    return;
                }
                DataTable found = BudgetDb.Query("BudgetGroupByCode",
                    "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND BudgetGroupCode = @Code AND BudgetType = @BudgetType",
                    BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Code", code, "BudgetType", BudgetManagementConsts.GLAccountBudgetType));
                if (found.Rows.Count == 0)
                {
                    ShowGroup(GroupId());
                    return;
                }
                WriteGroup(Convert.ToInt32(found.Rows[0]["RecId"]), Convert.ToString(found.Rows[0]["BudgetGroupCode"]).Trim(), Convert.ToString(found.Rows[0]["BudgetGroupName"]).Trim());
            }

            pickButton.Click += (sender, e) => OpenList();
            codeEdit.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key != Key.F10)
                    return;
                e.Handled = true;
                OpenList();
            };
            codeEdit.LostFocus += (sender, e) => ApplyTypedCode();
            if (bo is INotifyPropertyChanged notify)
            {
                notify.PropertyChanged += (sender, e) =>
                {
                    if (e.PropertyName == "CurrentRow")
                        ShowGroup(GroupId());
                };
            }
            ShowGroup(GroupId());
        }

        static bool BudgetMainGroupList_OnCommand(PMBase pm, PmParam parameter, ISysCommandParam commandParam)
        {
            if (pm is BudgetMainGroupPM || commandParam == null)
                return false;
            if (!string.Equals(commandParam.cmdName, "NewRecordCommand", StringComparison.OrdinalIgnoreCase))
                return false;
            DropBlankGroupRow(pm.ActiveBO as BusinessObjectBase);
            OpenBudgetMainGroupCard(0);
            DropBlankGroupRow(pm.ActiveBO as BusinessObjectBase);
            ReloadGroupList(pm);
            return true;
        }

        static void OpenBudgetMainGroupCard(int id)
        {
            short module = (short)Modules.ExternalModule37;
            BoParam boParam = new BoParam { LogicalModuleId = module };
            PmParam pmParam = new PmParam("BudgetMainGroupPM", "BOCardContext") { Name = "BudgetMainGroupPM" };
            if (id > 0)
            {
                boParam.ActiveRecordId = id;
                pmParam.Tag = id;
                pmParam.Tag2 = id;
                pmParam.itemID = id;
            }
            SysCommandParam param = new SysCommandParam(
                "BudgetMainGroupCard",
                "BudgetMainGroupPM",
                pmParam,
                "BudgetMainGroupBO",
                boParam,
                SLanguage.GetString("Bütçe Ana Grup"),
                id > 0 ? "RecId" : string.Empty)
            {
                logicalModuleID = module,
                moduleID = module,
                secID = (short)BudgetManagementModuleSecurityItems.BudgetMainGroup,
                subsecID = (short)BudgetManagementModuleSecuritySubItems.None
            };
            if (id > 0)
                param.itemID = id;
            SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
        }

        static void DropBlankGroupRow(BusinessObjectBase bo)
        {
            DataRow row = bo?.CurrentRow?.Row;
            if (row == null || row.RowState != DataRowState.Added)
                return;
            if (row.Table.Columns.Contains("BudgetGroupCode") && !row.IsNull("BudgetGroupCode")
                && !string.IsNullOrWhiteSpace(Convert.ToString(row["BudgetGroupCode"])))
                return;
            row.RejectChanges();
        }

        static void ReloadGroupList(PMBase pm)
        {
            BusinessObjectBase bo = pm?.ActiveBO as BusinessObjectBase;
            if (bo == null)
                return;
            try
            {
                System.Reflection.MethodInfo method = null;
                foreach (System.Reflection.MethodInfo candidate in bo.GetType().GetMethods())
                {
                    if (candidate.Name == "GetAll" && candidate.GetParameters().Length == 0)
                    {
                        method = candidate;
                        break;
                    }
                }
                if (method != null)
                    method.Invoke(bo, null);
            }
            catch (Exception ex)
            {
                TraceCardHook("ReloadGroupList", ex);
            }
            (pm as PMDesktop)?.FCtrl<LiveGridControl>("gridBudgetMainGroup")?.RefreshData();
        }
    }
}
