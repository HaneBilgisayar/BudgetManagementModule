# İş emri — Fiili veri yükleme

**Hedef proje:** ManagementBudget  
**Kaynak:** Sentez Live ERP, `E:\SENTEZ\ExtarnalModule\BudgetManagementModule`  
**DLL:** `E:\SENTEZ\Erp\OZGORKEY\2026\BudgetManagementModule.dll`  
**Veritabanı:** OZGORKEY2026, program `3035`

Bu iş emri hedef projede uygulanır. `BudgetManagementModulez` ve `BudgetManagementModule_Recep` ağaçları çalışma ağacı değildir.

Menü ve ekran metinleri Türkçe kalır. Güvenlik enum sayıları kaydırılmaz. `ActualValues` Live’da `59` durur; hedefte bu numara doluysa bir sonraki boş short kullanılır. `Erp_Budget` tip 1, 2, 10, 20, 21 ve 30 fişlerine yazılmaz. Kapak motoru bu hazır kümeye bağlanmaz.

Bu not yazıldığı gün şema `1.0.9`, Build `9` idi. Güncel damga `../../docs/Sema-Surum-Tablosu.md` içindedir: şema `1.0.22`, Build `22`. Kaynaklar: `BudgetManagementModuleDataSchema.xml`, `BudgetManagementModuleDbUpdateScripts.xml`, `Sql/Erp_BudgetActual.sql`. `Amount` ve `UnitPrice` kolonları şemada ve kurulum betiğinde durur.

Önceki tonaj iş emri (`ManagementBudget-Tonnage-Load-Handoff.md`) bu dosya ile değişti.

---

## 1. Tablolar

| Tablo | Şema Id | Anahtar | İş |
|-------|---------|---------|----|
| `Erp_BudgetActual` | 3509 | `BudgetNo` | Şirket ve yıl için bir hazır küme |
| `Erp_BudgetActualItem` | 3510 | `ItemOrderNo` | Beş okumanın ay özeti |

Başlık numarası `LIVE-` + yıl, açıklama `Canlı fiili`, özel kod `Live`. `IsApproved = 0` yazılırken, `IsApproved = 1` hazır kümedir. Yazma bitince `ApprovedAt` ve `ApprovedBy` dolar.

Satır türü:

| ItemType | Sekme | Kaynak | Grup | Yazılan tutar |
|----------|--------|--------|------|----------------|
| 1 | Fatura | `Erp_Invoice` | cari + ay | `Quantity`, `Amount`, `UnitPrice` |
| 5 | İrsaliye | `Erp_InventoryReceipt` + satır | cari + ay + malzeme kategorisi | `Quantity`, `Amount`, `UnitPrice` |
| 2 | Gelir | onaylı yevmiye | hesap + ay | `Debit`, `Credit`, `CDType = 0` |
| 3 | Gider | onaylı yevmiye | hesap + masraf yeri + proje + ay | `Debit`, `Credit`, `CDType = 1` |
| 4 | Kur | `Meta_ForexRate` | döviz + ay | `ForexRate`, `ForexId` |

Tip 1, 2, 3 ve 4’ün anlamı kaydırılmaz. Tip 5 İrsaliye’dir.

Şema 1.0.9 ile `Erp_BudgetActualItem` tablosuna iki kolon eklendi. İkisi de `UdtAmount`, boş olabilir.

| Kolon | Anlam |
|-------|--------|
| `Amount` | Faturada `SubTotal`, irsaliyede `ItemTotal` toplamı |
| `UnitPrice` | `Amount / Quantity`. Miktar sıfırsa boş |

Gelir, gider ve kur satırlarında bu iki kolon boş kalır.

---

## 2. Yükleme sırası

Veri Al, seçilen şirket ve yıl için tek transaction içinde şunu yapar. Başka yıllar durur.

1. O yılın `Erp_BudgetActualItem` satırlarını `DELETE` ile sil. Önce satır, çünkü başlığa bağlıdır.
2. O yılın `Erp_BudgetActual` başlıklarını `DELETE` ile sil.
3. Yeni başlığı `IsApproved = 0` ile aç. `@Id = SCOPE_IDENTITY()`.
4. Fatura tonajını yaz.
5. İrsaliye tonajını yaz.
6. Gelir, gider ve kur satırlarını yaz.
7. Başlığı `IsApproved = 1` yap.

Bir adım düşerse silinen küme geri gelir. Veri Al yumuşak silme kullanmaz.

Veri Sil ayrıdır. Seçilen kümenin satırlarını ve başlığını `IsDeleted = 1` yapar. Tablolar düşürülmez.

