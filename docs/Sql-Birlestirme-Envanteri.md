# SQL birleştirme envanteri

Tarih: 2026-12-20. Kaynak: BudgetManagementModule C# dosyaları.

Sınıf: **sabit** değişmez SQL; **sabit parça** ay/kolon üretici; **kolon-tablo adı** kimlik denetimli ad; **oturum/kimlik** şirket, yıl, RecId; **ayar/kod** parametre veya sabit kod; **kullanıcı girdisi** ekran veya Excel metni.

Satır sayısı: 501

Tarama satır içi `+` arar. `BudgetManagementModule.cs` 132 uyarı metnidir, SQL değildir. Excel önizleme `RowFilter` satırları SQL değildir. `UsedReportSeed` formül listeleri kod içi sabittir.

## Parametreye alınanlar

- `GroupExcelImportService.WriteCards`: Excel kod, ad ve açıklama `@Name`, `@Exp`, `@Code` oldu.
- `IncomeAccountTrialEngine`: hesap bandı `@From` ve `@To`.
- `ActualValueStore` ve `BudgetArchiveService`: gelir öneki `@IncomeLike`.

Parametre ekranındaki formül ve kapak alanı kaydı zaten `BudgetDb.Args` kullanır.


| Sınıf | Satır |
|---|---|
| ayar/kod | 5 |
| kolon-tablo adı | 82 |
| kullanıcı girdisi | 10 |
| oturum/kimlik | 124 |
| sabit | 201 |
| sabit parça | 79 |

## Kullanıcı girdisi

| Dosya | Satır | Parça |
|---|---|---|
| BudgetManagementModule.cs | 132 | ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; hesaplama formül tablosu (Erp_BudgetReportTotalFormula) eksik. Uygulama yenide... |
| PresentationModels/ExpenseExcelImportPM.cs | 186 | _preview.DefaultView.RowFilter = SelectedProject == AllProjects ? string.Empty : "ProjectCode = '" + SelectedProject.Replace("'", "''") + "'"; |
| PresentationModels/IncomeExcelImportPM.cs | 184 | _preview.DefaultView.RowFilter = SelectedProject == AllProjects ? string.Empty : "ProjectCode = '" + SelectedProject.Replace("'", "''") + "'"; |
| Services/GroupExcelImportService.cs | 610 | sql.Append("UPDATE Erp_BudgetMainGroup SET BudgetGroupName = ").Append(BudgetSql.Literal(card.Name)); |
| Services/UsedReportSeed.cs | 209 | AND (s.Formula IN (" + SqlList(DeadFinance) + @") OR s.Formula LIKE N'%GD06%' OR s.Formula LIKE N'%GÇ40%' OR s.Formula LIKE N'%GC40%')) |
| Services/UsedReportSeed.cs | 211 | AND (s.Formula IN (" + SqlList(DeadExchange) + @") OR s.Formula LIKE N'%GD04%' OR s.Formula LIKE N'%GÇ41%' OR s.Formula LIKE N'%GC41%')) |
| Services/UsedReportSeed.cs | 699 | SET Formula = N'" + finance + @"', UpdatedAt = GETDATE(), UpdatedBy = @UserId |
| Services/UsedReportSeed.cs | 704 | AND (s.Formula IN (" + financeList + @") OR s.Formula LIKE N'%GD06%' OR s.Formula LIKE N'%GÇ40%' OR s.Formula LIKE N'%GC40%'); |
| Services/UsedReportSeed.cs | 706 | SET Formula = N'" + exchange + @"', UpdatedAt = GETDATE(), UpdatedBy = @UserId |
| Services/UsedReportSeed.cs | 711 | AND (s.Formula IN (" + exchangeList + @") OR s.Formula LIKE N'%GD04%' OR s.Formula LIKE N'%GÇ41%' OR s.Formula LIKE N'%GC41%'); |

## Ayar ve kod

