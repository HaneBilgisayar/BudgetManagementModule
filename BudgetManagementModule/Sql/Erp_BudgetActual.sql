/*
  Fiili hazır küme. Aynı gövde şema 1.0.9 güncelleme 9 içindedir.
  IF NOT EXISTS olduğu için tablo duruyorsa atlanır.

  Erp_BudgetActual     şirket + yıl için yayınlanan kümenin başlığı.
  Erp_BudgetActualItem fiili satırıdır. Gelir ve gider, fiş numarası ve fiş günü ile ayrılır.

  Başlıkta IsApproved hazırlık bayrağıdır.
    0  küme yazılıyor
    1  hazır küme
  Aynı şirket ve yılda IsApproved = 1 ve IsDeleted = 0 olan tek satır durur.
  Veri Sil eski hazır kümeyi IsDeleted = 1 yapar.
  Veri Al aynı işlem içinde o yılın başlık ve satırlarını siler, sonra yenisini yazar. Eski satır geri gelmez.
  Tip 1, 2, 10, 20, 21 ve 30 fişlerine yazılmaz.

  Satırda ItemType tanenin türüdür.
    1  Fatura tonajı     Quantity, Amount, UnitPrice, CurrentAccountId. Kaynak Erp_Invoice.UD_Kilo ve SubTotal, fiş tipi 138, özel kod Laundry. UnitPrice = Amount / Quantity.
    2  Gelir yevmiyesi   Credit ve Debit, CDType = 0, AccountId, ReceiptNo, StartDate. Tutar Credit − Debit. Satır fiş ve gündür.
    3  Gider yevmiyesi   Debit ve Credit, CDType = 1, AccountId, CostCenterId, ProjectId, ReceiptNo, StartDate. Tutar Debit − Credit. Satır fiş ve gündür.
    4  Döviz kuru        ForexRate, ForexId. Döviz tutarı ForexDebit ve ForexCredit.
    5  İrsaliye tonajı   Quantity, Amount, UnitPrice, CurrentAccountId, CategoryId. Kaynak Erp_InventoryReceiptItem.UD_KG ve ItemTotal, fiş tipi 125. UnitPrice = Amount / Quantity.
    6  Sabit kıymet      Amount ve Debit, CDType = 1, InventoryId, AccountId, ProjectId. Dönem amortismanı CurrentDepreciationAmount, dönem 1–12. Gider yevmiyesine eklenmez.

  CategoryId irsaliye satırında (tür 5) kategori kartıdır. InventoryId sabit kıymet satırında (tür 6) kıymet kartıdır.
  Pax kişi sayısıdır. UnitId, miktarın birim setidir ve Meta_UnitSet.RecId tipindedir.
  Döviz kodu karttan ForexId ile okunur.
  ItemId tek karta bağlı değildir; hizmet kartı kimliği UdtRecId olduğu için o tiptedir.

  Kimlik kolonları kaynak tablonun RecId tipi ile aynıdır.
    UdtInt32    CompanyId, Category
    UdtRecId32  Workplace, GLAccount, CostCenter, Project, Department, Meta_Forex, BudgetMainGroup, Meta_UnitSet
    UdtRecId    CurrentAccount, Service, Inventory, BudgetActual

  Kod ve ad kolonları tarama anının kart metnidir. Yenileme dışında kart değişikliği bu satırı değiştirmez.
  AccountGroupCode, gider satırında hesabın kendi bütçe grup kodudur.
  BudgetGroupCode, satırın ana grubudur: gelirde hesabın grubu, giderde masraf yerinin grubu, yoksa hesabın grubu.
  BudgetReportId, hizmet veya masraf yerinin bütçe rapor kartıdır.
*/

SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Erp_BudgetActual]') AND type IN (N'U'))
BEGIN
CREATE TABLE [Erp_BudgetActual] (
[RecId] [dbo].[UdtRecId] IDENTITY (1, 1) NOT NULL
,[CompanyId] [dbo].[UdtInt32] NULL
,[WorkplaceId] [dbo].[UdtRecId32] NULL
,[BudgetNo] nvarchar(100) NULL
,[FiscalYear] [dbo].[UdtInt16] NULL
,[StartDate] [dbo].[UdtDateTime] NULL
,[EndDate] [dbo].[UdtDateTime] NULL
,[Explanation] [dbo].[UdtExpLong] NULL
,[SpecialCode] nvarchar(100) NULL
,[IsChecked] [dbo].[UdtBool] NULL
,[IsApproved] [dbo].[UdtBool] NULL
,[ApprovedAt] [dbo].[UdtDateTime] NULL
,[ApprovedBy] [dbo].[UdtInt32] NULL
,[IsLocked] [dbo].[UdtBool] NULL
,[IsClosed] [dbo].[UdtBool] NULL
,[IsCancelled] [dbo].[UdtBool] NULL
,[ControlCode] [dbo].[UdtInt16] NULL
,[InsertedAt] [dbo].[UdtDateTime] NULL
,[InsertedBy] [dbo].[UdtInt32] NULL
,[UpdatedAt] [dbo].[UdtDateTime] NULL
,[UpdatedBy] [dbo].[UdtInt32] NULL
,[IsDeleted] [dbo].[UdtBool] NULL
,[DeletedAt] [dbo].[UdtDateTime] NULL
,[DeletedBy] [dbo].[UdtInt32] NULL
,CONSTRAINT [PK_Erp_BudgetActual] PRIMARY KEY CLUSTERED ([RecId] ASC)
WITH (PAD_INDEX = OFF, STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON) ON [PRIMARY]
) ON [PRIMARY]
END
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE object_id = OBJECT_ID(N'[Erp_BudgetActual]') AND name = N'Erp_BudgetActual_IX0')
CREATE UNIQUE INDEX [Erp_BudgetActual_IX0] ON [Erp_BudgetActual] ([CompanyId] ASC, [FiscalYear] ASC)
WHERE [IsApproved] = 1 AND [IsDeleted] = 0
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE object_id = OBJECT_ID(N'[Erp_BudgetActual]') AND name = N'Erp_BudgetActual_IX1')
CREATE INDEX [Erp_BudgetActual_IX1] ON [Erp_BudgetActual] ([CompanyId] ASC, [FiscalYear] ASC, [IsApproved] ASC, [IsDeleted] ASC)
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActual_Erp_Company]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActual]'))
ALTER TABLE [Erp_BudgetActual] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActual_Erp_Company] FOREIGN KEY ([CompanyId])
REFERENCES [Erp_Company] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActual_Erp_Company]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActual]'))
ALTER TABLE [Erp_BudgetActual] CHECK CONSTRAINT [FK_Erp_BudgetActual_Erp_Company]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActual_Erp_Workplace]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActual]'))
ALTER TABLE [Erp_BudgetActual] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActual_Erp_Workplace] FOREIGN KEY ([WorkplaceId])
REFERENCES [Erp_Workplace] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActual_Erp_Workplace]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActual]'))
ALTER TABLE [Erp_BudgetActual] CHECK CONSTRAINT [FK_Erp_BudgetActual_Erp_Workplace]
GO

IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Erp_BudgetActualItem]') AND type IN (N'U'))
BEGIN
CREATE TABLE [Erp_BudgetActualItem] (
[RecId] [dbo].[UdtRecId] IDENTITY (1, 1) NOT NULL
,[CompanyId] [dbo].[UdtInt32] NULL
,[BudgetActualId] [dbo].[UdtRecId] NULL
,[ItemOrderNo] [dbo].[UdtInt32] NULL
,[ItemType] [dbo].[UdtInt16] NULL
,[FiscalMonth] [dbo].[UdtInt8] NULL
,[StartDate] [dbo].[UdtDateTime] NULL
,[EndDate] [dbo].[UdtDateTime] NULL
,[CDType] [dbo].[UdtInt8] NULL
,[AccountId] [dbo].[UdtRecId32] NULL
,[ItemId] [dbo].[UdtRecId] NULL
,[AccountCode] nvarchar(100) NULL
,[AccountName] nvarchar(1000) NULL
,[CostCenterId] [dbo].[UdtRecId32] NULL
,[CostCenterCode] nvarchar(100) NULL
,[CostCenterName] nvarchar(1000) NULL
,[ProjectId] [dbo].[UdtRecId32] NULL
,[ProjectCode] nvarchar(100) NULL
,[DepartmentId] [dbo].[UdtRecId32] NULL
,[CurrentAccountId] [dbo].[UdtRecId] NULL
,[ServiceCardId] [dbo].[UdtRecId] NULL
,[ServiceCode] nvarchar(100) NULL
,[ServiceName] nvarchar(1000) NULL
,[InventoryId] [dbo].[UdtRecId] NULL
,[CategoryId] [dbo].[UdtInt32] NULL
,[ForexId] [dbo].[UdtRecId32] NULL
,[ForexRate] [dbo].[UdtAmount] NULL
,[BudgetGroupId] [dbo].[UdtRecId32] NULL
,[BudgetGroupCode] nvarchar(100) NULL
,[BudgetGroupName] nvarchar(1000) NULL
,[AccountGroupCode] nvarchar(100) NULL
,[BudgetReportId] [dbo].[UdtRecId32] NULL
,[Quantity] [dbo].[UdtAmount] NULL
,[UnitId] [dbo].[UdtRecId32] NULL
,[Amount] [dbo].[UdtAmount] NULL
,[UnitPrice] [dbo].[UdtAmount] NULL
,[Pax] [dbo].[UdtInt32] NULL
,[Debit] [dbo].[UdtAmount] NULL
,[Credit] [dbo].[UdtAmount] NULL
,[ForexDebit] [dbo].[UdtAmount] NULL
,[ForexCredit] [dbo].[UdtAmount] NULL
,[Explanation] [dbo].[UdtExpLong] NULL
,[IsApproved] [dbo].[UdtBool] NULL
,[ApprovedAt] [dbo].[UdtDateTime] NULL
,[ApprovedBy] [dbo].[UdtInt32] NULL
,[IsCancelled] [dbo].[UdtBool] NULL
,[ControlCode] [dbo].[UdtInt16] NULL
,[InsertedAt] [dbo].[UdtDateTime] NULL
,[InsertedBy] [dbo].[UdtInt32] NULL
,[UpdatedAt] [dbo].[UdtDateTime] NULL
,[UpdatedBy] [dbo].[UdtInt32] NULL
,[IsDeleted] [dbo].[UdtBool] NULL
,[DeletedAt] [dbo].[UdtDateTime] NULL
,[DeletedBy] [dbo].[UdtInt32] NULL
,[ReceiptNo] nvarchar(100) NULL
,CONSTRAINT [PK_Erp_BudgetActualItem] PRIMARY KEY CLUSTERED ([RecId] ASC)
WITH (PAD_INDEX = OFF, STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON) ON [PRIMARY]
) ON [PRIMARY]
END
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE object_id = OBJECT_ID(N'[Erp_BudgetActualItem]') AND name = N'Erp_BudgetActualItem_IX0')
CREATE INDEX [Erp_BudgetActualItem_IX0] ON [Erp_BudgetActualItem] ([BudgetActualId] ASC, [ItemType] ASC, [FiscalMonth] ASC)
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Company]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Company] FOREIGN KEY ([CompanyId])
REFERENCES [Erp_Company] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Company]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Company]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_BudgetActual]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_BudgetActual] FOREIGN KEY ([BudgetActualId])
REFERENCES [Erp_BudgetActual] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_BudgetActual]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_BudgetActual]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_GLAccount]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_GLAccount] FOREIGN KEY ([AccountId])
REFERENCES [Erp_GLAccount] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_GLAccount]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_GLAccount]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_CostCenter]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_CostCenter] FOREIGN KEY ([CostCenterId])
REFERENCES [Erp_CostCenter] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_CostCenter]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_CostCenter]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Project]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Project] FOREIGN KEY ([ProjectId])
REFERENCES [Erp_Project] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Project]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Project]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Department]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Department] FOREIGN KEY ([DepartmentId])
REFERENCES [Erp_Department] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Department]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Department]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_CurrentAccount]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_CurrentAccount] FOREIGN KEY ([CurrentAccountId])
REFERENCES [Erp_CurrentAccount] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_CurrentAccount]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_CurrentAccount]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Service]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Service] FOREIGN KEY ([ServiceCardId])
REFERENCES [Erp_Service] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Service]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Service]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Meta_UnitSet]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Meta_UnitSet] FOREIGN KEY ([UnitId])
REFERENCES [Meta_UnitSet] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Meta_UnitSet]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Meta_UnitSet]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Inventory]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Inventory] FOREIGN KEY ([InventoryId])
REFERENCES [Erp_Inventory] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Inventory]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Inventory]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Category]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Category] FOREIGN KEY ([CategoryId])
REFERENCES [Erp_Category] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_Category]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_Category]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Meta_Forex]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Meta_Forex] FOREIGN KEY ([ForexId])
REFERENCES [Meta_Forex] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Meta_Forex]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Meta_Forex]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_BudgetMainGroup]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_Erp_BudgetMainGroup] FOREIGN KEY ([BudgetGroupId])
REFERENCES [Erp_BudgetMainGroup] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_Erp_BudgetMainGroup]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_Erp_BudgetMainGroup]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_BudgetReport]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualItem_BudgetReport] FOREIGN KEY ([BudgetReportId])
REFERENCES [Erp_BudgetMainGroup] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualItem_BudgetReport]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualItem]'))
ALTER TABLE [Erp_BudgetActualItem] CHECK CONSTRAINT [FK_Erp_BudgetActualItem_BudgetReport]
GO

IF COL_LENGTH(N'Erp_BudgetActualItem', N'ReceiptNo') IS NULL
ALTER TABLE [Erp_BudgetActualItem] ADD [ReceiptNo] nvarchar(100) NULL
GO
