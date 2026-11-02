# Senkron — satır kimliği envanteri

> Kaynak: spec 0009 (R7, AC-24), 2026-10-09. Kod taramasıyla çıkarıldı; her satır **Doğrulandı**
> (EF yapılandırması ve migration model snapshot'ı okunarak).

## Soru

Kutu, yazdığı aggregate'in durumunu olay olarak buluta gönderir (ADR 0012); bulut gövdeyi kendi
tablolarına yazar. Bir owned satırın kimliği her veritabanında ayrı üretiliyorsa, bulut gelen satırı
kendi kopyasıyla eşleyemez. Bu belge, yukarı akan aggregate'lerin owned satırlarını ve başka bir
satırın yerel kimliğine bakan alanları listeler.

## Owned satırlar

| Aggregate | Owned satır | Birincil anahtar | Satır anahtarı | Bulutta durum (spec 0009) |
|---|---|---|---|---|
| Sipariş | `OrderLine` | `int Id`, SQL Server identity | `LineKey` (Guid) — eklendi | Satır anahtarıyla eşlenir; `Id` her veritabanında yerel |
| Sipariş satırı | `OrderLineModifierSelection` | (`OrderLineId`, `Position`), identity yok | — | Sipariş satırının içinde gelir; sahibiyle birlikte yazılır |
| Mal kabul | `GoodsReceiptLine` | `int Id`, identity | `LineKey` (Guid) — eklendi (spec 0013) | Satır anahtarıyla eşlenir |
| Tedarikçi iadesi | `SupplierReturnLine` | `int Id`, identity | `LineKey` (Guid) — eklendi (spec 0013) | Satır anahtarıyla eşlenir |
| Sayım | `StockCountLine` | `int Id`, identity | `LineKey` (Guid) — eklendi (spec 0013) | Satır anahtarıyla eşlenir |
| Transfer | `StockTransferLine` | `int Id`, identity | `LineKey` (Guid) — eklendi (spec 0013) | Satır anahtarıyla eşlenir |
| Üretim | `ProductionOrderLine` | `int Id`, identity | `LineKey` (Guid) — eklendi (spec 0013) | Satır anahtarıyla eşlenir |
| Satınalma siparişi | `PurchaseOrderLine` | `int Id`, identity | `Id` eşleme anahtarı (spec 0013) | Satırı yalnız bulut oluşturur ve kutuya aynı kimlikle iner |

Ödeme, kasa oturumu, kasa hareketi, iş günü ve stok hareketinin owned satırı yoktur.

Satır anahtarı olmayan beş satır tipinin anahtarı yalnız `Id`'dir. Kutu bu değerleri başlangıç
paketinden sonra buluttan aldığı sayıdan devam ettirir (`BootstrapIdentityInsert`); bulut da kendi
sayısından devam eder. Aynı `Id` iki şubede farklı satırları gösterebilir. Bu yüzden bulut bu
satırları kutunun kimliğiyle yazamaz (bekleyen bulgu B14).

## Yerel satır kimliğine bakan alanlar

| Alan | Gösterdiği satır | Etki |
|---|---|---|
| `StockTransaction.OrderLineId` | `OrderLine.Id` | Stok hareketi olayı bulutta yansıtılınca kutunun satır kimliğini taşır; bulutta yanlış satırı ya da hiçbir satırı gösterir (bekleyen bulgu B12) |
| `OrderLineConsumptionPlan.OrderLineId` | `OrderLine.Id` | Aynı etki (B12) |
| `SupplierReturnLine.GoodsReceiptLineId` | `GoodsReceiptLine.Id` | Yanına `GoodsReceiptLineKey` eklendi; projektör bağı bulutun satırına çevirir (spec 0013) |

## Öneri (REST-355 için)

Beş satır tipine `OrderLine.LineKey` deseniyle satır anahtarı eklenir; yerel satır kimliğine bakan
üç alanın yanına bakılan satırın satır anahtarı eklenir ve projektör bağı bulutta satır anahtarıyla
çözer. Satır anahtarı işareti (`IsSyncMatchKey`) ve projektörün eşlemesi bu işte kuruldu; yeni satır
tipleri yalnız yapılandırma ve migration ister.
