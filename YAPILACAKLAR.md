# BudgetManagementModule — Yapılacaklar

Kaynak: proje analizi (20.12.2026). Kayıt yeri: `E:\SENTEZ\ExtarnalModule\BudgetManagementModule\YAPILACAKLAR.md`

Öncelik: **P1** kısa vade, **P2** orta vade, **P3** uzun vade.

---

## 1. Otomatik test altyapısı (P1)

- [x] `BudgetManagementModule.Tests` adlı test projesi açıldı (xUnit, `net6.0-windows`; ana modül WPF olduğu için `net6.0` yetmez).
- [x] Saf hesaplama sınıflarına test yazıldı:
  - [x] `Services/Cover/CoverFormulaEngine.cs`
  - [x] `Services/BudgetReportFormulas.cs`
  - [x] `Services/DepreciationBudgetMath.cs`
  - [x] `Services/BudgetMonthWindow.cs`
- [x] Kabul maddeleri otomatik senaryoya çevrildi (`ANT-GRUP-Kabul-ve-Recep-Notu-2026-10-16.md`):
  - [x] 6800 ANT proje listelerinde yok.
  - [x] ANT-GRUP proje listesi YÖNETİM + HİZMET 740 + SATIŞ birleşimi.
  - [x] Kitap sekme sırası Kapak İcmal, Kapak, ANT-GRUP, YÖNETİM, HİZMET 740, SATIŞ.
- [ ] Live'a bağlı sınıfları (`BudgetDb`, `LiveCore`) arayüz arkasına alıp test edilebilir hale getir.

## 2. SQL birleştirme envanteri (P1)

- [x] Birleştirilen SQL listesi: `docs/Sql-Birlestirme-Envanteri.md`
- [x] Parçalar sınıflandı: sabit / kolon-tablo adı / oturum kimliği / ayar / kullanıcı girdisi.
- [x] Kullanıcı girdisi içeren Excel grup kartı yazımı parametreye alındı. Formül ve kapak alanı kaydı zaten parametreliydi.
- [x] `Parameters`, `CoverFields`, `Formulas` kontrol edildi.
- [x] Başlangıç dosyaları tarandı: raporlar şirket ve yılı metne ekliyor; bunlar Live rapor SQL'i, `BudgetDb` değil.

## 3. Büyük dosyaları bölme (P2)

Plan: `docs/BolmePlani.md`. Davranış değişmez, yalnızca `partial class` dosyalarına taşınır.

- [x] `BudgetReportEngine` bölmesi duruyor (Cache, Definitions, Facts, LiveActual, Evaluate, Expand, Sheets, Formulas, Grid, Models). `Memory.cs` yok.
- [x] `BudgetManagementParameterPM` bölmesi duruyor. `docs/history.txt` kaydı yok.
- [x] Sıradaki adaylar bölündü. Metot gövdeleri aynı kaldı. Release derleme geçti, 22 test geçti.
  - [x] `PresentationModels/WashKgChartPM.cs` → Export, Table, Draw, Data, Models
  - [x] `Commands/BudgetManagementModule.CardHooks.cs` → Sales, Side, Cards, Account, CostCenter, Group
  - [x] `Services/AssetBudgetEngine.cs` → Models, Pages, Load, Helpers
  - [x] `Services/MonthlyIncomeStatementEngine.cs` → Build, Read, Math
  - [x] `Services/CoverFieldPreview.cs` → Place, Formula, Load
  - [x] `PresentationModels/BudgetWorkbookPM.cs` → Models, Grid, Menu, Export
- [x] Kalan 1000+ satırlık dosyalar bölündü: `LaundryGroupEngine`, `ExpenseBudgetReviewPM`, `BudgetAccountListPM`, `MainGroupRevenueEngine`.
- [x] Bölmeden önce temiz commit alındı (`c4e3b3d`).
- [ ] Dosya başına ayrı commit yapılmadı.
- [ ] Doğrulama: Release derleme ve test geçti. Parametre ekranı ve bütçe raporu duman testi Live açıkken yapılacak.
- [ ] Kapak formülleri geliştirilirken yarım kalmış Cursor oturumu varken bölme yapma.

