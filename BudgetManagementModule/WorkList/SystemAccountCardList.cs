using Prism.Ioc;
using Sentez.Localization;

namespace BudgetManagementModule.WorkList
{
    /// <summary>
    /// Sistem tanımları hesap kartları: yalnızca 6 ve 7 ile başlayan hesaplar.
    /// Çalışma yılı yerel borç, alacak, bakiye ve bakiye tipi gelir. Çift tıklama hesap kartını açar.
    /// </summary>
    public class SystemAccountCardList : BudgetAccountCardList
    {
        public const string ListName = "SystemAccountCardList";

        public SystemAccountCardList(IContainerExtension container)
            : base(container, ListName, "Muhasebe Kartları Listesi")
        {
        }

        protected override bool RequireBudgetGroup => false;

        protected override bool IncludeBalance => true;

        protected override string TagCodeCaption => SLanguage.GetString("Bütçe Etiket Kodu");

        protected override string TagNameCaption => SLanguage.GetString("Bütçe Etiket Adı");

        protected override string AccountWhere => @"
  AND (a.AccountCode LIKE N'6%' OR a.AccountCode LIKE N'7%')";
    }
}
