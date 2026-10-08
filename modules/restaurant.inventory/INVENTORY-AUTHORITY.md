# Envanter yazma otoritesi

REST-329 sonrasında aktif BranchBox bulunan şubede operasyonel stok olgularının tek yazarı
kutudur. Mal kabul, stok sayımı, üretim emri, manuel stok hareketi, tedarikçi iadesi ve stok
transferi kutuda çalışır. Aynı işlemi bulut portalı başlatırsa bulut veritabanına doğrudan
yazmak yerine `BranchCommand` üretir.

Akış `bulut kuyruğu → kutu inbox → envanter AppService → sync outbox → bulut replay`
şeklindedir. Kutu komutu çalıştırırken tenant, şube, aktör ve yetki kapsamını yeniden
doğrular. Yerel domain değişikliği, inbox sonucu ve sync outbox aynı transaction sınırındadır.
Buluttaki komut, causation kimliği taşıyan replay başarıyla kabul edilmeden tamamlanmış sayılmaz.

Katalog, reçete, hammadde ve tedarikçi tanımları ile satınalma planlama bulut otoritesinde
kalır.

Satınalma siparişinin otoritesi **duruma göre** bölünür (REST-344, ADR 0011). Hazırlama, satır
düzenleme, onay ve gönderim buluttadır. Gönderilen sipariş tanım kanalıyla kutuya iner ve bundan
sonra yazarı şubedir: mal kabul, tam teslimde kapanış, elle kapatma ve iptal. Aktif kutulu şubede
bulut portalı gönderilmiş siparişi doğrudan kapatamaz ya da iptal edemez;
`Inventory.ClosePurchaseOrder` ve `Inventory.CancelPurchaseOrder` komutlarını bırakır. Teslim
alınmış mal varken gelen iptal kutuda reddedilir, böylece "iptal edilmiş siparişe mal kabul"
yarışı tek yazarda çözülür. Kanal kutudaki siparişi değiştirmez, yalnız eksik olanı ekler. Cross-branch raporlama da buluttadır. Transfer, tek veritabanı transaction'ı gibi ele
alınmaz: gönderim kaynak şubede, teslim alma hedef şubede kendi otoritesi altında gerçekleşen
iki ayrı olgudur; tekrarlar idempotency anahtarıyla tekilleştirilir.

Kanal `Sync.InventoryCommandRoutingEnabled` tenant ayarıyla varsayılan kapalıdır. Rollout'ta
önce migration ve kutu sürümü dağıtılır, ardından ayar pilot tenant için açılır.
