# Sentez Live ERP — bütçe modülünün tablo ve alanları

**Program:** 3035 (`ExternalModule37`)  
**Şema:** `BudgetManagementModuleDataSchema.xml`, sürüm `1.0.22`  
**Güncelleme:** `BudgetManagementModuleDbUpdateScripts.xml`, Build `22`  
**Sürüm notu:** `../../docs/Sema-Surum-Tablosu.md`. Eski handoff `1.0.9` ve Build `9` yazar.
**Veritabanı:** şirket veritabanı (örnek OZGORKEY2026)

Bu dosya, bütçe modülünün Live veritabanında **oluşturduğu tabloları** ve **halihazırda var olan tablolara eklediği kolonları** anlatır. Kayıt, değişiklik ve silme kolonları (`InsertedAt`, `InsertedBy`, `UpdatedAt`, `UpdatedBy`, `IsDeleted`, `DeletedAt`, `DeletedBy`) her yeni tabloda vardır; aşağıda tekrarlanmaz.

Modül, `Erp_Budget`, `Erp_BudgetItem`, hesap, masraf yeri, departman, proje, hizmet ve döviz tablolarını yeniden yaratmaz. Bu tablolarda yalnızca eklenen kolonlar şemaya yazılır.

Parametreler ayrı tablo değildir. **Bütçe Modülü Parametreleri** mevcut `Erp_Parameter` tablosuna `PrmGroup = 3035` ile yazılır. Alan etiketi `Explanation` kolonundadır.

---

## 1. Oluşturulan tablolar

| Şema Id | Tablo | Amaç |
|---------|--------|------|
| 3501 | `Erp_BudgetMainGroup` | Bütçe ana grup kartı |
| 3502 | `Erp_IncomeBudget` | Hesap bazında elle girilen aylık gelir bütçesi |
| 3503 | `Erp_DailyStaffCheckIn` | Departmanın günlük kişi çizelgesi |
| 3504 | `Erp_BudgetCoverLine` | Kapak raporunun satır şablonu |
| 3505 | `Erp_BudgetReport` | Katmanlı bütçe rapor tanımı |
| 3506 | `Erp_BudgetReportLine` | Raporun kalem satırı |
| 3507 | `Erp_BudgetReportSource` | Kalemin tutar kaynağı |
| 3508 | `Erp_BudgetReportSourceMember` | Kaynağa bağlı grup veya kart üyesi |
| 3509 | `Erp_BudgetActual` | Bir şirket ve yılın hazır fiili kümesi |
| 3510 | `Erp_BudgetActualItem` | Fiili kümenin ay özeti satırı |

### Erp_BudgetMainGroup

Gelir ve gider kalemlerinin toplandığı ana grup kartıdır. Hesap, masraf yeri, hizmet ve projedeki bütçe grubu bu karta bağlanır.

| Alan | Amaç |
|------|------|
| `BudgetType` | Kartın bağlı olduğu bütçe türü |
| `BudgetGroupCode`, `BudgetGroupName` | Grup kodu ve adı |
| `CDType` | `0` gelir, `1` gider |
| `InUse` | Kart kullanımda mı |
| `IncomeOrderNo` | Gelir raporundaki sıra |
| `ExpenseOrderNo` | Gider raporundaki sıra |
| `CompanyId`, `WorkplaceId` | Şirket ve iş yeri |

Benzersiz anahtar: şirket, iş yeri, bütçe tipi ve grup kodu.

### Erp_IncomeBudget

Muhasebe gelir bütçesinin hesap kartına elle yazılan aylık tutarlarıdır. Bir satır, bir şirket, yıl, satır kodu ve hesap içindir.

| Alan | Amaç |
|------|------|
| `FiscalYear` | Yıl |
| `LineCode` | Satır kodu |
| `AccountId` | `Erp_GLAccount` hesabı |
| `Amount01` … `Amount12` | Ocak–Aralık tutarı |

### Erp_DailyStaffCheckIn

Personel bütçesi için departmanın ay içindeki günlük kişi sayısıdır. Bir satır, bir şirket, departman, yıl ve ay içindir.

| Alan | Amaç |
|------|------|
| `DepartmentId` | `Erp_Department` |
| `FiscalYear`, `FiscalMonth` | Yıl ve ay |
| `Day01` … `Day31` | O günün kişi sayısı |

### Erp_BudgetCoverLine

Kapak raporunun satır şablonudur. Hangi kalemin hangi bölümde, hangi kaynaktan ve hangi formülle üretileceğini tutar.

