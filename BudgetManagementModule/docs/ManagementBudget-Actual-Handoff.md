# Handoff — Fiili hazır küme ve Gerçek Değerler

**Kaynak:** Sentez Live ERP, `E:\SENTEZ\ExtarnalModule\BudgetManagementModule`  
**Hedef:** diğer bütçe projesi (ManagementBudget). Bu ağacı ve `BudgetManagementModulez` / `BudgetManagementModule_Recep` ağaçlarını bu iş için düzenleme. Taşıma hedef projenin kendi ağacında yapılır.

**DLL:** `E:\SENTEZ\Erp\OZGORKEY\2026\BudgetManagementModule.dll`  
**Veritabanı:** OZGORKEY2026, program `3035`. Bu not yazıldığı gün şema `1.0.8`, Build `8` idi. Güncel damga `../../docs/Sema-Surum-Tablosu.md` içindedir: şema `1.0.22`, Build `22`. Canlı `ReleaseNo`, yeni DLL açılışında `22` olur.

Menüdeki Türkçe başlıklar Türkçe kalır. Güvenlik enum sayılarını kaydırma. `Erp_Budget` tip 1, 2, 10, 20, 21 ve 30 fişlerine bu kümeyi yazma.

---

## 1. Ne eklendi

Canlı fiili dört okumadır: satış kilogramı, gelir yevmiyesi, gider yevmiyesi, aylık ortalama kur. Kapak bunları her açılışta yeniden tarıyordu. Hazır küme bu dört okumanın ay ve boyut özetidir. Ham fiş kopyası değildir.

İki yeni tablo:

| Tablo | Şema Id | Anahtar | Başlık |
|-------|---------|---------|--------|
| `Erp_BudgetActual` | 3509 | `RecId` | Bütçe Fiili |
| `Erp_BudgetActualItem` | 3510 | `RecId` | satır |

Kaynak DDL: `BudgetManagementModule/Sql/Erp_BudgetActual.sql`  
Şema: `BudgetManagementModuleDataSchema.xml`. Bu nottaki `1.0.8` eski damgadır; güncel değer `../../docs/Sema-Surum-Tablosu.md` içindedir.
Güncelleme: `BudgetManagementModuleDbUpdateScripts.xml` Build `8`. `CreateScript` Build değeri de `8`.

Başlıkta şirket ve yıl için tek hazır küme durur. `IsApproved = 0` küme yazılıyor, `IsApproved = 1` hazır küme demektir. `ApprovedAt` / `ApprovedBy` yayın damgasıdır. Benzersiz süzülmüş indeks `Erp_BudgetActual_IX0`, `(CompanyId, FiscalYear)` üzerinde `IsApproved = 1 AND IsDeleted = 0` koşulundadır. Veri Sil eski kümeyi `IsDeleted = 1` yapar. Veri Al aynı işlem içinde o yılın başlığını ve satırlarını siler, sonra tarar. İşlem bitmeden aradaki okuma boş küme görmez. Silinen satır geri gelmez.

`ItemOrderNo` satır sırasıdır. Her yazım kendi `INSERT` içinde 1'den başlar; başlık içinde tekil anahtar değildir. Fiili okuması buna bağlı değildir.

Plan tipleri 1, 2 ve 10 canlı `Erp_BudgetItem` okuması olarak kalır. Tip 20, 21 ve 30 önceki yıl aktarımı ve elle fiili giriştir. Bu tablolar onların yerine geçmez.

Satır türü `ItemType`:

| Değer | Okuma | Tutar |
|-------|--------|--------|
| 1 | Fatura tonajı | `Quantity`. Hizmet `ServiceCardId`, cari `CurrentAccountId` |
| 2 | Gelir yevmiyesi | `Credit − Debit`. `CDType = 0`, `AccountId` |
| 3 | Gider yevmiyesi | `Debit − Credit`. `CDType = 1`, masraf yeri ve proje |
| 4 | Döviz kuru | `ForexRate`, `ForexId`. Döviz tutarı `ForexDebit` ve `ForexCredit` |
| 5 | İrsaliye tonajı | `Quantity`, `CategoryId`. Fiş tipi 125 |
| 6 | Sabit kıymet | Dönem amortismanı. `InventoryId`, `Amount` |
| 7 | Personel kişi | `Pax`. Proje ve ay |

