# Büyük dosyaları bölme planı

Kapsam: `Services/BudgetReportEngine.cs` (2229 satır) ve `PresentationModels/BudgetManagementParameterPM.cs` (2924 satır).
Satır numaraları `BudgetManagementModule_1.zip` sürümüne göredir. Dosyalar değiştikçe kayar, bu yüzden bölme sırasında sembol adlarını esas alın.

## İlke

- Davranış değişmez. Yalnızca kod `partial class` dosyalarına taşınır. Genel API, erişim düzeyleri ve metot gövdeleri aynı kalır.
- `BudgetDetailEngine` için yaptığınız bölme (`.Cache.cs`, `.Grid.cs`, `.Lines.cs`...) örnek alınır: `BudgetReportEngine.<Alan>.cs`.
- `.csproj` SDK biçiminde olduğu için yeni `.cs` dosyaları otomatik derlemeye girer.
- Özel iç sınıflar (`PreparedFacts`, `ReportDef`, `FactBundle`...) partial dosyalar arasında görünür kalır.
- Her yeni dosyaya önce üstteki tam `using` bloğu kopyalanır, sonra IDE ile "kullanılmayanları kaldır" çalıştırılır.
- Satır sonu CRLF kalır (`.editorconfig`).

## 1. `BudgetReportEngine.cs`

Dosyada zaten üç `#region` var (Definition load 289–456, Facts 458–840, Evaluate 842–1912). Statik alanlar (67–68, 80–85) birbirine bağlı başlatılmıyor, yani partial dosyalara dağıtılması sıra sorunu çıkarmaz.

| Yeni dosya | İçerik (semboller) | Yaklaşık satır |
|---|---|---|
| `BudgetReportModels.cs` | `BudgetReportRunOptions`, `BudgetReportResultRow`, `BudgetReportRunResult` (12–64) ve `BudgetReportMemoryReport/Line/Source/Fact` (2167–sonu). Üst düzey, genel sınıflar. | ~120 |
| `BudgetReportEngine.cs` (çekirdek) | Sınıf bildirimi, `CreditChars`, `DebitChars`, `Run`, `Prepare`, `Fill`, `CopyActual`, `RowKey`, `BuildLoaded`, `ApplyShare` | ~160 |
| `BudgetReportEngine.Cache.cs` | `LiveGate`, `PreparedCache`, `LiveActualCache`, `LiveActualMark`, `CostGroupsByCompany`, `LiveEpoch`, `PreparedFacts`, `LiveKey`, `Forget`, `CachedLiveActual` | ~70 |
| `BudgetReportEngine.Definitions.cs` | Region "Definition load": `ReportDef`, `LineDef`, `SourceDef`, `MemberDef`, `LoadDefinitions` | ~170 |
| `BudgetReportEngine.Facts.cs` | `FactRow`, `FactBundle`, `LoadFacts` (458–664) | ~205 |
| `BudgetReportEngine.LiveActual.cs` | `LoadLiveActual`, `LoadLiveSales`, `LoadLiveLedger`, `LoadLiveForex`, `ResolveAccountSide` (665–840) | ~175 |
| `BudgetReportEngine.Evaluate.cs` | `EvaluateReport`, `ClosesSources`, `SumSources`, `DefinedGroupCode`, `AddGroupCode`, `AddFormulaGroups`, `AddGroupToken`, `IsGroupChar`, `AddCode`, `CostGroup`, `CostGroups`, `NewRow`, `ApplyYear` (844–1138) | ~300 |
| `BudgetReportEngine.Expand.cs` | `ExpandFact`, `SameMode`, `ExpenseOpens`, `ResolveExpand`, `SelectPool`, `MemberFilter` (1326–1415), `ExpandReportLine`, `NumberRows` (1139–1531) | ~395 |
| `BudgetReportEngine.Sheets.cs` | `BuildGelirGiderSheet`, `AddAccountKey`, `SixGroupKey`, `SourceSheet`, `LineSheet` (1532–1719) | ~190 |
| `BudgetReportEngine.Formulas.cs` | `EvalFormula`, `UnknownFormulaCode`, `ToCoverValues`, `SectionMonth`, `RoleMonth`, `YearOf` (1720–1913) | ~195 |
| `BudgetReportEngine.Grid.cs` | `ToGridTable`, `RowTone`, `ToneOf`, `ShowsOnGrid` (1914–2015). Genel API: `YearCompareService`, `BudgetReportOptionGrid`, `BudgetReportScreenAcceptance` ve `MonthlyBudgetActualEngine` kullanıyor. | ~100 |
| `BudgetReportEngine.Memory.cs` | `RunMemory` (2016–2166) | ~150 |

