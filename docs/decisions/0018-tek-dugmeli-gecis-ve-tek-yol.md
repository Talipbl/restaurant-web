# ADR 0018 — Kutu geçişi tek eylemle başlar, aktivasyon kendiliğinden yapılır; tek yol

- Status: Accepted
- Date: 2026-10-22

## Context
Bir şube kutusunu çalışır hâle getirmek yaklaşık 16 elle adım ve 4 ayar bayrağı istiyordu (REST-359,
spec 0017). Host geçişte üç ayrı eylem yürütüyordu: paketi hazırla, kutunun hazır olmasını izle,
aktive et. Şube bu sürenin tamamında satış yazamıyordu. Kurucu kiracı, şube ve kutu kimliğini ve bulut
adresini elle yazıyordu. `Devices.RequireBootstrapBeforeActivation` kapalıyken kutu geçmiş veri
aktarılmadan aktif oluyordu; yani iki ayrı yol vardı. Sistem canlıda değil, korunacak eski kutu yok.

ADR.md 2026-09-12 kaydı geçerliliğini korur: geçişi host yürütür, kiracı onayı kapıdır.

## Decision
Host geçiş için tek bir **Geçişi başlat** eylemi çalıştırır; eylem paket hazırlama ve aktivasyon
izinlerinin ikisini de ister. Bulut, kutuyu `Ready` yaptığı anda kutunun pakete bağlı ve iptal
edilmemiş bir kiracı onayı varsa kutuyu kendiliğinden aktive eder. Onayın süresi yalnız geçişi
başlatırken aranır.

Buna ek olarak:
- Her kutu enrollment sonrasında `Enrolled` olur ve geçişten geçer. `Devices.RequireBootstrapBeforeActivation`,
  `Devices.ChannelHealth.Enabled`, `Inventory.CaptureFrozenConsumptionPlans` ve
  `Inventory.UseFrozenConsumptionPlans` kaldırıldı; davranışları her zaman açıktır.
- Onay istemeyen doğrudan aktivasyon ucu (`POST api/host/devices/branch-boxes/{id}/activate`) silindi.
- İptal edilen geçiş `Syncing`/`Ready` kutuyu `Failed` yapar; Geçişi başlat oradan yeni paket hazırlar.
- Kutunun kimliği host ekranından indirilen kurulum dosyasıyla taşınır; her indirme yeni token üretir.

## Consequences
- Şubenin kilitli kaldığı süre kısalır: aktivasyon host'un ekranı izlemesini beklemez.
- Host'un aktivasyon için tek ayrı eylemi kalmaz. Kendiliğinden aktivasyon düşerse kutu `Ready` kalır,
  sebep kutu ekranında görünür ve aynı düğme aktivasyonu yeniden dener.
- Kendiliğinden aktivasyonun denetim kaydında taraf "makine"dir; geçişi başlatan host kullanıcısı şube
  kilidinden okunur, çünkü ABP host kullanıcısının kiracı kaydına `CreatorId` yazmaz.
- Plansız sipariş satırı artık açık hata verir; reçetesiz ürünün hatası satır eklenirken çıkar.
- Bayrakla geri alma yolu kalmadı; geri dönüş kod değişikliği gerektirir.

## Alternatives considered
- **Aktivasyonu host düğmesinde tutmak:** host'un `Ready` anını izlemesini ve kilidin o süre boyunca
  açık kalmasını gerektiriyordu; sadeleştirmenin amacına aykırı.
- **Aktivasyonu onay penceresine bağlamak:** 24 saati aşan bir aktarımda kutu `Ready`'de takılır, tek çıkış
  iptal olurdu. Bugünkü kural (süre yalnız başlatmada) korundu.
- **Bayrakları varsayılan açık bırakıp kodu tutmak:** iki yol ve test yükü sürerdi; canlı kutu olmadığı
  için korunacak bir şey yok.

## Revisit triggers
- Kiracı, aktivasyon anını kendisi seçmek isterse (ör. belirli bir saatte açılış).
- Sahada kendiliğinden aktivasyonun düştüğü ve `Ready`'de kalan kutu sayısı artarsa.
