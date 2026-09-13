/*
    bkz. REST-320 Faz 3 - şube hacim üreteci (YALNIZ GELİŞTİRME/ÖLÇÜM).

    Ne yapar: veritabanındaki KAPALI siparişleri şablon alıp geçmişe doğru çoğaltır ve
    bir yıllık gerçekçi bir sipariş geçmişi üretir. Amaç bootstrap paketinin boyutunu ve
    hazırlama/indirme/uygulama sürelerini ölçebilmek; üretim verisi taklit etmek değil.

    Neden domain üzerinden bir seeder değil: 12 ay x 150 sipariş ~ 55.000 sipariş demek.
    OrderManager üzerinden üretmek hem saatler sürer hem de kasa/iş günü/stok kurallarına
    takılır. Ölçüm için gereken şey satırların DAĞILIMI ve HACMİ; ikisini de şablon
    çoğaltması koruyor (satır/sipariş, modifiye/satır, ödeme/sipariş oranları sabit kalır).

    ÇALIŞTIRMADAN ÖNCE: bunu üretim veritabanında ÇALIŞTIRMA. Ölçüm için veritabanının
    bir kopyasını al (BACKUP/RESTORE) ve kopyada çalıştır.

    Kullanım (sqlcmd):
        sqlcmd -S localhost -E -C -I -d <KopyaVeritabani> \
               -v TargetOrderCount=54750 Months=12 \
               -i etc/volume-seed/seed-branch-volume.sql
*/

SET NOCOUNT ON;

DECLARE @TargetOrderCount int = CAST('$(TargetOrderCount)' AS int);
DECLARE @Months int = CAST('$(Months)' AS int);

DECLARE @now datetime2 = SYSUTCDATETIME();
DECLARE @windowStart datetime2 = DATEADD(MONTH, -@Months, @now);
DECLARE @windowMinutes int = DATEDIFF(MINUTE, @windowStart, @now);

/* Şablon: kapalı siparişler. Açık sipariş çoğaltmak cutover önkoşulunu bozardı. */
DECLARE @templateCount int = (SELECT COUNT(*) FROM Order_Orders WHERE Status = 2 AND IsDeleted = 0);

IF @templateCount = 0
BEGIN
    RAISERROR('Şablon alınacak kapalı sipariş yok; önce dev verisi gerekiyor.', 16, 1);
    RETURN;
END

DECLARE @existing int = (SELECT COUNT(*) FROM Order_Orders);
DECLARE @rounds int = CASE WHEN @TargetOrderCount <= @existing THEN 0
                           ELSE CEILING((@TargetOrderCount - @existing) * 1.0 / @templateCount) END;

PRINT CONCAT('Şablon sipariş: ', @templateCount, ' | mevcut: ', @existing, ' | tur: ', @rounds);

IF @rounds = 0
BEGIN
    PRINT 'Hedef zaten karşılanıyor.';
    RETURN;
END

/* Sipariş numarası çakışmasın: mevcut en büyük sayısal soneki bul. */
DECLARE @numberSeed int = ISNULL((SELECT MAX(TRY_CAST(RIGHT(OrderNumber, 9) AS int)) FROM Order_Orders), 0) + 1;

/* Şablon BİR KEZ sabitlenir: kopyalar şablona girerse her tur ikiye katlanır ve
   sipariş numarası üretimi çakışır. */
IF OBJECT_ID('tempdb..#template') IS NOT NULL DROP TABLE #template;

SELECT o.Id AS OldId, ROW_NUMBER() OVER (ORDER BY o.Id) AS Seq
INTO #template
FROM Order_Orders o
WHERE o.Status = 2 AND o.IsDeleted = 0;

DECLARE @round int = 1;