Not: `Expand.cs` ~395 satırla en büyüğü. İsterseniz `MemberFilter` ve `SelectPool` ayrı bir `.Pool.cs` dosyasına alınabilir. İlk turda gerekmez.

Bölme sırasında kaldırılacak: üç `#region`/`#endregion` çifti (içerikleri dosya adlarına dağıldığı için).

## 2. `BudgetManagementParameterPM.cs`

Sınıf `public class BudgetManagementParameterPM : PMDesktop` (partial değil). Modülde `RegisterPM` içinde `"BudgetManagementParameterPM"` adıyla kaydediliyor ve menüde `pmname` ile geçiyor. Tür adı ve ad alanı değişmeyeceği için kayıt bozulmaz.
XAML (`BudgetManagementParameterView.xaml`) yalnızca özellik adlarıyla bağlanıyor (`FormulaOperands`, `SelectedOperand` gibi). İç sınıflara tür yoluyla başvurmuyor. İç sınıflar PM'in içinde kalacak, dışarı alınmayacak.

| Yeni dosya | İçerik (semboller) | Yaklaşık satır |
|---|---|---|
| `BudgetManagementParameterPM.cs` (çekirdek) | Alanlar ve bağlı özellikler (33–178), yapıcı, `PickSectionColor`, `Init`, `LoadCommands`, `WatchParameterGrids`, `OnRevert/Default/Cancel/CloseCommand`, `FocusParameterTab` | ~330 |
| `...Parameters.cs` | `LoadParameters`, `LoadReceiptSeries`, `LoadSectionColors`, `OnParameterChanged`, `LoadActualTonnageUnits/Services`, `OnSaveParametersCommand`, `TrySaveParameters`, `ValidateFieldTypes`, `EditorTypeError`, `DigitsOnly`, `ExpensePrefixError`, `ColumnName`, `SaveReceiptSeries`, `SaveSectionColors`, `WriteFieldExplanations` | ~350 |
| `...YearRules.cs` | `EnsureYearRuleList`, `EnsurePersonnelEntryModeList`, `LockYearRules`, `LockYearRule`, `OnYearRuleGridLoaded`, `ApplyYearRuleLock`, `YearRuleOf` | ~110 |
| `...FormulaBuilder.cs` | `EnsureRowRefs`, `FillFormulaOperands`, `AddOperand`, `AppendSelectedOperand`, `AppendOperator`, `UndoFormula`, `ClearFormula`, `AppendFormulaPiece`, `FormulaIsLocked`, `CurrentFormulaRow`, `OnFormulaCurrentChanged`, `OnOperandDoubleClick`, `ShowFormulaDraft`, `PaintOperands`, `FormulaTokens`, `LockedOf`, `DropLastToken`, `TakeRowRefs`, `AddRowRef`, `OnFormulaChanged`, `WireFormulaBuilder` | ~290 |
| `...Formulas.cs` | `PreviewFormulas`, `LoadFormulas`, `LoadDefaultFormulas`, `ValidateFormulas`, `SaveFormulas`, `CatalogFormulas` + `_catalogFormulas`, `FormulaRank` + `_formulaRank`, `FormulaCodes`, `StatementCodes`, `CurrentFormulaRows` | ~400 |
| `...CoverFields.cs` | Izgara düzenleme (`OnCoverFieldGridLoaded` … `CostField`, `AllowCostCode`), `PreviewCoverFields`, `AddCoverColumn`, `CoverCompanyName`, `LoadCoverRows`, `WatchCoverFields`, `OnCoverFieldSourceChanged`, `RefreshCoverFieldLookups`, `BindCoverFieldColumns`, `FillEmptyGroups`, `DefaultCoverGroup`, `KeepCoverChoice`, `LoadCoverFields`, `ValidateCoverFields`, `CopyBudgetCoverFields`, `StoreCoverFields`, `CoverCodes`, `ValidateCoverRows`, `StoreCoverRows`, `ReplaceBudgetCoverParameter` | ~620 |
| `...CoverLookups.cs` | `CoverPick` (özel iç sınıf), `SetCoverFieldLookup`, `AddFormulaPicks`, `EnsureCoverFieldGroupList`, `NormalizeGroup`, `CoverChoiceTable`, `CoverChoiceInGroup`, `RestoreCoverChoices`, `TakeCoverPick`, `CoverHeaderRow`, `CoverListGroup`, `HeadingCode`, `TotalCode`, `CoverListOrder`, `CompareCoverPick`, `CoverGroupRank`, `NumberSuffix` (1716–2005) | ~290 |
| `...CoverTitles.cs` | `WireTitlePage`, `OnTitleNewRow`, `LoadCoverTitles`, `EnsureCoverPages`, `EnsureTitle`, `BindTitleViews`, `OnTitleColumnChanged`, `BindTotalTitles`, `FilterTitles`, `StoreCoverTitles`, `TitleCompanyId`, `TitleWorkplaceId`, `CoverTitleId`, `CoverTitleText`, `CoverTitleCodes` | ~210 |
| `...CostCenterCards.cs` | `OfferReportCard`, `EmptyCostCenters`, `BareCode`, `ApplyCostCenterReportCards`, `ApplyCostCenterReportCardsCore` | ~150 |
| `...Helpers.cs` | `StatementLine`, `CurrentRows`, `Cell`, `Flag`, `MirrorStep`, `MirrorKind`, `Fold`, `IsSystemCode` | ~90 |
| `...Rows.cs` | Iç sınıflar: `ReceiptSeriesRow`, `SectionColorRow`, `FormulaOperand`, `SectionColorPickCommand`, `FormOwner` (2735–2924). Hepsi `partial class BudgetManagementParameterPM` içinde iç sınıf olarak kalır. | ~190 |