Yükleme, parametrede Fiili Tonaj Hizmet Kodu ve Öndeğer Birim seçili değilse durur. `Erp_Invoice.UD_Kilo` veya `Erp_InventoryReceiptItem.UD_KG` yoksa da durur.

---

## 3. Parametre damgası

Tonaj satırının hizmeti faturadaki hizmet değildir. Parametre kartı her iki tonaj türüne de yazılır.

| PrmId | Alan | Kayıt |
|-------|------|--------|
| 12 | Fiili Tonaj Hizmet Kodu | `Erp_Parameter`, `PrmGroup = 3035`, değer hizmet kodu |
| 13 | Öndeğer Birim | Aynı grup, değer `Meta_UnitSetItem.RecId` |

Liste, şirkette silinmemiş ve özel kodu `Bütçe` veya `Budget` olan `Erp_Service` kartlarıdır. Birim listesi, seçilen hizmetin `Erp_ServiceUnitItemSize` satırlarıdır.

Satıra yazılanlar: `ServiceCardId`, `ServiceCode`, `ServiceName`, `BudgetReportId`, `BudgetGroupCode`, `BudgetGroupName`. `UnitId` birim kalemi değil, birim setinin `Meta_UnitSet.RecId` değeridir. Ekranda, bu set seçili birim kalemine uyuyorsa birim kodu görünür.

---

## 4. Fatura tonajı

Fiş tipi `138`, özel kod `Laundry`, onaylı, iptal ve silinmiş değil. Cari aynı şirkettedir. Kilogram fatura başlığındaki `UD_Kilo`, tutar `SubTotal` alanıdır.

```sql
SELECT inv.CurrentAccountId,
       MONTH(inv.ReceiptDate),
       SUM(ISNULL(inv.UD_Kilo, 0)) AS Quantity,
       SUM(ISNULL(inv.SubTotal, 0)) AS Amount,
       CAST(CAST(SUM(ISNULL(inv.SubTotal, 0)) AS float)
            / NULLIF(CAST(SUM(ISNULL(inv.UD_Kilo, 0)) AS float), 0) AS decimal(28,8)) AS UnitPrice
FROM Erp_Invoice inv
INNER JOIN Erp_CurrentAccount c ON c.RecId = inv.CurrentAccountId
WHERE inv.CompanyId = @CompanyId AND c.CompanyId = @CompanyId
  AND inv.ReceiptType = 138 AND inv.SpecialCode = N'Laundry'
  AND ISNULL(inv.IsApproved, 0) = 1
  AND ISNULL(inv.IsCancelled, 0) = 0 AND ISNULL(inv.IsDeleted, 0) = 0
  AND inv.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1)
  AND inv.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)
GROUP BY inv.CurrentAccountId, MONTH(inv.ReceiptDate);
```

Satır `ItemType = 1`. `CurrentAccountId` yazılır.

---

## 5. İrsaliye tonajı

Fiş tipi `125`, özel kod boş değil, onaylı, iptal ve silinmiş değil. Satır da silinmiş ve iptal değildir. Cari irsaliye başlığındadır. Kilogram satırdaki `UD_KG`, tutar satırdaki `ItemTotal` alanıdır. Kategori, malzemenin `Erp_Inventory.CategoryId` değeridir. Malzemesi veya kategorisi olmayan satırlar aynı cari ve ayda tek grupta toplanır; `CategoryId` boş kalır.

```sql
SELECT ir.CurrentAccountId,
       MONTH(ir.ReceiptDate),
       NULLIF(n.CategoryId, 0),
       SUM(ISNULL(iri.UD_KG, 0)) AS Quantity,
       SUM(ISNULL(iri.ItemTotal, 0)) AS Amount,
       CAST(CAST(SUM(ISNULL(iri.ItemTotal, 0)) AS float)
            / NULLIF(CAST(SUM(ISNULL(iri.UD_KG, 0)) AS float), 0) AS decimal(28,8)) AS UnitPrice
FROM Erp_InventoryReceipt ir
INNER JOIN Erp_InventoryReceiptItem iri ON iri.InventoryReceiptId = ir.RecId
   AND ISNULL(iri.IsDeleted, 0) = 0 AND ISNULL(iri.IsCancelled, 0) = 0
INNER JOIN Erp_CurrentAccount c ON c.RecId = ir.CurrentAccountId
LEFT JOIN Erp_Inventory n ON n.RecId = iri.InventoryId AND ISNULL(n.IsDeleted, 0) = 0
WHERE ir.CompanyId = @CompanyId AND c.CompanyId = @CompanyId
  AND ir.ReceiptType = 125 AND ir.SpecialCode > N''
  AND ISNULL(ir.IsApproved, 0) = 1
  AND ISNULL(ir.IsDeleted, 0) = 0 AND ISNULL(ir.IsCancelled, 0) = 0
  AND ir.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1)
  AND ir.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)
GROUP BY ir.CurrentAccountId, MONTH(ir.ReceiptDate), n.CategoryId;
```

