# Şema ve sürüm tablosu

Kaynak dosyalar ve canlı veritabanı 20.12.2026 tarihinde okundu. Handoff notlarındaki eski numaralar bu tabloya göre okunur.

## Geçerli değerler

| Yer | Değer | Ne işe yarar |
|---|---|---|
| `BudgetManagementModuleDataSchema.xml` | `Version="1.0.1"` | Live meta şema damgası |
| `BudgetManagementModuleDbUpdateScripts.xml` | `CreateScript` / `Build` `1` | İlk kurulum betiği. `Updates` bölümü yok |
| OZGORKEY2026 `Meta_DBVersion` | Program `3035`, `ReleaseNo` `1`, `UpdatedAt` `2026-12-20 00:13` | Live’ın uyguladığı son Build |
| `Erp_BudgetActualItem.Amount` | kolon var, uzunluk 13 | `UdtAmount` |
| `Erp_BudgetActualItem.UnitPrice` | kolon var, uzunluk 13 | `UdtAmount` |

Üç damga şu an aynı sayıyı taşır: şema dosyası `1.0.1`, güncelleme Build `1`, canlı `ReleaseNo` `1`.

## Handoff farkı

| Belge | Yazdığı sürüm | Durum |
|---|---|---|
| `BudgetManagementModule/docs/ManagementBudget-Actual-Handoff.md` | şema `1.0.8`, Build `8` | Eski iş emri. Güncel XML bu numarayı taşımaz |
| `BudgetManagementModule/docs/ManagementBudget-Actual-Load-Handoff.md` | şema `1.0.9`, Build `9` | Eski iş emri. `Amount` ve `UnitPrice` kolonları kaynakta duruyor |
| `BudgetManagementModule/docs/SentezLiveErp-Tablo-ve-Alanlar.md` | şema `1.0.9`, Build `1`–`9` | Tablo anlatımı duruyor. Build aralığı güncel XML ile uyuşmaz |

`Amount` ve `UnitPrice` hem şema XML’inde hem `CreateScript` içindedir. Betik, kolon yoksa `ALTER TABLE ... ADD` çalıştırır. Canlı tabloda iki kolon da vardır.

## Kurulum ve yükseltme

Yeni ortamda Live, `Meta_DBVersion` satırı yoksa veya `ReleaseNo` Build değerinden küçükse `CreateScript` çalıştırır. Betik `IF NOT EXISTS` kullandığı için duran tabloyu yeniden yaratmaz; eksik kolonu ekler.

Mevcut ortamda `ReleaseNo` zaten `1` ise Live bu betiği yeniden çalıştırmaz. Bundan sonra eklenecek kolon için `Updates` altında yeni bir Build gerekir. Yalnız `CreateScript` içine yazılan kolon, `ReleaseNo = 1` olan veritabanına inmez.

Boş bir şirket veritabanında sıfırdan kurulum bu turda denenmedi. Canlı OZGORKEY2026 üzerinde `ReleaseNo` ve iki kolon okundu.