| Alan | Amaç |
|------|------|
| `ReportCode`, `LineCode` | Rapor ve satır kodu |
| `Label`, `SortOrder` | Ekranda görünen ad ve sıra |
| `Section` | Bölüm (tonaj, kur, gelir, gider, sonuç) |
| `Kind`, `Format` | Satır türü ve sayı biçimi |
| `SourceKind`, `GroupCodes`, `BudgetSide` | Tutarın geldiği kaynak ve gruplar |
| `Role`, `Formula`, `YearFormula`, `YearRule` | Ay ve yıl formülü |
| `InUse` | Satır kullanılıyor mu |

Benzersiz anahtar: şirket, rapor kodu ve satır kodu.

### Erp_BudgetReport, satır, kaynak, üye

Kapak şablonundan ayrı, katmanlı rapor tanımıdır. Bir rapor alt rapora bağlanabilir. Satırın tutarı bir veya birkaç kaynaktan gelir. Kaynak, üye kodlarıyla grup veya karta iner.

`Erp_BudgetReport`

| Alan | Amaç |
|------|------|
| `ReportCode`, `ReportName` | Rapor kodu ve adı |
| `ReportLevel` | Katman |
| `SourceReportId` | Dayandığı üst rapor |
| `ShowAccount`, `ShowCostCenter` | Alt kırılımda hesap ve masraf yeri açılsın mı |
| `GroupByReportCard` | Rapor kartına göre gruplansın mı |
| `SortOrder`, `InUse` | Sıra ve kullanım |

`Erp_BudgetReportLine` rapora bağlı kalemdir. `Section` bölüm, `LineKind` satır türü, `ExpandMode` açılım, `ValueKind` değer türü, `YearRule` yıl kuralı, `Role` ve `Marker` formül işaretidir. `IncludeInTotal` satırın toplama girip girmediğini söyler.

`Erp_BudgetReportSource` bir kalemin tutar kaynağıdır.

| Alan | Amaç |
|------|------|
| `LineId` | Bağlı rapor satırı |
| `Sign` | Toplama artı veya eksi |
| `SourceKind` | Kaynak türü |
| `BudgetType`, `CdType` | Bütçe tipi ve gelir/gider |
| `Measure` | Tutar, miktar veya kur gibi ölçü |
| `AccountPrefix`, `AccountSide` | Hesap öneki ve borç/alacak tarafı |
| `RefReportId`, `RefLineCode` | Başka rapor satırına referans |
| `Formula` | Kaynak formülü |

`Erp_BudgetReportSourceMember` kaynağın üyesidir. `MemberKind` üyenin türü, `MemberCode` grup veya kart kodudur.

### Erp_BudgetActual

Gerçek Değerler ekranının küme başlığıdır. Bir şirket ve yıl için Veri Al’ın yazdığı hazır fiili kayıttır. Plan fişlerinin (`Erp_Budget` tip 1, 2, 10) ve elle fiili fişlerinin (tip 20, 21, 30) yerine geçmez.

| Alan | Amaç |
|------|------|
| `BudgetNo` | Belge no. Yükleme `LIVE-` ve yılı yazar |
| `FiscalYear`, `StartDate`, `EndDate` | Yıl ve dönem |
| `Explanation`, `SpecialCode` | Açıklama ve özel kod. Yükleme `Canlı fiili` ve `Live` yazar |
| `IsApproved` | `0` yazılıyor, `1` hazır |
| `ApprovedAt`, `ApprovedBy` | Hazır damgası |
| `IsChecked`, `IsLocked`, `IsClosed`, `IsCancelled` | Kontrol, kilit, kapanış ve iptal |

Aynı şirket ve yılda hazır ve silinmemiş tek başlık durur. Veri Al, seçilen yılın başlık ve satırlarını silip yeniden yazar. Veri Sil, kaydı `IsDeleted = 1` yapar.

### Erp_BudgetActualItem

Kümenin ay özetidir. Ham fatura veya yevmiye kopyası değildir.

`ItemType` satırın türüdür.

| Değer | Tür | Ne yazılır |
|-------|-----|------------|
| 1 | Fatura | Cari ve ay. Miktar `Erp_Invoice.UD_Kilo`, tutar `SubTotal`. Fiş tipi 138, özel kod Laundry |
| 5 | İrsaliye | Cari, ay ve malzeme kategorisi. Miktar `UD_KG`, tutar `ItemTotal`. Fiş tipi 125 |
| 2 | Gelir | Hesap ve ay. `CDType = 0`. Borç ve alacak ayrı durur |
| 3 | Gider | Hesap, masraf yeri, proje ve ay. `CDType = 1` |
| 4 | Kur | Döviz ve ay. `ForexRate` aylık ortalama |

