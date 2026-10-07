using BudgetManagementModule.Parameters;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using Sentez.Core.ParameterClasses;
using Sentez.Data.Tools;
using Sentez.Localization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public class BudgetManagementParameterPM : PMDesktop
    {
        public LookupList Lists { get; set; }

        BudgetManagementParameters _parameters;
        public BudgetManagementParameters BudgetManagementParameters
        {
            get { return _parameters; }
            set
            {
                _parameters = value;
                OnPropertyChanged("BudgetManagementParameters");
            }
        }

        public Dictionary<byte, string> BudgetControlTypeList { get; } = new Dictionary<byte, string>();

        Visibility _companyBasedParameterVisibility = Visibility.Collapsed;
        public Visibility CompanyBasedParameterVisibility
        {
            get { return _companyBasedParameterVisibility; }
            set
            {
                _companyBasedParameterVisibility = value;
                OnPropertyChanged("CompanyBasedParameterVisibility");
            }
        }

        int? _parameterCompanyId;
        public int? ParameterCompanyId
        {
            get { return _parameterCompanyId; }
            set
            {
                if (_parameterCompanyId == value) return;
                _parameterCompanyId = value;
                OnPropertyChanged("ParameterCompanyId");
                LoadParameters();
            }
        }

        public BudgetManagementParameterPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            Lists = ActiveSession.LookupList.GetChild(UtilityFunctions.GetConnection(ActiveSession.dbInfo.DBProvider, ActiveSession.dbInfo.ConnectionString));

            BudgetControlTypeList.Clear();
            BudgetControlTypeList.Add(0, SLanguage.GetString("Uyar"));
            BudgetControlTypeList.Add(1, SLanguage.GetString("Engelle"));

            InsertContextMenu(AddToMenu(new MenuItemPM(SLanguage.GetString("Kaydet"), "SaveParametersCommand") { ShortcutKey = System.Windows.Input.Key.F5, ShortcutKeyModifier = System.Windows.Input.ModifierKeys.None }, null));

            var programParam = ActiveSession.ParamService.GetParameterClass<ProgramParameters>();
            CompanyBasedParameterVisibility = programParam != null && programParam.CanCompanyBased == 1 ? Visibility.Visible : Visibility.Collapsed;

            LoadParameters();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(901, "SaveParametersCommand", SLanguage.GetString("Parametreleri Kaydet"), OnSaveParametersCommand, null);
        }

        void LoadParameters()
        {
            var parameters = SysMng.Instance.getSession().ParamService.GetParameterClass<BudgetManagementParameters>();
            if (parameters == null)
                return;

            parameters.Load(ParameterCompanyId, null, null, SysMng.Instance.getSession().dbInfo.Connection);
            BudgetManagementParameters = parameters;
        }

        void OnSaveParametersCommand(ISysCommandParam arg)
        {
            TabControl focusedTab = FCtrl("TabGenel") as TabControl;
            if (focusedTab != null) focusedTab.Focus();

            if (BudgetManagementParameters == null)
                return;

            BudgetManagementParameters.Save(ParameterCompanyId, null, null, SysMng.Instance.getSession().dbInfo.Connection);
        }
    }
}
