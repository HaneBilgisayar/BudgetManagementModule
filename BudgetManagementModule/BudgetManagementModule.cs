using BudgetManagementModule.Common;
using BudgetManagementModule.Models;
using BudgetManagementModule.Parameters;
using BudgetManagementModule.PresentationModels;
using BudgetManagementModule.Reports;
using BudgetManagementModule.Services;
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
            BudgetDepartmentBO.EnsureDepartmentType();
            BudgetOptionChrome.Install();
        }

        public override void RegisterModuleCommands()
        {
            RegisterCardHooks();
            RegisterSalesBudgetCommands();
        }

        private void _sysMng_AfterDesktopLogin(object sender, EventArgs e)
        {
            BudgetOptionChrome.Install();
            LookupList lists = BudgetDb.Session?.LookupList;
            if (lists != null)
                BudgetLookups.Ensure(lists);
            BudgetUpdateLog.WriteIfVersionChanged();
            WarnMissingColumns();

            try
            {
                if (BudgetDb.CompanyId > 0)
                {
                    string sideMsg = LedgerBudgetSideSeed.Ensure(BudgetDb.CompanyId);
                    if (!string.IsNullOrEmpty(sideMsg))
                        ShowMessage(sideMsg, ConstantStr.Warning);
                    if (BudgetReportSeed.TableExists())
                    {
                        string reportMsg = UsedReportSeed.Ensure(BudgetDb.CompanyId, BudgetDb.UserId);
                        if (!string.IsNullOrEmpty(reportMsg))
                            ShowMessage(reportMsg, ConstantStr.Warning);
                    }
                }
            }
            catch (Exception ex)
            {
                ShowMessage(SLanguage.GetString("Bütçe modülü açılış hazırlığı tamamlanamadı.") + " " + ex.GetType().Name + ": " + ex.Message, ConstantStr.Warning);
            }
        }

        static void WarnMissingColumns()
        {
            try
            {
                object missing = BudgetDb.Scalar(@"
SELECT CASE WHEN OBJECT_ID(N'Erp_BudgetMainGroup', N'U') IS NULL THEN 0
            WHEN COL_LENGTH(N'Erp_BudgetMainGroup', N'IncomeOrderNo') IS NULL OR COL_LENGTH(N'Erp_BudgetMainGroup', N'ExpenseOrderNo') IS NULL THEN 1
            ELSE 0 END");
                bool orderMissing = BudgetDb.Int(missing) == 1;
                bool coverMissing = BudgetDb.Int(BudgetDb.Scalar("SELECT CASE WHEN OBJECT_ID(N'Erp_BudgetCoverLine', N'U') IS NULL THEN 1 ELSE 0 END")) == 1;
                bool reportMissing = BudgetDb.Int(BudgetDb.Scalar("SELECT CASE WHEN OBJECT_ID(N'Erp_BudgetReport', N'U') IS NULL THEN 1 ELSE 0 END")) == 1;
                bool formulaMissing = !BudgetReportFormulas.TableExists();
                bool sideMissing = !LedgerBudgetSideSeed.ColumnExists();

                if (orderMissing)
                    ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; \"Gelir Sıra No\" ve \"Gider Sıra No\" alanları eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı.") + BudgetUpdateLog.DialogSuffix(), ConstantStr.Warning);
                if (coverMissing)
                    ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; kapak satır şablonu tablosu (Erp_BudgetCoverLine) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı.") + BudgetUpdateLog.DialogSuffix(), ConstantStr.Warning);
                if (reportMissing)
                    ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; bütçe rapor tanım tabloları (Erp_BudgetReport) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı.") + BudgetUpdateLog.DialogSuffix(), ConstantStr.Warning);
                if (formulaMissing)
                    ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; hesaplama formül tablosu (Erp_BudgetReportTotalFormula) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı.") + BudgetUpdateLog.DialogSuffix(), ConstantStr.Warning);
                if (sideMissing)
                    ShowMessage(LedgerBudgetSideSeed.MissingColumnMessage() + BudgetUpdateLog.DialogSuffix(), ConstantStr.Warning);
            }
            catch (Exception ex)
            {
                ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı kontrolü tamamlanamadı.") + " " + ex.GetType().Name + ": " + ex.Message, ConstantStr.Warning);
            }
        }

        private void RegisterBO()
        {
            ParameterFactory.StaticFactory.RegisterParameterClass(typeof(BudgetManagementParameters), (int)Modules.ExternalModule37);

            _container.Register<IBusinessObject, BudgetMainGroupBO>("BudgetMainGroupBO");
            _container.Register<IBusinessObject, BudgetDepartmentBO>("BudgetDepartmentBO");
            _container.Register<IBusinessObject, BudgetReportBO>("BudgetReportBO");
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
            AddView("BudgetMainGroupCard", "BudgetMainGroupCard");
            AddView("BudgetDepartmentCard", "BudgetDepartmentCard");
            AddView("BudgetTypeListViewW", "BudgetTypeListView");
            AddView("BudgetAccountListViewW", "BudgetAccountListView");
            AddView("CurrentAccountContractListViewW", "CurrentAccountContractListView");
            AddView("ExpenseAccountControlViewW", "ExpenseAccountControlView");
            AddView("ExpenseBudgetViewW", "ExpenseBudgetView");
            AddView("IncomeBudgetViewW", "IncomeBudgetView");
            AddView("PersonnelBudgetViewW", "PersonnelBudgetView");
            AddView("PersonnelBudgetEntryViewW", "PersonnelBudgetEntryView");
            AddView("PersonnelBudgetExcelViewW", "PersonnelBudgetExcelView");
            AddView("PersonnelBudgetCompareViewW", "PersonnelBudgetCompareView");
            AddView("DailyStaffCheckInViewW", "DailyStaffCheckInView");
            AddView("ForexBudgetViewW", "ForexBudgetView");
            AddView("IncomeExcelImportViewW", "IncomeExcelImportView");
            AddView("GroupExcelImportViewW", "GroupExcelImportView");
            AddView("ExpenseExcelImportViewW", "ExpenseExcelImportView");
            AddView("SalesBudgetImportViewW", "SalesBudgetImportView");
            AddView("BudgetGLAccountTabViewW", "BudgetGLAccountTabView");
            AddView("BudgetCurrentAccountTabViewW", "BudgetCurrentAccountTabView");
            AddView("BudgetCostCenterTabViewW", "BudgetCostCenterTabView");
            AddView("BudgetDepartmentTabViewW", "BudgetDepartmentTabView");
            AddView("DepartmentProjectViewW", "DepartmentProjectView");
            AddView("BudgetManagementParameterViewW", "BudgetManagementParameterView");
            AddView("BudgetWorkbookViewW", "BudgetWorkbookView");
            AddView("ActualEntryViewW", "ActualEntryView");
            AddView("IncomeBreakdownViewW", "IncomeBreakdownView");
            AddView("ArchiveListViewW", "ArchiveListView");
            AddView("YearCompareViewW", "YearCompareView");
            AddView("WashKgChartViewW", "WashKgChartView");
            AddView("ProfitChartViewW", "ProfitChartView");
            AddView("BudgetGroupChartViewW", "WashKgChartView");
            AddView("ExpenseSummaryCompareViewW", "ExpenseSummaryCompareView");
            AddView("AntBudgetScreenViewW", "AntBudgetScreenView");
            AddView("PlaceActualViewW", "PlaceActualView");
            AddView("CoverTemplateViewW", "CoverTemplateView");
            AddView("BudgetReportRunViewW", "BudgetReportRunView");
            AddView("LaundryGroupViewW", "LaundryGroupView");
            AddView("ExpenseBudgetReviewViewW", "ExpenseBudgetReviewView");
            AddView("MonthlyBudgetActualViewW", "MonthlyBudgetActualView");
            AddView("PriorYearActualViewW", "MonthlyBudgetActualView");
            AddView("SalesTonnageViewW", "SalesTonnageView");
            AddView("SalesCategoryViewW", "SalesTonnageView");
            AddView("RevenueBudgetCompareViewW", "RevenueBudgetCompareView");
            AddView("InvoiceTonnageViewW", "InvoiceTonnageView");
            AddView("IncomeStatementViewW", "IncomeStatementView");
            AddView("MonthlyIncomeStatementViewW", "MonthlyIncomeStatementView");
            AddView("AssetBudgetBoardViewW", "AssetBudgetBoardView");
            AddView("RevenueBudgetActualViewW", "RevenueBudgetActualView");
            AddView("MainGroupRevenueViewW", "MainGroupRevenueView");
            AddView("IncomeAccountTrialViewW", "IncomeAccountTrialView");
            AddView("ExpenseAccountTrialViewW", "IncomeAccountTrialView");
            AddView("IncomeAccountYearCompareViewW", "IncomeAccountYearCompareView");
            AddView("CustomerTonnageCompareViewW", "CustomerTonnageCompareView");
            AddView("BudgetDetailReportViewW", "BudgetDetailReportView");
            AddView("ControlReportViewW", "ControlReportView");
            AddView("FixedAssetBudgetViewW", "FixedAssetBudgetView");
            AddView("FixedAssetBudgetReportViewW", "FixedAssetBudgetReportView");
            AddView("BudgetArchiveViewW", "BudgetArchiveView");
            AddView("PeriodCloseViewW", "PeriodCloseView");
            AddView("ActualArchiveCompareViewW", "ActualArchiveCompareView");
            AddView("ArchiveGroupReceiptViewW", "ArchiveGroupReceiptView");
            AddView("BudgetServiceReportTabViewW", "BudgetServiceReportTabView");
            AddView("BudgetProjectReportTabViewW", "BudgetProjectReportTabView");
            AddView("BudgetLedgerSideTabViewW", "BudgetLedgerSideTabView");
            AddView("BudgetCdTypeHeaderViewW", "BudgetCdTypeHeaderView");
            AddView("ActualValuesViewW", "ActualValuesView");
            AddView("FixedAssetBudgetDefinitionViewW", "FixedAssetBudgetDefinitionView");
            AddView("FixedAssetBudgetLineViewW", "FixedAssetBudgetLineView");
        }

        static void AddView(string resourceName, string fileName)
        {
            ResMng.AddRes(resourceName, "/BudgetManagementModule;component/Views/" + fileName + ".xaml", ResSource.Resource, ResourceType.View, Modules.ExternalModule37, 0, 0);
        }

        private void RegisterPM()
        {
            _container.Register<IPMBase, BudgetMainGroupPM>("BudgetMainGroupPM");
            _container.Register<IPMBase, BudgetDepartmentPM>("BudgetDepartmentPM");
            _container.Register<IPMBase, BudgetTypeListPM>("BudgetTypeListPM");
            _container.Register<IPMBase, ExpenseAccountListPM>("ExpenseAccountListPM");
            _container.Register<IPMBase, IncomeAccountListPM>("IncomeAccountListPM");
            _container.Register<IPMBase, CurrentAccountContractListPM>("CurrentAccountContractListPM");
            _container.Register<IPMBase, ExpenseAccountControlPM>("ExpenseAccountControlPM");
            _container.Register<IPMBase, ExpenseBudgetPM>("ExpenseBudgetPM");
            _container.Register<IPMBase, IncomeBudgetPM>("IncomeBudgetPM");
            _container.Register<IPMBase, PersonnelBudgetPM>("PersonnelBudgetPM");
            _container.Register<IPMBase, PersonnelBudgetEntryPM>("PersonnelBudgetEntryPM");
            _container.Register<IPMBase, PersonnelBudgetExcelPM>("PersonnelBudgetExcelPM");
            _container.Register<IPMBase, PersonnelBudgetComparePM>("PersonnelBudgetComparePM");
            _container.Register<IPMBase, DailyStaffCheckInPM>("DailyStaffCheckInPM");
            _container.Register<IPMBase, ForexBudgetPM>("ForexBudgetPM");
            _container.Register<IPMBase, IncomeExcelImportPM>("IncomeExcelImportPM");
            _container.Register<IPMBase, GroupExcelImportPM>("GroupExcelImportPM");
            _container.Register<IPMBase, ExpenseExcelImportPM>("ExpenseExcelImportPM");
            _container.Register<IPMBase, SalesBudgetImportPM>("SalesBudgetImportPM");
            _container.Register<IPMBase, BudgetManagementParameterPM>("BudgetManagementParameterPM");
            _container.Register<IPMBase, BudgetWorkbookPM>("BudgetWorkbookPM");
            _container.Register<IPMBase, ActualEntryPM>("ActualEntryPM");
            _container.Register<IPMBase, IncomeBreakdownPM>("IncomeBreakdownPM");
            _container.Register<IPMBase, ArchiveListPM>("ArchiveListPM");
            _container.Register<IPMBase, ArchiveSalesPM>("ArchiveSalesPM");
            _container.Register<IPMBase, ArchiveExpensePM>("ArchiveExpensePM");
            _container.Register<IPMBase, ArchiveIncomePM>("ArchiveIncomePM");
            _container.Register<IPMBase, ArchiveForexPM>("ArchiveForexPM");
            _container.Register<IPMBase, YearComparePM>("YearComparePM");
            _container.Register<IPMBase, WashKgChartPM>("WashKgChartPM");
            _container.Register<IPMBase, ProfitChartPM>("ProfitChartPM");
            _container.Register<IPMBase, BudgetGroupChartPM>("BudgetGroupChartPM");
            _container.Register<IPMBase, YearCompareCariPM>("YearCompareCariPM");
            _container.Register<IPMBase, YearCompareResultPM>("YearCompareResultPM");
            _container.Register<IPMBase, YearCompareBookPM>("YearCompareBookPM");
            _container.Register<IPMBase, YearCompareCostPM>("YearCompareCostPM");
            _container.Register<IPMBase, YearCompareProjectPM>("YearCompareProjectPM");
            _container.Register<IPMBase, YearCompareAccountPM>("YearCompareAccountPM");
            _container.Register<IPMBase, YearCompareIncomePM>("YearCompareIncomePM");
            _container.Register<IPMBase, YearCompareSalesPM>("YearCompareSalesPM");
            _container.Register<IPMBase, YearCompareGroupPM>("YearCompareGroupPM");
            _container.Register<IPMBase, IncomeAccountYearComparePM>("IncomeAccountYearComparePM");
            _container.Register<IPMBase, CustomerTonnageComparePM>("CustomerTonnageComparePM");
            _container.Register<IPMBase, BudgetDetailReportPM>("BudgetDetailReportPM");
            _container.Register<IPMBase, ExpenseSummaryComparePM>("ExpenseSummaryComparePM");
            _container.Register<IPMBase, AntGroupBudgetScreenPM>("AntGroupBudgetScreenPM");
            _container.Register<IPMBase, AntManagementBudgetScreenPM>("AntManagementBudgetScreenPM");
            _container.Register<IPMBase, AntService740BudgetScreenPM>("AntService740BudgetScreenPM");
            _container.Register<IPMBase, AntSalesBudgetScreenPM>("AntSalesBudgetScreenPM");
            _container.Register<IPMBase, PlaceActualPM>("PlaceActualPM");
            _container.Register<IPMBase, CoverTemplatePM>("CoverTemplatePM");
            _container.Register<IPMBase, BudgetReportGenelPM>("BudgetReportGenelPM");
            _container.Register<IPMBase, BudgetReportIcmalPM>("BudgetReportIcmalPM");
            _container.Register<IPMBase, BudgetReportKapakPM>("BudgetReportKapakPM");
            _container.Register<IPMBase, BudgetDetailReportAccountPM>("BudgetDetailReportAccountPM");
            _container.Register<IPMBase, BudgetDetailReportCostPM>("BudgetDetailReportCostPM");
            _container.Register<IPMBase, ArchiveBudgetReportPM>("ArchiveBudgetReportPM");
            _container.Register<IPMBase, ActualIcmalPM>("ActualIcmalPM");
            _container.Register<IPMBase, CoverFieldReportPM>("CoverFieldReportPM");
            _container.Register<IPMBase, ActualValuesPM>("ActualValuesPM");
            _container.Register<IPMBase, LaundryGroupPM>("LaundryGroupPM");
            _container.Register<IPMBase, ExpenseBudgetReviewPM>("ExpenseBudgetReviewPM");
            _container.Register<IPMBase, MonthlyBudgetActualPM>("MonthlyBudgetActualPM");
            _container.Register<IPMBase, PriorYearActualComparePM>("PriorYearActualComparePM");
            _container.Register<IPMBase, SalesTonnagePM>("SalesTonnagePM");
            _container.Register<IPMBase, SalesCategoryPM>("SalesCategoryPM");
            _container.Register<IPMBase, RevenueBudgetComparePM>("RevenueBudgetComparePM");
            _container.Register<IPMBase, InvoiceTonnagePM>("InvoiceTonnagePM");
            _container.Register<IPMBase, IncomeStatementPM>("IncomeStatementPM");
            _container.Register<IPMBase, AssetBudgetBoardPM>("AssetBudgetBoardPM");
            _container.Register<IPMBase, RevenueBudgetActualPM>("RevenueBudgetActualPM");
            _container.Register<IPMBase, MonthlyIncomeStatementPM>("MonthlyIncomeStatementPM");
            _container.Register<IPMBase, MainGroupRevenuePM>("MainGroupRevenuePM");
            _container.Register<IPMBase, IncomeAccountTrialPM>("IncomeAccountTrialPM");
            _container.Register<IPMBase, ExpenseAccountTrialPM>("ExpenseAccountTrialPM");
            _container.Register<IPMBase, Control6100PM>("Control6100PM");
            _container.Register<IPMBase, Control6200PM>("Control6200PM");
            _container.Register<IPMBase, Control6300PM>("Control6300PM");
            _container.Register<IPMBase, Control6400PM>("Control6400PM");
            _container.Register<IPMBase, Control6500PM>("Control6500PM");
            _container.Register<IPMBase, Control6600PM>("Control6600PM");
            _container.Register<IPMBase, Control6700PM>("Control6700PM");
            _container.Register<IPMBase, Control6800PM>("Control6800PM");
            _container.Register<IPMBase, Control6900PM>("Control6900PM");
            _container.Register<IPMBase, FixedAssetBudgetPM>("FixedAssetBudgetPM");
            _container.Register<IPMBase, FixedAssetBudgetReportPM>("FixedAssetBudgetReportPM");
            _container.Register<IPMBase, BudgetArchivePM>("BudgetArchivePM");
            _container.Register<IPMBase, PeriodClosePM>("PeriodClosePM");
            _container.Register<IPMBase, ActualArchiveComparePM>("ActualArchiveComparePM");
            _container.Register<IPMBase, ArchiveGroupReceiptPM>("ArchiveGroupReceiptPM");
            _container.Register<IPMBase, FixedAssetBudgetDefinitionPM>("FixedAssetBudgetDefinitionPM");
            _container.Register<IPMBase, FixedAssetBudgetLinePM>("FixedAssetBudgetLinePM");
        }

        private void RegisterReports()
        {
            _container.Register<IReport, BudgetMainGroupList>(BudgetMainGroupBO.ListName);
            _container.Register<IReport, BudgetGroupPickList>(BudgetGroupPickList.ListName);
            _container.Register<IReport, BudgetReportCardPickList>(BudgetReportCardPickList.ListName);
            _container.Register<IReport, BudgetDepartmentList>(BudgetDepartmentBO.ListName);
            _container.Register<IReport, IncomeBudgetAccountList>(IncomeBudgetAccountList.ListName);
            _container.Register<IReport, ExpenseBudgetAccountList>(ExpenseBudgetAccountList.ListName);
            _container.Register<IReport, SystemAccountCardList>(SystemAccountCardList.ListName);

            _container.Register<IReport, BudgetCoverRpr>(BudgetCoverRpr.ReportName);
            _container.Register<IReport, EstimatedBudgetCoverRpr>(EstimatedBudgetCoverRpr.ReportName);
            _container.Register<IReport, BudgetCoverIcmalRpr>(BudgetCoverIcmalRpr.ReportName);
            _container.Register<IReport, BudgetGroupRpr>(BudgetGroupRpr.ReportName);
            _container.Register<IReport, BudgetCostCenterRpr>(BudgetCostCenterRpr.ReportName);
            _container.Register<IReport, BudgetProjectRpr>(BudgetProjectRpr.ReportName);
            _container.Register<IReport, BudgetAccountRpr>(BudgetAccountRpr.ReportName);
            _container.Register<IReport, ExpensePlaceRpr>(ExpensePlaceRpr.ReportName);
            _container.Register<IReport, InvoiceTonnageRpr>(InvoiceTonnageRpr.ReportName);
            _container.Register<IReport, IncomeAccountYearCompareRpr>(IncomeAccountYearCompareRpr.ReportName);
            _container.Register<IReport, ExpenseAccountYearCompareRpr>(ExpenseAccountYearCompareRpr.ReportName);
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