Tonajda kullanılan alanlar:

| Alan | Amaç |
|------|------|
| `CurrentAccountId` | Cari kimliği. Ekranda kod ve ad karttan okunur |
| `CategoryId` | İrsaliyede malzemenin kategorisi |
| `ServiceCardId`, `ServiceCode`, `ServiceName` | Parametredeki fiili tonaj hizmet kartı |
| `Quantity` | Kilogram |
| `Amount` | Faturada ara toplam, irsaliyede satır tutarı |
| `UnitPrice` | Tutar bölü miktar. Miktar sıfırsa boş |
| `UnitId` | Miktarın birim seti (`Meta_UnitSet`). Birim kalemi değildir |
| `BudgetReportId`, `BudgetGroupCode`, `BudgetGroupName` | Hizmet kartının rapor kartı ve ana grubu |

Gelir ve giderde `AccountCode`, `AccountName`, `Debit`, `Credit` kullanılır. Giderde ayrıca masraf yeri, proje ve `AccountGroupCode` (hesabın kendi bütçe grubu) durur. Kurda `ForexId` ve `ForexRate` durur. `ForexDebit` ve `ForexCredit` bu yüklemede boş kalır. `Pax` kişi sayısı içindir; mevcut yükleme doldurmaz.

---

## 2. Mevcut tablolara eklenen alanlar

Bu kolonlar Live’ın kendi kartlarındadır. Modül yalnızca bütçe bağını ekler.

| Tablo | Eklenen alan | Tip | Amaç |
|-------|----------------|-----|------|
| `Erp_Budget` | `CDType` | `UdtInt8` | Başlığın gelir (`0`) veya gider (`1`) olması. Gelir ve gider bütçe serisi bu ayrımla numara üretir |
| `Erp_BudgetItem` | `DepartmentId` | `UdtInt32` | Satırın departmanı. `Erp_Department` |
| `Erp_BudgetItem` | `Pax` | `UdtInt32` | Bütçelenen kişi sayısı |
| `Erp_BudgetItem` | `ActualPax` | `UdtInt32` | Fiili kişi sayısı |
| `Erp_GLAccount` | `BudgetGroupId` | `UdtInt32` | Hesabın ana grubu. `Erp_BudgetMainGroup` |
| `Erp_CostCenter` | `BudgetGroupId` | `UdtInt32` | Masraf yerinin ana grubu |
| `Erp_CostCenter` | `BudgetReportId` | `UdtInt32` | Masraf yerinin rapor kartı. Hedef yine `Erp_BudgetMainGroup` |
| `Erp_Service` | `BudgetReportId` | `UdtInt32` | Hizmet kartının rapor kartı |
| `Erp_Project` | `BudgetReportId` | `UdtInt32` | Proje kartının rapor kartı |
| `Erp_Department` | `ProjectId` | `UdtInt32` | Departmanın bağlı olduğu proje. `Erp_Project` |
| `Erp_CurrentAccount` | `ContractStartDate` | `UdtDateTime` | Cari sözleşme başlangıcı |
| `Erp_CurrentAccount` | `ContractEndDate` | `UdtDateTime` | Cari sözleşme bitişi |
| `Erp_CurrentAccount` | `ContractStatus` | `UdtInt8` | Cari sözleşme durumu |
| `Meta_Forex` | `BudgetInUse` | `UdtBool` | Döviz bütçe kurunda kullanılsın mı |

`Erp_BudgetMainGroup` modülün kendi tablosudur. Sonradan eklenen `IncomeOrderNo` ve `ExpenseOrderNo`, gelir ve gider raporlarındaki sıra numarasıdır.

Gider fiili okumasında ana grup önce masraf yerinin `BudgetGroupId` değerinden, o boşsa hesabın `BudgetGroupId` değerinden gelir. Rapor kartı masraf yerindeki `BudgetReportId` üzerinden okunur. Tonaj satırında rapor kartı, parametrede seçilen hizmetin `BudgetReportId` değeridir.

---

## 3. Bütçe fişi türleri

Bu türler `Erp_Budget` üzerinde zaten vardır. Modülün hazır kümesi bunlara yazmaz.

| Tip | Anlam |
|-----|--------|
| 1 | Satış bütçesi |
| 2 | Muhasebe hesap bütçesi |
| 5 | Personel bütçesi |
| 10 | Kur bütçesi |
| 20 | Fiili giriş |
| 21 | Satış fiili |
| 30 | Kur fiili |
| 50 | Eski gelir bütçesi |
| 99 | Diğer |

`CDType` bütçe tipi değildir. `0` gelir, `1` gider demektir.
