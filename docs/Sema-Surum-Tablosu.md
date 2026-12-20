# Şema ve sürüm tablosu

Kaynak dosyalar 20.12.2026 tarihinde sürüme 22 olarak ayarlandı. Canlı `ReleaseNo`, yeni DLL ile Live açılınca yazılır.

## Geçerli değerler

| Yer | Değer | Ne işe yarar |
|---|---|---|
| `BudgetManagementModuleDataSchema.xml` | `Version="1.0.22"` | Live meta şema damgası. `Meta_DBVersion` bu değeri yazar |
| `BudgetManagementModuleDbUpdateScripts.xml` | `CreateScript` / `Build` `22` | İlk kurulum betiği |
| `BudgetManagementModuleDbUpdateScripts.xml` | `Updates` / `Build` `22` | 22 ve sonrası alanları tek blokta uygular |
| OZGORKEY2026 `Meta_DBVersion` | Program `3035`, `ReleaseNo` `1`, `UpdatedAt` `2026-12-20 00:13` | DLL açılmadan önceki kayıt. Açılışta `22` olur |
| `Erp_CurrentAccount.ContractStartDate` | şema ve Build `22` | 22 sonrası alan |
| `Erp_CurrentAccount.ContractEndDate` | şema ve Build `22` | 22 sonrası alan |
| `Erp_CurrentAccount.ContractStatus` | şema ve Build `22` | 22 sonrası alan |
| `Erp_BudgetActualItem.Amount` | kolon var, uzunluk 13 | `UdtAmount` |
| `Erp_BudgetActualItem.UnitPrice` | kolon var, uzunluk 13 | `UdtAmount` |

Şema dosyası `1.0.22`, kurulum Build `22`, güncelleme Build `22`. Ayrı Build `23` veya `24` yoktur. Eski Build `23` parametresi, Build `24` `NETGELIR` formülü ve cari sözleşme alanları Build `22` içindedir.

## Handoff farkı

| Belge | Yazdığı sürüm | Durum |
|---|---|---|
| `BudgetManagementModule/docs/ManagementBudget-Actual-Handoff.md` | şema `1.0.8`, Build `8` | Eski iş emri. Güncel XML bu numarayı taşımaz |
| `BudgetManagementModule/docs/ManagementBudget-Actual-Load-Handoff.md` | şema `1.0.9`, Build `9` | Eski iş emri. `Amount` ve `UnitPrice` kolonları kaynakta duruyor |
| `BudgetManagementModule/docs/SentezLiveErp-Tablo-ve-Alanlar.md` | şema `1.0.9`, Build `1`–`9` | Tablo anlatımı duruyor. Build aralığı güncel XML ile uyuşmaz |

`Amount` ve `UnitPrice` hem şema XML’inde hem `CreateScript` içindedir. Betik, kolon yoksa `ALTER TABLE ... ADD` çalıştırır. Canlı tabloda iki kolon da vardır.

## Kurulum ve yükseltme

Live, `Meta_DBVersion` satırındaki `1.0.x` değerini şema `Version` ile karşılaştırır. Şema daha büyükse `Updates` içinden kayıtlı sürümden büyük Build bloklarını çalıştırır, sonra `ReleaseNo` değerini şema Build’ine yazar.

OZGORKEY2026 şu an `ReleaseNo` `1` taşır. Yeni DLL ile Live açılınca Build `22` bloğu çalışır ve `ReleaseNo` `22` olur. Blok `IF NOT EXISTS` ve `COL_LENGTH` kullanır; duran tabloyu yeniden yaratmaz, duran parametre ve formül satırını silmez.

Yeni ortamda `Meta_DBVersion` satırı yoksa Live `CreateScript` çalıştırır. `CreateScript` Build değeri de `22` dir.

Boş bir şirket veritabanında sıfırdan kurulum bu turda denenmedi. Canlı `ReleaseNo` yeni DLL açılışından sonra okunmalıdır.
