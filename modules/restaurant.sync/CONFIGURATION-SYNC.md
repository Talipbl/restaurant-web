# Yapılandırma senkron kanalı (REST-326)

Aktif bir şube kutusunun, bulutta yönetilen davranış ayarlarını **yeniden bootstrap
gerektirmeden** alması.

## Neden gerekti

Ayarlar, feature değerleri ve şube politikaları yalnız **başlangıç paketinde** taşınıyordu.
`BootstrapOrchestrator.RunOnceAsync` ise `identity.ActivationPending` false olduğunda
`NotNeeded` dönüp hiç koşmuyor — yani aktivasyondan sonra paket bir daha hiç uygulanmıyor.
Sonuç: merkezî bir ayar değişikliğinin aktif bir şubeye ulaşmasının **hiçbir yolu yoktu**.

Somut örnekler: `Inventory.AllowNegativeStock`, `Inventory.RejectSaleWithoutRecipe`,
`Order.OrderNumberFormat`, `Shared.TipsCountTowardCash`, `Shared.MaxPinUnlockAttempts`,
`BranchSecuritySettings.InactivityLockTimeoutMinutes`, `BranchDaySettings.DayStartHour`.
Hepsi satış ya da güvenlik davranışını değiştiriyor, hepsi şubede eski değerde kalıyordu.

## Kapsam

| Küme | Kaynak | Daraltma |
| --- | --- | --- |
| ABP Settings | `Setting`, `ProviderName = "T"` | `ConfigurationSyncConsts.SettingNamePrefixes` |
| ABP Features | `FeatureValue`, `ProviderName = "T"` | kiracının tamamı |
| Şube güvenliği | `BranchSecuritySettings` | kutunun şubesi (PK = OU kimliği) |
| Şube iş günü | `BranchDaySettings` | kutunun şubesi |

Ön ek listesi **başlangıç paketiyle ortaktır** (`BootstrapExportDefinitions.SettingNamePrefixes`
artık aynı sabite yönlendiriyor). İki liste ayrışsaydı, aktivasyondan sonraki ilk senkron
paketle gelmiş bir ayarı "fazlalık" sayıp silerdi.

Kapsam dışı kalan kiracı ayarları (ör. `Abp.Mailing.Smtp.Password`) kanala **hiç girmez**:
çalınan bir kutu sır taşımamalıdır.

## Neden delta değil, ayna

Delta modelinin iki ön koşulu da burada yok:

1. **ABP, değeri varsayılana eşitlenen ayarın satırını siler.** Yani "bu ayar sıfırlandı"
   sinyali üretecek bir satır geride kalmaz. Zaman damgasına dayalı bir delta tam da bu
   durumu kaçırırdı — REST-328'de katalogda tarif edilen tuzağın aynısı.
2. **`Setting` ve `FeatureValue` güvenilir bir değişiklik damgası taşımaz.**

Yapılandırma kümesi küçük (birkaç düzine satır) olduğu için tamamını taşımanın bedeli yok.
Karşılığında tombstone, sıra numarası, boşluk algılama ve full-resync mekanizmalarının
hiçbirine ihtiyaç kalmıyor: **her snapshot zaten tam kurtarmadır.**

## Akış

```
kutu                                   bulut
 │  POST /api/sync/configuration
 │  { BoxId, Credential, ProtocolVersion, KnownHash }
 ├──────────────────────────────────────►
 │                                        kutuyu doğrula (kayıt + sır + Active)
 │                                        kiracıyı KUTUNUN KAYDINDAN çöz
 │                                        bayrak kapalıysa → IsEnabled=false, gövde yok
 │                                        kapsamı oku → Hash hesapla
 │                                        KnownHash == Hash ise → IsUnchanged=true, gövde yok
 │  ◄──────────────────────────────────────
 │  tek transaction:
 │    ayna uygula (yaz + fazlalığı sil)
 │    özeti YERELDE yeniden hesapla
 │    tutmuyorsa istisna → geri alma
 │    ConfigurationSyncState.RecordSuccess(version, hash)
 │  commit
```

