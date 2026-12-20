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

Plan: `BolmePlani.md`. Davranış değişmez, yalnızca `partial class` dosyalarına taşınır.

- [x] `BudgetReportEngine` bölmesi duruyor (Cache, Definitions, Facts, LiveActual, Evaluate, Expand, Sheets, Formulas, Grid, Models). `Memory.cs` yok.
- [x] `BudgetManagementParameterPM` bölmesi duruyor. `docs/history.txt` kaydı yok.
- [ ] Sıradaki adaylar (1000+ satır):
  - [ ] `PresentationModels/WashKgChartPM.cs` (1819)
  - [ ] `Commands/BudgetManagementModule.CardHooks.cs` (1577)
  - [ ] `Services/AssetBudgetEngine.cs` (1479)
  - [ ] `Services/MonthlyIncomeStatementEngine.cs` (1112)
  - [ ] `Services/CoverFieldPreview.cs` (1104)
  - [ ] `PresentationModels/BudgetWorkbookPM.cs` (1055)
- [ ] Her bölmeden önce temiz commit al; dosya başına ayrı commit yap.
- [ ] Doğrulama: Release derleme, `git diff --color-moved=dimmed-zebra`, parametre ekranı ve bütçe raporu duman testi.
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

- [ ] `BudgetManagementModuleDataSchema.xml` sürümü (`1.0.1`) ile handoff `1.0.8` / `1.0.9` farkını netleştir.
- [ ] `BudgetManagementModuleDbUpdateScripts.xml` içindeki Build numaralandırmasını kontrol et. Dosyada yalnız `Build 1` var.
- [ ] Şema sürümü, güncelleme Build'i ve `Meta_DBVersion` için tek bir sürüm tablosu oluştur.
- [ ] Yeni bir ortamda sıfırdan kurulum ve yükseltme senaryosunu dene.

## 7. Ortam bağımsızlığı ve README (P3)

- [ ] `README.md` yaz: modül nedir, nasıl derlenir, DLL nereye kopyalanır, hangi DLL'ler gerekir.
- [ ] `.csproj` içindeki `..\..\Dlls\x64\` referans yollarını belgele (veya bir `Directory.Build.props` ile tek noktaya al).
- [ ] `.cursor/rules/copy-live-dll.mdc` içindeki sabit hedef yolu (`E:\SENTEZ\Erp\OZGORKEY\2026\`) yapılandırılabilir yap.
- [ ] Git hook yolu (`core.hooksPath`) kişiye özel; ekip için not düş.

## 8. Depo hijyeni (P3)

- [ ] Kök klasördeki rapor ve doküman dosyalarını `docs/` altına taşı (`*.html`, `*.pdf`, `KarsilastirmaTablolari.docx`).
- [ ] `AmortismanDefteri.sql`, `AmortismanHesap.sql` dosyalarını `Sql/` veya `docs/sql/` altına al.
- [ ] `kayit.txt` her işlemde üzerine yazılan geçici dosya; `.gitignore`'a ekle veya `tools/` altına taşı.
- [ ] `_tmp_*.ps1` ve `_findstr/` zaten `.gitignore`'da; yedek zip'lere dahil etme.
- [ ] Zip yedeklerinde `.git/objects`, `bin`, `obj`, `.vs` klasörlerini hariç tut (zip 16 MB).

## 9. Doğrulama gerektiren notlar

- [ ] Formül motoru ve fiili birleştirme mantığı satır satır gözden geçirilmedi; kod incelemesi planla.
- [ ] Mevcut dal: `cursor/budget-report-fiili-and-cache`. `main` ile birleştirme planı belirle.

---

## Önerilen sıra

1. Test projesi + kabul senaryoları (Bölüm 1) — testler yazıldı, Live arayüzü kaldı
2. SQL birleştirme envanteri (Bölüm 2) — envanter ve kullanıcı girdisi dönüşümü yapıldı
3. Hata günlüğü ve önbellek politikası (Bölüm 4, 5) — yardımcı ve belge yazıldı, tüm catch'ler bağlanmadı
4. Dosya bölme (Bölüm 3) — kalan büyük dosyalar
5. Sürüm tutarlılığı, README, depo düzeni (Bölüm 6, 7, 8)
