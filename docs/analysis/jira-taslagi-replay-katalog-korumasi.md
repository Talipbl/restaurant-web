# Jira taslağı — replay katalog koruması

> Jira: REST-346 (2026-10-06). Kaynak: REST-341 geliştirmesi sırasında bulundu (spec 0003, plan risk 6).

**Tür:** Bug · **Üst kayıt:** REST-313 (E3) · **Etiketler:** branchbox, bug, offline-sync
**Bağlantı:** relates to REST-341

**Başlık:** [E3] Kesintide merkezde yapılan katalog değişikliği şubenin senkronunu süresiz durduruyor

## Beklenen hata

> **Durum: kod okumasıyla bulundu, yeniden üretilmedi.** İlk iş, senaryoyu replay entegrasyon
> testiyle göstermektir. Reçete kısmının aynı davranışı REST-341'de testle gösterildi
> (`ReplayStockConsumption_Tests.Ayarlar_kapaliyken_sonradan_degisen_tanim_replay_i_bugunku_gibi_reddetmeli`).

Bulut bir sipariş komutunu replay etmeden önce `ReplayCatalogGuard` çalışır. Komutun katalog
sürümünden (kutunun son eşitlediği katalog) sonra kiracıda **herhangi bir** kategori, ürün, varyant,
fiyat, şube satış durumu, bileşen, modifiye, menü, kampanya, departman ya da masa kaydı değişmişse
komut `Sync:Replay:CatalogMismatch` ile **kalıcı** reddedilir (`ReplayCatalogGuard.cs:24–32`).

- Kontrol ürüne özel değil: siparişte olmayan bir ürünün değişmesi de reddettirir.
- Ret kalıcı; kuyruk sıralı olduğu için sonraki komutlar `Sync:Replay:Blocked` alır. Dead-letter
  15 dakikada bir yeniden denenir ve değişiklik zamanı hep sonra kaldığı için her seferinde reddedilir.

## Senaryo

1. Kutu son katalog eşitlemesini 10:00'da yaptı; internet 10:05'te kesildi.
2. Şube 10:10'da sipariş açtı (katalog sürümü 10:00).
3. Merkez 10:20'de başka bir ürünün fiyatını değiştirdi.
4. İnternet 11:00'de geldi; bulut 10:10 siparişini `CatalogMismatch` ile reddeder, şubenin bütün
   senkronu durur.

## Karar gerektiren nokta

**Öneri:** Önce yeniden üretim testi; ardından kontrolü komutun kendi ürünlerine daraltmak. Tutar
sonucu (fiyat, kampanya) değiştiren bir değişiklik varsa reddetmek yerine, tüketim planında olduğu
gibi fiyatı da satır eklenirken dondurup kutudan taşımak ayrı bir tasarım kararıdır.

## Kabul kriterleri (taslak)

1. Yeniden üretim testi düzeltmeden önce kırmızı, sonra yeşil.
2. Siparişte bulunmayan bir ürünün kesinti sırasında değişmesi replay'i reddettirmez.
3. Siparişteki ürünün fiyatı kesinti sırasında değişirse davranış kararlaştırılan şekildedir (ret
   ya da kutunun fiyatı) ve şubenin kuyruğu süresiz durmaz.