Satır `ItemType = 5`.

---

## 6. Gelir, gider, kur

Bu üç okuma tonaj değişikliğinden etkilenmez.

Gelir, `ItemType = 2`. Onaylı yevmiye, hesap kodu `6` ile başlar ve ilk iki hane `60`–`69` arasındadır. Grup hesap ve aydır. `Debit` ve `Credit` ayrı toplanır. `CDType = 0`.

Gider, `ItemType = 3`. Hesap kodu `700` ile `800` arasında ve ilk üç hanesi parametredeki öneklerdedir. Öndeğer `710,720,730,740,750,760,770,780,790`. Grup hesap, masraf yeri, proje ve aydır. `CDType = 1`. Ana grup masraf yerinden, yoksa hesaptan gelir. `AccountGroupCode` hesabın kendi bütçe grubudur.

Kur, `ItemType = 4`. Kullanımdaki `Meta_Forex` için `Meta_ForexRate.Price` aylık ortalamasıdır. Şirket süzgeci yoktur. `ForexDebit` ve `ForexCredit` bu okumada boş kalır.

---

## 7. Gerçek Değerler ekranı

Menü: **Bütçe Tanımları → Gerçek Değerler**. Karşılıklar: `ActualValuesView`, `ActualValuesPM`, `ActualValueStore`.

Üstte yıl, küme listesi ve dört düğme durur. Satırlar tek tabloda değil, tür sekmesindedir: Fatura, İrsaliye, Gelir, Gider, Kur.

| Sekme | Kolonlar |
|-------|----------|
| Fatura | Sıra, ay, cari, cari hesap adı, hizmet, miktar, birim, tutar, birim fiyat, grup |
| İrsaliye | Sıra, ay, cari, cari hesap adı, kategori, hizmet, miktar, birim, tutar, birim fiyat, grup |
| Gelir | Sıra, ay, hesap kodu, hesap adı, borç, alacak, grup |
| Gider | Sıra, ay, hesap, masraf yeri, proje, borç, alacak, grup, hesap grubu |
| Kur | Sıra, ay, döviz kodu, kur |

Cari kolonu `CurrentAccountCode`, birim kolonu birim kodu, döviz kolonu `ForexCode`, kategori kolonu `CategoryName` gösterir. Kimlik numarası gösterilmez.

| Düğme | İş |
|-------|-----|
| Veri Al | Seçilen yılı siler ve beş kaynağı yeniden yazar |
| Veri Sil | Seçilen kümeyi silinmiş işaretler |
| Excel aktarma | Kümeler sayfası ve dolu olan tür sayfaları |
| Çıkış | Ekranı kapatır |

Mevcut satırlarda tutar boştur. Veri Al, yılı silip bu kurallarla yeniden yazar.

---

## 8. Hedef projede yapılacaklar

1. Şemayı `1.0.9` yap. `Erp_BudgetActualItem` tablosuna `Amount` ve `UnitPrice` kolonlarını `UdtAmount` olarak ekle. Güncelleme, kolon varsa atlasın.
2. Veri Al’ı bu sıraya bağla: seçilen şirket ve yılın satırlarını, sonra başlıklarını `DELETE` et; beş kaynağı yaz; başlığı hazır işaretle.
3. Fatura tutarını `Erp_Invoice.SubTotal`, irsaliye tutarını `Erp_InventoryReceiptItem.ItemTotal` toplamından yaz. Birim fiyatı tutar bölü miktar olarak hesapla. Miktar sıfırsa fiyatı boş bırak.
4. İrsaliyeyi cari, ay ve malzeme kategorisi ile grupla. ItemType 5’i İrsaliye olarak kullan.
5. Fiili Tonaj Hizmet Kodu ve Öndeğer Birim seçili değilse yüklemeyi durdur. Tonaj satırına bu kartı ve birim setini yaz.
6. Gerçek Değerler satırlarını Fatura, İrsaliye, Gelir, Gider ve Kur sekmelerinde aç. Fatura ve İrsaliye sekmelerinde Tutar ve Birim Fiyat görünsün.
7. Kapak raporunu bu tabloya bağlama. Tip 20, 21 ve 30 fişlerini değiştirme.
