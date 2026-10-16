using System;
using System.Collections.Generic;
using System.Linq;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Seed / formül kabul kontrolleri (şema sonrası derleme ve kayıt öncesi).
    /// </summary>
    public static class CoverTemplateAcceptance
    {
        public static string VerifySeedTemplates(int companyId = 0)
        {
            string icmalErr = CoverTemplateStore.ValidateSet(CoverTemplateSeed.BuildIcmal(companyId));
            if (icmalErr != null)
                return "ICMAL seed: " + icmalErr;

            string kapakErr = CoverTemplateStore.ValidateSet(CoverTemplateSeed.BuildKapak(companyId));
            if (kapakErr != null)
                return "KAPAK seed: " + kapakErr;

            string reject = ExpectReject(CoverTemplateSeed.BuildIcmal(companyId), lines =>
            {
                CoverTemplateLine top = lines.First(l => l.LineCode == "GELIR_TOP");
                top.Formula = "BILINMEYEN_KOD";
            });
            if (reject == null)
                return "Beklenen bilinmeyen kod reddi oluşmadı.";

            reject = ExpectReject(CoverTemplateSeed.BuildIcmal(companyId), lines =>
            {
                lines.First(l => l.LineCode == "GELIR_TOP").Formula = "KAR";
                lines.First(l => l.LineCode == "KAR").Formula = "GELIR_TOP";
            });
            if (reject == null)
                return "Beklenen döngü reddi oluşmadı.";

            reject = ExpectReject(CoverTemplateSeed.BuildIcmal(companyId), lines =>
            {
                lines.Add(new CoverTemplateLine
                {
                    LineCode = "YIKAMA2",
                    Label = "Çift",
                    SortOrder = 9990,
                    Section = CoverSections.Gelir,
                    Kind = CoverTemplateKinds.Detail,
                    Format = CoverFormats.Money,
                    SourceKind = CoverSourceKinds.GroupList,
                    GroupCodes = "GL01",
                    BudgetSide = CoverBudgetSides.GelirButcesi,
                    Role = CoverRoles.Yok,
                    YearRule = CoverYearRules.Sum,
                    InUse = true
                });
            });
            if (reject == null)
                return "Beklenen mükerrer grup reddi oluşmadı.";

            // Aynı grup, farklı rol (gelir / iade) — KAPAK 61x senaryosu kabul
            List<CoverTemplateLine> dual = CoverTemplateSeed.BuildIcmal(companyId);
            dual.Add(new CoverTemplateLine
            {
                LineCode = "GL01_IADE",
                Label = "İade",
                SortOrder = 9991,
                Section = CoverSections.Gelir,
                Kind = CoverTemplateKinds.Detail,
                Format = CoverFormats.Money,
                SourceKind = CoverSourceKinds.GroupList,
                GroupCodes = "GL01",
                BudgetSide = CoverBudgetSides.GelirButcesi,
                Role = CoverRoles.Iade,
                YearRule = CoverYearRules.Sum,
                InUse = true
            });
            string dualOk = CoverTemplateStore.ValidateSet(dual);
            if (dualOk != null)
                return "Farklı rol ile aynı grup kabul edilmeli: " + dualOk;

            // Rol: Amortisman satırı AMORT token'ına girer
            List<CoverTemplateLine> withAmort = CoverTemplateSeed.BuildIcmal(companyId);
            if (!withAmort.Any(l => string.Equals(l.Role, CoverRoles.Amortisman, StringComparison.OrdinalIgnoreCase))
                && withAmort.Any(l => l.SourceKind == CoverSourceKinds.GroupList && l.Section == CoverSections.Gider))
            {
                CoverTemplateLine firstExpense = withAmort.First(l => l.SourceKind == CoverSourceKinds.GroupList && l.Section == CoverSections.Gider);
                firstExpense.Role = CoverRoles.Amortisman;
                string ok = CoverTemplateStore.ValidateSet(withAmort);
                if (ok != null)
                    return "Amortisman rolü doğrulaması: " + ok;
            }

            List<CoverTemplateLine> icmal = CoverTemplateSeed.BuildIcmal(companyId);
            if (!icmal.Any(l => string.Equals(l.SourceKind, CoverSourceKinds.AntHizmet, StringComparison.OrdinalIgnoreCase)
                && string.Equals(l.LineCode, "ANT_HIZMET", StringComparison.OrdinalIgnoreCase)))
                return "ICMAL seed: ANT_HIZMET (AntHizmet) satırı eksik.";

            return null;
        }

        static string ExpectReject(List<CoverTemplateLine> lines, Action<List<CoverTemplateLine>> mutate)
        {
            mutate(lines);
            return CoverTemplateStore.ValidateSet(lines);
        }
    }
}
