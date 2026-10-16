using BudgetManagementModule.Common;
using BudgetManagementModule.Models;
using BudgetManagementModule.Parameters;
using BudgetManagementModule.PresentationModels;
using BudgetManagementModule.Reports;
using BudgetManagementModule.WorkList;
using LiveCore.Desktop.Common;
using LiveCore.Desktop.SBase.MenuManager;
using Prism.Ioc;
using Sentez.Common;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.Report;
using Sentez.Common.ResourceManager;
using Sentez.Common.SBase;
using Sentez.Common.Utilities;
using Sentez.Data.BusinessObjects;
using Sentez.Data.MetaData.DatabaseControl;
using Sentez.Localization;
using Sentez.Parameters;
using System;
using System.IO;
using System.Reflection;

namespace Sentez.BudgetManagementModule
{
    public partial class BudgetManagementModule : LiveModule
    {
        IContainerExtension _container;
        SysMng _sysMng;

        public Stream _MenuDefination = null;
        public override Stream MenuDefination
        {
            get
            {
                return _MenuDefination;
            }
        }

        public override short moduleID { get { return (short)Modules.ExternalModule37; } }

        public BudgetManagementModule(IContainerExtension container)
        {
            _container = container;
            _sysMng = _container.Resolve<SysMng>();
            if (_sysMng != null)
            {
                _sysMng.AfterDesktopLogin += _sysMng_AfterDesktopLogin;
            }
        }

        public override void OnRegister(IContainerRegistry containerRegistry)
        {
            RegisterCoreDocuments();
            RegisterBO();
            RegisterViews();
            RegisterRes();
            RegisterPM();
            RegisterReports();
            RegisterModuleCommands();
            BudgetManagementModuleSecurity.RegisterSecurityDefinitions();

            MenuManager.Instance.RegisterMenu("BudgetManagementModule", "BudgetManagementModuleMenu", moduleID, true);
        }

        public override void OnInitialize(IContainerProvider containerProvider)
        {
            _sysMng.AddApplication("BudgetManagementModule");
        }

        public override void RegisterModuleCommands()
        {
            RegisterCardHooks();
            RegisterSalesBudgetCommands();
        }

        private void _sysMng_AfterDesktopLogin(object sender, EventArgs e)
        {
            LookupList lists = BudgetDb.Session?.LookupList;
            if (lists != null)
                BudgetLookups.Ensure(lists);
            WarnMissingColumns();
        }

        static void WarnMissingColumns()
        {
            try
            {
                object missing = BudgetDb.Scalar(@"
SELECT CASE WHEN OBJECT_ID(N'Erp_BudgetMainGroup', N'U') IS NULL THEN 0
            WHEN COL_LENGTH(N'Erp_BudgetMainGroup', N'IncomeOrderNo') IS NULL OR COL_LENGTH(N'Erp_BudgetMainGroup', N'ExpenseOrderNo') IS NULL THEN 1
            ELSE 0 END");
                if (BudgetDb.Int(missing) == 1)
                    ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; \"Gelir Sıra No\" ve \"Gider Sıra No\" alanları eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı."), ConstantStr.Warning);

                object coverMissing = BudgetDb.Scalar("SELECT CASE WHEN OBJECT_ID(N'Erp_BudgetCoverLine', N'U') IS NULL THEN 1 ELSE 0 END");
                if (BudgetDb.Int(coverMissing) == 1)
                    ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; kapak satır şablonu tablosu (Erp_BudgetCoverLine) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı."), ConstantStr.Warning);
            }
            catch (Exception)
            {
            }
        }

        private void RegisterBO()
        {
            ParameterFactory.StaticFactory.RegisterParameterClass(typeof(BudgetManagementParameters), (int)Modules.ExternalModule37);

            _container.Register<IBusinessObject, BudgetMainGroupBO>("BudgetMainGroupBO");
            _container.Register<IBusinessObject, IncomeBudgetBO>("IncomeBudgetBO");
            _container.Register<IBusinessObject, DailyStaffCheckInBO>("DailyStaffCheckInBO");
        }

        private void RegisterRes()
        {
            ResMng.AddRes("BudgetManagementModuleMenu", "BudgetManagementModule;component/ModuleMenu.xml", ResSource.Resource, ResourceType.MenuXml, Modules.ExternalModule37, 0, 0);
        }

        private void RegisterViews()
        {
            AddView("BudgetMainGroup", "BudgetMainGroup");
            AddView("BudgetTypeListViewW", "BudgetTypeListView");
            AddView("BudgetAccountListViewW", "BudgetAccountListView");
            AddView("ExpenseBudgetViewW", "ExpenseBudgetView");
            AddView("IncomeBudgetViewW", "IncomeBudgetView");
            AddView("PersonnelBudgetViewW", "PersonnelBudgetView");
            AddView("DailyStaffCheckInViewW", "DailyStaffCheckInView");
            AddView("ForexBudgetViewW", "ForexBudgetView");
            AddView("ExpenseExcelImportViewW", "ExpenseExcelImportView");
            AddView("SalesBudgetImportViewW", "SalesBudgetImportView");
            AddView("BudgetGLAccountTabViewW", "BudgetGLAccountTabView");
            AddView("BudgetCostCenterTabViewW", "BudgetCostCenterTabView");
            AddView("BudgetDepartmentTabViewW", "BudgetDepartmentTabView");
            AddView("BudgetManagementParameterViewW", "BudgetManagementParameterView");
            AddView("BudgetWorkbookViewW", "BudgetWorkbookView");
            AddView("ActualEntryViewW", "ActualEntryView");
            AddView("IncomeBreakdownViewW", "IncomeBreakdownView");
            AddView("PriorYearTransferViewW", "PriorYearTransferView");
            AddView("ArchiveListViewW", "ArchiveListView");
            AddView("YearCompareViewW", "YearCompareView");
            AddView("ExpenseSummaryCompareViewW", "ExpenseSummaryCompareView");
            AddView("AntBudgetScreenViewW", "AntBudgetScreenView");
            AddView("PlaceActualViewW", "PlaceActualView");
            AddView("CoverTemplateViewW", "CoverTemplateView");
        }