Bölmeden önce: kapak alanları (`CoverFields`) çok bağlı olduğu için `...CoverFields.cs` ~620 satır çıkıyor. İkinci turda bu dosya ızgara düzenleme ve saklama olarak ikiye ayrılabilir. Ayrıca kapak formülleri sürekli geliştirildiği için (0097–0104 kayıtları) yarım kalmış bir Cursor oturumu varken bölmeyin.

## Doğrulama

1. Bölme öncesi temiz bir commit alın. Her dosya için ayrı commit tercih edin.
2. Derleme (Release) hatasız geçmeli. Yeni uyarı çıkmamalı.
3. Taşımanın yalnızca taşıma olduğunu görmek için: `git diff --color-moved=dimmed-zebra HEAD~1` (taşınan bloklar soluk, değişen satırlar renkli görünür).
4. Duman testi: Parametre ekranını açın; formül sekmesinde bir formül ekleyin; kapak alan listesini açın; kaydedin. Bütçe raporunu (`BudgetReportRunPM`) bir yıl için çalıştırın ve grid satır sayısını bölmeden önceki sürümle karşılaştırın.
5. `docs/changes` altında kayıt açın (rapor motoru ve parametre PM için ayrı iki kayıt).

## Sıra

1. `BudgetReportEngine.cs`. Region'lar hazır ve arayüz bağı az.
2. `BudgetManagementParameterPM.cs`. Daha çok iç içe geçmiş bağlanma var, ikinci sırada.

## Sonraki adaylar

Bölünenler: `WashKgChartPM`, `BudgetManagementModule.CardHooks`, `AssetBudgetEngine`, `MonthlyIncomeStatementEngine`, `CoverFieldPreview`, `BudgetWorkbookPM`. `YearComparePM` daha önce bölündü.

Hâlâ 1000+ satır: `LaundryGroupEngine.cs` (1035), `ExpenseBudgetReviewPM.cs` (1031), `BudgetAccountListPM.cs` (1013), `MainGroupRevenueEngine.cs` (1008).