| Dosya | Satır | Parça |
|---|---|---|
| Common/BudgetSql.cs | 121 | "(SELECT i.RecId, a.CompanyId, i.CurrentAccountId, i.ServiceCardId, DATEFROMPARTS(a.FiscalYear, CASE WHEN ISNULL(i.FiscalMonth, 1) BETWEEN 1 AND 12 THEN ISNULL(... |
| Reports/TonnageReports.cs | 61 | sb.AppendLine("INNER JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ServiceCardId AND ISNULL(s.IsDeleted, 0) = 0 AND s.SpecialCode = " + BudgetSql.Literal(Budg... |
| Services/ActualValueStore.cs | 178 | string income = "a.AccountCode LIKE N'" + IncomePrefix() + "%'" |
| Services/BudgetArchiveService.cs | 529 | AND a.AccountCode LIKE N'" + IncomePrefix() + @"%' |
| Services/IncomeAccountTrialEngine.cs | 185 | WHERE LTRIM(RTRIM(a.AccountCode)) >= N'" + scope.FromCode + @"' |

## Tüm satırlar

| Dosya | Satır | Sınıf | Parça |
|---|---|---|---|
| BudgetManagementModule.cs | 126 | sabit | ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; \"Gelir Sıra No\" ve \"Gider Sıra No\" alanları eksik. Uygulama yeniden açılıp... |
| BudgetManagementModule.cs | 128 | sabit | ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; kapak satır şablonu tablosu (Erp_BudgetCoverLine) eksik. Uygulama yeniden açıl... |
| BudgetManagementModule.cs | 130 | sabit | ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; bütçe rapor tanım tabloları (Erp_BudgetReport) eksik. Uygulama yeniden açılıp ... |
| BudgetManagementModule.cs | 132 | kullanıcı girdisi | ShowMessage(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; hesaplama formül tablosu (Erp_BudgetReportTotalFormula) eksik. Uygulama yenide... |
| BudgetManagementModule.cs | 134 | kolon-tablo adı | ShowMessage(LedgerBudgetSideSeed.MissingColumnMessage() + BudgetUpdateLog.DialogSuffix(), ConstantStr.Warning); |
| BoExtensions/BudgetItemRulesExtension.cs | 150 | kolon-tablo adı | DataTable table = BudgetDb.Query("Accounts", "SELECT RecId, AccountCode FROM Erp_GLAccount WITH (NOLOCK) WHERE RecId IN (" + idList + ")"); |
| BoExtensions/BudgetMainGroupValidationExtension.cs | 148 | kolon-tablo adı | sql.Append("UPDATE Erp_BudgetMainGroup SET ").Append(column).Append(" = ").Append(column).Append(" + 1"); |
| BoExtensions/BudgetMainGroupValidationExtension.cs | 149 | kolon-tablo adı | sql.Append(" WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(").Append(column).Append(", 0) >= @OrderNo"); |
| Commands/BudgetManagementModule.CardHooks.cs | 107 | kolon-tablo adı | statement.columnList.Insert(explanation + 1, column); |
| Common/BudgetLookupData.cs | 38 | oturum/kimlik | SELECT a.RecId, a.AccountCode, a.AccountName, a.AccountCode + N' - ' + ISNULL(a.AccountName, N'') AS Display, ISNULL(a.BudgetGroupId, 0) AS BudgetGroupId |
| Common/BudgetLookupData.cs | 40 | sabit parça | WHERE a.CompanyId = @CompanyId AND ISNULL(a.IsDeleted, 0) = 0" + accountFilter + @" |
| Common/BudgetLookupData.cs | 47 | oturum/kimlik | SELECT c.RecId, c.CostCenterCode, c.CostCenterName, c.CostCenterCode + N' - ' + ISNULL(c.CostCenterName, N'') AS Display, ISNULL(c.BudgetGroupId, 0) AS BudgetGr... |
| Common/BudgetLookupData.cs | 56 | oturum/kimlik | SELECT p.RecId, p.ProjectCode, p.ProjectName, p.ProjectCode + N' - ' + ISNULL(p.ProjectName, N'') AS Display |
| Common/BudgetLookupData.cs | 65 | oturum/kimlik | SELECT d.RecId, d.DepartmentCode, d.DepartmentName, d.DepartmentCode + N' - ' + ISNULL(d.DepartmentName, N'') AS Display, ISNULL(d.ProjectId, 0) AS ProjectId |
| Common/BudgetLookupData.cs | 75 | oturum/kimlik | SELECT f.RecId, f.ForexCode, f.ForexName, f.ForexCode + N' - ' + ISNULL(f.ForexName, N'') AS Display, ISNULL(f.BudgetInUse, 0) AS BudgetInUse |
| Common/BudgetLookupData.cs | 77 | sabit | WHERE ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.InUse, 0) = 1" + (onlyBudgetInUse ? " AND ISNULL(f.BudgetInUse, 0) = 1" : string.Empty) + @" |
| Common/BudgetLookupData.cs | 84 | oturum/kimlik | SELECT g.RecId, g.BudgetGroupCode, g.BudgetGroupName, g.BudgetGroupCode + N' - ' + ISNULL(g.BudgetGroupName, N'') AS Display, ISNULL(g.CDType, 1) AS CDType, |
| Common/BudgetSql.cs | 26 | oturum/kimlik | "(SELECT i.RecId, a.RecId AS GLReceiptId, a.CompanyId, i.AccountId, ISNULL(i.ProjectId, 0) AS ProjectId, ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(i.Deb... |
| Common/BudgetSql.cs | 36 | sabit | + " AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType IN (" |
| Common/BudgetSql.cs | 75 | sabit | + " AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1)"; |
| Common/BudgetSql.cs | 101 | oturum/kimlik | "(SELECT i.ForexId, DATEFROMPARTS(a.FiscalYear, CASE WHEN ISNULL(i.FiscalMonth, 1) BETWEEN 1 AND 12 THEN ISNULL(i.FiscalMonth, 1) ELSE 1 END, 1) AS RateDate, IS... |
| Common/BudgetSql.cs | 117 | oturum/kimlik | "(SELECT i.RecId, a.CompanyId, a.FiscalYear, i.FiscalMonth, ISNULL(i.CurrentAccountId, 0) AS CurrentAccountId, ISNULL(i.ServiceCardId, 0) AS ServiceCardId, ISNU... |
| Common/BudgetSql.cs | 121 | ayar/kod | "(SELECT i.RecId, a.CompanyId, i.CurrentAccountId, i.ServiceCardId, DATEFROMPARTS(a.FiscalYear, CASE WHEN ISNULL(i.FiscalMonth, 1) BETWEEN 1 AND 12 THEN ISNULL(... |
| Common/LedgerBudgetSide.cs | 37 | sabit | + " AND " + b + ".BudgetNo LIKE N'0000%'" |
| Common/LedgerBudgetSide.cs | 38 | sabit | + " AND " + b + ".BudgetNo NOT LIKE N'%[^0-9]%'" |
| Common/LedgerBudgetSide.cs | 47 | sabit | + " OR (" + b + ".CDType IS NULL AND " + b + ".BudgetNo LIKE N'GL00%')" |
| Common/LedgerBudgetSide.cs | 56 | sabit | + " OR (" + b + ".CDType IS NULL AND " + b + ".BudgetNo LIKE N'GD01%')" |
| Common/LedgerBudgetSide.cs | 59 | sabit | + " AND " + b + ".BudgetNo NOT LIKE N'GL00%'" |
| Common/LedgerBudgetSide.cs | 60 | sabit | + " AND NOT (" + b + ".BudgetNo LIKE N'0000%' AND " + b + ".BudgetNo NOT LIKE N'%[^0-9]%')" |
| PresentationModels/ActualValuesPM.cs | 466 | sabit | + string.Format(where, 5); |
| PresentationModels/ActualValuesPM.cs | 485 | sabit | + string.Format(where, 2); |
| PresentationModels/ActualValuesPM.cs | 492 | sabit | + string.Format(where, 3); |
| PresentationModels/ActualValuesPM.cs | 499 | sabit | + string.Format(where, 4); |
| PresentationModels/ActualValuesPM.cs | 508 | sabit | + string.Format(where, 6); |
| PresentationModels/ActualValuesPM.cs | 521 | sabit | + string.Format(where, 1); |
| PresentationModels/ActualValuesPM.cs | 532 | sabit | pages.SelectionChanged += (s, e) => OnTabChanged(); |
| PresentationModels/AssetBudgetBoardPM.cs | 329 | sabit | grid.LayoutUpdated += (sender, args) => SyncFooter(); |
| PresentationModels/BudgetAccountListPM.cs | 134 | sabit parça | SELECT a.RecId, a.AccountCode, a.AccountName, ISNULL(a.BudgetGroupId, 0) AS BudgetGroupId, ISNULL(g.BudgetGroupName, N'') AS BudgetGroupName" + tagSelect + @" |
| PresentationModels/BudgetAccountListPM.cs | 136 | sabit parça | INNER JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON a.BudgetGroupId = g.RecId AND ISNULL(g.IsDeleted, 0) = 0" + tagJoin + @" |
| PresentationModels/BudgetAccountListPM.cs | 137 | sabit parça | WHERE a.CompanyId = @CompanyId AND ISNULL(a.IsDeleted, 0) = 0" + AccountFilter + @" |
| PresentationModels/BudgetAccountListPM.cs | 210 | sabit | sb.Append("UPDATE Erp_GLAccount SET BudgetGroupId = ").Append(groupId == 0 ? "NULL" : groupId.ToString()); |
| PresentationModels/BudgetAccountListPM.cs | 213 | oturum/kimlik | sb.Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = ").Append(ToInt(row["RecId"])).AppendLine(" AND CompanyId = @CompanyId;"); |
| PresentationModels/BudgetArchivePM.cs | 500 | kolon-tablo adı | return Year + "/" + (SelectedDatabase ?? string.Empty) + "/" + companyId + "/" + string.Join(",", keys); |
| PresentationModels/BudgetManagementParameterPM.CoverFields.cs | 389 | kolon-tablo adı | table.RowDeleted += OnCoverFieldSourceChanged; |
| PresentationModels/BudgetMatrixPMBase.cs | 202 | oturum/kimlik | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| PresentationModels/BudgetMatrixPMBase.cs | 408 | sabit parça | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + sideFilter + AccountFilter +... |
| PresentationModels/BudgetWorkbookPM.cs | 421 | sabit | span += " (" + string.Join(", ", Enumerable.Range(1, 12).Where(m => state.Months[m]).Select(m => Text(BudgetManagementConsts.MonthName(m)))) + ")"; |
| PresentationModels/CoverTemplatePM.cs | 201 | sabit | int next = LiveRows(_lines).Select(r => ToInt(r["SortOrder"])).DefaultIfEmpty(0).Max() + 10; |
| PresentationModels/CurrentAccountContractListPM.cs | 223 | sabit | sb.Append("UPDATE Erp_CurrentAccount SET ContractStartDate = @").Append(startName) |
| PresentationModels/CurrentAccountContractListPM.cs | 226 | oturum/kimlik | .Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = @").Append(idName) |
| PresentationModels/CurrentAccountContractListPM.cs | 320 | kolon-tablo adı | object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'Erp_CurrentAccount', N'" + column.Replace("'", "") + "')"); |
| PresentationModels/ExpenseAccountControlPM.cs | 175 | sabit | expense.CurrentItemChanged += (s, args) => ShowSelectedExpense(); |
| PresentationModels/ExpenseAccountControlPM.cs | 599 | sabit | SelectedAccountText = string.IsNullOrEmpty(code) ? string.Empty : code + "  " + name; |
| PresentationModels/ExpenseBudgetReviewPM.cs | 561 | sabit | body.LayoutUpdated += (s, e) => |
| PresentationModels/ExpenseExcelImportPM.cs | 186 | kullanıcı girdisi | _preview.DefaultView.RowFilter = SelectedProject == AllProjects ? string.Empty : "ProjectCode = '" + SelectedProject.Replace("'", "''") + "'"; |
| PresentationModels/GroupExcelImportPM.cs | 390 | sabit | question.Append(string.Format(Text("{0} grup kartı yazılacak ({1} yeni, {2} güncelleme)."), ready, news, updates)); |
| PresentationModels/GroupExcelImportPM.cs | 395 | sabit | question.Append(" ").Append(string.Format(Text("{0} kapak kartı yazılacak ({1} yeni, {2} güncelleme)."), coverReady, coverNew, coverUpdate)); |
| PresentationModels/IncomeBudgetPM.cs | 103 | oturum/kimlik | .Select(a => "A" + ToInt(a["RecId"])) |
| PresentationModels/IncomeExcelImportPM.cs | 184 | kullanıcı girdisi | _preview.DefaultView.RowFilter = SelectedProject == AllProjects ? string.Empty : "ProjectCode = '" + SelectedProject.Replace("'", "''") + "'"; |
| PresentationModels/InvoiceTonnagePM.cs | 300 | sabit | string path = ExcelWrite.Prepare("Fatura Tonaj " + DateFrom.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + " " + DateTo.ToString("yyyyMMdd", CultureInfo.I... |
| PresentationModels/LaundryGroupPM.cs | 367 | sabit | StatusText = (_selected?.Body.Rows.Count ?? 0).ToString(CultureInfo.GetCultureInfo("tr-TR")) + " satır."; |
| PresentationModels/LaundryGroupPM.cs | 519 | sabit | body.LayoutUpdated += (s, e) => SyncScroll(body, foot); |
| PresentationModels/MonthOptionMark.cs | 38 | sabit | root.Dispatcher.BeginInvoke(new Action(() => Push(root, data, selected, attempt + 1)), DispatcherPriority.ApplicationIdle); |
| PresentationModels/PeriodClosePM.cs | 94 | sabit | grid.CurrentItemChanged += (s, args) => ShowSelected(); |
| PresentationModels/PersonnelBudgetPM.cs | 27 | sabit parça | protected override string AccountFilter => " AND REPLACE(REPLACE(REPLACE(a.AccountCode, N' ', N''), N'.', N''), N'-', N'') LIKE N'" + BudgetSettings.PersonnelAc... |
| PresentationModels/PersonnelBudgetPM.cs | 47 | sabit parça | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @" |
| PresentationModels/PersonnelBudgetPM.cs | 61 | sabit | AND ISNULL(ai.IsDeleted, 0) = 0 AND ai.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @" |
| PresentationModels/PersonnelBudgetPM.cs | 65 | sabit parça | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @" |
| Reports/BudgetCoverRpr.cs | 123 | sabit parça | sb.AppendLine(InsertValues("SortKey, LineCode, Label, Source, " + MonthList("M") + ", Total", values)); |
| Reports/BudgetReportBase.cs | 65 | kolon-tablo adı | protected virtual string SelectSql => "SELECT * FROM " + ResultTable + " ORDER BY " + OrderBy + ";"; |
| Reports/BudgetReportBase.cs | 90 | kolon-tablo adı | sb.AppendLine("IF OBJECT_ID('tempdb.." + ResultTable + "') IS NOT NULL DROP TABLE " + ResultTable + ";"); |
| Reports/BudgetReportBase.cs | 148 | oturum/kimlik | protected string YearStart => "DATEFROMPARTS(" + Year.ToString(CultureInfo.InvariantCulture) + ", 1, 1)"; |
| Reports/BudgetReportBase.cs | 150 | oturum/kimlik | protected string YearEnd => "DATEFROMPARTS(" + (Year + 1).ToString(CultureInfo.InvariantCulture) + ", 1, 1)"; |
| Reports/BudgetReportBase.cs | 224 | kolon-tablo adı | sb.AppendLine("INSERT INTO " + ResultTable + " (" + columns + ") VALUES"); |
| Reports/BudgetReportBase.cs | 340 | sabit | return Enumerable.Range(1, 12).Where(m => IsOpsChecked(MonthOptionPrefix + m.ToString("00", CultureInfo.InvariantCulture))); |
| Reports/BudgetReportBase.cs | 399 | kolon-tablo adı | sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(" + budgetCol + ", 0) = 0 AND ISNULL(" + actualCol + ", 0) = 0;"); |
| Reports/BudgetReportBase.cs | 401 | kolon-tablo adı | sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(" + budgetCol + ", 0) = 0;"); |
| Reports/BudgetReportBase.cs | 403 | kolon-tablo adı | sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(" + actualCol + ", 0) = 0;"); |
| Reports/BudgetReportBase.cs | 421 | kolon-tablo adı | AddReportSubInformation(Caption("Aylar") + " :", string.Join(", ", ReportColumnMonths.Select(m => Caption(BudgetManagementConsts.MonthName(m))))); |
| Reports/BudgetVarianceReports.cs | 139 | kolon-tablo adı | ? string.Join(" + ", columns.Select(m => "ISNULL(" + Col("B", m) + ", 0)")) |
| Reports/BudgetVarianceReports.cs | 142 | kolon-tablo adı | ? string.Join(" + ", columns.Select(m => "ISNULL(" + Col("A", m) + ", 0)")) |
| Reports/BudgetVarianceReports.cs | 148 | sabit parça | sb.AppendLine("  SELECT " + BudgetManagementConsts.BudgetAccountExpr + ", " + dims + ", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))"); |
| Reports/BudgetVarianceReports.cs | 152 | oturum/kimlik | sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.GLAccountBudgetType); |
| Reports/BudgetVarianceReports.cs | 158 | sabit parça | sb.AppendLine("  SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), " + dims + ", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))"); |
| Reports/BudgetVarianceReports.cs | 162 | oturum/kimlik | sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.PersonnelBudgetType); |
| Reports/BudgetVarianceReports.cs | 166 | sabit parça | sb.Append(ActualEntryService.ReportSelect(CompanySql, YearStart, YearEnd, accountFilter, actualDims, cdType)); |
| Reports/BudgetVarianceReports.cs | 168 | sabit parça | sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, " + InsertColumns + ", " + MonthList("B") + ", " + MonthList("A") + ")"); |
| Reports/BudgetVarianceReports.cs | 169 | kolon-tablo adı | sb.AppendLine("SELECT " + SortExpression + ", " + DimensionColumns + ","); |
| Reports/BudgetVarianceReports.cs | 177 | sabit | sb.AppendLine("WHERE " + ReportMonthSql("s.Mon")); |
| Reports/BudgetVarianceReports.cs | 179 | kolon-tablo adı | sb.AppendLine("UPDATE " + ResultTable + " SET " + Months(m => Col("D", m) + " = ISNULL(" + Col("A", m) + ", 0) - ISNULL(" + Col("B", m) + ", 0)") + ","); |
| Reports/BudgetVarianceReports.cs | 181 | kolon-tablo adı | sb.AppendLine("UPDATE " + ResultTable + " SET DiffTotal = ActualTotal - BudgetTotal,"); |
| Reports/BudgetVarianceReports.cs | 185 | kolon-tablo adı | sb.AppendLine("DELETE FROM " + ResultTable + " WHERE BudgetTotal = 0 AND ActualTotal = 0;"); |
| Reports/EstimatedBudgetCoverRpr.cs | 156 | kolon-tablo adı | "SELECT * FROM " + ResultTable + " " + Alias + " WHERE 1 = 1 " + ResultTable + "_SENTEZ_" + Alias + " ORDER BY " + OrderBy + ";"; |
| Reports/EstimatedBudgetCoverRpr.cs | 211 | kolon-tablo adı | sb.Append(string.Join(", ", columns.Select(column => Quote(column.SqlName) + " " + column.SqlType))); |
| Reports/EstimatedBudgetCoverRpr.cs | 219 | kolon-tablo adı | sb.Append(InsertValues(string.Join(", ", columns.Select(column => Quote(column.SqlName))), rows)); |
| Reports/EstimatedBudgetCoverRpr.cs | 258 | sabit | selected[month] = IsOpsChecked(MonthOptionPrefix + month.ToString("00", CultureInfo.InvariantCulture)); |
| Reports/ExpensePivotReports.cs | 63 | kolon-tablo adı | ? string.Join(" + ", columns.Select(m => "ISNULL(" + Col("M", m) + ", 0)")) |
| Reports/ExpensePivotReports.cs | 69 | sabit | sb.AppendLine("  SELECT " + BudgetManagementConsts.BudgetAccountExpr + ", ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0), MONTH(i.StartDate), ISNULL(i.Amount... |
| Reports/ExpensePivotReports.cs | 73 | oturum/kimlik | sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.GLAccountBudgetType); |
| Reports/ExpensePivotReports.cs | 81 | oturum/kimlik | sb.AppendLine("  WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.PersonnelBudgetType); |
| Reports/ExpensePivotReports.cs | 86 | sabit parça | sb.Append(ActualEntryService.ReportSelect(CompanySql, YearStart, YearEnd, accountFilter, "ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)", BudgetManagementCo... |
| Reports/ExpensePivotReports.cs | 89 | sabit parça | sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, ProjectCode, ProjectName, GroupCode, GroupName, CostCenterCode, CostCenterName, AccountCode, AccountNam... |
| Reports/ExpensePivotReports.cs | 90 | sabit | sb.AppendLine("SELECT " + SortExpression + ", ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''), ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName... |
| Reports/ExpensePivotReports.cs | 98 | sabit | sb.AppendLine("WHERE " + ReportMonthSql("s.Mon")); |
| Reports/ExpensePivotReports.cs | 101 | kolon-tablo adı | sb.AppendLine("UPDATE " + ResultTable + " SET Total = " + totalExpr + ";"); |
| Reports/ExpensePivotReports.cs | 103 | kolon-tablo adı | sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(Total, 0) = 0;"); |
| Reports/ExpensePivotReports.cs | 105 | kolon-tablo adı | sb.AppendLine("DELETE FROM " + ResultTable + " WHERE " + Months(m => "ISNULL(" + Col("M", m) + ", 0) = 0", " AND ") + ";"); |
| Reports/ExpensePivotReports.cs | 107 | kolon-tablo adı | sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(Total, 0) = 0;"); |
| Reports/ExpensePivotReports.cs | 109 | kolon-tablo adı | sb.AppendLine("DELETE FROM " + ResultTable + " WHERE ISNULL(Total, 0) = 0;"); |
| Reports/IncomeAccountYearCompareRpr.cs | 264 | kolon-tablo adı | return "SELECT " + string.Join(", ", columns) + " FROM " + ResultTable + " ORDER BY " + OrderBy + ";"; |
| Reports/IncomeAccountYearCompareRpr.cs | 285 | kolon-tablo adı | sb.AppendLine("IF OBJECT_ID('tempdb.." + FactTableName + "') IS NOT NULL DROP TABLE " + FactTableName + ";"); |
| Reports/IncomeAccountYearCompareRpr.cs | 313 | sabit parça | sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, LineKey, GroupCode, GroupName, PlaceCode, PlaceName, AccountCode, AccountName, " + MonthList("C") + ", ... |
| Reports/IncomeAccountYearCompareRpr.cs | 314 | sabit | sb.AppendLine("SELECT " + sortKey + ", " + lineKey + ","); |
| Reports/IncomeAccountYearCompareRpr.cs | 322 | kolon-tablo adı | sb.AppendLine("FROM " + FactTableName + " f"); |
| Reports/IncomeAccountYearCompareRpr.cs | 328 | kolon-tablo adı | sb.AppendLine(";WITH n AS (SELECT LineKey, ROW_NUMBER() OVER (ORDER BY SortKey, LineKey) No FROM " + ResultTable + ")"); |
| Reports/IncomeAccountYearCompareRpr.cs | 329 | kolon-tablo adı | sb.AppendLine("UPDATE r SET Sira = n.No FROM " + ResultTable + " r INNER JOIN n ON n.LineKey = r.LineKey;"); |
| Reports/IncomeAccountYearCompareRpr.cs | 334 | kolon-tablo adı | sb.AppendLine("IF EXISTS (SELECT 1 FROM " + (grain ? ResultTable : FactTableName) + ")"); |
| Reports/IncomeAccountYearCompareRpr.cs | 335 | sabit parça | sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, LineKey, Sira, GroupCode, GroupName, PlaceCode, PlaceName, AccountCode, AccountName, " + MonthList("C")... |
| Reports/IncomeAccountYearCompareRpr.cs | 338 | sabit parça | sb.AppendLine("SELECT N'zzzz', N'zzzz', NULL, N'', " + totalGroupName + ", N'', " + totalPlaceName + ", N'', " + totalAccountName + ", " + MonthSumList("C") + "... |
| Reports/IncomeAccountYearCompareRpr.cs | 341 | kolon-tablo adı | sb.AppendLine("FROM " + ResultTable + ";"); |
| Reports/IncomeAccountYearCompareRpr.cs | 351 | kolon-tablo adı | sb.AppendLine("FROM " + FactTableName + " f;"); |
| Reports/IncomeAccountYearCompareRpr.cs | 354 | kolon-tablo adı | sb.AppendLine("UPDATE " + ResultTable + " SET " + Months(m => Col("R", m) + " = NULL") + " WHERE SortKey = N'zzzz';"); |
| Reports/IncomeAccountYearCompareRpr.cs | 404 | sabit | string currentOnly = string.Join(", ", Enumerable.Range(1, last <= 0 ? 0 : last).Select(m => "ISNULL(" + Col("C", m) + ", 0)")); |
| Reports/IncomeAccountYearCompareRpr.cs | 407 | kolon-tablo adı | return "UPDATE " + ResultTable + " SET TotalCurrent = " + currentOnly + ";"; |
| Reports/IncomeAccountYearCompareRpr.cs | 410 | kolon-tablo adı | sb.Append("UPDATE " + ResultTable + " SET "); |
| Reports/IncomeAccountYearCompareRpr.cs | 414 | sabit | string current = string.Join(" + ", Enumerable.Range(1, last).Select(m => "ISNULL(" + Col("C", m) + ", 0)")); |
| Reports/IncomeAccountYearCompareRpr.cs | 415 | sabit | string previous = string.Join(" + ", Enumerable.Range(1, last).Select(m => "ISNULL(" + Col("P", m) + ", 0)")); |
| Reports/IncomeAccountYearCompareRpr.cs | 439 | kolon-tablo adı | return "INSERT INTO " + FactTableName + " (" + columns + ")\r\n" + |
| Reports/IncomeAccountYearCompareRpr.cs | 440 | sabit | "SELECT LTRIM(RTRIM(ISNULL(a.AccountCode, N''))), MAX(LTRIM(RTRIM(ISNULL(a.AccountName, N'')))), MAX(LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N'')))), MAX(LTRIM(RT... |
| Reports/IncomeAccountYearCompareRpr.cs | 441 | sabit | "FROM " + ReceiptLines + " gli\r\n" + |
| Reports/IncomeAccountYearCompareRpr.cs | 444 | oturum/kimlik | "LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0\r\n" + |
| Reports/IncomeAccountYearCompareRpr.cs | 446 | oturum/kimlik | "WHERE gl.CompanyId = " + CompanySql + "\r\n" + |
| Reports/IncomeAccountYearCompareRpr.cs | 447 | oturum/kimlik | "  AND gli.ReceiptDate >= DATEFROMPARTS(" + y + ", 1, 1) AND gli.ReceiptDate < DATEFROMPARTS(" + (year + 1).ToString(CultureInfo.InvariantCulture) + ", 1, 1)\r\... |
| Reports/IncomeAccountYearCompareRpr.cs | 449 | oturum/kimlik | "  AND NOT EXISTS (SELECT 1 FROM " + ReceiptLines + " rx WHERE rx.GLReceiptId = gl.RecId AND ISNULL(rx.IsDeleted, 0) = 0 AND ISNULL(rx.IsReflecting, 0) = 1)\r\n... |
| Reports/IncomeAccountYearCompareRpr.cs | 450 | sabit | "  AND a.AccountCode >= " + AccountFrom + " AND a.AccountCode < " + AccountTo + "\r\n" + |
| Reports/IncomeAccountYearCompareRpr.cs | 451 | sabit | "  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0\r\n" + |
| Reports/IncomeAccountYearCompareRpr.cs | 460 | oturum/kimlik | "(SELECT a.RecId, a.CompanyId, CAST(1 AS smallint) AS ReceiptType, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCa... |
| Reports/TonnageReports.cs | 50 | oturum/kimlik | string end = lastMonth >= 12 ? YearEnd : "DATEFROMPARTS(" + Year.ToString(CultureInfo.InvariantCulture) + ", " + (lastMonth + 1) + ", 1)"; |
| Reports/TonnageReports.cs | 53 | kolon-tablo adı | sb.AppendLine("IF OBJECT_ID('tempdb.." + FactTable + "') IS NOT NULL DROP TABLE " + FactTable + ";"); |
| Reports/TonnageReports.cs | 57 | kolon-tablo adı | sb.AppendLine("INSERT INTO " + FactTable + " (CurrentAccountId, ServiceCardId, Mon, BudKg, BudAmt, ActKg, ActAmt)"); |
| Reports/TonnageReports.cs | 61 | ayar/kod | sb.AppendLine("INNER JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ServiceCardId AND ISNULL(s.IsDeleted, 0) = 0 AND s.SpecialCode = " + BudgetSql.Literal(Budg... |
| Reports/TonnageReports.cs | 62 | oturum/kimlik | sb.AppendLine("WHERE b.CompanyId = " + CompanySql + " AND b.BudgetType = " + BudgetManagementConsts.SalesBudgetType); |
| Reports/TonnageReports.cs | 69 | kolon-tablo adı | sb.AppendLine("INSERT INTO " + FactTable + " (CurrentAccountId, ServiceCardId, Mon, BudKg, BudAmt, ActKg, ActAmt)"); |
| Reports/TonnageReports.cs | 71 | sabit parça | sb.AppendLine("FROM " + BudgetSql.TonnageActual + " i"); |
| Reports/TonnageReports.cs | 73 | oturum/kimlik | sb.AppendLine("WHERE i.CompanyId = " + CompanySql + " AND i.FiscalYear = " + Year.ToString(CultureInfo.InvariantCulture)); |
| Reports/TonnageReports.cs | 104 | kolon-tablo adı | ? string.Join(" + ", columns.Select(m => "ISNULL(" + Col("M", m) + ", 0)")) |
| Reports/TonnageReports.cs | 110 | sabit parça | sb.AppendLine("INSERT INTO " + ResultTable + " (SortKey, CurrentAccountCode, CurrentAccountName, ServiceCode, ServiceName, " + MonthList("M") + ", Amount)"); |
| Reports/TonnageReports.cs | 111 | sabit parça | sb.AppendLine("SELECT ISNULL(c.CurrentAccountCode, N'') + N'/' + ISNULL(s.ServiceCode, N''), ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N''... |
| Reports/TonnageReports.cs | 112 | kolon-tablo adı | sb.AppendLine("FROM " + FactTable + " f"); |
| Reports/TonnageReports.cs | 115 | sabit | sb.AppendLine("WHERE " + ReportMonthSql("f.Mon")); |
| Reports/TonnageReports.cs | 117 | kolon-tablo adı | sb.AppendLine("UPDATE " + ResultTable + " SET Total = " + totalExpr + ";"); |
| Services/ActualEntryService.cs | 29 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @" |
| Services/ActualEntryService.cs | 81 | oturum/kimlik | SELECT gi.AccountId, " + dimensions + @", MONTH(gi.ReceiptDate) AS Mon, SUM(" + amount + @") AS Amount |
| Services/ActualEntryService.cs | 82 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gi |
| Services/ActualEntryService.cs | 86 | sabit parça | AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetActualService.ReceiptFilter + accountFilter + @" |
| Services/ActualEntryService.cs | 154 | oturum/kimlik | return "  SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), " + dimensionSelect + ", MONTH(i.StartDate), CAST(0 AS DECIMAL(28,8)), ISNULL(i.Amount, 0)\r\n" |
| Services/ActualEntryService.cs | 155 | sabit | + "  FROM Erp_BudgetItem i WITH (NOLOCK)\r\n" |
| Services/ActualEntryService.cs | 158 | oturum/kimlik | + "  WHERE b.CompanyId = " + companySql + " AND b.BudgetType = " + BudgetManagementConsts.ActualBudgetType.ToString(CultureInfo.InvariantCulture) + "\r\n" |
| Services/ActualStamp.cs | 66 | oturum/kimlik | SELECT TOP 1 CAST(a.RecId AS NVARCHAR(20)) + N'/' + CONVERT(NVARCHAR(30), COALESCE(a.ApprovedAt, a.InsertedAt), 126) AS Stamp |
| Services/ActualValueStore.cs | 53 | sabit | sql.AppendLine("   AND i.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + " AND ISNULL(i.IsDeleted, 0) = 0;"); |
| Services/ActualValueStore.cs | 143 | oturum/kimlik | sql.AppendLine("  AND inv.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND inv.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)"); |
| Services/ActualValueStore.cs | 170 | oturum/kimlik | sql.AppendLine("  AND ir.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND ir.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)"); |
| Services/ActualValueStore.cs | 178 | ayar/kod | string income = "a.AccountCode LIKE N'" + IncomePrefix() + "%'" |
| Services/ActualValueStore.cs | 196 | sabit | sql.AppendLine("SELECT MONTH(gi.ReceiptDate), CAST(gi.ReceiptDate AS date), " + ReceiptNo("g") + ","); |
| Services/ActualValueStore.cs | 204 | oturum/kimlik | sql.AppendLine("  AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)"); |
| Services/ActualValueStore.cs | 226 | sabit | sql.AppendLine("WHERE " + income); |
| Services/ActualValueStore.cs | 254 | sabit | sql.AppendLine("WHERE " + expense); |
| Services/ActualValueStore.cs | 285 | oturum/kimlik | sql.AppendLine("WHERE r.RateDate >= DATEFROMPARTS(@Year, 1, 1) AND r.RateDate < DATEFROMPARTS(@Year + 1, 1, 1)"); |
| Services/AssetBudgetEngine.cs | 279 | sabit | return decimal.Round(amount * (1m + rate / 100m), 2, MidpointRounding.AwayFromZero); |
| Services/AssetBudgetEngine.cs | 633 | sabit | rows.Insert(index + 1, child); |
| Services/AssetBudgetEngine.cs | 1038 | sabit | SELECT TOP (1) G.AccountCode, G.AccountName" + giderExtra + @" |
| Services/AssetBudgetEngine.cs | 1148 | sabit | SELECT ISNULL(g.BudgetGroupCode, N''), " + projectExpr + @", |
| Services/AssetBudgetEngine.cs | 1161 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/BudgetAccountMoves.cs | 57 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/BudgetActualService.cs | 29 | sabit | string list = string.Join(", ", BudgetSettings.ExpensePrefixes.Select(p => "N'" + p.ToString(CultureInfo.InvariantCulture) + "'")); |
| Services/BudgetActualService.cs | 48 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gi |
| Services/BudgetActualService.cs | 52 | sabit parça | AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" + ReceiptFilter + accountFilter + @" |
| Services/BudgetActualService.cs | 127 | sabit | FROM " + BudgetSql.ForexRates + @" r |
| Services/BudgetActualService.cs | 130 | oturum/kimlik | AND r.RateDate >= DATEFROMPARTS(@Year, 1, 1) AND r.RateDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/BudgetArchiveService.cs | 49 | kolon-tablo adı | object exists = BudgetDb.Scalar("SELECT OBJECT_ID(N'" + Quoted(name) + ".dbo.Erp_Company')"); |
| Services/BudgetArchiveService.cs | 70 | kolon-tablo adı | FROM " + db + @".dbo.Erp_Company WITH (NOLOCK) |
| Services/BudgetArchiveService.cs | 184 | oturum/kimlik | sql.AppendLine(" WHERE CompanyId = @TargetCompany AND BudgetActualId = @Id AND ItemType IN (" + TypeList(selected) + ");"); |
| Services/BudgetArchiveService.cs | 229 | sabit | string from = "FROM " + Source(key, db) + ";"; |
| Services/BudgetArchiveService.cs | 332 | sabit | return "SELECT ROW_NUMBER() OVER (ORDER BY s.Ay, s.Kod, s.Ek, s.EkAd) AS Sira, s.Ay, s.Kod, s.Ad, s.Ek, s.EkAd, " + GroupExpr(key) + " AS Grup, s.Miktar, s.Tuta... |
| Services/BudgetArchiveService.cs | 333 | sabit | + MatchExpr(key) + " AS Eslesme FROM " + Source(key, db) |
| Services/BudgetArchiveService.cs | 470 | kolon-tablo adı | FROM " + db + @".dbo.Erp_Invoice inv WITH (NOLOCK) |
| Services/BudgetArchiveService.cs | 475 | oturum/kimlik | AND inv.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND inv.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/BudgetArchiveService.cs | 493 | kolon-tablo adı | FROM " + db + @".dbo.Erp_InventoryReceipt ir WITH (NOLOCK) |
| Services/BudgetArchiveService.cs | 497 | kolon-tablo adı | LEFT JOIN " + db + @".dbo.Erp_Inventory n WITH (NOLOCK) ON n.RecId = iri.InventoryId AND ISNULL(n.IsDeleted, 0) = 0 |
| Services/BudgetArchiveService.cs | 498 | kolon-tablo adı | LEFT JOIN " + db + @".dbo.Erp_Category cat WITH (NOLOCK) ON cat.RecId = n.CategoryId AND ISNULL(cat.IsDeleted, 0) = 0 |
| Services/BudgetArchiveService.cs | 502 | oturum/kimlik | AND ir.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND ir.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/BudgetArchiveService.cs | 522 | kolon-tablo adı | FROM " + db + @".dbo.Erp_GLReceiptItem gi WITH (NOLOCK) |
| Services/BudgetArchiveService.cs | 527 | oturum/kimlik | AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" |
| Services/BudgetArchiveService.cs | 529 | ayar/kod | AND a.AccountCode LIKE N'" + IncomePrefix() + @"%' |
| Services/BudgetArchiveService.cs | 549 | kolon-tablo adı | FROM " + db + @".dbo.Erp_GLReceiptItem gi WITH (NOLOCK) |
| Services/BudgetArchiveService.cs | 555 | oturum/kimlik | AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" |
| Services/BudgetArchiveService.cs | 581 | kolon-tablo adı | FROM " + db + @".dbo.Meta_ForexRate r WITH (NOLOCK) |
| Services/BudgetArchiveService.cs | 582 | kolon-tablo adı | INNER JOIN " + db + @".dbo.Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId AND ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.InUse, 0) = 1 |
| Services/BudgetArchiveService.cs | 583 | oturum/kimlik | WHERE r.RateDate >= DATEFROMPARTS(@Year, 1, 1) AND r.RateDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/BudgetArchiveService.cs | 635 | kolon-tablo adı | FROM " + db + @".sys.columns c |
| Services/BudgetArchiveService.cs | 638 | kolon-tablo adı | WHERE s.name = N'dbo' AND t.name = N'" + table + "' AND c.name = N'" + column + "'"); |
| Services/BudgetCoverService.cs | 380 | sabit | Fill(templates, map, BudgetDb.Query("CoverBudget", CoverAmountSelect + @" |
| Services/BudgetCoverService.cs | 382 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLike... |
| Services/BudgetCoverService.cs | 391 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLike... |
| Services/BudgetCoverService.cs | 419 | oturum/kimlik | WHERE a.CompanyId = @CompanyId AND a.FiscalYear = @Year AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualIte... |
| Services/BudgetCoverService.cs | 432 | oturum/kimlik | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)"; |
| Services/BudgetCoverService.cs | 436 | kolon-tablo adı | SELECT MONTH(i.StartDate) AS Mon, ISNULL(i." + column + @", 0) AS Value |
| Services/BudgetCoverService.cs | 439 | oturum/kimlik | WHERE" + filter + @" AND ISNULL(i.CurrentAccountId, 0) <> 0 |
| Services/BudgetCoverService.cs | 441 | kolon-tablo adı | SELECT MONTH(i.StartDate), ISNULL(i." + column + @", 0) |
| Services/BudgetCoverService.cs | 444 | oturum/kimlik | WHERE" + filter + @" AND ISNULL(i.CurrentAccountId, 0) = 0 |
| Services/BudgetDetailReader.cs | 51 | oturum/kimlik | return "FROM Erp_BudgetActualCloseItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActualClose " + alias + " WITH (NOLOCK) ON " + alias + ".RecId = i.CloseId"; |
| Services/BudgetDetailReader.cs | 52 | oturum/kimlik | return "FROM Erp_BudgetActualItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActual " + alias + " WITH (NOLOCK) ON " + alias + ".RecId = i.BudgetActualId"; |
| Services/BudgetDetailReader.cs | 58 | oturum/kimlik | return alias + ".RecId = @CloseId AND " + alias + ".CompanyId = @C AND ISNULL(" + alias + ".IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0"; |
| Services/BudgetDetailReader.cs | 59 | oturum/kimlik | return alias + ".CompanyId = @C AND " + alias + ".FiscalYear = @Y AND ISNULL(" + alias + ".IsDeleted, 0) = 0 AND ISNULL(" + alias + ".IsApproved, 0) = 1 AND ISN... |
| Services/BudgetDetailReader.cs | 75 | sabit | " + ActualFrom("a", closeId) + @" |
| Services/BudgetDetailReader.cs | 76 | sabit | WHERE " + ActualWhere("a", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @" |
| Services/BudgetDetailReader.cs | 89 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/BudgetDetailReader.cs | 117 | sabit | " + ActualFrom("a", closeId) + @" |
| Services/BudgetDetailReader.cs | 119 | sabit | WHERE " + ActualWhere("a", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + @" |
| Services/BudgetDetailReader.cs | 129 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/BudgetDetailReader.cs | 153 | sabit | " + ActualFrom("h", closeId) + @" |
| Services/BudgetDetailReader.cs | 157 | sabit | WHERE " + ActualWhere("h", closeId) + " AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @") |
| Services/BudgetDetailReader.cs | 176 | sabit parça | WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @") |
| Services/BudgetDetailReader.cs | 177 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/BudgetDetailReader.cs | 258 | sabit | + " AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) NOT LIKE N'" + BudgetManagementConsts.CanteenProjectCode + "%'" |
| Services/BudgetDetailReader.cs | 261 | kolon-tablo adı | string projectSelect = noteProjects ? "LTRIM(RTRIM(" + projectColumn + ")) AS ProjectCode," : ""; |
| Services/BudgetDetailReader.cs | 269 | sabit | " + projectSelect + @" |
| Services/BudgetDetailReader.cs | 274 | sabit | " + ActualFrom("h", closeId) + @" |
| Services/BudgetDetailReader.cs | 278 | sabit | WHERE " + ActualWhere("h", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @" |
| Services/BudgetDetailReader.cs | 291 | sabit | " + projectSelect + @" |
| Services/BudgetDetailReader.cs | 302 | sabit parça | WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @" |
| Services/BudgetDetailReader.cs | 303 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/BudgetDetailReader.cs | 440 | sabit parça | WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @" |
| Services/BudgetDetailReader.cs | 441 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/BudgetDetailReader.cs | 447 | oturum/kimlik | WHERE h.CompanyId = @C AND h.FiscalYear = @Y AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @" |
| Services/BudgetDetailReportService.cs | 28 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter} |
| Services/BudgetDetailReportService.cs | 40 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}", |
| Services/BudgetDetailReportService.cs | 55 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter} |
| Services/BudgetDetailReportService.cs | 73 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter} |
| Services/BudgetDetailReportService.cs | 109 | oturum/kimlik | sql += " OR (b.CDType IS NULL AND b.BudgetNo LIKE N'%" + year.ToString() + project.ToString() + "%')"; |
| Services/BudgetOptionPolicy.cs | 134 | sabit | return (ops.IsChecked == true ? "1" : "0") + "/" + StampValue(ops.selectedItem); |
| Services/BudgetReportEngine.Facts.cs | 74 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter} |
| Services/BudgetReportEngine.Facts.cs | 105 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter} |
| Services/BudgetReportEngine.Facts.cs | 153 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter} |
| Services/BudgetReportEngine.Facts.cs | 193 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter} |
| Services/BudgetReportEngine.LiveActual.cs | 38 | sabit parça | FROM " + BudgetSql.TonnageActual + @" i |
| Services/BudgetReportEngine.LiveActual.cs | 97 | sabit | SELECT MONTH(gi.ReceiptDate) Mon, " + amount + @" Amt, |
| Services/BudgetReportEngine.LiveActual.cs | 101 | sabit parça | FROM " + BudgetSql.ActualLines("C", "Y") + @" gi |
| Services/BudgetReportEngine.LiveActual.cs | 107 | sabit | AND gi.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)" |
| Services/BudgetReportEngine.LiveActual.cs | 160 | sabit | FROM " + BudgetSql.ForexRates + @" r |
| Services/BudgetReportEngine.LiveActual.cs | 162 | sabit | WHERE r.RateDate >= DATEFROMPARTS(@Y, 1, 1) AND r.RateDate < DATEFROMPARTS(@Y + 1, 1, 1) AND ISNULL(r.Price, 0) <> 0 |
| Services/BudgetReportRunPolicy.cs | 265 | sabit | list.Insert(after + 1, ops); |
| Services/BudgetReportRunPolicy.cs | 283 | sabit | OptionsList.Insert(after + 1, ops); |
| Services/BudgetUpdateLog.cs | 35 | sabit | SELECT TOP 1 ReleaseNo, UpdatedAt FROM Meta_DBVersion WHERE ProgramNo = " + ProgramNo); |
| Services/BudgetUpdateLog.cs | 95 | kolon-tablo adı | static readonly Regex UpdateTable = new Regex(@"UPDATE\s+\[?(?<t>Erp_[A-Za-z0-9_]+/Meta_[A-Za-z0-9_]+)\]?", RegexOptions.IgnoreCase / RegexOptions.Compiled); |
| Services/BudgetUpdateLog.cs | 96 | kolon-tablo adı | static readonly Regex InsertTable = new Regex(@"INSERT\s+INTO\s+\[?(?<t>Erp_[A-Za-z0-9_]+/Meta_[A-Za-z0-9_]+)\]?", RegexOptions.IgnoreCase / RegexOptions.Compil... |
| Services/BudgetUpdateLog.cs | 103 | sabit | sb.AppendLine("Önceki sürüm: " + fromRelease); |
| Services/BudgetUpdateLog.cs | 107 | sabit | sb.AppendLine("Veritabanı: " + BudgetDb.Str(BudgetDb.Scalar("SELECT DB_NAME()"))); |
| Services/BudgetUpdateLog.cs | 272 | kolon-tablo adı | count += WriteMatches(sb, seen, UpdateTable.Matches(sql), delegate (Match m) { return "Kayıt güncellenir: " + m.Groups["t"].Value; }); |
| Services/BudgetUpdateLog.cs | 273 | kolon-tablo adı | count += WriteMatches(sb, seen, InsertTable.Matches(sql), delegate (Match m) { return "Kayıt eklenir: " + m.Groups["t"].Value; }); |
| Services/BudgetWriter.cs | 84 | oturum/kimlik | SELECT @CompanyId, " + budgetType + @", m.BudgetNo, DATEFROMPARTS(@Year, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Year, m.Mon, 1)), |
| Services/BudgetWriter.cs | 91 | oturum/kimlik | WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + budgetType + @" AND b.BudgetNo = m.BudgetNo AND ISNULL(b.IsDe... |
| Services/BudgetWriter.cs | 100 | oturum/kimlik | WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + budgetType + @" AND ISNULL(b.IsDeleted, 0) = 0 AND b.CDType IS NULL; |
| Services/BudgetWriter.cs | 106 | oturum/kimlik | SELECT @CompanyId, " + budgetType + @", m.BudgetNo, DATEFROMPARTS(@Year, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Year, m.Mon, 1)), |
| Services/BudgetWriter.cs | 109 | oturum/kimlik | WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + budgetType + @" AND b.BudgetNo = m.BudgetNo AND ISNULL(b.IsDe... |
| Services/BudgetWriter.cs | 214 | oturum/kimlik | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/BudgetWriter.cs | 272 | oturum/kimlik | sb.AppendLine(string.Join(",\r\n", ready.Skip(start).Take(ChunkSize).Select(line => FixtureValue(line, year, budgetType))) + ";"); |
| Services/CoverCatalogSync.cs | 43 | oturum/kimlik | sb.Append("UPDATE Erp_BudgetReport SET SourceReportId=").Append(budget); |
| Services/CoverCatalogSync.cs | 44 | oturum/kimlik | sb.Append(", ReportName=N'").Append(Esc(UsedReportSeed.CoverName)).Append("', ReportLevel=3, UpdatedAt=@Now, UpdatedBy=@UserId"); |
| Services/CoverCatalogSync.cs | 45 | oturum/kimlik | sb.Append(" WHERE CompanyId=@CompanyId AND RecId=").Append(cover).AppendLine(";"); |
| Services/CoverCatalogSync.cs | 53 | sabit | sb.Append("UPDATE Erp_BudgetReportLine SET Label=N'").Append(Esc(spec.Label)); |
| Services/CoverCatalogSync.cs | 60 | oturum/kimlik | sb.Append(", InUse=1, IsDeleted=0, UpdatedAt=@Now, UpdatedBy=@UserId WHERE CompanyId=@CompanyId AND RecId=").Append(recId).AppendLine(";"); |
| Services/CoverCatalogSync.cs | 61 | oturum/kimlik | sb.AppendLine("DELETE m FROM Erp_BudgetReportSourceMember m INNER JOIN Erp_BudgetReportSource s ON s.RecId=m.SourceId WHERE s.CompanyId=@CompanyId AND s.LineId=... |
| Services/CoverCatalogSync.cs | 62 | oturum/kimlik | sb.AppendLine("DELETE FROM Erp_BudgetReportSource WHERE CompanyId=@CompanyId AND LineId=" + recId + ";"); |
| Services/CoverCatalogSync.cs | 81 | oturum/kimlik | sb.Append("UPDATE Erp_BudgetReportLine SET IsDeleted=1, InUse=0, UpdatedAt=@Now, UpdatedBy=@UserId WHERE CompanyId=@CompanyId AND RecId="); |
| Services/CoverFieldPreview.cs | 748 | sabit parça | WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @" |
| Services/CoverFieldPreview.cs | 749 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/CoverFieldPreview.cs | 803 | sabit parça | WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @") |
| Services/CoverFieldPreview.cs | 804 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/CoverFieldPreview.cs | 868 | sabit parça | WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @") |
| Services/CoverFieldPreview.cs | 869 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/CoverFieldPreview.cs | 890 | sabit parça | FROM " + BudgetSql.TonnageActual + @" i |
| Services/CoverFieldPreview.cs | 904 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/CoverFieldPreview.cs | 948 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/CustomerTonnageCompareEngine.cs | 443 | sabit | " + AccountReportStatus.SelectSql("C") + @", |
| Services/CustomerTonnageCompareEngine.cs | 447 | sabit | FROM " + BudgetSql.InvoiceActual + @" INV |
| Services/CustomerTonnageCompareEngine.cs | 452 | sabit | AND INV.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND INV.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/ExpenseAccountControlEngine.cs | 315 | oturum/kimlik | WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND BudgetType IN (" + BudgetManagementConsts.GLAccountBudgetType.ToString(CultureInfo.InvariantCultur... |
| Services/ExpenseAccountControlEngine.cs | 381 | sabit | AND ISNULL(a.IsDeleted, 0) = 0" + PrefixWhere("a", prefixes) + @" |
| Services/ExpenseAccountControlEngine.cs | 447 | oturum/kimlik | AND ((d.Type = 1 AND c.RecId IS NOT NULL) OR (d.Type = 2 AND p.RecId IS NOT NULL))" + PrefixWhere("a", prefixes) + @" |
| Services/ExpenseAccountControlEngine.cs | 658 | sabit | sql.Append("UPDATE Erp_CostCenter SET BudgetGroupId = ").Append(SqlId(groupId)); |
| Services/ExpenseAccountControlEngine.cs | 660 | oturum/kimlik | sql.Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = ").Append(centerId.ToString(CultureInfo.InvariantCulture)); |
| Services/ExpenseAccountControlEngine.cs | 667 | sabit | sql.Append("UPDATE Erp_GLAccount SET BudgetGroupId = ").Append(SqlId(groupId)); |
| Services/ExpenseAccountControlEngine.cs | 668 | oturum/kimlik | sql.Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = ").Append(accountId.ToString(CultureInfo.InvariantCulture)); |
| Services/ExpenseAccountControlEngine.cs | 682 | kolon-tablo adı | sql.Append("INSERT INTO Erp_GLAccountDimension (GLAccountId, Type, ").Append(column).Append(", InUse, InsertedAt, InsertedBy, IsDeleted) VALUES ("); |
| Services/ExpenseAccountControlEngine.cs | 691 | oturum/kimlik | sql.Append("UPDATE Erp_GLAccountDimension SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId WHERE RecId = "); |
| Services/ExpenseAccountControlEngine.cs | 695 | kolon-tablo adı | sql.Append("UPDATE Erp_GLAccountDimension SET ").Append(column).Append(" = ").Append(targetId.ToString(CultureInfo.InvariantCulture)); |
| Services/ExpenseAccountControlEngine.cs | 696 | oturum/kimlik | sql.Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = ").Append(dimensionId.ToString(CultureInfo.InvariantCulture)); |
| Services/ExpenseBudgetReviewEngine.cs | 151 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gli |
| Services/ExpenseExcelImportService.cs | 333 | oturum/kimlik | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/ExpenseSummaryCompareService.cs | 556 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gli |
| Services/FixedAssetActual.cs | 73 | sabit | FROM " + prefix + @"Erp_Inventory i WITH (NOLOCK) |
| Services/FixedAssetActual.cs | 78 | oturum/kimlik | SELECT TOP (1) g.RecId, g.AccountCode, g.AccountName" + giderExtra + @" |
| Services/FixedAssetActual.cs | 79 | sabit | FROM " + prefix + @"Erp_InventoryIA ia WITH (NOLOCK) |
| Services/FixedAssetActual.cs | 85 | oturum/kimlik | WHERE i.InventoryType = 2 AND i.CompanyId = " + company + @" AND ISNULL(i.IsDeleted, 0) = 0 |
| Services/FixedAssetActual.cs | 102 | sabit | FROM " + prefix + @"Erp_GLAccountDimension D WITH (NOLOCK) |
| Services/FixedAssetActual.cs | 103 | oturum/kimlik | INNER JOIN " + prefix + @"Erp_Project P WITH (NOLOCK) ON P.RecId = D.ProjectId AND P.CompanyId = " + company + @" AND ISNULL(P.IsDeleted, 0) = 0 |
| Services/FixedAssetActual.cs | 108 | oturum/kimlik | SELECT TOP (1) P.RecId, P.ProjectCode FROM " + prefix + @"Erp_Project P WITH (NOLOCK) |
| Services/FixedAssetActual.cs | 109 | oturum/kimlik | WHERE P.CompanyId = " + company + @" AND LTRIM(RTRIM(P.ProjectCode)) = LTRIM(RTRIM(gider.UD_Project)) AND ISNULL(P.IsDeleted, 0) = 0 |
| Services/FixedAssetActual.cs | 113 | oturum/kimlik | SELECT TOP (1) P.RecId, P.ProjectCode FROM " + prefix + @"Erp_Project P WITH (NOLOCK) |
| Services/FixedAssetActual.cs | 133 | kolon-tablo adı | object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'" + table + "', N'" + column + "')"); |
| Services/FixedAssetActual.cs | 140 | kolon-tablo adı | FROM [" + database + @"].sys.columns c |
| Services/FixedAssetActual.cs | 143 | kolon-tablo adı | WHERE s.name = N'dbo' AND t.name = N'" + table + "' AND c.name = N'" + column + "'"); |
| Services/FixedAssetBudgetDefinition.cs | 25 | sabit | AND b.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/FixedAssetBudgetReceipt.cs | 29 | sabit | AND b.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/FixedAssetBudgetReceipt.cs | 73 | oturum/kimlik | AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/FixedAssetBudgetReceipt.cs | 83 | oturum/kimlik | AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/FixedAssetBudgetReceipt.cs | 88 | oturum/kimlik | sql.AppendLine("SELECT v.Ay, N'" + Prefix + "' + CONVERT(NVARCHAR(25), @Year * 100 + v.Ay), N'Sabit kıymet bütçesi - ' + v.Ad, DATEFROMPARTS(@Year, v.Ay, 1), EO... |
| Services/FixedAssetBudgetReceipt.cs | 89 | sabit | sql.Append("FROM (VALUES "); |
| Services/FixedAssetBudgetReceipt.cs | 157 | sabit | sql.Append("INSERT INTO @Line (AccountCode, ProjectCode, Ay, Amount) VALUES "); |
| Services/ForexBudgetService.cs | 25 | oturum/kimlik | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/ForexBudgetService.cs | 65 | sabit | sb.AppendLine("INSERT INTO @Cells (Mon, ForexId, Rate) VALUES " + string.Join(",", chunk) + ";"); |
| Services/ForexBudgetService.cs | 68 | oturum/kimlik | SELECT @CompanyId, @BudgetType, CONVERT(NVARCHAR(25), @Year * 100 + m.Mon), DATEFROMPARTS(@Year, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Year, m.Mon, 1)), |
| Services/ForexBudgetService.cs | 71 | oturum/kimlik | WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = CONVERT(NVARCHAR(25), @Year * 100 + ... |
| Services/ForexBudgetService.cs | 77 | oturum/kimlik | INNER JOIN Erp_Budget b ON b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = CONVERT(NVARCHAR(25), @Year * 100 + m.Mon) AND ISNULL(b.IsDe... |
| Services/GroupExcelImportService.cs | 610 | kullanıcı girdisi | sql.Append("UPDATE Erp_BudgetMainGroup SET BudgetGroupName = ").Append(BudgetSql.Literal(card.Name)); |
| Services/GroupExcelImportService.cs | 616 | oturum/kimlik | sql.Append(", IsDeleted = 0, DeletedAt = NULL, DeletedBy = NULL, UpdatedAt = GETDATE(), UpdatedBy = ").Append(userId.ToString(CultureInfo.InvariantCulture)); |
| Services/GroupExcelImportService.cs | 617 | oturum/kimlik | sql.Append(" WHERE RecId = ").Append(card.RecId.ToString(CultureInfo.InvariantCulture)); |
| Services/GroupExcelImportService.cs | 622 | oturum/kimlik | sql.Append("INSERT INTO Erp_BudgetMainGroup (CompanyId, WorkplaceId, BudgetType, BudgetGroupCode, BudgetGroupName, Explanation, CDType, InUse, IncomeOrderNo, Ex... |
| Services/IncomeAccountTrialEngine.cs | 179 | sabit parça | FROM " + BudgetSql.ActualLines("C", "Y") + @" gli |
| Services/IncomeAccountTrialEngine.cs | 185 | ayar/kod | WHERE LTRIM(RTRIM(a.AccountCode)) >= N'" + scope.FromCode + @"' |
| Services/IncomeAccountYearCompareEngine.cs | 208 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gli |
| Services/IncomeAccountYearCompareEngine.cs | 212 | sabit | AND gli.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND gli.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/IncomeAccountYearCompareEngine.cs | 215 | sabit parça | SELECT 1 FROM " + BudgetSql.ApprovedActual + @" rx |
| Services/IncomeBreakdownService.cs | 161 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gi |
| Services/IncomeBudgetCatalog.cs | 157 | sabit | sb.AppendLine("INSERT INTO @Lines VALUES (@" + code + "," + amounts + ");"); |
| Services/IncomeBudgetCatalog.cs | 191 | oturum/kimlik | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/IncomeExcelImportService.cs | 325 | oturum/kimlik | AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/IncomeStatementEngine.cs | 312 | sabit parça | FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli |
| Services/IncomeStatementEngine.cs | 325 | sabit parça | FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli |
| Services/IncomeStatementEngine.cs | 356 | sabit parça | FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli |
| Services/IncomeStatementEngine.cs | 424 | sabit | string parameters = string.Join(", ", ids.Select((id, index) => "@T" + index.ToString(CultureInfo.InvariantCulture))); |
| Services/IncomeStatementEngine.cs | 429 | oturum/kimlik | "SELECT CONVERT(nvarchar(40), RecId) RecId, ISNULL(CodeValue, N'') Kod FROM Meta_DataFieldValue WITH (NOLOCK) WHERE RecId IN (" + parameters + ")", |
| Services/InvoiceTonnageEngine.cs | 101 | sabit | FROM " + BudgetSql.InvoiceActual + @" INV |
| Services/InvoiceTonnageEngine.cs | 103 | sabit | CROSS APPLY (SELECT " + beyan + @" AS Beyan) K |
| Services/InvoiceTonnageEngine.cs | 175 | sabit | page.Lines.Add(YearLine(page.Lines.Count + 1, "", "Genel Toplam", true, kept.SelectMany(row => row).ToList())); |
| Services/InvoiceTonnageEngine.cs | 176 | sabit | page.Note = Range(from, to) + " · " + kept.Count.ToString(CultureInfo.InvariantCulture) + " cari"; |
| Services/InvoiceTonnageEngine.cs | 224 | sabit | page.Note = (seasonal ? "Dönemsel · " : "Aylık · ") + Range(from, to) + " · " + kept.Count.ToString(CultureInfo.InvariantCulture) + " cari"; |
| Services/InvoiceTonnageEngine.cs | 379 | sabit | return from.ToString("dd.MM.yyyy", Tr) + " – " + to.ToString("dd.MM.yyyy", Tr); |
| Services/LaundryGroupEngine.cs | 769 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gli |
| Services/LaundryGroupEngine.cs | 864 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gli |
| Services/LaundryGroupEngine.cs | 969 | sabit | return "NOT (" + string.Join(" OR ", accounts.Select(code => "LTRIM(a.AccountCode) LIKE N'" + code + "%'")) + ")"; |
| Services/MainGroupRevenueEngine.cs | 162 | sabit | accounts += WriteGroups(rows, groups.Where(group => IsGl(group.Code)), incomeBudget, incomeActual, mode, detail); |
| Services/MainGroupRevenueEngine.cs | 164 | sabit | accounts += WriteGroups(rows, groups.Where(group => !IsGl(group.Code) && !IsGd(group.Code)), null, null, mode, detail); |
| Services/MainGroupRevenueEngine.cs | 165 | sabit | accounts += WriteGroups(rows, groups.Where(group => IsGd(group.Code)), expenseBudget, expenseActual, mode, detail, true); |
| Services/MainGroupRevenueEngine.cs | 503 | sabit | AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/MainGroupRevenueEngine.cs | 729 | sabit | AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/MainGroupRevenueEngine.cs | 747 | sabit | AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/MainGroupRevenueEngine.cs | 794 | sabit parça | FROM " + BudgetSql.TonnageActual + @" i |
| Services/MonthlyIncomeStatementEngine.cs | 632 | sabit parça | FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli |
| Services/MonthlyIncomeStatementEngine.cs | 686 | sabit parça | FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli |
| Services/MonthlyIncomeStatementEngine.cs | 756 | oturum/kimlik | "C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1), "From", from, "To", to); |
| Services/MonthlyIncomeStatementEngine.cs | 760 | sabit parça | FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli |
| Services/MonthlyIncomeStatementEngine.cs | 829 | sabit | FROM " + BudgetSql.InvoiceActual + @" INV |
| Services/MonthlyIncomeStatementEngine.cs | 831 | sabit | CROSS APPLY (SELECT " + beyan + @" AS Beyan) K |
| Services/MonthlyIncomeStatementEngine.cs | 893 | sabit | FROM " + BudgetSql.ForexRates + @" r |
| Services/PeriodCloseStore.cs | 119 | sabit | SELECT @Ver = ISNULL(MAX(VersionNo), 0) + 1 |
| Services/PeriodCloseStore.cs | 183 | sabit | SELECT " + ReceiptKey("i") + @" AS MatchKey, |
| Services/PeriodCloseStore.cs | 206 | sabit | SELECT " + ReceiptKey("i") + @" AS MatchKey, |
| Services/PeriodCloseStore.cs | 241 | sabit | WHERE (" + FoldSql("l.GroupCode") + @" = @Group OR " + FoldSql("r.GroupCode") + @" = @Group) |
| Services/PeriodCloseStore.cs | 276 | sabit | + " AND " + code + " NOT LIKE N'" + BudgetManagementConsts.CanteenProjectCode.Replace("'", "''") + "%'))"; |
| Services/PeriodCloseStore.cs | 308 | sabit | SELECT " + KeySql("i") + @" AS MatchKey, |
| Services/PeriodCloseStore.cs | 322 | sabit | SELECT " + KeySql("i") + @" AS MatchKey, |
| Services/PeriodCloseStore.cs | 413 | sabit | WHERE " + filter + @" AND ISNULL(i.IsDeleted, 0) = 0 |
| Services/PersonnelBudgetCompareService.cs | 120 | sabit | AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @" |
| Services/PersonnelBudgetEntryService.cs | 30 | sabit | SELECT " + key + @" AS LineId, MONTH(b.StartDate) AS Mon, MAX(ISNULL(i.Pax, 0)) AS Pax |
| Services/PersonnelBudgetEntryService.cs | 34 | sabit | AND b.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND b.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/PlaceActualExcel.cs | 63 | sabit | sheet.Range(3, 1, 4, month + 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#0F2744"); |
| Services/PlaceActualService.cs | 367 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gli |
| Services/PriorActualService.cs | 150 | sabit parça | SELECT gi.AccountId, " + dims + @", MONTH(gi.ReceiptDate) AS Month, |
| Services/PriorActualService.cs | 152 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gi |
| Services/PriorActualService.cs | 156 | oturum/kimlik | AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetActualService.ReceiptFilter + blocked + @" |
| Services/PriorActualService.cs | 187 | sabit parça | FROM " + BudgetSql.TonnageActual + @" i |
| Services/PriorActualService.cs | 219 | sabit | FROM " + BudgetSql.ForexRates + @" r |
| Services/PriorActualService.cs | 221 | oturum/kimlik | WHERE r.RateDate >= DATEFROMPARTS(@Year, 1, 1) AND r.RateDate < DATEFROMPARTS(@Year + 1, 1, 1) AND ISNULL(r.Price, 0) <> 0 |
| Services/PriorActualService.cs | 286 | sabit | SELECT MONTH(i.StartDate) AS Month, ISNULL(a.AccountCode, N'') AS Code, ISNULL(a.AccountName, N'') AS Name, " + detail + @" AS Detail, |
| Services/PriorActualService.cs | 291 | oturum/kimlik | WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + BudgetManagementConsts.ActualBudgetType + @" |
| Services/PriorActualService.cs | 293 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter; |
| Services/PriorActualService.cs | 305 | oturum/kimlik | WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + BudgetManagementConsts.SalesActualBudgetType + @" |
| Services/PriorActualService.cs | 306 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter; |
| Services/PriorActualService.cs | 317 | oturum/kimlik | WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + BudgetManagementConsts.ForexActualBudgetType + @" |
| Services/PriorActualService.cs | 318 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter; |
| Services/PriorYearActualEngine.cs | 335 | sabit | current.Rows.Insert(at + 1, extra); |
| Services/RevenueBudgetActualEngine.cs | 494 | sabit parça | FROM " + BudgetSql.ApprovedActual + @" gli |
| Services/RevenueBudgetActualEngine.cs | 562 | sabit | AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetActualEngine.cs | 575 | sabit | AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetActualEngine.cs | 606 | sabit | FROM " + BudgetSql.InvoiceActual + @" INV |
| Services/RevenueBudgetActualEngine.cs | 608 | sabit | CROSS APPLY (SELECT " + beyan + @" AS Beyan) K |
| Services/RevenueBudgetActualEngine.cs | 617 | sabit | AND INV.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetActualEngine.cs | 675 | sabit | FROM " + BudgetSql.ForexRates + @" r |
| Services/RevenueBudgetActualEngine.cs | 679 | sabit | AND r.RateDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetCompareEngine.cs | 159 | sabit | AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetCompareEngine.cs | 184 | sabit | AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetCompareEngine.cs | 197 | sabit | AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetCompareEngine.cs | 228 | sabit | FROM " + BudgetSql.InvoiceActual + @" INV |
| Services/RevenueBudgetCompareEngine.cs | 230 | sabit | CROSS APPLY (SELECT " + beyan + @" AS Beyan) K |
| Services/RevenueBudgetCompareEngine.cs | 239 | sabit | AND INV.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetCompareEngine.cs | 256 | sabit parça | FROM " + BudgetSql.ActualLines("C", "Y") + @" gli |
| Services/RevenueBudgetCompareEngine.cs | 261 | sabit | AND gli.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/RevenueBudgetCompareEngine.cs | 271 | sabit parça | FROM " + BudgetSql.ActualLines("C", "Y") + @" rx |
| Services/SalesBudgetCopyService.cs | 33 | kolon-tablo adı | WHERE c.TABLE_NAME = @Table AND COLUMNPROPERTY(OBJECT_ID(c.TABLE_SCHEMA + '.' + c.TABLE_NAME), c.COLUMN_NAME, 'IsIdentity') = 0 |
| Services/SalesBudgetCopyService.cs | 75 | sabit | INSERT INTO Erp_Budget (" + string.Join(", ", header.Select(c => "[" + c + "]")) + @", BudgetNo, IsApproved, IsLocked, IsClosed, InsertedAt, InsertedBy) |
| Services/SalesBudgetCopyService.cs | 76 | oturum/kimlik | SELECT " + string.Join(", ", header.Select(c => "s.[" + c + "]")) + @", @BudgetNo, 0, 0, 0, GETDATE(), @UserId |
| Services/SalesBudgetCopyService.cs | 80 | sabit | INSERT INTO Erp_BudgetItem (" + string.Join(", ", item.Select(c => "[" + c + "]")) + @", BudgetId, IsApproved, InsertedAt, InsertedBy) |
| Services/SalesBudgetCopyService.cs | 81 | oturum/kimlik | SELECT " + string.Join(", ", item.Select(c => "i.[" + c + "]")) + @", @NewId, 0, GETDATE(), @UserId |
| Services/SalesCategoryEngine.cs | 38 | sabit | SELECT " + codeSql + @" Code, |
| Services/SalesCategoryEngine.cs | 44 | sabit | " + AccountReportStatus.SelectSql("c") + @", |
| Services/SalesCategoryEngine.cs | 52 | oturum/kimlik | WHERE a.CompanyId = @C AND a.FiscalYear = @Y AND i.ItemType = " + BudgetManagementConsts.ActualItemSalesCategory + @" |
| Services/SalesCategoryEngine.cs | 118 | kolon-tablo adı | object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'" + table.Replace("'", "") + "', N'" + column.Replace("'", "") + "')"); |
| Services/SalesExcelImportService.cs | 206 | sabit | if (Pick(row, accounts.Where(a => a.Norm.StartsWith(excelName + " ", StringComparison.Ordinal)).ToList())) |
| Services/SalesExcelImportService.cs | 213 | sabit | Pick(row, accounts.Where(a => a.Norm == head // a.Norm.StartsWith(head + " ", StringComparison.Ordinal)).ToList()); |
| Services/SalesExcelImportService.cs | 228 | sabit | row.CurrentAccountName = string.Join(" · ", hits.Select(a => a.Code + " " + a.Name)); |
| Services/SalesExcelImportService.cs | 245 | oturum/kimlik | SELECT s.RecId, ISNULL(s.ServiceCode, N'') + N' - ' + ISNULL(s.ServiceName, N'') AS Display, ISNULL(u.RecId, 0) AS UnitId |
| Services/SalesExcelImportService.cs | 345 | sabit | sb.AppendLine("INSERT INTO @H VALUES " + string.Join(",", chunk) + ";"); |
| Services/SalesExcelImportService.cs | 348 | sabit | sb.AppendLine("INSERT INTO @L VALUES " + string.Join(",", chunk) + ";"); |
| Services/SalesTonnageEngine.cs | 324 | sabit | " + AccountReportStatus.SelectSql("ca") + @", |
| Services/SalesTonnageEngine.cs | 335 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/SalesTonnageEngine.cs | 349 | sabit | " + AccountReportStatus.SelectSql("c") + @", |
| Services/SalesTonnageEngine.cs | 353 | sabit parça | FROM " + BudgetSql.TonnageActual + @" i |
| Services/StaffCheckInService.cs | 36 | kolon-tablo adı | string days = string.Join(", ", Enumerable.Range(1, 31).Select(d => "ISNULL(" + DayColumn(d) + ", 0) AS " + DayColumn(d))); |
| Services/StaffCheckInService.cs | 38 | sabit | SELECT DepartmentId, " + days + @" |
| Services/StaffCheckInService.cs | 52 | kolon-tablo adı | sb.AppendLine("DECLARE @Rows TABLE (DepartmentId INT, " + string.Join(", ", Enumerable.Range(1, 31).Select(d => DayColumn(d) + " INT")) + ");"); |
| Services/StaffCheckInService.cs | 54 | sabit | sb.AppendLine("INSERT INTO @Rows VALUES (" + item.Key + ", " + string.Join(", ", Enumerable.Range(0, 31).Select(i => Math.Max(0, i < item.Value.Length ? item.Va... |
| Services/StaffCheckInService.cs | 56 | kolon-tablo adı | UPDATE s SET " + string.Join(", ", Enumerable.Range(1, 31).Select(d => DayColumn(d) + " = r." + DayColumn(d))) + @", |
| Services/StaffCheckInService.cs | 62 | kolon-tablo adı | INSERT INTO Erp_DailyStaffCheckIn (CompanyId, DepartmentId, FiscalYear, FiscalMonth, " + dayColumns + @", IsDeleted, InsertedAt, InsertedBy) |
| Services/StaffCheckInService.cs | 63 | kolon-tablo adı | SELECT @CompanyId, r.DepartmentId, @Year, @Month, " + string.Join(", ", Enumerable.Range(1, 31).Select(d => "r." + DayColumn(d))) + @", 0, GETDATE(), @UserId |
| Services/StaffCheckInService.cs | 65 | kolon-tablo adı | WHERE (" + string.Join(" + ", Enumerable.Range(1, 31).Select(d => "r." + DayColumn(d))) + @") > 0 |
| Services/StaffCheckInService.cs | 80 | sabit | sb.AppendLine("INSERT INTO @Rows VALUES (" + item.Key + ", " + Math.Max(0, item.Value) + ");"); |
| Services/StaffCheckInService.cs | 82 | kolon-tablo adı | UPDATE s SET " + column + @" = r.Pax, IsDeleted = 0, UpdatedAt = GETDATE(), UpdatedBy = @UserId |
| Services/StaffCheckInService.cs | 87 | kolon-tablo adı | INSERT INTO Erp_DailyStaffCheckIn (CompanyId, DepartmentId, FiscalYear, FiscalMonth, " + column + @", IsDeleted, InsertedAt, InsertedBy) |
| Services/StaffCheckInService.cs | 209 | sabit | WHERE i.BudgetActualId = @Id AND i.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @" |
| Services/UsedReportSeed.cs | 209 | kullanıcı girdisi | AND (s.Formula IN (" + SqlList(DeadFinance) + @") OR s.Formula LIKE N'%GD06%' OR s.Formula LIKE N'%GÇ40%' OR s.Formula LIKE N'%GC40%')) |
| Services/UsedReportSeed.cs | 211 | kullanıcı girdisi | AND (s.Formula IN (" + SqlList(DeadExchange) + @") OR s.Formula LIKE N'%GD04%' OR s.Formula LIKE N'%GÇ41%' OR s.Formula LIKE N'%GC41%')) |
| Services/UsedReportSeed.cs | 280 | oturum/kimlik | sb.Append("WHERE r.CompanyId=@CompanyId AND r.ReportCode=N'").Append(BudgetCode).AppendLine("'"); |
| Services/UsedReportSeed.cs | 343 | oturum/kimlik | sb.Append("UPDATE Erp_BudgetReportLine SET UpdatedAt=@Now, UpdatedBy=@UserId"); |
| Services/UsedReportSeed.cs | 345 | sabit | sb.Append(", IsDeleted=0, DeletedAt=NULL, DeletedBy=NULL"); |
| Services/UsedReportSeed.cs | 350 | oturum/kimlik | sb.Append(" WHERE RecId=").Append(BudgetDb.Int(row["RecId"])).Append(" AND CompanyId=@CompanyId").AppendLine(";"); |
| Services/UsedReportSeed.cs | 673 | oturum/kimlik | sb.AppendLine("DELETE m FROM Erp_BudgetReportSourceMember m INNER JOIN Erp_BudgetReportSource s ON s.RecId=m.SourceId INNER JOIN Erp_BudgetReportLine l ON l.Rec... |
| Services/UsedReportSeed.cs | 674 | oturum/kimlik | sb.AppendLine("DELETE s FROM Erp_BudgetReportSource s INNER JOIN Erp_BudgetReportLine l ON l.RecId=s.LineId WHERE l.ReportId=" + reportId + " AND l.CompanyId=@C... |
| Services/UsedReportSeed.cs | 675 | oturum/kimlik | sb.AppendLine("DELETE FROM Erp_BudgetReportLine WHERE ReportId=" + reportId + " AND CompanyId=@CompanyId;"); |
| Services/UsedReportSeed.cs | 676 | oturum/kimlik | sb.AppendLine("DELETE FROM Erp_BudgetReport WHERE RecId=" + reportId + " AND CompanyId=@CompanyId;"); |
| Services/UsedReportSeed.cs | 699 | kullanıcı girdisi | SET Formula = N'" + finance + @"', UpdatedAt = GETDATE(), UpdatedBy = @UserId |
| Services/UsedReportSeed.cs | 704 | kullanıcı girdisi | AND (s.Formula IN (" + financeList + @") OR s.Formula LIKE N'%GD06%' OR s.Formula LIKE N'%GÇ40%' OR s.Formula LIKE N'%GC40%'); |
| Services/UsedReportSeed.cs | 706 | kullanıcı girdisi | SET Formula = N'" + exchange + @"', UpdatedAt = GETDATE(), UpdatedBy = @UserId |
| Services/UsedReportSeed.cs | 711 | kullanıcı girdisi | AND (s.Formula IN (" + exchangeList + @") OR s.Formula LIKE N'%GD04%' OR s.Formula LIKE N'%GÇ41%' OR s.Formula LIKE N'%GC41%'); |
| Services/WashKgExcelChart.cs | 43 | sabit | int fromRow = headerRow + seriesCount; |
| Services/WashKgExcelChart.cs | 44 | sabit | int toRow = fromRow + 18; |
| Services/WashKgExcelChart.cs | 120 | sabit | chart.Append(new C.AutoTitleDeleted { Val = false }); |
| Services/WashKgExcelChart.cs | 213 | sabit | axis.Append(new C.Delete { Val = false }); |
| Services/WashKgExcelChart.cs | 229 | sabit | axis.Append(new C.Delete { Val = false }); |
| Services/YearCompareService.cs | 393 | sabit | SELECT i.FiscalMonth AS Mon, ISNULL(c.CurrentAccountCode, N'') AS Code, MAX(ISNULL(c.CurrentAccountName, N'')) AS Name, " + detail + @" AS Detail, |
| Services/YearCompareService.cs | 395 | sabit parça | FROM " + BudgetSql.TonnageActual + @" i |
| Services/YearCompareService.cs | 401 | sabit | SELECT MONTH(i.StartDate) AS Mon, ISNULL(c.CurrentAccountCode, N'') AS Code, ISNULL(c.CurrentAccountName, N'') AS Name, " + detail + @" AS Detail, |
| Services/YearCompareService.cs | 407 | oturum/kimlik | WHERE b.CompanyId = @C AND b.BudgetType = " + BudgetManagementConsts.SalesBudgetType + @" |
| Services/YearCompareService.cs | 409 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @" |
| Services/YearCompareService.cs | 555 | sabit parça | SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), " + personnelDims + @", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8)) |
| Services/YearCompareService.cs | 559 | oturum/kimlik | WHERE b.CompanyId = @C AND b.BudgetType = " + BudgetManagementConsts.PersonnelBudgetType + @" |
| Services/YearCompareService.cs | 561 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSql("a... |
| Services/YearCompareService.cs | 565 | sabit parça | SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), " + dims + @", MONTH(i.StartDate), CAST(0 AS DECIMAL(28,8)), ISNULL(i.Amount, 0) |
| Services/YearCompareService.cs | 569 | oturum/kimlik | WHERE b.CompanyId = @C AND b.BudgetType = " + BudgetManagementConsts.ActualBudgetType + @" |
| Services/YearCompareService.cs | 571 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + accountFilter; |
| Services/YearCompareService.cs | 574 | sabit parça | SELECT " + account + ", " + dims + @", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8)) |
| Services/YearCompareService.cs | 578 | oturum/kimlik | WHERE b.CompanyId = @C AND b.BudgetType = " + BudgetManagementConsts.GLAccountBudgetType + @" |
| Services/YearCompareService.cs | 579 | sabit | AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1) |
| Services/YearCompareService.cs | 584 | sabit | SELECT " + code + " AS Code, " + name + " AS Name, " + detail + " AS Detail, " + splitSelect + @" s.Mon AS Mon, |
| Services/YearCompareService.cs | 600 | sabit parça | FROM " + BudgetSql.ActualLines("C", "Y") + @" gi |
| Services/YearCompareService.cs | 610 | sabit | AND gi.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)" |
| Services/Cover/CoverTemplateEngine.cs | 256 | sabit | template.Insert(insertAt++, def); |
| Services/Cover/CoverTemplateEngine.cs | 491 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @" |
| Services/Cover/CoverTemplateEngine.cs | 537 | oturum/kimlik | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/Workbook/BudgetLineSource.cs | 75 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + accountFilter + (income ? st... |
| Services/Workbook/BudgetLineSource.cs | 83 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLike... |
| Services/Workbook/ComparePage.cs | 177 | oturum/kimlik | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/Workbook/ComparePage.cs | 181 | sabit parça | FROM " + BudgetSql.TonnageActual + @" i |
| Services/Workbook/ComparePage.cs | 222 | sabit | AND ISNULL(ai.IsDeleted, 0) = 0 AND ai.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @" |
| Services/Workbook/ComparePage.cs | 225 | sabit parça | WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(i.AccountId, 0) > 0" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSq... |
| Services/Workbook/ComparePage.cs | 226 | oturum/kimlik | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/Workbook/MainGroupPage.cs | 91 | sabit parça | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @" |
| Services/Workbook/MainGroupPage.cs | 346 | oturum/kimlik | AND i.StartDate >= DATEFROMPARTS(@Year, " + month.ToString(CultureInfo.InvariantCulture) + @", 1) |
| Services/Workbook/MainGroupPage.cs | 347 | oturum/kimlik | AND i.StartDate < DATEADD(MONTH, 1, DATEFROMPARTS(@Year, " + month.ToString(CultureInfo.InvariantCulture) + @", 1)) |
| Services/Workbook/TonnagePage.cs | 67 | sabit parça | WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType" + BudgetWriter.ActiveBudgetFilter + @" |
| Services/Workbook/TonnagePage.cs | 69 | oturum/kimlik | AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) |
| Services/Workbook/TonnagePage.cs | 74 | sabit parça | FROM " + BudgetSql.TonnageActual + @" i |
| WorkList/BudgetAccountCardList.cs | 66 | oturum/kimlik | + " Erp_BudgetMainGroup g WITH (NOLOCK) ON a.BudgetGroupId = g.RecId AND ISNULL(g.IsDeleted, 0) = 0"; |
| WorkList/BudgetAccountCardList.cs | 97 | sabit | " + tagName + @" AS " + Quote(tagNameCaption) + balanceSelect + @" |
| WorkList/BudgetAccountCardList.cs | 100 | oturum/kimlik | WHERE a.CompanyId = " + companyId.ToString(CultureInfo.InvariantCulture) + @" |
| WorkList/BudgetAccountCardList.cs | 101 | sabit | AND ISNULL(a.IsDeleted, 0) = 0" + AccountWhere + @" |
| WorkList/BudgetAccountCardList.cs | 197 | oturum/kimlik | WHERE a.CompanyId = " + id + @" AND ISNULL(a.IsDeleted, 0) = 0 |
| WorkList/BudgetAccountCardList.cs | 200 | oturum/kimlik | WHERE p.CompanyId = " + id + @" AND ISNULL(p.IsDeleted, 0) = 0 |
| WorkList/BudgetDepartmentList.cs | 55 | oturum/kimlik | WHERE d.CompanyId = " + companyId.ToString(CultureInfo.InvariantCulture) + @" |
| WorkList/IncomeBudgetAccountList.cs | 24 | sabit | return " AND a.AccountCode LIKE N'" + prefix + "%'"; |
