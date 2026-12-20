using System;
using System.Windows;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Satış Tonaj. Liste Seçenekleri Bütçe Kapak kabuğundadır.</summary>
    public class SalesTonnagePolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string MonthGroup = "OptionsGroupMonths";
        public const string ShapeOption = "OptionsGroupShape";
        public const string CompareYearOption = "OptionsGroupCompareYear";
        public const string BesideOption = "OptionsGroupBeside";
        public const string HideBudgetOption = "OptionsGroupHideBudget";
        public const string HideActualOption = "OptionsGroupHideActual";
        public const string HideIdleOption = "OptionsGroupHideIdle";
        public const string CompareGroup = "OptionsGroupCompare";
        public const string ShowTutarOption = "ShowTutar";
        public const string ShowTonajOption = "ShowTonaj";
        public const string ShowFiyatOption = "ShowFiyat";
        public const string ReportStatusOption = "OptionsGroupReportStatus";
        public const int ReportStatusAll = 0;
        public const int ReportStatusOpen = 1;
        public const int ReportStatusEnding = 2;
        public const int ReportStatusEnded = 3;
        public const int ReportStatusNone = 4;

        protected virtual string DetailShape => SalesTonnageEngine.ShapeCari;

        protected virtual string RollupShape => SalesTonnageEngine.ShapeSales;

        protected virtual bool IncludeShapeOption => true;

        protected virtual bool IncludeLayoutOptions => true;

        protected virtual bool IncludeReportStatusOption => true;

        protected virtual string DefaultPeriod => "Aylık";

        protected virtual string ZeroLeftCaption => "Bütçe 0 gelmeyecek";

        protected virtual string ZeroRightCaption => "Fiili 0 gelmeyecek";

        public SalesTonnagePolicy(IContainerExtension container)
            : base(container)
        {
            Name = "SalesTonnagePolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();

            int current = BudgetSettings.WorkingYear;
            AddYearList(YearOption, SLanguage.GetString("Yıl"), 2015, current);

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.SelItem(DefaultPeriod);

            AddMonthChecks(MonthGroup);

            if (IncludeShapeOption)
            {
                RepOps shape = AddOptionGroup(ShapeOption, SLanguage.GetString("Rapor"), false, EditorType.ComboBox);
                shape.AddItem(1, SLanguage.GetString(DetailShape));
                shape.AddItem(0, SLanguage.GetString(RollupShape));
                shape.SelItem(1);
            }
            if (IncludeReportStatusOption)
            {
                RepOps status = AddOptionGroup(ReportStatusOption, SLanguage.GetString(AccountReportStatus.Caption), false, EditorType.ComboBox);
                status.AddItem(ReportStatusAll, SLanguage.GetString("Tümü"));
                status.AddItem(ReportStatusOpen, SLanguage.GetString("Sözleşmesi Devam Eden"));
                status.AddItem(ReportStatusEnding, SLanguage.GetString("Bu Dönem Aralığında Biten"));
                status.AddItem(ReportStatusEnded, SLanguage.GetString("Sözleşmesi Sona Eren"));
                status.AddItem(ReportStatusNone, SLanguage.GetString("Sözleşmesiz"));
                status.SelItem(ReportStatusAll);
            }
            AddAfterReport(current);

            if (IncludeLayoutOptions)
            {
                RepOps beside = AddOptionGroup(BesideOption, SLanguage.GetString("Veri gösterimi"), false, EditorType.ComboBox);
                beside.AddItem(1, SLanguage.GetString("Sütun"));
                beside.AddItem(0, SLanguage.GetString("Satır"));
                beside.SelItem(1);

                AddYesNo(HideBudgetOption, SLanguage.GetString(ZeroLeftCaption), 0);
                AddYesNo(HideActualOption, SLanguage.GetString(ZeroRightCaption), 0);
                AddYesNo(HideIdleOption, SLanguage.GetString("Hareketsizler Gelmesin"), 0);
            }

            RepOps compare = AddOptionGroup(CompareGroup, SLanguage.GetString("Karşılaştır"), true, EditorType.CheckBox);
            compare.AddOption(ShowTutarOption, SLanguage.GetString("Tutar"), Visibility.Visible).IsChecked = true;
            compare.AddOption(ShowTonajOption, SLanguage.GetString("Yıkama KG"), Visibility.Visible).IsChecked = true;
            compare.AddOption(ShowFiyatOption, SLanguage.GetString("Fiyat"), Visibility.Visible).IsChecked = true;
        }

        protected virtual void AddAfterReport(int currentYear)
        {
        }

        void AddYesNo(string name, string caption, int selected)
        {
            RepOps ops = AddOptionGroup(name, caption, false, EditorType.ComboBox);
            ops.AddItem(1, SLanguage.GetString("Evet"));
            ops.AddItem(0, SLanguage.GetString("Hayır"));
            ops.SelItem(selected);
        }

        public override bool ReadChecked(string optionName, bool defaultValue)
        {
            bool found = false;
            bool value = defaultValue;
            VisitAllOptions(ops =>
            {
                if (ops == null || !string.Equals(ops.Name, optionName, StringComparison.OrdinalIgnoreCase))
                    return;
                found = true;
                value = ops.IsChecked == true;
            });
            return found ? value : defaultValue;
        }

        public int[] ReadMonths()
        {
            return ReadMonthNumbers(false);
        }
    }
}