`Pax` kişi sayısıdır, `UdtInt32`. Döviz kodu kolon değildir; kart `ForexId` ile okunur. `ItemId` tek karta bağlı değildir, tipi `UdtRecId`dir, yabancı anahtarı yoktur.

Kod ve ad kolonları tarama anının kart metnidir. `AccountGroupCode` gider satırında hesabın kendi bütçe grup kodudur. `BudgetGroupCode` satırın ana grubudur. `BudgetReportId` hizmet veya masraf yerinin bütçe rapor kartıdır.

---

## 2. Kimlik tipleri

Kolon tipi, kartın `RecId` tipidir. Fiş satırındaki takma ad (`UdtInt64`, `UdtInt32`) kullanılmaz. Ölçüm OZGORKEY2026 kataloğundandır.

| UDT | Kart |
|-----|------|
| `UdtRecId32` | Company, Workplace, GLAccount, CostCenter, Project, Department, Meta_Forex, BudgetMainGroup |
| `UdtRecId` | CurrentAccount, Service, Inventory, BudgetActual |
| `UdtInt32` | Category |

`InsertedBy` ve `ApprovedBy` `Erp_Budget` ile aynı, `UdtInt32` kalır. `Meta_User.RecId` `UdtRecId32` olsa da bu iki kolon kart anahtarına çekilmedi.

Başlık yabancı anahtarları: şirket, işyeri. Satır yabancı anahtarları: şirket, başlık, muhasebe hesabı, masraf yeri, proje, departman, cari, hizmet, malzeme, kategori, döviz, bütçe ana grup (`BudgetGroupId` ve `BudgetReportId`). `ItemId` için yabancı anahtar yok.

Süzülmüş indeks için `SET QUOTED_IDENTIFIER ON` gerekir. Betiğin başında durur.

---

## 3. Gerçek Değerler ekranı

Menü: **Bütçe Tanımları → Gerçek Değerler**. Salt okunur. Üst ızgara hazır kümeleri, alt ızgara seçilen kümenin satırlarını gösterir. Aktif şirketin `IsDeleted = 0` başlıkları gelir. Satır türü ekranda Satış, Gelir, Gider, Kur olarak okunur. Durum `Hazır` veya `Hazırlanıyor`.

Live’daki kayıt:

| Parça | Ad |
|-------|----|
| Menü | `ModuleMenu.xml`, `CmdGeneralOpen`, görünüm `ActualValuesViewW`, model `ActualValuesPM` |
| Görünüm | `Views/ActualValuesView.xaml` |
| Model | `PresentationModels/ActualValuesPM.cs` |
| Güvenlik | `BudgetManagementModuleSecurityItems.ActualValues = 59`, yalnız `Select` |
| Kayıt | `RegisterViews` içinde `AddView`, `RegisterPM` içinde `ActualValuesPM` |

Hedef projede `59` doluysa bir sonraki boş short kullanılır. Var olan güvenlik sayılarını kaydırma.

Kapak hâlâ canlı dört okumayı kullanır. Bu ekran tabloyu gösterir; motoru hazır kümeye bağlamaz. Yayın servisi henüz yoktur, tablo boş durabilir. Ekran boşsa “Yayınlanmış gerçek değer kaydı yok.” yazar.

---

## 4. Hedef projede yapılacaklar

1. `Erp_BudgetActual.sql` gövdesini hedef şemaya, kendi sürüm numarasının bir sonraki Build değeriyle ekle. Sürümü elle `Meta_DBVersion` satırına yazma.
2. Kimlik tiplerini hedef veritabanında kart `RecId` tiplerine göre doğrula. Bu listedeki tipler OZGORKEY2026 içindir.
3. Menüye **Gerçek Değerler** koy. Güvenlik sayısını hedef projenin kendi son boş değerinden ver.
4. Tip 20, 21 ve 30 fişlerini ve kapak formül bölümlerini (`Tonaj`, `Kur`, `Gelir`, `Gider`, `Sonuc`) bu taşımayla değiştirme.
5. Kapak motorunu hazır kümeye bağlama. O ayrı bir iştir ve yayın servisi yazılmadan yapılmaz.