        static void AddView(string resourceName, string fileName)
        {
            ResMng.AddRes(resourceName, "/BudgetManagementModule;component/Views/" + fileName + ".xaml", ResSource.Resource, ResourceType.View, Modules.ExternalModule37, 0, 0);
        }

        private void RegisterPM()
        {
            _container.Register<IPMBase, BudgetTypeListPM>("BudgetTypeListPM");
            _container.Register<IPMBase, ExpenseAccountListPM>("ExpenseAccountListPM");
            _container.Register<IPMBase, IncomeAccountListPM>("IncomeAccountListPM");
            _container.Register<IPMBase, ExpenseBudgetPM>("ExpenseBudgetPM");
            _container.Register<IPMBase, IncomeBudgetPM>("IncomeBudgetPM");
            _container.Register<IPMBase, PersonnelBudgetPM>("PersonnelBudgetPM");
            _container.Register<IPMBase, DailyStaffCheckInPM>("DailyStaffCheckInPM");
            _container.Register<IPMBase, ForexBudgetPM>("ForexBudgetPM");
            _container.Register<IPMBase, ExpenseExcelImportPM>("ExpenseExcelImportPM");
            _container.Register<IPMBase, SalesBudgetImportPM>("SalesBudgetImportPM");
            _container.Register<IPMBase, BudgetManagementParameterPM>("BudgetManagementParameterPM");
            _container.Register<IPMBase, BudgetWorkbookPM>("BudgetWorkbookPM");
            _container.Register<IPMBase, ActualEntryPM>("ActualEntryPM");
            _container.Register<IPMBase, IncomeBreakdownPM>("IncomeBreakdownPM");
            _container.Register<IPMBase, PriorYearTransferPM>("PriorYearTransferPM");
            _container.Register<IPMBase, ArchiveListPM>("ArchiveListPM");
            _container.Register<IPMBase, YearComparePM>("YearComparePM");
            _container.Register<IPMBase, ExpenseSummaryComparePM>("ExpenseSummaryComparePM");
            _container.Register<IPMBase, AntGrupBudgetScreenPM>("AntGrupBudgetScreenPM");
            _container.Register<IPMBase, AntYonetimBudgetScreenPM>("AntYonetimBudgetScreenPM");
            _container.Register<IPMBase, AntHizmet740BudgetScreenPM>("AntHizmet740BudgetScreenPM");
            _container.Register<IPMBase, AntSatisBudgetScreenPM>("AntSatisBudgetScreenPM");
            _container.Register<IPMBase, PlaceActualPM>("PlaceActualPM");
            _container.Register<IPMBase, CoverTemplatePM>("CoverTemplatePM");
        }

        private void RegisterReports()
        {
            _container.Register<IReport, BudgetMainGroupList>(BudgetMainGroupBO.ListName);

            _container.Register<IReport, BudgetCoverRpr>(BudgetCoverRpr.ReportName);
            _container.Register<IReport, BudgetGroupRpr>(BudgetGroupRpr.ReportName);
            _container.Register<IReport, BudgetCostCenterRpr>(BudgetCostCenterRpr.ReportName);
            _container.Register<IReport, BudgetProjectRpr>(BudgetProjectRpr.ReportName);
            _container.Register<IReport, BudgetAccountRpr>(BudgetAccountRpr.ReportName);
            _container.Register<IReport, IncomeBudgetRpr>(IncomeBudgetRpr.ReportName);
            _container.Register<IReport, ExpensePlaceRpr>(ExpensePlaceRpr.ReportName);
            _container.Register<IReport, AntGrupRpr>(AntGrupRpr.ReportName);
            _container.Register<IReport, AntYonetimRpr>(AntYonetimRpr.ReportName);
            _container.Register<IReport, AntHizmet740Rpr>(AntHizmet740Rpr.ReportName);
            _container.Register<IReport, AntSatisRpr>(AntSatisRpr.ReportName);
            _container.Register<IReport, CustomerTonajRpr>(CustomerTonajRpr.ReportName);
            _container.Register<IReport, SalesTonajRpr>(SalesTonajRpr.ReportName);
            _container.Register<IReport, MainGroupExpenseRpr>(MainGroupExpenseRpr.ReportName);
            _container.Register<IReport, InvoiceTonajRpr>(InvoiceTonajRpr.ReportName);
            _container.Register<IReport, DistributionRpr>(DistributionRpr.ReportName);
            _container.Register<IReport, DistributionSummaryRpr>(DistributionSummaryRpr.ReportName);
        }

        public void RegisterCoreDocuments()
        {
            Data.MetaData.Schema.ReadXml(Assembly.GetAssembly(typeof(BudgetManagementModule)).GetManifestResourceStream("BudgetManagementModule.BudgetManagementModuleDataSchema.xml"));
            DbCreator.AddRegistration((int)Modules.ExternalModule37, BudgetManagementModuleDbUpdateScript);
        }

        DbScripts BudgetManagementModuleDbUpdateScript(DbCreator instance)
        {
            return DbScripts.LoadFromAssembly(Assembly.GetAssembly(typeof(BudgetManagementModule)), "BudgetManagementModule.BudgetManagementModuleDbUpdateScripts.xml");
        }
    }
}
