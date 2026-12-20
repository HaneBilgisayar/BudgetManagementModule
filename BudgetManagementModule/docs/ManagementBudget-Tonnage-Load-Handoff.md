# İş emri — Fiili tonajın iki kaynağı

Bu dosyanın yerini `ManagementBudget-Actual-Load-Handoff.md` aldı. Tutar, birim fiyat ve güncel yükleme sırası oradadır. Şema damgası `../../docs/Sema-Surum-Tablosu.md` içindedir.

**Hedef proje:** ManagementBudget  
**Kaynak:** Sentez Live ERP, `E:\SENTEZ\ExtarnalModule\BudgetManagementModule`  
Bu iş emri hedef projede uygulanır. `BudgetManagementModulez` ve `BudgetManagementModule_Recep` ağaçları çalışma ağacı değildir.

Menü ve ekran metinleri Türkçe kalır. Güvenlik enum sayıları kaydırılmaz. `Erp_Budget` tip 1, 2, 10, 20, 21 ve 30 fişlerine yazılmaz. Kapak motoru bu iş emrinde hazır kümeye bağlanmaz.

---

## 1. Karar

Tonaj artık tek fatura-satırı taraması değildir. İki kaynak vardır.

| ItemType | Ekran | Kaynak | Grup |
|----------|--------|--------|------|
| 1 | Fatura | `Erp_Invoice.UD_Kilo` | cari + ay |
| 5 | İrsaliye | `Erp_InventoryReceiptItem.UD_KG` | cari + ay + malzeme kategorisi |
| 2 | Gelir | onaylı yevmiye | değişmedi |
| 3 | Gider | onaylı yevmiye | değişmedi |
| 4 | Kur | `Meta_ForexRate` aylık ortalama | değişmedi |

ItemType 5 yeni değerdir. Yeni kolon yoktur. `CategoryId` irsaliye satırında malzemenin kategorisidir.

Yükleme, seçilen şirket ve yıl için önce satırları, sonra başlıkları `DELETE` ile siler. Ardından başlığı ve beş kaynağı `INSERT` eder. `IsDeleted` ile yumuşak silme bu yüklemede kullanılmaz. Başka yılların kümeleri durur.

Hizmet kartı ve birim, parametredeki Fiili Tonaj Hizmet Kodu ile Öndeğer Birim’den yazılır. İkisi de seçili değilse yükleme durur.

---

## 2. Fatura tonajı

Fiş tipi `138`, özel kod `Laundry`, onaylı, iptal ve silinmiş değil. Cari şirketi aynı şirkettir. Kilogram fatura başlığındaki `UD_Kilo` alanıdır.

```sql
SELECT inv.CurrentAccountId, MONTH(inv.ReceiptDate), SUM(ISNULL(inv.UD_Kilo, 0))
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

Satırda `ItemType = 1`, `CurrentAccountId`, `Quantity`, parametrenin hizmet kartı ve birim seti durur.

---

## 3. İrsaliye tonajı

Fiş tipi `125`, özel kod boş değil, onaylı, iptal ve silinmiş değil. Satır da silinmiş ve iptal değil. Cari, irsaliye başlığındadır. Kilogram satırdaki `UD_KG` alanıdır. Kategori, satırdaki malzemenin `Erp_Inventory.CategoryId` değeridir.

```sql
SELECT ir.CurrentAccountId, MONTH(ir.ReceiptDate), NULLIF(n.CategoryId, 0), SUM(ISNULL(iri.UD_KG, 0))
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
GROUP BY ir.CurrentAccountId, MONTH(ir.ReceiptDate), ISNULL(n.CategoryId, 0);
```

Satırda `ItemType = 5` ve `CategoryId` durur. Malzemesi veya kategorisi olmayan satırlar aynı cari ve ay içinde tek grupta toplanır; `CategoryId` boş kalır.

---

## 4. Yükleme sırası

1. Seçilen yılın `Erp_BudgetActualItem` satırlarını sil.
2. Seçilen yılın `Erp_BudgetActual` başlıklarını sil.
3. Yeni başlığı `IsApproved = 0` ile aç.
4. Fatura tonajını yaz (`ItemType` 1).
5. İrsaliye tonajını yaz (`ItemType` 5).
6. Gelir, gider ve kur satırlarını yaz.
7. Başlığı `IsApproved = 1` yap.

Adımlar tek transaction içindedir. Bir adım düşerse silinen küme geri gelir.

---

## 5. Gerçek Değerler ekranı

Menü: **Bütçe Tanımları → Gerçek Değerler**.

| Buton | İş |
|-------|-----|
| Veri Al | Seçilen yılı siler ve beş kaynağı yeniden yazar |
| Veri Sil | Seçilen kümeyi silinmiş işaretler |
| Excel aktarma | Kümeler ve satırlar sayfalarını açar |
| Çıkış | Ekranı kapatır |

Satır türü Fatura, Gelir, Gider, Kur veya İrsaliye olarak okunur. Cari kolonunda cari kodu, Birim kolonunda öndeğer birimin kodu, Döviz Kodu kolonunda döviz kodu, Kategori kolonunda kategori adı görünür.

Live’daki karşılıklar: `ActualValuesView`, `ActualValuesPM`, `ActualValueStore`. Güvenlik `ActualValues`. Hedef projede bu numara doluysa bir sonraki boş short kullanılır.

---

## 6. Hedef projede yapılacaklar

1. Tonaj yüklemesini bu iki sorguya ayır. ItemType 5’i İrsaliye olarak kullan; var olan 1, 2, 3 ve 4 değerlerinin anlamını kaydırma.
2. Veri Al, seçilen şirket ve yılın başlık ve satırlarını `DELETE` ile silsin, sonra yeniden yazsın.
3. Gerçek Değerler ekranında tür, cari kodu, birim kodu, döviz kodu ve kategori adı görünsün.
4. Fiili Tonaj Hizmet Kodu ve Öndeğer Birim parametreleri seçili değilse yüklemeyi durdur.
5. Kapak raporunu bu tabloya bağlama. Tip 20, 21 ve 30 fişlerini değiştirme.
