using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>ICMAL ve KAPAK varsayılan satır şablonunu üretir / yazar.</summary>
    public static class CoverTemplateSeed
    {
        static readonly (string Code, string Label, string Group)[] IcmalIncome =
        {
            ("YIKAMA", "YIKAMA GELİRİ", "GL01"),
            ("KURU", "KURU TEMİZLEME GELİRİ", "GL02"),
            ("DIS_CAMASIR", "DIŞ ÇAMAŞIRHANE GELİRLERİ", "GL03"),
            ("TEKSTIL_KIRA", "TEKSTİL KİRALAMA GELİRİ", "GL04"),
            ("NAKLIYE", "NAKLİYE GELİRLERİ", "GL05"),
            ("TEKSTIL_SATIS", "TEKSTİL SATIŞ GELİRİ", "GL06"),
            ("OZEL", "ÖZEL YIKAMA GELİRLERİ", "GL07"),
            ("DIGER_HIZMET", "DİĞER HİZMET GELİRLERİ", "GL08"),
            ("YEMEK_SATIS", "YEMEK SATIŞ GELİRLERİ", "GL09"),
            ("SOGUK_DEPO", "SOĞUK HAVA DEPO KİRA GEL.", "GL10"),
            ("DIGER_SATIS", "DİĞER SATIŞ GELİRLERİ", "GL11"),
            ("PRIM", "PRİM GELİRLERİ", "GL12"),
            ("DIGER_FAAL", "64-67 DİĞ.FAAL. OLAN GEL", "GL13")
        };

        public static string Ensure(int companyId, string reportCode)
        {
            if (!CoverTemplateStore.TableExists())
                return CoverTemplateStore.MissingTableMessage();
            if (CoverTemplateStore.HasAny(companyId, reportCode))
                return null;
            return Reset(companyId, reportCode);
        }

        public static string Reset(int companyId, string reportCode)
        {
            if (!CoverTemplateStore.TableExists())
                return CoverTemplateStore.MissingTableMessage();
            List<CoverTemplateLine> lines = string.Equals(reportCode, CoverReportCodes.Icmal, StringComparison.OrdinalIgnoreCase)
                ? BuildIcmal(companyId)
                : BuildKapak(companyId);
            string seedError = CoverTemplateStore.ValidateSet(lines);
            if (seedError != null)
                return "Varsayılan şablon geçersiz: " + seedError;
            return CoverTemplateStore.ReplaceAll(companyId, reportCode, lines);
        }

        public static List<CoverTemplateLine> BuildIcmal(int companyId)
        {
            List<CoverTemplateLine> lines = new List<CoverTemplateLine>();
            int order = 0;
            void Add(CoverTemplateLine line)
            {
                order += 10;
                line.ReportCode = CoverReportCodes.Icmal;
                line.SortOrder = order;
                lines.Add(line);
            }

            Add(Meta("TONAJ", SLanguage.GetString("Aylık Yıkama KG"), CoverSourceKinds.Tonaj, CoverFormats.Qty, CoverYearRules.Sum));
            Add(Meta("KUR", SLanguage.GetString("KUR"), CoverSourceKinds.Kur, CoverFormats.Rate, CoverYearRules.AverageNonZero));
            Add(Header("GELIR_HDR", SLanguage.GetString("GELİRLER"), CoverSections.Gelir));

            foreach ((string code, string label, string group) in IcmalIncome)
            {
                string role = group == "GL13" ? CoverRoles.DigerFaaliyet : CoverRoles.Yok;
                Add(Group(code, label, CoverSections.Gelir, group, CoverBudgetSides.RevenueBudgetComparesi, role, CoverTemplateKinds.Detail));
            }

            Add(Formula("GELIR_TOP", SLanguage.GetString("GELİRLER TOPLAMI"), CoverSections.Gelir, CoverTemplateKinds.Total, CoverFormats.Money, "GELIR", null, CoverYearRules.Sum));
            Add(Formula("BRUT_KG", SLanguage.GetString("Brüt Gelir Kg"), CoverSections.Gelir, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GELIR, TONAJ)", "DIV(Y(GELIR_TOP), Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("SATIS_KG", SLanguage.GetString("Satış Fiyat Kg"), CoverSections.Gelir, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GELIR - DIGER, TONAJ)", "DIV(Y(GELIR_TOP) - DIGER, Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("NET_KG", SLanguage.GetString("Net Gelir Kg (iade-isk. düşülmüş)"), CoverSections.Gelir, CoverTemplateKinds.Ratio, CoverFormats.PerKg,
                "DIV(GELIR - DIGER - ABS(IADE) - ABS(ISKONTO), TONAJ)",
                "DIV(Y(GELIR_TOP) - DIGER - ABS(IADE) - ABS(ISKONTO), Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("FX_GELIR", SLanguage.GetString("Döviz Gelir"), CoverSections.Gelir, CoverTemplateKinds.Ratio, CoverFormats.Fx,
                "DIV(SATIS_KG, KUR)", "DIV(Y(SATIS_KG), Y(KUR))", CoverYearRules.Formula));

            Add(Header("GIDER_HDR", SLanguage.GetString("GİDERLER"), CoverSections.Gider));
            foreach (GroupInfo group in LoadExpenseGroups(companyId))
            {
                string role = RoleForExpense(group.Code, group.Name);
                string kind = role == CoverRoles.Iade || role == CoverRoles.Iskonto ? CoverTemplateKinds.Accent : CoverTemplateKinds.Detail;
                string side = role == CoverRoles.Iade || role == CoverRoles.Iskonto ? CoverBudgetSides.RevenueBudgetComparesi : CoverBudgetSides.ExpenseBudgetReviewsi;
                Add(Group("G" + group.Code.Replace("Ç", "C").Replace("ç", "c"), group.Name, CoverSections.Gider, group.Code, side, role, kind));
            }

            Add(AntServiceLine("ANT_HIZMET", SLanguage.GetString("ANT-HİZMET MALİYET TOPLAMI")));
            Add(Formula("GIDER_TOP", SLanguage.GetString("GİDERLER TOPLAMI"), CoverSections.Gider, CoverTemplateKinds.Total, CoverFormats.Money, "GIDER", null, CoverYearRules.Sum));
            Add(Formula("GIDER_KG", SLanguage.GetString("Kg Başına Genel Maliyet"), CoverSections.Alt, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GIDER, TONAJ)", "DIV(Y(GIDER_TOP), Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("AMORT_HARIC_KG", SLanguage.GetString("Amortisman Hariç Kg Mal."), CoverSections.Alt, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GIDER - AMORT, TONAJ)", "DIV(Y(GIDER_TOP) - AMORT, Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("EBITDA_KG", SLanguage.GetString("E Bitda Kg Maliyet"), CoverSections.Alt, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GIDER - AMORT - FINANS, TONAJ)", "DIV(Y(GIDER_TOP) - AMORT - FINANS, Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("KAR", SLanguage.GetString("KAR/ZARAR"), CoverSections.Alt, CoverTemplateKinds.Result, CoverFormats.Money, "GELIR - GIDER", null, CoverYearRules.Sum));
            Add(Formula("KAR_AMORT", SLanguage.GetString("Amor. Hariç Kar-Zarar"), CoverSections.Alt, CoverTemplateKinds.Result, CoverFormats.Money, "KAR + AMORT", null, CoverYearRules.Sum));
            Add(Formula("EBITDA", SLanguage.GetString("E Bitda"), CoverSections.Alt, CoverTemplateKinds.Result, CoverFormats.Money, "KAR + AMORT + FINANS", null, CoverYearRules.Sum));
            Add(Formula("EBITDA_EUR", SLanguage.GetString("E Bitda Euro"), CoverSections.Alt, CoverTemplateKinds.Ratio, CoverFormats.Fx, "DIV(EBITDA, KUR)", "DIV(Y(EBITDA), Y(KUR))", CoverYearRules.Formula));
            Add(Formula("EBITDA_PCT", SLanguage.GetString("E Bitda %"), CoverSections.Alt, CoverTemplateKinds.Ratio, CoverFormats.Rate,
                "PCT(EBITDA, GELIR - DIGER - ABS(IADE) - ABS(ISKONTO))",
                "PCT(Y(EBITDA), Y(GELIR_TOP) - DIGER - ABS(IADE) - ABS(ISKONTO))", CoverYearRules.Formula));
            return lines;
        }

        public static List<CoverTemplateLine> BuildKapak(int companyId)
        {
            List<CoverTemplateLine> lines = new List<CoverTemplateLine>();
            int order = 0;
            void Add(CoverTemplateLine line)
            {
                order += 10;
                line.ReportCode = CoverReportCodes.Kapak;
                line.SortOrder = order;
                lines.Add(line);
            }

            List<GroupInfo> groups = LoadAllGroups(companyId);
            HashSet<string> incomeCodes = IncomeCodesFromBudget(companyId);
            Add(Meta("TONAJ", SLanguage.GetString("Aylık Yıkama KG"), CoverSourceKinds.Tonaj, CoverFormats.Qty, CoverYearRules.Sum));
            Add(Meta("KUR", SLanguage.GetString("KUR"), CoverSourceKinds.Kur, CoverFormats.Rate, CoverYearRules.AverageNonZero));
            Add(Header("GELIR_HDR", SLanguage.GetString("GELİRLER"), CoverSections.Gelir));

            foreach (GroupInfo group in OrderedIncome(groups, incomeCodes))
            {
                if (IsWash(group.Name))
                {
                    Add(new CoverTemplateLine
                    {
                        LineCode = LineCodeFor(group) + "B1",
                        Label = string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name,
                        Section = CoverSections.Gelir,
                        Kind = CoverTemplateKinds.Detail,
                        Format = CoverFormats.Money,
                        SourceKind = CoverSourceKinds.SalesAmount,
                        GroupCodes = group.Code,
                        BudgetSide = CoverBudgetSides.Yok,
                        Role = CoverRoles.Yok,
                        YearRule = CoverYearRules.Sum,
                        InUse = true
                    });
                }
                else
                {
                    string role = group.Code.Equals("GL13", StringComparison.OrdinalIgnoreCase) ? CoverRoles.DigerFaaliyet : CoverRoles.Yok;
                    Add(Group(LineCodeFor(group) + "B1", string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name,
                        CoverSections.Gelir, group.Code, CoverBudgetSides.HerIkisi, role, CoverTemplateKinds.Detail));
                }
            }

            Add(Formula("GELIR_TOP", SLanguage.GetString("GELİRLER TOPLAMI"), CoverSections.Gelir, CoverTemplateKinds.Total, CoverFormats.Money, "GELIR", null, CoverYearRules.Sum));
            Add(Formula("BRUT_KG", SLanguage.GetString("Brüt Gelir Kg"), CoverSections.Gelir, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GELIR, TONAJ)", "DIV(Y(GELIR_TOP), Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("SATIS_KG", SLanguage.GetString("Satış Fiyat Kg"), CoverSections.Gelir, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GELIR - DIGER, TONAJ)", "DIV(Y(GELIR_TOP) - DIGER, Y(TONAJ))", CoverYearRules.Formula));

            // 61x indirim kovası: mevcut yıl bütçesinde görünen gruplar (yoksa boş)
            foreach (GroupInfo group in DiscountGroupsFromBudget(companyId, groups))
            {
                Add(Group(LineCodeFor(group) + "B2", string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name,
                    CoverSections.Gelir, group.Code, CoverBudgetSides.HerIkisi, CoverRoles.Iade, CoverTemplateKinds.Detail));
            }

            Add(Formula("NET_KG", SLanguage.GetString("Net Gelir Kg (iade-isk. düşülmüş)"), CoverSections.Gelir, CoverTemplateKinds.Ratio, CoverFormats.PerKg,
                "DIV(GELIR - DIGER - ABS(IADE) - ABS(ISKONTO), TONAJ)",
                "DIV(Y(GELIR_TOP) - DIGER - ABS(IADE) - ABS(ISKONTO), Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("FX_GELIR", SLanguage.GetString("Döviz Gelir"), CoverSections.Gelir, CoverTemplateKinds.Ratio, CoverFormats.Fx,
                "DIV(NET_KG, KUR)", "DIV(Y(NET_KG), Y(KUR))", CoverYearRules.Formula));

            Add(Header("GIDER_HDR", SLanguage.GetString("GİDERLER"), CoverSections.Gider));
            HashSet<string> expenseCodes = ExpenseCodesFromBudget(companyId);
            foreach (GroupInfo group in OrderedExpense(groups, expenseCodes))
            {
                string role = RoleForExpense(group.Code, group.Name);
                Add(Group(LineCodeFor(group) + "B3", string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name,
                    CoverSections.Gider, group.Code, CoverBudgetSides.HerIkisi, role, CoverTemplateKinds.Detail));
            }

            Add(Formula("GIDER_TOP", SLanguage.GetString("GİDERLER TOPLAMI"), CoverSections.Gider, CoverTemplateKinds.Total, CoverFormats.Money, "GIDER", null, CoverYearRules.Sum));
            Add(Formula("GIDER_KG", SLanguage.GetString("Kg Başına Genel Maliyet"), CoverSections.Alt, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GIDER, TONAJ)", "DIV(Y(GIDER_TOP), Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("AMORT_HARIC_KG", SLanguage.GetString("Amortisman Hariç Kg Mal."), CoverSections.Alt, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GIDER - AMORT, TONAJ)", "DIV(Y(GIDER_TOP) - AMORT, Y(TONAJ))", CoverYearRules.Formula));
            // Kapak: E Bitda kg giderden amort + finans düşer
            Add(Formula("EBITDA_KG", SLanguage.GetString("E Bitda Kg Maliyet"), CoverSections.Alt, CoverTemplateKinds.Ratio, CoverFormats.PerKg, "DIV(GIDER - AMORT - FINANS, TONAJ)", "DIV(Y(GIDER_TOP) - AMORT - FINANS, Y(TONAJ))", CoverYearRules.Formula));
            Add(Formula("KAR", SLanguage.GetString("KAR/ZARAR"), CoverSections.Alt, CoverTemplateKinds.Result, CoverFormats.Money, "GELIR - ABS(IADE) - ABS(ISKONTO) - GIDER", null, CoverYearRules.Sum));
            Add(Formula("KAR_AMORT", SLanguage.GetString("Amor. Hariç Kar-Zarar"), CoverSections.Alt, CoverTemplateKinds.Result, CoverFormats.Money, "KAR + AMORT", null, CoverYearRules.Sum));
            Add(Formula("EBITDA", SLanguage.GetString("E Bitda"), CoverSections.Alt, CoverTemplateKinds.Result, CoverFormats.Money, "KAR + AMORT + FINANS", null, CoverYearRules.Sum));
            return lines;
        }

        static string RoleForExpense(string code, string name)
        {
            if (code.Equals("GD01", StringComparison.OrdinalIgnoreCase))
                return CoverRoles.Iade;
            if (code.Equals("GD02", StringComparison.OrdinalIgnoreCase))
                return CoverRoles.Iskonto;
            if (code.Equals(BudgetManagementConsts.AmortizationGroupCode, StringComparison.OrdinalIgnoreCase)
                || code.Equals("GC32", StringComparison.OrdinalIgnoreCase)
                || (name ?? string.Empty).IndexOf("AMORT", StringComparison.OrdinalIgnoreCase) >= 0)
                return CoverRoles.Amortisman;
            string upper = (name ?? string.Empty).ToUpper(BudgetManagementConsts.Turkish);
            if (upper.Contains("FİNANSMAN") || upper.Contains("FINANSMAN") || upper.Contains("KUR FARK"))
                return CoverRoles.Finansman;
            return CoverRoles.Yok;
        }

        static CoverTemplateLine Meta(string code, string label, string source, string format, string yearRule)
        {
            return new CoverTemplateLine
            {
                LineCode = code,
                Label = label,
                Section = CoverSections.Ust,
                Kind = CoverTemplateKinds.Meta,
                Format = format,
                SourceKind = source,
                BudgetSide = CoverBudgetSides.Yok,
                Role = CoverRoles.Yok,
                YearRule = yearRule,
                InUse = true
            };
        }

        static CoverTemplateLine Header(string code, string label, string section)
        {
            return new CoverTemplateLine
            {
                LineCode = code,
                Label = label,
                Section = section,
                Kind = CoverTemplateKinds.Header,
                Format = CoverFormats.Money,
                SourceKind = CoverSourceKinds.None,
                BudgetSide = CoverBudgetSides.Yok,
                Role = CoverRoles.Yok,
                YearRule = CoverYearRules.Sum,
                InUse = true
            };
        }

        static CoverTemplateLine Group(string code, string label, string section, string groupCode, string side, string role, string kind)
        {
            return new CoverTemplateLine
            {
                LineCode = code,
                Label = label,
                Section = section,
                Kind = kind,
                Format = CoverFormats.Money,
                SourceKind = CoverSourceKinds.GroupList,
                GroupCodes = groupCode,
                BudgetSide = side,
                Role = role,
                YearRule = CoverYearRules.Sum,
                InUse = true
            };
        }

        public static CoverTemplateLine AntServiceLine(string code, string label)
        {
            return new CoverTemplateLine
            {
                LineCode = code,
                Label = label,
                Section = CoverSections.Gider,
                Kind = CoverTemplateKinds.Detail,
                Format = CoverFormats.Money,
                SourceKind = CoverSourceKinds.AntService,
                BudgetSide = CoverBudgetSides.ExpenseBudgetReviewsi,
                Role = CoverRoles.Yok,
                YearRule = CoverYearRules.Sum,
                InUse = true
            };
        }

        static CoverTemplateLine Formula(string code, string label, string section, string kind, string format, string formula, string yearFormula, string yearRule)
        {
            return new CoverTemplateLine
            {
                LineCode = code,
                Label = label,
                Section = section,
                Kind = kind,
                Format = format,
                SourceKind = CoverSourceKinds.Formula,
                BudgetSide = CoverBudgetSides.Yok,
                Role = CoverRoles.Yok,
                Formula = formula,
                YearFormula = yearFormula ?? string.Empty,
                YearRule = yearRule,
                InUse = true
            };
        }

        sealed class GroupInfo
        {
            public int RecId;
            public string Code;
            public string Name;
            public int IncomeOrder;
            public int ExpenseOrder;
        }

        static List<GroupInfo> LoadAllGroups(int companyId)
        {
            DataTable table = BudgetDb.Query("CoverSeedGroups", @"
SELECT RecId, ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, IncomeOrderNo, ExpenseOrderNo
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
ORDER BY BudgetGroupCode, RecId", BudgetDb.Args("CompanyId", companyId));
            return table.Rows.Cast<DataRow>().Select(r => new GroupInfo
            {
                RecId = BudgetDb.Int(r["RecId"]),
                Code = BudgetDb.Str(r["Code"]).Trim(),
                Name = BudgetDb.Str(r["Name"]).Trim(),
                IncomeOrder = BudgetDb.Int(r["IncomeOrderNo"]),
                ExpenseOrder = BudgetDb.Int(r["ExpenseOrderNo"])
            }).Where(g => g.Code.Length > 0).ToList();
        }

        static List<GroupInfo> LoadExpenseGroups(int companyId)
        {
            return LoadAllGroups(companyId)
                .Where(g => Starts(g.Code, "GD") || Starts(g.Code, "GÇ") || Starts(g.Code, "GC") || Starts(g.Code, "GÇ"))
                .OrderBy(g => Starts(g.Code, "GD") ? 0 : 1)
                .ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static HashSet<string> IncomeCodesFromBudget(int companyId)
        {
            try
            {
                return new HashSet<string>(
                    BudgetCoverService.ReadBudget(companyId, BudgetSettings.WorkingYear).Groups
                        .Where(g => g.Bucket == CoverBucket.Income).Select(g => g.Code),
                    StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        static HashSet<string> ExpenseCodesFromBudget(int companyId)
        {
            try
            {
                return new HashSet<string>(
                    BudgetCoverService.ReadBudget(companyId, BudgetSettings.WorkingYear).Groups
                        .Where(g => g.Bucket == CoverBucket.Expense).Select(g => g.Code),
                    StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        static IEnumerable<GroupInfo> OrderedIncome(IEnumerable<GroupInfo> groups, HashSet<string> incomeCodes)
        {
            return groups.Where(g => Starts(g.Code, "GL") || IsWash(g.Name) || incomeCodes.Contains(g.Code))
                .OrderBy(g => g.IncomeOrder > 0 ? 0 : 1)
                .ThenBy(g => g.IncomeOrder > 0 ? g.IncomeOrder : 0)
                .ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase);
        }

        static IEnumerable<GroupInfo> DiscountGroupsFromBudget(int companyId, List<GroupInfo> groups)
        {
            try
            {
                CoverData data = BudgetCoverService.ReadBudget(companyId, BudgetSettings.WorkingYear);
                HashSet<string> codes = new HashSet<string>(
                    data.Groups.Where(g => g.Bucket == CoverBucket.Discount).Select(g => g.Code),
                    StringComparer.OrdinalIgnoreCase);
                return groups.Where(g => codes.Contains(g.Code))
                    .OrderBy(g => g.Code, StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return Enumerable.Empty<GroupInfo>();
            }
        }

        static IEnumerable<GroupInfo> OrderedExpense(IEnumerable<GroupInfo> groups, HashSet<string> expenseCodes)
        {
            return groups.Where(g => expenseCodes.Contains(g.Code) || (!Starts(g.Code, "GL") && !IsWash(g.Name) && !Starts(g.Code, "GL")))
                .Where(g => !Starts(g.Code, "GL") && !IsWash(g.Name))
                .OrderBy(g => Starts(g.Code, "GD") ? 0 : Starts(g.Code, "GÇ") || Starts(g.Code, "GC") ? 1 : 2)
                .ThenBy(g => g.ExpenseOrder > 0 ? 0 : 1)
                .ThenBy(g => g.ExpenseOrder > 0 ? g.ExpenseOrder : 0)
                .ThenBy(g => g.Code, StringComparer.OrdinalIgnoreCase);
        }

        static bool Starts(string code, string prefix)
        {
            return (code ?? string.Empty).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        static bool IsWash(string name)
        {
            string normalized = string.Join(" ", (name ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish)
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return normalized == "YIKAMA GELİRİ";
        }

        static string LineCodeFor(GroupInfo group)
        {
            string raw = "G" + group.RecId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return raw;
        }
    }
}