## 4. Hata günlüğü (P2)

- [x] `BudgetErrorLog` eklendi. `BudgetDb.Execute` hata kodunu `Logs\BudgetError.Log` dosyasına yazar.
- [ ] 175 `catch` bloğunun tamamı henüz bu yardımcıyı çağırmaz.
- [x] `BudgetDb.LastSqlError` artık `SqlError.Log` ayrıştırmaz; son Execute hata metnini döner.
- [x] Kullanıcı mesajına kısa hata kodu eklenir.

## 5. Statik önbellek politikası (P2)

- [x] Önbellekler listelendi: `docs/Onbellek-Politikasi.md`
- [x] Adı geçen önbellek anahtarları şirket ve yıl içerir.
- [x] Geçersiz kılma kuralları belgelendi.
- [x] Adı geçen veri önbelleklerinde kilit var. Kilitsiz kalanlar çizim sözlükleri olarak belgede duruyor.

## 6. Şema ve sürüm tutarlılığı (P2)

- [x] `BudgetManagementModuleDataSchema.xml` sürümü (`1.0.22`) ile handoff `1.0.8` / `1.0.9` farkı netleşti. Handoff numaraları eski; güncel damga `1.0.22`.
- [x] `BudgetManagementModuleDbUpdateScripts.xml` içinde `CreateScript` ve `Updates` Build `22` var. 22 sonrası alanlar bu blokta toplanır. Canlı `ReleaseNo`, DLL açılışında `22` olur.
- [x] Sürüm tablosu: `docs/Sema-Surum-Tablosu.md`
- [ ] Yeni bir ortamda sıfırdan kurulum ve yükseltme senaryosunu dene. Canlı OZGORKEY2026 üzerinde `ReleaseNo` ve `Amount` / `UnitPrice` okundu.

## 7. Ortam bağımsızlığı ve README (P3)

- [x] `README.md` yazıldı: modül, derleme, DLL kopyası, gereken derlemeler.
- [x] `.csproj` içindeki `..\..\Dlls\x64\` referans yolları README içinde belgelendi.
- [x] Live DLL hedefi `tools/live-dll-target.txt` dosyasından okunur.
- [x] Git hook yolu (`core.hooksPath`) kişiye özel; README içinde not düşüldü.

## 8. Depo hijyeni (P3)

- [x] Kök klasördeki rapor ve doküman dosyaları `docs/` altına taşındı.
- [x] `AmortismanDefteri.sql`, `AmortismanHesap.sql` dosyaları `docs/sql/` altına alındı.
- [x] `kayit.txt` `.gitignore` içine alındı.
- [x] `_tmp_*.ps1` ve `_findstr/` zaten `.gitignore`'da; yedek zip'lere dahil etme.
- [x] Zip yedeklerinde `.git/objects`, `bin`, `obj`, `.vs` klasörlerini hariç tutma notu README içine yazıldı.

## 9. Doğrulama gerektiren notlar

- [ ] Formül motoru ve fiili birleştirme mantığı satır satır gözden geçirilmedi; kod incelemesi planla.
- [ ] Mevcut dal: `cursor/budget-report-fiili-and-cache`. `main` ile birleştirme planı belirle.

---

## Önerilen sıra

1. Test projesi + kabul senaryoları (Bölüm 1) — testler yazıldı, Live arayüzü kaldı
2. SQL birleştirme envanteri (Bölüm 2) — envanter ve kullanıcı girdisi dönüşümü yapıldı
3. Hata günlüğü ve önbellek politikası (Bölüm 4, 5) — yardımcı ve belge yazıldı, tüm catch'ler bağlanmadı
4. Dosya bölme (Bölüm 3) — 1000+ satırlık dosyalar bölündü; Live duman testi kaldı
5. Sürüm tutarlılığı, README, depo düzeni (Bölüm 6, 7, 8) — tablo, README ve taşıma yapıldı; boş kurulum denemesi kaldı
