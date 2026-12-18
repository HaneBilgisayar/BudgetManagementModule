using System;
using System.Collections.Generic;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Aylık bütçe-fiili tablosu. Bütçe kolonunun yerinde geçmiş yılın fiili durur.
    /// Geçmiş yıl, seçilen yıldan bir önceki yıldır.
    /// </summary>
    public sealed class PriorYearActualComparePM : MonthlyBudgetActualPM
    {
        public PriorYearActualComparePM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenMenu => PriorYearActualEngine.Menu;

        protected override bool LeadWithActual => true;

        protected override bool RateOnCurrent => true;

        protected override string LeftMonthCaption => "Ay " + PriorText;

        protected override string RightMonthCaption => "Ay Fiili";

        protected override string LeftPeriodCaption => "Dönem " + PriorText;

        protected override string RightPeriodCaption => "Dönem Fiili";

        string PriorText
        {
            get
            {
                int prior = PriorYearActualEngine.PriorYear(Year);
                return prior > 0 ? prior.ToString() : "Geçmiş";
            }
        }

        protected override string CompareSentence =>
            "Sapma, fiili eksi " + PriorText + " kolonudur. Yüzde, sapmanın fiiliye bölümüdür. Fiili sıfırsa yüzde çizgidir.";

        protected override string Heading(bool group, string tabHeader)
        {
            return PriorYearActualEngine.Title(Year, PriorYearActualEngine.PriorYear(Year), SelectedMonth, tabHeader, group);
        }

        protected override MonthlyBudgetActualPolicy CreatePolicy()
        {
            return new PriorYearActualPolicy(_container);
        }

        protected override void ForgetSources()
        {
            int companyId = BudgetDb.CompanyId;
            ActualSnapshot.Forget(companyId, Year);
            int prior = PriorYearActualEngine.PriorYear(Year);
            if (prior > 0)
                ActualSnapshot.Forget(companyId, prior);
        }

        protected override bool EnsureFacts()
        {
            if (!base.EnsureFacts())
                return false;
            int prior = PriorYearActualEngine.PriorYear(Year);
            if (prior <= 0 || !ActualSnapshot.Ensure(BudgetDb.CompanyId, prior))
            {
                FactsNote = "Geçmiş yıl fiili değerleri bulunamadı.";
                return false;
            }
            return true;
        }

        protected override IEnumerable<string> TabCodes(int companyId)
        {
            SortedSet<string> codes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            Take(codes, BudgetDetailEngine.ExpenseProjectCodes(companyId, Year));
            int prior = PriorYearActualEngine.PriorYear(Year);
            if (prior > 0)
                Take(codes, BudgetDetailEngine.ExpenseProjectCodes(companyId, prior));
            return codes;
        }

        protected override BudgetReportRunResult DetailSheet(IReadOnlyCollection<string> projects, string shape)
        {
            BudgetReportRunResult result = new BudgetReportRunResult { ShowCostCenter = true };
            try
            {
                int companyId = BudgetDb.CompanyId;
                string detail = MonthlyBudgetActualEngine.DetailShape(shape);
                result.Rows.AddRange(BudgetDetailEngine.ReportRows(companyId, Year, true, projects, detail));
                int prior = PriorYearActualEngine.PriorYear(Year);
                List<BudgetReportResultRow> priorRows = prior > 0
                    ? BudgetDetailEngine.ReportRows(companyId, prior, true, projects, detail)
                    : new List<BudgetReportResultRow>();
                PriorYearActualEngine.Overlay(result, priorRows);
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        protected override string HelpBody()
        {
            int prior = PriorYearActualEngine.PriorYear(Year);
            string priorText = prior > 0 ? prior.ToString() : "geçmiş yıl";
            return (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                "Ay ve dönem toplamında iki yılın fiili\r\n\r\n" +
                "Giriş\r\n\r\n" +
                "Bu tablo, Aylık Karşılaştırma Bütçe Fiili Raporu ile aynı satır ve sekmeleri kullanır. İlk kolon seçilen yılın fiilidir. Yanındaki kolon " + priorText + " fiilidir. Dönem toplamı Ocak’tan seçili aya kadardır. Satır listesi Bütçe Detay iskeletidir. Ocak seçilince ay toplamı ile dönem toplamı aynıdır. Üstte sekmeler durur. Grup, şirket raporudur. Aylık Yıkama KG, gelirler ve gider grupları yalnız bu sekmededir. Ardından Yönetim, Üretim ve Satış Pazarlama gelir. Projeler onların ardından 6100, 6200 sırasında durur. Bu sayfalarda yıkama KG, gelir ve gider grubu yazılmaz. Görünen satırlar o sayfanın projelerine ait gider çeşitleridir.\r\n\r\n" +
                "Satır\r\n\r\n" +
                "Seçeneklerde Satır, satırın tanımını seçer. Grup Kodu, her bütçe grubunu tek satırda toplar ve Grup Kodu kolonuna GL, GD veya GÇ kodunu yazar. Masraf yeri, gider grubunun altına masraf yerlerini açar. Muhasebe Hesap, grubun altına hesapları açar. İki ayrıntıda da Grup Kodu kolonu o satırın bütçe grubunu gösterir. Toplam satırları ayrıntıyı ikinci kez toplamaz.\r\n\r\n" +
                "Kolon\r\n\r\n" +
                "Her iki grup dört kolondur: Fiili, " + priorText + ", Sapma ve yüzde. Fiili, seçilen yılın fiilidir. " + priorText + ", bir önceki yılın fiilidir. Sapma, fiili eksi " + priorText + " kolonudur. Yüzde, sapmanın fiiliye bölümüdür. Fiili sıfırsa yüzde çizgi olur. Kg satırı, dönemin gelirini Aylık Yıkama KG’ye böler. E Bitda kg, amortisman, finansman ve kur farkı düşülmüş giderin Aylık Yıkama KG’ye bölümüdür.\r\n\r\n" +
                "Ay\r\n\r\n" +
                "Ay listesinden ay seçilir. Yıl değişince geçmiş yıl da bir yıl geriye kayar. Yenile, iki yılın fiilisini yeniden okur.\r\n\r\n" +
                "Excel\r\n\r\n" +
                "Excel Aktar, ekrandaki tabloyu dosyaya yazar ve açar.";
        }

        static void Take(SortedSet<string> codes, IEnumerable<string> source)
        {
            if (source == null)
                return;
            foreach (string code in source)
            {
                string trimmed = (code ?? "").Trim();
                if (trimmed.Length > 0)
                    codes.Add(trimmed);
            }
        }
    }
}
