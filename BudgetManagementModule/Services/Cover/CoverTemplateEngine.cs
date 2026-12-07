using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Erp_BudgetCoverLine şablonundan CoverLine listesi üretir.</summary>
    public static class CoverTemplateEngine
    {
        public static CoverBuildResult Build(string reportCode, int companyId, int year, bool[] use, bool seasonal, bool actual)
        {
            CoverBuildResult result = new CoverBuildResult();
            if (!CoverTemplateStore.TableExists())
            {
                result.Error = CoverTemplateStore.MissingTableMessage();
                return result;
            }

            string ensure = CoverTemplateSeed.Ensure(companyId, reportCode);
            if (ensure != null)
            {
                result.Error = ensure;
                return result;
            }

            List<CoverTemplateLine> template = CoverTemplateStore.Load(companyId, reportCode, onlyInUse: true);
            if (template.Count == 0)
            {
                result.Error = "Kapak satır şablonu boş.";
                return result;
            }

            if (string.Equals(reportCode, CoverReportCodes.Icmal, StringComparison.OrdinalIgnoreCase))
                EnsureAntServiceLine(template);

            string validation = CoverTemplateStore.ValidateSet(CoverTemplateStore.Load(companyId, reportCode, onlyInUse: false));
            if (validation != null)
            {
                result.Error = validation;
                return result;
            }

            CoverAmountMap amounts = CoverAmountReader.Read(reportCode, companyId, year, actual);
            bool[] months = use ?? BudgetCoverService.AllMonths();
            Dictionary<string, CoverLine> values = new Dictionary<string, CoverLine>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> mappedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CoverTemplateLine def in template.OrderBy(t => t.SortOrder).ThenBy(t => t.LineCode, StringComparer.OrdinalIgnoreCase))
            {
                CoverLine line = new CoverLine
                {
                    Code = def.LineCode,
                    Label = def.Label,
                    Kind = MapKind(def.Kind),
                    GroupCodes = def.GroupCodes,
                    Months = new decimal[13],
                    Total = 0m
                };

                switch (def.SourceKind)
                {
                    case CoverSourceKinds.None:
                        break;
                    case CoverSourceKinds.Tonaj:
                        Array.Copy(Mask(amounts.Tonaj, months), line.Months, 13);
                        break;
                    case CoverSourceKinds.Kur:
                        Array.Copy(Mask(amounts.Kur, months), line.Months, 13);
                        break;
                    case CoverSourceKinds.SalesAmount:
                        Array.Copy(Mask(amounts.SalesAmount, months), line.Months, 13);
                        foreach (string code in def.ParsedGroupCodes())
                            mappedCodes.Add(code);
                        break;
                    case CoverSourceKinds.AntService:
                        Array.Copy(Mask(AntBudgetSource.HizmetMonthlyTotal(companyId, year), months), line.Months, 13);
                        break;
                    case CoverSourceKinds.GroupList:
                        decimal[] sum = new decimal[13];
                        foreach (string code in def.ParsedGroupCodes())
                        {
                            mappedCodes.Add(code);
                            decimal[] part = amounts.ByGroupCode(code, def.BudgetSide, def.Section, def.Role);
                            for (int m = 1; m <= 12; m++)
                                sum[m] += part[m];
                        }
                        Array.Copy(Mask(sum, months), line.Months, 13);
                        break;
                    case CoverSourceKinds.Formula:
                        // sonra
                        break;
                }

                if (def.SourceKind != CoverSourceKinds.Formula)
                    line.Total = YearValue(def, line, seasonal, null);
                values[line.Code] = line;
            }

            // Formül satırları: bağımlılık sırasıyla birkaç geçiş
            List<CoverTemplateLine> formulas = template.Where(t => t.SourceKind == CoverSourceKinds.Formula).OrderBy(t => t.SortOrder).ToList();
            for (int pass = 0; pass < formulas.Count + 2; pass++)
            {
                foreach (CoverTemplateLine def in formulas)
                {
                    CoverLine line = values[def.LineCode];
                    for (int m = 1; m <= 12; m++)
                    {
                        if (!months[m])
                        {
                            line.Months[m] = 0m;
                            continue;
                        }
                        line.Months[m] = CoverFormulaEngine.EvalMonth(def.Formula, m, values,
                            (role, month) => RoleMonth(template, values, role, month),
                            (section, month) => SectionMonth(template, values, section, month));
                    }
                    line.Total = YearValue(def, line, seasonal, code =>
                    {
                        if (values.TryGetValue(code, out CoverLine other))
                            return other.Total;
                        return CoverFormulaEngine.EvalYear(code, values,
                            (role, month) => RoleMonth(template, values, role, month),
                            (section, month) => SectionMonth(template, values, section, month),
                            c => values.TryGetValue(c, out CoverLine y) ? y.Total : 0m);
                    });
                    if (!string.IsNullOrWhiteSpace(def.YearFormula) || def.YearRule == CoverYearRules.Formula)
                    {
                        if (!(seasonal && (def.Format == CoverFormats.PerKg || def.Format == CoverFormats.Fx || def.Format == CoverFormats.Rate)))
                        {
                            line.Total = CoverFormulaEngine.EvalYear(def.YearFormula, values,
                                (role, month) => RoleMonth(template, values, role, month),
                                (section, month) => SectionMonth(template, values, section, month),
                                c => values.TryGetValue(c, out CoverLine y) ? y.Total : 0m);
                        }
                    }
                }
            }

            // ICMAL: şablonda olmayan GL grupları gelir toplamı öncesine
            if (string.Equals(reportCode, CoverReportCodes.Icmal, StringComparison.OrdinalIgnoreCase))
            {
                InsertUnmappedIncomeGl(template, values, amounts, mappedCodes, months);
            }

            result.Lines = template.OrderBy(t => t.SortOrder).ThenBy(t => t.LineCode, StringComparer.OrdinalIgnoreCase)
                .Where(t => values.ContainsKey(t.LineCode))
                .Select(t => values[t.LineCode])
                .ToList();

            // Şablona bağlı olmayan tutarlı gruplar (kod bazında birleştir)
            foreach (IGrouping<string, CoverAmountGroup> orphanGroup in amounts.Groups
                .Where(g => g.HasAmount && !mappedCodes.Contains(g.Code))
                .GroupBy(g => g.Code, StringComparer.OrdinalIgnoreCase))
            {
                if (result.Lines.Any(l => string.Equals(l.Code, "X_" + orphanGroup.Key, StringComparison.OrdinalIgnoreCase)))
                    continue;
                decimal[] monthsSum = new decimal[13];
                foreach (CoverAmountGroup part in orphanGroup)
                    for (int m = 1; m <= 12; m++)
                        monthsSum[m] += part.Months[m];
                CoverLine orphan = new CoverLine
                {
                    Code = "UNMAP_" + orphanGroup.Key,
                    Label = (string.IsNullOrWhiteSpace(orphanGroup.First().Name) ? orphanGroup.Key : orphanGroup.First().Name) + " [" + orphanGroup.Key + "]",
                    Kind = CoverKinds.Detail,
                    GroupCodes = orphanGroup.Key,
                    Months = Mask(monthsSum, months)
                };
                orphan.Total = Sum(orphan.Months);
                result.Unmapped.Add(orphan);
            }

            if (result.Unmapped.Count > 0)
            {
                result.StatusNote = string.Format(SLanguage.GetString("Eşlenmemiş {0} grup tutarı şablon dışında; toplam ve formüle girmez."), result.Unmapped.Count);
                result.Lines.Add(new CoverLine { Code = "UNMAP_HDR", Label = SLanguage.GetString("Eşlenmemiş gruplar"), Kind = CoverKinds.Header });
                result.Lines.AddRange(result.Unmapped);
            }
            else if (!string.IsNullOrEmpty(result.StatusNote))
            {
                // keep
            }

            return result;
        }

        /// <summary>Mevcut ICMAL şablonunda AntService satırı yoksa GIDER_TOP öncesine ekler (DB yazılmaz).</summary>
        static void EnsureAntServiceLine(List<CoverTemplateLine> template)
        {
            if (template.Any(t => string.Equals(t.SourceKind, CoverSourceKinds.AntService, StringComparison.OrdinalIgnoreCase)
                || string.Equals(t.LineCode, "ANT_HIZMET", StringComparison.OrdinalIgnoreCase)))
                return;

            CoverTemplateLine line = CoverTemplateSeed.AntServiceLine("ANT_HIZMET", SLanguage.GetString("ANT-HİZMET MALİYET TOPLAMI"));
            int insertAt = template.FindIndex(t => string.Equals(t.LineCode, "GIDER_TOP", StringComparison.OrdinalIgnoreCase));
            int giderTopOrder = template.FirstOrDefault(t => string.Equals(t.LineCode, "GIDER_TOP", StringComparison.OrdinalIgnoreCase))?.SortOrder
                ?? (template.Count > 0 ? template.Max(t => t.SortOrder) + 10 : 100);
            line.SortOrder = giderTopOrder - 1;
            if (insertAt >= 0)
                template.Insert(insertAt, line);
            else
                template.Add(line);
        }

        static void InsertUnmappedIncomeGl(
            List<CoverTemplateLine> template,
            Dictionary<string, CoverLine> values,
            CoverAmountMap amounts,
            HashSet<string> mappedCodes,
            bool[] months)
        {
            int gelirTopOrder = template.FirstOrDefault(t => t.LineCode == "GELIR_TOP")?.SortOrder ?? int.MaxValue;
            List<CoverAmountGroup> extras = amounts.Groups
                .Where(g => g.Code.StartsWith("GL", StringComparison.OrdinalIgnoreCase) && g.HasAmount && !mappedCodes.Contains(g.Code))
                .OrderBy(g => g.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (extras.Count == 0)
                return;

            int insertAt = template.FindIndex(t => t.LineCode == "GELIR_TOP");
            int sort = gelirTopOrder - extras.Count;
            foreach (CoverAmountGroup group in extras)
            {
                string code = "X_" + group.Code;
                CoverTemplateLine def = new CoverTemplateLine
                {
                    LineCode = code,
                    Label = string.IsNullOrWhiteSpace(group.Name) ? group.Code : group.Name,
                    SortOrder = sort++,
                    Section = CoverSections.Gelir,
                    Kind = CoverTemplateKinds.Detail,
                    Format = CoverFormats.Money,
                    SourceKind = CoverSourceKinds.GroupList,
                    GroupCodes = group.Code,
                    BudgetSide = CoverBudgetSides.RevenueBudgetComparesi,
                    Role = CoverRoles.Yok,
                    YearRule = CoverYearRules.Sum,
                    InUse = true
                };
                CoverLine line = new CoverLine
                {
                    Code = code,
                    Label = def.Label,
                    Kind = CoverKinds.Detail,
                    GroupCodes = group.Code,
                    Months = Mask(group.Months, months)
                };
                line.Total = Sum(line.Months);
                values[code] = line;
                mappedCodes.Add(group.Code);
                if (insertAt >= 0)
                    template.Insert(insertAt++, def);
                else
                    template.Add(def);
            }

            // GELIR_TOP yeniden: formül GELIR token'ı yeni detayları da alır (SortOrder arası)
            if (values.TryGetValue("GELIR_TOP", out CoverLine top))
            {
                for (int m = 1; m <= 12; m++)
                    top.Months[m] = SectionMonth(template, values, "GELIR", m);
                top.Total = Sum(top.Months);
            }
        }

        static decimal SectionMonth(List<CoverTemplateLine> template, IReadOnlyDictionary<string, CoverLine> values, string token, int month)
        {
            string section = string.Equals(token, "GIDER", StringComparison.OrdinalIgnoreCase) ? CoverSections.Gider : CoverSections.Gelir;
            string headerCode = section == CoverSections.Gider ? "GIDER_HDR" : "GELIR_HDR";
            string totalCode = section == CoverSections.Gider ? "GIDER_TOP" : "GELIR_TOP";
            int headerOrder = template.FirstOrDefault(t => t.LineCode == headerCode)?.SortOrder ?? int.MinValue;
            int totalOrder = template.FirstOrDefault(t => t.LineCode == totalCode)?.SortOrder ?? int.MaxValue;
            decimal sum = 0m;
            foreach (CoverTemplateLine def in template)
            {
                if (def.SortOrder <= headerOrder || def.SortOrder >= totalOrder)
                    continue;
                if (!string.Equals(def.Section, section, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (def.Kind != CoverTemplateKinds.Detail && def.Kind != CoverTemplateKinds.Accent)
                    continue;
                if (!def.InUse)
                    continue;
                if (values.TryGetValue(def.LineCode, out CoverLine line))
                    sum += line.Months[month];
            }
            return sum;
        }

        static decimal RoleMonth(List<CoverTemplateLine> template, IReadOnlyDictionary<string, CoverLine> values, string token, int month)
        {
            string role = token.ToUpperInvariant() switch
            {
                "DIGER" => CoverRoles.DigerFaaliyet,
                "IADE" => CoverRoles.Iade,
                "ISKONTO" => CoverRoles.Iskonto,
                "AMORT" => CoverRoles.Amortisman,
                "FINANS" => CoverRoles.Finansman,
                _ => CoverRoles.Yok
            };
            decimal sum = 0m;
            foreach (CoverTemplateLine def in template.Where(t => t.InUse && string.Equals(t.Role, role, StringComparison.OrdinalIgnoreCase)))
            {
                if (values.TryGetValue(def.LineCode, out CoverLine line))
                    sum += line.Months[month];
            }
            return sum;
        }

        static decimal YearValue(CoverTemplateLine def, CoverLine line, bool seasonal, Func<string, decimal> yearOf)
        {
            if (seasonal && (def.Format == CoverFormats.PerKg || def.Format == CoverFormats.Fx || def.Format == CoverFormats.Rate)
                && def.SourceKind == CoverSourceKinds.Formula)
                return AverageNonZero(line.Months);

            if (!string.IsNullOrWhiteSpace(def.YearFormula) && def.YearRule == CoverYearRules.Formula)
                return 0m; // formül geçişinde doldurulur

            if (def.YearRule == CoverYearRules.AverageNonZero || def.SourceKind == CoverSourceKinds.Kur)
                return AverageNonZero(line.Months);
            return Sum(line.Months);
        }

        static string MapKind(string kind)
        {
            if (string.Equals(kind, CoverTemplateKinds.Accent, StringComparison.OrdinalIgnoreCase))
                return CoverKinds.Detail;
            if (string.Equals(kind, CoverTemplateKinds.Result, StringComparison.OrdinalIgnoreCase))
                return CoverKinds.Total;
            return kind;
        }

        static decimal[] Mask(decimal[] months, bool[] use)
        {
            decimal[] result = new decimal[13];
            for (int m = 1; m <= 12; m++)
                result[m] = use[m] ? months[m] : 0m;
            return result;
        }

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                total += months[m];
            return total;
        }

        static decimal AverageNonZero(decimal[] months)
        {
            decimal total = 0m;
            int count = 0;
            for (int m = 1; m <= 12; m++)
            {
                if (months[m] == 0m)
                    continue;
                total += months[m];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }
    }

    sealed class CoverAmountGroup
    {
        public string Code;
        public string Name;
        public CoverBucket Bucket = CoverBucket.None;
        public decimal[] Months = new decimal[13];
        public bool HasAmount => Months.Skip(1).Take(12).Any(v => v != 0m);
    }

    sealed class CoverAmountMap
    {
        public List<CoverAmountGroup> Groups = new List<CoverAmountGroup>();
        public decimal[] Tonaj = new decimal[13];
        public decimal[] Kur = new decimal[13];
        public decimal[] SalesAmount = new decimal[13];

        public decimal[] ByGroupCode(string code, string budgetSide, string section, string role)
        {
            CoverBucket bucket = ResolveBucket(section, role);
            decimal[] sum = new decimal[13];
            foreach (CoverAmountGroup group in Groups.Where(g =>
                string.Equals(g.Code, code, StringComparison.OrdinalIgnoreCase)
                && (g.Bucket == CoverBucket.None || g.Bucket == bucket)))
            {
                for (int m = 1; m <= 12; m++)
                    sum[m] += group.Months[m];
            }
            return sum;
        }

        static CoverBucket ResolveBucket(string section, string role)
        {
            if (string.Equals(role, CoverRoles.Iade, StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, CoverRoles.Iskonto, StringComparison.OrdinalIgnoreCase))
                return CoverBucket.Discount;
            if (string.Equals(section, CoverSections.Gider, StringComparison.OrdinalIgnoreCase))
                return CoverBucket.Expense;
            return CoverBucket.Income;
        }
    }

    /// <summary>Şablon kaynak tutarlarını okur (ICMAL fiş öneki / KAPAK mevcut kapak SQL).</summary>
    static class CoverAmountReader
    {
        public static CoverAmountMap Read(string reportCode, int companyId, int year, bool actual)
        {
            if (string.Equals(reportCode, CoverReportCodes.Kapak, StringComparison.OrdinalIgnoreCase))
                return FromCoverData(actual ? BudgetCoverService.ReadActual(companyId, year) : BudgetCoverService.ReadBudget(companyId, year), companyId, year, actual);

            return ReadIcmal(companyId, year, actual);
        }

        static CoverAmountMap FromCoverData(CoverData data, int companyId, int year, bool actual)
        {
            CoverAmountMap map = new CoverAmountMap
            {
                Tonaj = data.Tonaj,
                Kur = data.Kur,
                SalesAmount = actual ? new decimal[13] : ReadSales(companyId, year)
            };
            foreach (CoverGroup part in data.Groups)
            {
                map.Groups.Add(new CoverAmountGroup
                {
                    Code = part.Code,
                    Name = part.Name,
                    Bucket = part.Bucket,
                    Months = (decimal[])part.Months.Clone()
                });
                if (actual && part.Bucket == CoverBucket.Income && IsWashIncomeName(part.Name))
                    map.SalesAmount = (decimal[])part.Months.Clone();
            }
            return map;
        }

        static CoverAmountMap ReadIcmal(int companyId, int year, bool actual)
        {
            CoverAmountMap map = new CoverAmountMap();
            CoverData meta = actual ? BudgetCoverService.ReadActual(companyId, year) : BudgetCoverService.ReadBudget(companyId, year);
            map.Tonaj = meta.Tonaj;
            map.Kur = meta.Kur;
            map.SalesAmount = new decimal[13];

            Dictionary<string, CoverAmountGroup> byCode = new Dictionary<string, CoverAmountGroup>(StringComparer.OrdinalIgnoreCase);
            void Add(string code, string name, int month, decimal amount)
            {
                if (month < 1 || month > 12)
                    return;
                if (!byCode.TryGetValue(code, out CoverAmountGroup group))
                {
                    group = new CoverAmountGroup { Code = code, Name = name, Months = new decimal[13] };
                    byCode[code] = group;
                }
                group.Months[month] += KeepsSign(code) ? amount : Math.Abs(amount);
            }

            if (actual)
            {
                foreach (CoverGroup g in meta.Groups)
                    for (int m = 1; m <= 12; m++)
                        Add(g.Code, g.Name, m, g.Months[m]);
            }
            else
            {
                FillIcmalSide(companyId, year, LedgerBudgetSide.IncomeSql("b"), byCode);
                FillIcmalSide(companyId, year, LedgerBudgetSide.ExpenseSql("b"), byCode);
            }
            map.Groups = byCode.Values.ToList();
            return map;
        }

        static void FillIcmalSide(int companyId, int year, string sideSql, Dictionary<string, CoverAmountGroup> byCode)
        {
            System.Data.DataTable table = BudgetDb.Query("CoverIcmalAmt", @"
SELECT ISNULL(mg.BudgetGroupCode, N'') AS Code, ISNULL(mg.BudgetGroupName, N'') AS Name,
       MONTH(i.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
INNER JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL AND ISNULL(i.IsApproved, 0) = 1
  AND " + sideSql + @"
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
GROUP BY mg.BudgetGroupCode, mg.BudgetGroupName, MONTH(i.StartDate)",
                BudgetDb.Args("CompanyId", companyId, "Year", year, "BudgetType", BudgetManagementConsts.GLAccountBudgetType));
            foreach (System.Data.DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (code.Length == 0)
                    continue;
                if (!byCode.TryGetValue(code, out CoverAmountGroup group))
                {
                    group = new CoverAmountGroup { Code = code, Name = BudgetDb.Str(row["Name"]).Trim(), Months = new decimal[13] };
                    byCode[code] = group;
                }
                int month = BudgetDb.Int(row["Mon"]);
                if (month >= 1 && month <= 12)
                {
                    decimal amount = BudgetDb.Dec(row["Amount"]);
                    group.Months[month] += KeepsSign(code) ? amount : Math.Abs(amount);
                }
            }
        }

        static bool KeepsSign(string code)
        {
            string text = (code ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish).Replace("Ç", "C");
            return text.StartsWith("GL", StringComparison.Ordinal) || text.StartsWith("GD", StringComparison.Ordinal) || text.StartsWith("GC", StringComparison.Ordinal);
        }

        static bool IsWashIncomeName(string name)
        {
            string normalized = string.Join(" ", (name ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish)
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return normalized == "YIKAMA GELİRİ";
        }

        static decimal[] ReadSales(int companyId, int year)
        {
            CoverData data = BudgetCoverService.ReadBudget(companyId, year);
            // satış tutarı ReadBudget içinde yıkama grubuna yazılmış olabilir; ayrıca satış bütçesini tekrar oku
            System.Data.DataTable table = BudgetDb.Query("CoverSeedSales", @"
SELECT MONTH(i.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Value
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND ISNULL(i.CurrentAccountId, 0) <> 0
GROUP BY MONTH(i.StartDate)", BudgetDb.Args("CompanyId", companyId, "Year", year, "BudgetType", BudgetManagementConsts.SalesBudgetType));
            decimal[] result = new decimal[13];
            foreach (System.Data.DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month >= 1 && month <= 12)
                    result[month] += BudgetDb.Dec(row["Value"]);
            }
            return result;
        }
    }
}
