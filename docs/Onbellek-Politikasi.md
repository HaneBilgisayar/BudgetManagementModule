# Önbellek politikası

Önbellekler istemci sürecinde durur. Anahtar şirket ve yılı taşır. Kullanıcı veya oturum kimliği yoktur; aynı Live sürecindeki ekranlar aynı kümeyi paylaşır.

Fiili damgası `ActualStamp.Refresh` ile en çok beş saniyede bir okunur. Damga değişince `ActualSnapshot.Forget` o şirket ve yılın kapısını düşürür.

## Önbellekler

| Önbellek | Anahtar | Kilit | Düşürme |
|---|---|---|---|
| `BudgetCoverService.CoverCache` | `şirket\|yıl\|B` veya `A` | `CoverGate` | `BudgetCoverService.Forget` |
| `BudgetReportEngine.PreparedCache` | `şirket\|yıl` | `LiveGate` | `BudgetReportEngine.Forget` |
| `BudgetReportEngine.LiveActualCache` | `şirket\|yıl` | `LiveGate` | `BudgetReportEngine.Forget` |
| `BudgetReportEngine.CostGroupsByCompany` | şirket | `LiveGate` | `BudgetReportEngine.Forget` |
| `MainGroupRevenueEngine.Cache` | `şirket\|yıl` | `CacheGate` | `MainGroupRevenueEngine.Forget` |
| `IncomeAccountTrialEngine.Cache` | `şirket\|yıl\|...` öneki | `CacheGate` | `IncomeAccountTrialEngine.Forget` |
| `MonthlyIncomeStatementEngine.Cache` | `şirket\|yıl` | `CacheGate` | `MonthlyIncomeStatementEngine.Forget` |
| `BudgetDetailCache` kitap ve çekirdek listeleri | şirket ve yıl alanları | `BookGate` | `BudgetDetailCache.Forget` |
| `BudgetReportFormulas.ByCompany` | şirket | `Gate` | `Load` üzerine yazar |
| `ActualStamp.SeenByKey` | `şirket\|yıl` | `Gate` | süreç ömrü |

`BudgetDetailEngine.Forget` sırasıyla detay, rapor motoru, ana grup gelir, aylık gelir tablosu ve kapak önbelleğini düşürür.

## Kilitsiz sözlükler

Veri önbelleği olmayan, süreç boyunca biriken çizim sözlükleri:

- `BudgetScreenGrid` fırça ve Excel tonu
- `WorkbookPalette`
- `GroupExcelImportService` iç eşlemeleri

Bunlar rapor tutarı tutmaz. Yazma aynı anda olursa kilit eklenir.

## Kural

1. Yeni statik sözlük şirket ve yıl olmadan fiili veya bütçe tutarı saklamaz.
2. Okuma ve yazma aynı kilitte olur.
3. Yenile, Veri Al ve Veri Sil ilgili `Forget` metodunu çağırır.
4. Kilit tutulurken SQL okunmaz; yükleme kilit dışında yapılır, sonra kilitlenip yazılır.
