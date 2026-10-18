/*
    Başlangıç aktarımından sonra kimlik sayacı denetimi (YALNIZ GELİŞTİRME/ÖLÇÜM, REST-323 AC-35).

    Aktarım sipariş satırlarını bulutun kimlik değerleriyle yazar (IDENTITY_INSERT). Kutunun ilk yeni
    satırı aktarılan bir kimlikle çakışmamalı. Betik bunu gerçek bir eklemeyle sınar ve geri alır:
      1. Sipariş satırı tablosunun kimlik sayacını ve en büyük kimliği yazar.
      2. Transaction içinde var olan bir siparişin kopyasını yeni kimlikle, bir satırının kopyasını
         kimlik vermeden ekler ve üretilen satır kimliğini yazar.
      3. Transaction'ı geri alır; veritabanında iz kalmaz (kimlik sayacı ilerlemiş olabilir).

    Kanıt: SONUÇ satırı GEÇTİ ve yeni kimlik aktarılan en büyük kimlikten büyük.

    Kutu veritabanında, aktivasyondan sonra çalıştırılır:
        sqlcmd -S localhost -E -C -I -b -d <KutuVeritabani> -i etc/volume-seed/check-identity-after-bootstrap.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT OFF;

DECLARE @identCurrent bigint = IDENT_CURRENT('Order_OrderLines');
DECLARE @maxLineId bigint = (SELECT MAX(Id) FROM Order_OrderLines);
DECLARE @lineCount bigint = (SELECT COUNT_BIG(*) FROM Order_OrderLines);

PRINT CONCAT('Satır sayısı: ', @lineCount, ' | kimlik sayacı: ', @identCurrent, ' | en büyük kimlik: ', @maxLineId);

IF @maxLineId IS NULL
BEGIN
    RAISERROR('Kutuda sipariş satırı yok; aktarım satış geçmişini yazmamış.', 16, 1);
    RETURN;
END

/* Kaynak: aktarılmış ve en az bir satırı olan bir sipariş. */
DECLARE @sourceOrderId uniqueidentifier;
DECLARE @sourceLineId bigint;

SELECT TOP 1 @sourceOrderId = l.OrderId, @sourceLineId = l.Id
FROM Order_OrderLines l
ORDER BY l.Id DESC;

DECLARE @newOrderId uniqueidentifier = NEWID();
DECLARE @newOrderNumber nvarchar(32) = CONCAT('AC35-', LEFT(REPLACE(CONVERT(varchar(36), @newOrderId), '-', ''), 12));

/* Kolon listeleri şemadan okunur: betik sipariş tablolarına eklenen kolonlarla bozulmasın. */
DECLARE @orderColumns nvarchar(max), @orderValues nvarchar(max);
SELECT
    @orderColumns = STRING_AGG(CONVERT(nvarchar(max), QUOTENAME(c.name)), ', ') WITHIN GROUP (ORDER BY c.column_id),
    @orderValues = STRING_AGG(CONVERT(nvarchar(max),
        CASE c.name
            WHEN 'Id' THEN '@newOrderId'
            WHEN 'OrderNumber' THEN '@newOrderNumber'
            ELSE QUOTENAME(c.name)
        END), ', ') WITHIN GROUP (ORDER BY c.column_id)
FROM sys.columns c
WHERE c.object_id = OBJECT_ID('Order_Orders') AND c.is_identity = 0 AND c.is_computed = 0;

DECLARE @lineColumns nvarchar(max), @lineValues nvarchar(max);
SELECT
    @lineColumns = STRING_AGG(CONVERT(nvarchar(max), QUOTENAME(c.name)), ', ') WITHIN GROUP (ORDER BY c.column_id),
    @lineValues = STRING_AGG(CONVERT(nvarchar(max),
        CASE c.name
            WHEN 'OrderId' THEN '@newOrderId'
            WHEN 'LineKey' THEN 'NEWID()'
            ELSE QUOTENAME(c.name)
        END), ', ') WITHIN GROUP (ORDER BY c.column_id)
FROM sys.columns c
WHERE c.object_id = OBJECT_ID('Order_OrderLines') AND c.is_identity = 0 AND c.is_computed = 0;

IF OBJECT_ID('tempdb..#newLine') IS NOT NULL DROP TABLE #newLine;
CREATE TABLE #newLine (Id bigint);

DECLARE @sql nvarchar(max);
DECLARE @newLineId bigint;
DECLARE @error nvarchar(4000);

BEGIN TRANSACTION;
BEGIN TRY
    SET @sql = CONCAT(
        N'INSERT INTO Order_Orders (', @orderColumns, N') SELECT ', @orderValues,
        N' FROM Order_Orders WHERE Id = @sourceOrderId;');
    EXEC sp_executesql @sql,
        N'@newOrderId uniqueidentifier, @newOrderNumber nvarchar(32), @sourceOrderId uniqueidentifier',
        @newOrderId, @newOrderNumber, @sourceOrderId;

    SET @sql = CONCAT(
        N'INSERT INTO Order_OrderLines (', @lineColumns, N') OUTPUT inserted.Id INTO #newLine (Id) SELECT ', @lineValues,
        N' FROM Order_OrderLines WHERE Id = @sourceLineId;');
    EXEC sp_executesql @sql,
        N'@newOrderId uniqueidentifier, @sourceLineId bigint',
        @newOrderId, @sourceLineId;

    SET @newLineId = (SELECT MAX(Id) FROM #newLine);
END TRY
BEGIN CATCH
    SET @error = ERROR_MESSAGE();
END CATCH

IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;

IF @error IS NOT NULL
BEGIN
    PRINT CONCAT('SONUÇ: KALDI | ekleme hata verdi: ', @error);
    RAISERROR('AC-35: yeni sipariş satırı eklenemedi.', 16, 1);
    RETURN;
END

PRINT CONCAT('Yeni satır kimliği: ', @newLineId, ' (geri alındı)');

IF @newLineId > @maxLineId
    PRINT CONCAT('SONUÇ: GEÇTİ | yeni kimlik ', @newLineId, ' > aktarılan en büyük kimlik ', @maxLineId);
ELSE
BEGIN
    PRINT CONCAT('SONUÇ: KALDI | yeni kimlik ', @newLineId, ' <= aktarılan en büyük kimlik ', @maxLineId);
    RAISERROR('AC-35: kimlik sayacı aktarılan kimliklerin gerisinde.', 16, 1);
END
