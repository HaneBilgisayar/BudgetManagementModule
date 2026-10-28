# İş emirleri — Bütçe Raporu performansı ve fiili kolonları

Tarih: 28.10.2026  
Kime: Mustafa  
Konu: `BudgetManagementModule` — Bütçe Raporu  
Çalışma kopyası: `E:\SENTEZ\ExtarnalModule\BudgetManagementModule`

Bu iki emir 28.10.2026 tarihinde çalışma kopyasına yazıldı. `IE-BMM-2026-029` grafik içindir ve açılmaz. Numaralar `030` ve `031` dir.

| No | Konu | Yazma |
|---|---|---|
| 030 | Rapor fiş önbelleği, tohum kontrolü, üye eşlemesi | Tanım tablosu yalnız eksik kayıtta |
| 031 | Bütçe Raporu ay kolonları: Bütçe / Fiili | Yok. Fiili, duran tip 20, 21 ve 30 fişinden okunur |

Ortak kurallar:

- Yeni tablo ve yeni kolon yoktur.
- Duran rapor tanımı açılışta ezilmez.
- Genel, İcmal ve Kapak ekranlarının ay başlıkları `Ocak` … `Aralık` kalır. Fiili kolonları onlarda kapalıdır.
- Kod, Hesap ve Masraf kolonları varsayılanda kapalıdır. Kolon seçiciden açılır.

---

# İş emri — Rapor fiş önbelleği

İş emri no: IE-BMM-2026-030  
Tarih: 28.10.2026  
Kime: Mustafa  
Konu: Aynı yıl ve şirket için fiş kümesinin bellekte kalması

Bütçe raporunu çalıştırırken gösterim kutusu veritabanına gitmez. Yıl değişimi ve Yenile gider. Tanım ekranı, üç rapor yerindeyse tek sorguyla çıkar. Üye listesi kaynak başına bir kez kurulur.

## Kapsam

| Yapılacak | Duracak |
|---|---|
| `BudgetReportEngine.Prepare` şirket ve yıl anahtarı | Fiş tablosuna yazmak |
| `BudgetReportRunOptions.Reload` | Kapak şablonu ve ANT sayfaları |
| `UsedReportSeed.Ensure` hızlı çıkış | Eksik tanımın yazılma yolu |
| `MemberFilter` kaynak başına bir kez | Formül metinleri |

## Yapılacaklar

1. `BudgetReportEngine.Run` tanımı ve fiş kümesini `PreparedFacts` içinde tutar. Anahtar şirket ve yıldır.
2. `Reload` yanlışsa ve anahtar tutuyorsa `LoadDefinitions` ve `LoadFacts` çağrılmaz. `TableExists` de çağrılmaz.
3. Genel ekranda Hesap, Masraf yeri ve Grupla değişimi `Rebuild(false)` olur. Yıl değişimi ve Yenile `Rebuild(true)` olur.
4. Fiili istenmiş ve bütçe kümesi bellekteyse yalnız fiili kümesi okunur. İkisi de varsa ikinci tur açılmaz.
5. `UsedReportSeed.Ensure` önce `UsedReady` sorgusunu çalıştırır. Bütçe raporu, kapak, seviye 1 kaynak, GELİR ve MASRAF fact satırları duruyorsa ve ikinci bir `butceraporgelirgider` kaydı yoksa metot çıkar. Tablo yoksa eksik tablo mesajı döner. Bu yol tek turdur.
6. Üçlüden biri yoksa, kova satırı bozuksa veya fazla katalog kaydı varsa bugünkü yazma yolu durur.
7. `ExpandFact` ve `ExpandReportLine` üye kümesini `MemberFilter.Create` ile kaynak başına bir kez kurar. Fiş satırı bu kümeye bakar. Hesap rakamları fiş okunurken `AccountDigits` alanına yazılır.

## Ekran

Genel Gelir Gider Bütçe Raporu. Üç kutu başlıkta durur. Kutu değişince ızgara aynı fiş kümesinden yeniden kurulur. Yenile ve yıl kutusu fişi yeniden okur.

Tanımlamalar, Bütçe Rapor Tanımı. Listele, raporlar duruyorsa tanım yazmaz.

## Kabul

- Aynı yılda Hesap kutusu kapanıp açılınca satış, gelir, gider ve kur sorguları tekrar gitmez. Satır tutarı ilk açılıştaki tutarla aynıdır.
- Yıl değişince dört fiş sorgusu yeniden gider. Eski yılın kümesi yeni yılda kullanılmaz.
- Yenile, aynı yılda da sorguları yeniden gider.
- Tanım ekranı, üç rapor ve GELİR/MASRAF fact satırları dururken ikinci bir yazma yapmaz.
- GELIR satırı silinmiş şirkette Listele satırı geri açar. Bu yavaş yoldur.
- Masraf yeri üyesi olan satır, üye dışı masraf yerinin tutarını almaz. Ay toplamı üye süzgecinden önceki toplamla aynıdır.
- Yıl karşılaştırma ekranı iki yılı da okur. Önbellek ikinci yılın tutarını birinci yıla yazmaz.

