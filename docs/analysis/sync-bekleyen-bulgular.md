# Senkron dönüşümü — bekleyen bulgular

> Kural (2026-10-08): Bir işin kapsamı Jira'daki metnidir. Çalışırken çıkan yeni bulgu işe
> eklenmez, buraya yazılır. Ne zaman ve hangi işte ele alınacağına Talip karar verir.

| # | Tarih | Bulgu | Durum | Nerede çıktı |
|---|---|---|---|---|
| B1 | 2026-10-08 | Yapılandırma kanalı, kutunun tanımadığı yeni bir ayar ya da özellik gelince büyük olasılıkla duruyor. Kutu tanımsız ayarı yazmaya çalışıyor; ABP tanımsız ayarda hata veriyor. **Doğrulanmadı** (kod okumasından çıkarım). | Karar bekliyor | REST-349 spec'i hazırlanırken |
| B2 | 2026-10-08 | `ConfigurationSnapshotHasher.cs` içindeki `Escape` metodunda `null` değer için dönen metin sabiti ham bir NUL (0x00) karakteri taşıyor. Git dosyayı ikili sayıyor: PR farkında bu dosyadaki değişiklik görünmez. Sabitin `"\0"` kaçışıyla yazılması gerekir; özet biçimi değişmez. **Doğrulandı** (bayt taraması: HEAD'de 3698. bayt `0x00`). | Karar bekliyor | REST-349 geliştirmesi, adım 2 |
| B3 | 2026-10-08 | Atlanan kayıt ve tanınmayan enum sayıları bulutta `BranchBoxChannelHealth` kaydına yazılıyor, ama kanal sağlığı sorgusu ve DTO'ları (`BranchBoxChannelHealthDtos`, `BranchBoxChannelHealthQuery`) bu iki alanı taşımıyor; arayüz göremez. **Doğrulandı** (kod okuması). | Karar bekliyor | REST-349 geliştirmesi, adım 5 |
| B4 | 2026-10-08 | Atlanan kayıt sayısı kutuda "kutu başladığından beri toplam"dır. Tanım kanalı her değişen snapshot'ı baştan uyguladığı için aynı atlanan kayıt her uygulamada yeniden sayılır; sayı "şu an kaç kayıt atlanıyor"u değil birikimi gösterir. Plan Risk 4 bu davranışı onayladı; ekran eklenirken yeniden değerlendirilmeli. **Doğrulanmadı** (davranış kod okumasından çıkarım). | Karar bekliyor | REST-349 geliştirmesi, adım 6 |
| B5 | 2026-10-08 | Bulutun protokol aralığı (`SyncProtocolOptions`) yapılandırma dosyasından okunmuyor; varsayılanlar kod sabitlerinden geliyor. İlk gerçek protokol yükseltmesinde `Current` ve `MinSupported` değerlerinin nereden geleceği (sabit mi, yapılandırma mı) kararlaştırılmalı. | Karar bekliyor | REST-349 geliştirmesi, adım 2 |