Watermark (`AppliedHash`) **yalnızca** uygulama commit edildikten sonra yazılır. Kısmi
uygulama kabul edilmez.

## Protokol aralığı ve eski kutu toleransı

Bulut kutunun protokol sürümünü `[MinSupported, Current]` aralığıyla kontrol eder
(`SyncProtocolOptions`, kanal adı `Configuration`; varsayılan 1/1) ve yanıtı **kutunun sürümüyle**
verir. İçerik özeti de kutunun sürümüyle hesaplanır (`ConfigurationSnapshotHasher.Compute(..., protocolVersion)`):
kutu özeti kendi sürümüyle yeniden hesapladığı için iki taraf aynı sürümle hesaplamak zorundadır.
Bulut kendi sürümüyle hesaplasaydı eski kutunun özet doğrulaması her turda düşerdi.

Aralığın dışındaki kutuya snapshot üretilmez; yanıt bulutun `Current` sürümünü taşır. Kutu bunu
kendi sürümünden büyük görürse `Sync:Protocol:BoxOutdated` hata kodunu kanal raporuna yazar ve
`AppliedHash` ilerlemez. Kutunun yazılım sürümü değişince ilk tur `KnownHash` olmadan gider; bulut
tam gövdeyi gönderir ve sürüm uygulama başarılı olunca `ConfigurationSyncState`'e yazılır.

## Kurtarma

| Durum | Davranış |
| --- | --- |
| Bulut erişilemez | `RecordFailure`; `AppliedHash` korunur, kutu elindeki yapılandırmayla çalışır |
| Özet uyuşmazlığı | İş birimi geri alınır, watermark ilerlemez, sonraki tur tam gövdeyi çeker |
| Sürüm geriye gitti | `ConfigurationVersionWentBackwards`; eski snapshot uygulanmaz |
| Sözleşme uyuşmazlığı | Snapshot üretilmez; kutu `IsProtocolMismatch` ile ayırt eder. Bulutun sürümü kutununkinden büyükse `IsBoxOutdated`: çözüm kutu yazılımını güncellemektir |
| Kutu iptal edilmiş | Kimlik deposuna işlenir, döngü durur |
| Uzun çevrimdışılık | Ek bir "catch-up" yolu YOK — bağlantı dönünce ilk tur zaten tam yapılandırmayı getirir |

## Özellik bayrağı

`SyncSettings.ConfigurationSyncEnabled`, kiracı bazında, **varsayılan kapalı**.

Bayrak **bulutta** değerlendirilir. Kutuda değerlendirilseydi kilitlenirdi: bayrağın kendisi
de bir kiracı ayarı olduğu için, kanalı açmak için kanalın çalışıyor olması gerekirdi.
Kapatmak bir geri alma yoludur — kanal durur, kutu elindeki yapılandırmayla çalışmaya devam
eder; kapatmak kutudaki ayarları geri almaz.

## Gözlemlenebilirlik

`ConfigurationSyncState` (şube başına tek satır, bulutta boş kalır): `AppliedHash`,
`LastSyncedVersion`, `LastAttemptAt`, `LastSuccessAt`, `LastError`,
`ConsecutiveFailureCount`. Kutunun `/api/branchbox/status` ucu bunları
`ConfigurationHash`, `ConfigurationVersion`, `ConfigurationLastSuccessAt`,
`IsConfigurationStale` alanlarıyla yayınlar. Heartbeat'e taşınması REST-330'un konusudur.

## Bilinen sınır

Kanal **kiracı düzeyi** ayarları taşır. ABP'de şube (OrganizationUnit) düzeyi bir setting
sağlayıcısı yoktur; şubeye özgü politikalar bu yüzden ayrı entity'lerdir
(`BranchSecuritySettings`, `BranchDaySettings`) ve snapshot'ta ayrı alanlar olarak durur.
Yeni bir şube politikası eklenirse snapshot DTO'suna, özet hesabına ve aynaya **üçüne birden**
eklenmelidir; özete eklenmeyen bir alan değiştiğinde kanal "değişmedi" der ve şubeye hiç
ulaşmaz.
