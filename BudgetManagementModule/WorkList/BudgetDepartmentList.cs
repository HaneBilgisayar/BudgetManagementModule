using System.Globalization;
using System.Windows.Input;
using BudgetManagementModule.Common;
using Reeb.SqlOM;
using BudgetManagementModule.Models;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.BusinessObjects;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.WorkList
{
    /// <summary>Sistem tanımları: DepartmentType = 100 departman kartları.</summary>
    public class BudgetDepartmentList : ReportBase
    {
        const string Alias = "BudgetDepartment";

        public override bool CacheResults => false;

        public BudgetDepartmentList(IContainerExtension container)
            : base(container)
        {
            Name = BudgetDepartmentBO.ListName;
            Title = SLanguage.GetString("Departman Tanımları");
            WorkMode = ReportWorkMode.WorkList;
        }

        public override void Init()
        {
            InitBegin();

            int companyId = activeSession?.ActiveCompany?.RecId ?? BudgetDb.CompanyId;
            string code = SLanguage.GetString("Departman Kodu");
            string name = SLanguage.GetString("Departman Adı");
            string projectCode = SLanguage.GetString("Proje Kodu");
            string projectName = SLanguage.GetString("Proje Adı");
            string inUse = SLanguage.GetString("Kullanımda");
            int departmentType = BudgetManagementConsts.BudgetDepartmentType;

            string sql = @"
SELECT d.RecId AS RecId,
       d.DepartmentCode AS " + Quote(code) + @",
       d.DepartmentName AS " + Quote(name) + @",
       ISNULL(p.ProjectCode, N'') AS " + Quote(projectCode) + @",
       ISNULL(p.ProjectName, N'') AS " + Quote(projectName) + @",
       d.InUse AS " + Quote(inUse) + @"
FROM Erp_Department d WITH (NOLOCK)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(d.ProjectId, 0) AND ISNULL(p.IsDeleted, 0) = 0
WHERE d.CompanyId = " + companyId.ToString(CultureInfo.InvariantCulture) + @"
  AND ISNULL(d.IsDeleted, 0) = 0
  AND d.DepartmentType = " + departmentType.ToString(CultureInfo.InvariantCulture) + @"
ORDER BY d.DepartmentCode";

            Statement statement = new Statement(Alias);
            statement.UseSchema = false;
            statement.UseSqlOm = false;
            statement.AddTable(Alias, Alias);
            statement.LoadAllFields(false);
            statement.AddSql(sql);
            statement.SetBaseTable(Alias);
            statement.SetViewTable(Alias);

            statement.AddCol("RecId", Alias, "RecId", false);
            AddText(statement, "DepartmentCode", code, FieldUsage.Code);
            AddText(statement, "DepartmentName", name, FieldUsage.Name);
            AddText(statement, "ProjectCode", projectCode, FieldUsage.Code);
            AddText(statement, "ProjectName", projectName, FieldUsage.Name);
            statement.AddCol("InUse", Alias, inUse, "", SqlAggregationFunction.None, true, false, FieldUsage.Bool);

            AddStatement(statement);
            InitEnd();
        }

        public override object GetResultFieldValue(int row)
        {
            if (!Data.Tables[0].Columns.Contains(GetResultFieldName()))
                return null;
            return Data.Tables[0].DefaultView[row][GetResultFieldName()];
        }

        public override MenuItemPM GetCommands()
        {
            if (WorkMode == ReportWorkMode.ChoseList || WorkMode == ReportWorkMode.TransferList)
                return base.GetCommands();

            RootMenu = new MenuItemPM();
            SeparatorCmd = new MenuItemPM("-", "");

            short module = (short)Modules.ExternalModule37;
            short sec = (short)BudgetManagementModuleSecurityItems.DepartmentCards;
            short sub = (short)BudgetManagementModuleSecuritySubItems.None;
            string title = SLanguage.GetString("Departman Tanımları");

            PmParam openPm = new PmParam("BudgetDepartmentPM", "BOCardContext");
            openPm.Name = "BudgetDepartmentPM";
            BoParam openBo = new BoParam();
            openBo.Type = BudgetManagementConsts.BudgetDepartmentType;
            openBo.ValRefs["ActiveRecordId"] = GetActiveRefId;
            openBo.LogicalModuleId = module;

            OpenCmd = new MenuItemPM("Değiştir", "CmdGeneralOpen");
            OpenCmd.MenuItemCommandParam = CardParam(openPm, openBo, title, "RecId", module, sec, sub);
            OpenCmd.ShortcutKey = Key.F4;
            OpenCmd.ShortcutKeyModifier = ModifierKeys.Shift;
            RootMenu.Children.Add(OpenCmd);

            PmParam newPm = new PmParam("BudgetDepartmentPM", "BOCardContext");
            newPm.Name = "BudgetDepartmentPM";
            BoParam newBo = new BoParam();
            newBo.Type = BudgetManagementConsts.BudgetDepartmentType;
            newBo.LogicalModuleId = module;

            NewCmd = new MenuItemPM("Yeni", "CmdGeneralOpen");
            NewCmd.MenuItemCommandParam = CardParam(newPm, newBo, title, string.Empty, module, sec, sub);
            NewCmd.ShortcutKey = Key.F4;
            RootMenu.Children.Add(NewCmd);

            MenuItemPM deleteCmd = new MenuItemPM("Sil", "Delete");
            deleteCmd.MenuItemCommandParam = CardParam(string.Empty, string.Empty, title, "RecId", module, sec, sub);
            deleteCmd.ShortcutKey = Key.F6;
            RootMenu.Children.Add(deleteCmd);

            return RootMenu;
        }

        static SysCommandParam CardParam(PmParam pmParam, BoParam boParam, string title, string refField, short module, short sec, short sub)
        {
            SysCommandParam param = new SysCommandParam("BudgetDepartmentCard", "BudgetDepartmentPM", pmParam, "BudgetDepartmentBO", boParam, title, refField);
            param.logicalModuleID = module;
            param.moduleID = module;
            param.secID = sec;
            param.subsecID = sub;
            return param;
        }

        static SysCommandParam CardParam(string pmParam, string boParam, string title, string refField, short module, short sec, short sub)
        {
            SysCommandParam param = new SysCommandParam("BudgetDepartmentCard", "BudgetDepartmentPM", pmParam, "BudgetDepartmentBO", boParam, title, refField);
            param.logicalModuleID = module;
            param.moduleID = module;
            param.secID = sec;
            param.subsecID = sub;
            return param;
        }

        static void AddText(Statement statement, string field, string caption, FieldUsage usage)
        {
            statement.AddCol(field, Alias, caption, "", SqlAggregationFunction.None, true, false, usage);
        }

        static string Quote(string caption)
        {
            return "[" + (caption ?? string.Empty).Replace("]", "]]") + "]";
        }
    }
}