## Kurulum

Yeni alan ve yeni tablo yoktur. Okunan yer `Erp_BudgetItem` ve `Erp_BudgetReport` ailesidir.

---

# İş emri — Bütçe Raporu fiili kolonları

İş emri no: IE-BMM-2026-031  
Tarih: 28.10.2026  
Kime: Mustafa  
Bağımlılık: IE-BMM-2026-030  
Konu: Ay kolonunun Bütçe ve Fiili çifti

Bütçe Raporu ekranı her ayı iki kolon açar. Başlık `Ocak Bütçe`, yanında `Ocak Fiili` olur. Aralık bitince `Toplam Bütçe` ve `Toplam Fiili` gelir. Oran kolonu bütçe yılına bağlı kalır.

Fiili, ayrı bir formül değildir. Aynı rapor tanımı tip 20, tip 21 ve tip 30 fişleriyle ikinci kez çalışır. Tip 20 gelir `CDType = 0`, gider `CDType = 1` ve hesap `7` ile okunur. Tip 21 miktarı satış havuzuna, tip 30 kuru kur havuzuna yazılır. Motorun gördüğü bütçe tipi değişmez: satış 1, muhasebe 2, kur 10.

## Kapsam

| Yapılacak | Duracak |
|---|---|
| `TahminiButcePM.IncludeActual` | Bütçe Kapak ekranı |
| `BudgetReportRunView` A1–A12 ve `ActualTotal` | Genel, İcmal, Kapak ay başlıkları |
| `CopyActual` satır anahtarı | Fiili fiş yazmak |
| Excel aktarımında aynı çift | Kod, Hesap, Masraf varsayılanı |

## Yapılacaklar

1. `BudgetReportResultRow` ay fiilisini `ActualMonths` ve yıl fiilisini `ActualYear` taşır.
2. `ToGridTable` bütçe ayını `M1`…`M12`, fiili ayı `A1`…`A12` yazar. Yıl kolonları `Total` ve `ActualTotal` olur.
3. `TahminiButcePM` fiiliyi ister. Diğer çalıştırma ekranları istemez.
4. `ArrangeMonthColumns` Bütçe Raporunda ay başlığını `Ay Bütçe` yapar ve fiili kolonunu açar. Diğer ekranlarda `A1`…`A12` ve `Toplam Fiili` kapalı kalır. Kolon seçicide dururlar.
5. Eşleme anahtarı satır kodu, hesap, masraf yeri ve kalemdir. Aynı anahtarın sırası korunur. Eşleşmeyen satırın fiilisi sıfırdır.
6. Kg ve yüzde satırı fiili fişle yeniden hesaplanır. Fiili yıl, ayların düz toplamı olmak zorunda değildir. Kur satırı sıfır olmayan ayların ortalamasıdır.
7. Excel, Bütçe Raporunda `Ocak Bütçe`, `Ocak Fiili` … `Toplam Bütçe`, `Toplam Fiili`, `Oran %` sırasını yazar. Diğer raporlar eski tek ay sırasını yazar.

## Ekran

Menü: 002 Gelir gider. Başlık: Bütçe Raporu. Görünüm: `BudgetReportRunView`. PM: `TahminiButcePM`.

Kolon sırası: Sıra, Kalem, Ocak Bütçe, Ocak Fiili, … Aralık Bütçe, Aralık Fiili, Toplam Bütçe, Toplam Fiili, Oran %. Kod, Hesap ve Masraf kapalıdır.

Kayıtlı ızgara düzeni eski ay sırasını tutuyorsa çiftler dağılır. Düzen sıfırlanır. Yenilemeden sonra çiftler yan yana durur.

## Kabul

- Bütçe Raporunda on iki ayın her biri iki kolondur. Başlıkta `Bütçe` ve `Fiili` yazılır.
- Tip 20 gider fişi olan masraf satırının fiili ayı, o fişin tutarıdır. Bütçe ayı tip 2 tutarıdır. İkisi birbirinin yerine yazılmaz.
- Tip 21 miktarı tonaj satırının fiili ayına girer. Tip 30 kuru, kur satırının fiili ayına girer.
- Fiili fiş yoksa fiili kolon sıfırdır. Bütçe kolonu durur.
- `GIDER_KG` fiili ayı, fiili giderin fiili tonaja bölümüdür.
- Genel Gelir Gider Bütçe Raporunda ay başlığı `Ocak` kalır. Fiili kolonu görünmez.
- Bütçe Kapak ekranı fiili kolon açmaz.
- Excel dosyasında Bütçe Raporunun ilk ay çifti `Ocak Bütçe` ve `Ocak Fiili` dir.
- Hesap kutusu bu ekranda kapalıdır. Fiili okuması kutu yüzünden tekrarlanmaz. Yenile tekrarlar.

## Kurulum

Yeni alan ve yeni tablo yoktur. Okunan fiili tipler 20, 21 ve 30 dur. Yazılan yer yoktur.