WHILE @round <= @rounds
BEGIN
    /* Tur başına eşleme: şablon sipariş -> yeni kimlik ve pencereye dağıtılmış yeni zaman. */
    IF OBJECT_ID('tempdb..#map') IS NOT NULL DROP TABLE #map;

    SELECT
        t.OldId,
        NEWID() AS NewId,
        DATEADD(MINUTE, ABS(CHECKSUM(NEWID())) % @windowMinutes, @windowStart) AS NewTime,
        t.Seq
    INTO #map
    FROM #template t;

    INSERT INTO Order_Orders (
        Id, OrderNumber, TotalAmount, TenantId, OrganizationUnitId, ExtraProperties,
        ConcurrencyStamp, CreationTime, CreatorId, LastModificationTime, LastModifierId,
        IsDeleted, DeleterId, DeletionTime, Status, ServiceType, TableId, TotalTaxAmount,
        SalesChannel, ClosedAt, OwnerOrganizationUnitId, OwnershipAcquiredAt, OwnershipVersion,
        CatalogVersion, TerminalId)
    SELECT
        m.NewId,
        LEFT(CONCAT('V', @numberSeed + (@round - 1) * @templateCount + m.Seq), 32),
        o.TotalAmount, o.TenantId, o.OrganizationUnitId, o.ExtraProperties,
        NEWID(), m.NewTime, o.CreatorId, m.NewTime, o.LastModifierId,
        0, NULL, NULL, o.Status, o.ServiceType, o.TableId, o.TotalTaxAmount,
        o.SalesChannel, DATEADD(MINUTE, 40, m.NewTime), o.OwnerOrganizationUnitId,
        o.OwnershipAcquiredAt, o.OwnershipVersion, o.CatalogVersion, o.TerminalId
    FROM #map m
    JOIN Order_Orders o ON o.Id = m.OldId;

    /* Satırlar: Id identity, yeniden üretilir; satır içi sıra (Position) korunur. */
    IF OBJECT_ID('tempdb..#lineMap') IS NOT NULL DROP TABLE #lineMap;
    CREATE TABLE #lineMap (OldLineId int, NewLineId int);

    MERGE INTO Order_OrderLines AS target
    USING (
        SELECT l.*, m.NewId AS NewOrderId
        FROM Order_OrderLines l
        JOIN #map m ON m.OldId = l.OrderId
    ) AS source
    ON 1 = 0
    WHEN NOT MATCHED THEN
        INSERT (Quantity, UnitPrice, LineTotal, OrderId, UnitCost, FiredAt, Status, WasteReason,
                WasteReasonNote, ProductVariantId, DiscountAmount, TaxAmount, TaxRate,
                ModifierChargeAmount, CampaignId, DeliveredAt, ReadyAt, PreparationStartedAt)
        VALUES (source.Quantity, source.UnitPrice, source.LineTotal, source.NewOrderId, source.UnitCost,
                source.FiredAt, source.Status, source.WasteReason, source.WasteReasonNote,
                source.ProductVariantId, source.DiscountAmount, source.TaxAmount, source.TaxRate,
                source.ModifierChargeAmount, source.CampaignId, source.DeliveredAt, source.ReadyAt,
                source.PreparationStartedAt)
    OUTPUT source.Id, inserted.Id INTO #lineMap (OldLineId, NewLineId);

    INSERT INTO Order_OrderLineModifierSelections (OrderLineId, Position, ModifierGroupId, ModifierOptionId, Name, ExtraCharge)
    SELECT lm.NewLineId, s.Position, s.ModifierGroupId, s.ModifierOptionId, s.Name, s.ExtraCharge
    FROM Order_OrderLineModifierSelections s
    JOIN #lineMap lm ON lm.OldLineId = s.OrderLineId;

    /* Ödeme kasa oturumuna bağlı: oturum çoğaltılmadığı için mevcut oturuma bağlı kalır. */
    INSERT INTO Order_Payments (Id, OrderId, Type, Amount, PaidAt, Tip, CashSessionId, ReceivedByUserId, TenantId)
    SELECT NEWID(), m.NewId, p.Type, p.Amount, m.NewTime, p.Tip, p.CashSessionId, p.ReceivedByUserId, p.TenantId
    FROM Order_Payments p
    JOIN #map m ON m.OldId = p.OrderId;

    IF @round % 25 = 0
    BEGIN
        DECLARE @progress nvarchar(200) = CONCAT('  tur ', @round, '/', @rounds,
            ' - toplam sipariş: ', (SELECT COUNT(*) FROM Order_Orders));
        RAISERROR(@progress, 0, 1) WITH NOWAIT;
    END

    SET @round = @round + 1;
END

DECLARE @summary nvarchar(400) = CONCAT(
    'BİTTİ. Sipariş: ', (SELECT COUNT(*) FROM Order_Orders),
    ' | satır: ', (SELECT COUNT(*) FROM Order_OrderLines),
    ' | modifiye: ', (SELECT COUNT(*) FROM Order_OrderLineModifierSelections),
    ' | ödeme: ', (SELECT COUNT(*) FROM Order_Payments));

PRINT @summary;
