/*
  Dönem kapanışında bütçe detay raporunun fiili kümesi.
  Şema 1.0.21, güncelleme Build 19, 20 ve 21.
  Tablo duruyorsa atlanır. Kapanış satırı bu betikle yazılmaz.

  Erp_BudgetActualClose      kapanış başlığı. Canlı Erp_BudgetActual kopyasıdır.
  Erp_BudgetActualCloseItem  kapanış anındaki fiili satır. Canlı Erp_BudgetActualItem kopyasıdır.

  Anahtar şirket + yıl + kapanan son aydır. FiscalMonth kapanan son aydır.
  Kopya, o aya kadar olan satırları tutar (FiscalMonth 1 .. başlıktaki ay).
  VersionNo 1 den başlar. Aynı anahtarda IsCurrent = 1 olan tek sürüm durur.
  Yeni kapanış eskisini silmez. Eskinin IsCurrent değeri 0 olur.

  ArchiveTime, ArchiveComputer ve ArchiveUserId arşivin zamanı, bilgisayarı ve kullanıcısıdır.
  SourceActualId ve SourceItemId kopyanın alındığı canlı kimliktir.
  Veri Al canlı kümeyi sildiği için bu kolonlara yabancı anahtar yoktur.
  Karşılaştırma raporu ayrı tablo tutmaz. Arşiv kontrolü bu satırları okur.

  Erp_BudgetActual ve Erp_BudgetActualItem bu betikle değişmez.
*/

SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Erp_BudgetActualClose]') AND type IN (N'U'))
BEGIN
CREATE TABLE [Erp_BudgetActualClose] (
[RecId] [dbo].[UdtRecId] IDENTITY (1, 1) NOT NULL
,[CompanyId] [dbo].[UdtInt32] NOT NULL
,[WorkplaceId] [dbo].[UdtRecId32] NULL
,[BudgetNo] nvarchar(100) NULL
,[FiscalYear] [dbo].[UdtInt16] NOT NULL
,[FiscalMonth] [dbo].[UdtInt8] NOT NULL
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
,[VersionNo] [dbo].[UdtInt16] NOT NULL CONSTRAINT [DF_Erp_BudgetActualClose_VersionNo] DEFAULT (1)
,[IsCurrent] [dbo].[UdtBool] NOT NULL CONSTRAINT [DF_Erp_BudgetActualClose_IsCurrent] DEFAULT (0)
,[ClosedAt] [dbo].[UdtDateTime] NULL
,[ClosedBy] [dbo].[UdtInt32] NULL
,[ArchiveTime] [dbo].[UdtDateTime] NULL
,[ArchiveComputer] nvarchar(1000) NULL
,[ArchiveUserId] [dbo].[UdtInt32] NULL
,[SourceActualId] [dbo].[UdtRecId] NULL
,[Note] [dbo].[UdtExpLong] NULL
,[InsertedAt] [dbo].[UdtDateTime] NULL
,[InsertedBy] [dbo].[UdtInt32] NULL
,[UpdatedAt] [dbo].[UdtDateTime] NULL
,[UpdatedBy] [dbo].[UdtInt32] NULL
,[IsDeleted] [dbo].[UdtBool] NOT NULL CONSTRAINT [DF_Erp_BudgetActualClose_IsDeleted] DEFAULT (0)
,[DeletedAt] [dbo].[UdtDateTime] NULL
,[DeletedBy] [dbo].[UdtInt32] NULL
,CONSTRAINT [PK_Erp_BudgetActualClose] PRIMARY KEY CLUSTERED ([RecId] ASC)
WITH (PAD_INDEX = OFF, STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON) ON [PRIMARY]
) ON [PRIMARY]
END
GO

IF COL_LENGTH(N'Erp_BudgetActualClose', N'ArchiveTime') IS NULL
ALTER TABLE [Erp_BudgetActualClose] ADD [ArchiveTime] [dbo].[UdtDateTime] NULL
GO
IF COL_LENGTH(N'Erp_BudgetActualClose', N'ArchiveComputer') IS NULL
ALTER TABLE [Erp_BudgetActualClose] ADD [ArchiveComputer] nvarchar(1000) NULL
GO
IF COL_LENGTH(N'Erp_BudgetActualClose', N'ArchiveUserId') IS NULL
ALTER TABLE [Erp_BudgetActualClose] ADD [ArchiveUserId] [dbo].[UdtInt32] NULL
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE object_id = OBJECT_ID(N'[Erp_BudgetActualClose]') AND name = N'Erp_BudgetActualClose_IX0')
EXEC(N'SET QUOTED_IDENTIFIER ON; CREATE UNIQUE INDEX [Erp_BudgetActualClose_IX0] ON [Erp_BudgetActualClose] ([CompanyId] ASC, [FiscalYear] ASC, [FiscalMonth] ASC, [VersionNo] ASC) WHERE [IsDeleted] = 0')
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE object_id = OBJECT_ID(N'[Erp_BudgetActualClose]') AND name = N'Erp_BudgetActualClose_IX1')
EXEC(N'SET QUOTED_IDENTIFIER ON; CREATE UNIQUE INDEX [Erp_BudgetActualClose_IX1] ON [Erp_BudgetActualClose] ([CompanyId] ASC, [FiscalYear] ASC, [FiscalMonth] ASC) WHERE [IsCurrent] = 1 AND [IsDeleted] = 0')
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualClose_Erp_Company]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualClose]'))
ALTER TABLE [Erp_BudgetActualClose] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualClose_Erp_Company] FOREIGN KEY ([CompanyId])
REFERENCES [Erp_Company] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualClose_Erp_Company]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualClose]'))
ALTER TABLE [Erp_BudgetActualClose] CHECK CONSTRAINT [FK_Erp_BudgetActualClose_Erp_Company]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualClose_Erp_Workplace]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualClose]'))
ALTER TABLE [Erp_BudgetActualClose] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualClose_Erp_Workplace] FOREIGN KEY ([WorkplaceId])
REFERENCES [Erp_Workplace] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualClose_Erp_Workplace]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualClose]'))
ALTER TABLE [Erp_BudgetActualClose] CHECK CONSTRAINT [FK_Erp_BudgetActualClose_Erp_Workplace]
GO

IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]') AND type IN (N'U'))
BEGIN
CREATE TABLE [Erp_BudgetActualCloseItem] (
[RecId] [dbo].[UdtRecId] IDENTITY (1, 1) NOT NULL
,[CompanyId] [dbo].[UdtInt32] NULL
,[CloseId] [dbo].[UdtRecId] NOT NULL
,[SourceItemId] [dbo].[UdtRecId] NULL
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
,CONSTRAINT [PK_Erp_BudgetActualCloseItem] PRIMARY KEY CLUSTERED ([RecId] ASC)
WITH (PAD_INDEX = OFF, STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON) ON [PRIMARY]
) ON [PRIMARY]
END
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]') AND name = N'Erp_BudgetActualCloseItem_IX0')
CREATE INDEX [Erp_BudgetActualCloseItem_IX0] ON [Erp_BudgetActualCloseItem] ([CloseId] ASC, [ItemType] ASC, [FiscalMonth] ASC)
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Company]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Company] FOREIGN KEY ([CompanyId])
REFERENCES [Erp_Company] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Company]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Company]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_BudgetActualClose]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_BudgetActualClose] FOREIGN KEY ([CloseId])
REFERENCES [Erp_BudgetActualClose] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_BudgetActualClose]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_BudgetActualClose]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_GLAccount]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_GLAccount] FOREIGN KEY ([AccountId])
REFERENCES [Erp_GLAccount] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_GLAccount]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_GLAccount]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_CostCenter]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_CostCenter] FOREIGN KEY ([CostCenterId])
REFERENCES [Erp_CostCenter] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_CostCenter]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_CostCenter]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Project]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Project] FOREIGN KEY ([ProjectId])
REFERENCES [Erp_Project] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Project]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Project]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Department]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Department] FOREIGN KEY ([DepartmentId])
REFERENCES [Erp_Department] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Department]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Department]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_CurrentAccount]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_CurrentAccount] FOREIGN KEY ([CurrentAccountId])
REFERENCES [Erp_CurrentAccount] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_CurrentAccount]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_CurrentAccount]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Service]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Service] FOREIGN KEY ([ServiceCardId])
REFERENCES [Erp_Service] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Service]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Service]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Meta_UnitSet]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Meta_UnitSet] FOREIGN KEY ([UnitId])
REFERENCES [Meta_UnitSet] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Meta_UnitSet]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Meta_UnitSet]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Inventory]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Inventory] FOREIGN KEY ([InventoryId])
REFERENCES [Erp_Inventory] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Inventory]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Inventory]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Category]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Category] FOREIGN KEY ([CategoryId])
REFERENCES [Erp_Category] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_Category]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_Category]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Meta_Forex]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Meta_Forex] FOREIGN KEY ([ForexId])
REFERENCES [Meta_Forex] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Meta_Forex]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Meta_Forex]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_BudgetMainGroup]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_BudgetMainGroup] FOREIGN KEY ([BudgetGroupId])
REFERENCES [Erp_BudgetMainGroup] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_Erp_BudgetMainGroup]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_Erp_BudgetMainGroup]
GO

IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_BudgetReport]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] WITH CHECK ADD CONSTRAINT [FK_Erp_BudgetActualCloseItem_BudgetReport] FOREIGN KEY ([BudgetReportId])
REFERENCES [Erp_BudgetMainGroup] ([RecId])
GO
IF EXISTS (SELECT * FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[FK_Erp_BudgetActualCloseItem_BudgetReport]') AND parent_object_id = OBJECT_ID(N'[Erp_BudgetActualCloseItem]'))
ALTER TABLE [Erp_BudgetActualCloseItem] CHECK CONSTRAINT [FK_Erp_BudgetActualCloseItem_BudgetReport]
GO

IF COL_LENGTH(N'Erp_BudgetActualCloseItem', N'ReceiptNo') IS NULL
ALTER TABLE [Erp_BudgetActualCloseItem] ADD [ReceiptNo] nvarchar(100) NULL
GO
