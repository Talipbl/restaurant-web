# ADR 0012 — Bulut, kutunun ürettiği durumu yeniden hesaplamadan yansıtır; kutu bilmediği veriyi atlar

- Status: Accepted
- Date: 2026-10-08

## Context

Şube kutusu vardiya boyunca şubenin tek yazarıdır (sipariş, ödeme, kasa, iş günü, stok
hareketleri). Kutuda yapılan işlem buluta iki aşamada gidiyordu. Önce kutu, çağrılan uygulama
servisi metodunu argümanları ve sonucuyla birlikte outbox'a yazıyordu. Sonra bulut aynı metodu
kendi veritabanında **yeniden çalıştırıyor** ve sonucu kutununkiyle alan alan karşılaştırıyordu.
Herhangi bir iş kuralı hatası kalıcı ret sayılıyordu. Sıra şube genelinde tutulduğu için tek bir
ret şubenin bütün kuyruğunu durduruyordu.

Bu model, kutuda fiziksel olarak gerçekleşmiş işleri bulutun o anki verisiyle yeniden
yargılıyordu. Sahada ve testte görülen ya da kod okumasıyla bulunan retler:

- Kesinti sırasında kiracıda herhangi bir katalog satırı değiştiyse sipariş reddediliyordu.
  Ürün maliyetini güncelleyen arka plan işi de bu kontrolü tetikliyor: başka bir şubedeki mal
  kabul bile yeterli (kod okumasıyla bulundu, testle yeniden üretilmedi).
- Kutu ile bulut farklı kod sürümündeyken tutarı değiştiren her düzeltme sonuç uyuşmazlığı
  üretiyordu.
- Kesintide pasifleştirilen kullanıcının ya da ürünün satışı reddediliyordu.
- Rastgele üretilen kimlikler iki tarafta farklı çıkıyordu (REST-345).
- Bulut, reçeteyi kutunun değil kendi güncel sürümüyle çözüyordu (REST-341).

Bunlar tek tek düzeltildi (ADR 0010, deterministik kimlik, dondurulmuş tüketim planı). Ama her
düzeltme domain koduna bir "replay'deysen kutunun değerini kullan" dalı ekledi. Bu dallar yaklaşık
50 yere ulaştı. Her uygulama servisi metodu örtük bir senkron sözleşmesi hâline geldi: replay
argümanları parametre adıyla eşlediği için bir parametrenin adını değiştirmek bile sahadaki eski
kutuların komutlarını kalıcı olarak reddettirir.

Aşağı kanalda (buluttan kutuya) satır ve DTO düzeyinde okuma zaten toleranslı: kutu yalnızca
kendi EF modelinde olan alanları yazıyor. Ama bunun üstündeki birkaç kontrol, eski sürümdeki
kutuyu yeni buluta karşı durduruyor:

- protokol sürümünün eşitlikle karşılaştırılması,
- yapılandırma özetinin protokol sürümünü içermesi,
- bilinmeyen entity tipinin reddedilmesi,
- kayıt sayısının eşitlikle karşılaştırılması.

Ayrıntılı envanter: `docs/analysis/replay-olgu-alimi-analizi.md` ve `docs/analysis/sync-donusum-plani.md`.

## Decision

**Yukarı kanal.**

- Kutu, şube adına yazdığı aggregate'in son durumunu iş işlemiyle aynı transaction içinde
  outbox'a yazar. Yakalama EF `SaveChanges` sırasında yapılır, uygulama servisi metoduna bağlı
  değildir.
- Bulut bu durumu kendi tablolarına yansıtır. İş kuralı çalıştırmaz, fiyat, vergi ya da maliyet
  hesaplamaz, yetkiyi yeniden sormaz.
- Bulut olayı yalnız üç durumda kalıcı olarak reddeder: zarf bozuksa, kutu kimliği
  doğrulanmıyorsa, bütünlük özeti tutmuyorsa. İş kuralı açısından tutarsız bir durum (fiyat
  katalogdan farklı, kullanıcı şu an pasif) uygulanır ve mutabakat kaydı olarak işaretlenir.
- Sıra aggregate akışı bazında tutulur. Bekletilen bir akış diğer akışları durdurmaz.

**Olayın biçimi.**

- Olay, aggregate'in EF satır biçimindeki durumudur. Değerler EF sütun adıyla tutulur, owned
  çocuklar iç içe gelir. Bu, başlangıç paketinin kullandığı `BootstrapRow` biçimidir.
- Sipariş, kasa oturumu, iş günü ve belge tipli envanter işlemleri (sayım, transfer, üretim, mal
  kabul, tedarikçi iadesi) durum anlık görüntüsü olarak akar. Stok hareketleri eklemeli bir defter
  olduğu için tek tek olay olarak akar.

**Olay yükseltme ve varsayılan değer.**

- Kutu, bildiği her alanı yazar; `null` değerler de yazılır. Böylece olayda bir alanın hiç
  olmaması "kutu bu alanı tanımıyor" anlamına gelir.
- Geliştirici, eksik alanın alacağı varsayılan değeri entity'nin model creation'ında, şemaya
  dokunmayan bir işaretle tanımlar (ör. `HasSyncDefault(0m)`). Projektör bu değeri EF
  metadata'sından okur. Varsayılan için ayrı bir sınıf yazılmaz.
- Projektör eksik alanı şöyle doldurur: varsayılanı işaretli alana o değeri yazar; nullable alana
  `null` yazar. İkisi de değilse olayı o aggregate'in akışında bekletir ve mutabakat kaydı açar.
- Yukarı akan bir entity'de alanın adı, tipi ya da anlamı değişirse geliştirici bir upcaster
  yazar. Upcaster eski sürümün satırını yeni sürüme çevirir. Alanın anlamı aynı adla asla
  değiştirilmez.
- Bulut, tanımadığı **yeni** bir olay sürümünü geçici retle bekletir. Önce bulut güncellenir,
  sonra kutular.

**Satır kimliği.** Geliştirici `OrderLine`'a kutuda üretilen bir `LineKey` (Guid) ekler.
Projektör sipariş satırlarını bu anahtarla eşleştirir. `OrderLine.Id` her veritabanında yerel
kalır.

**Aşağı kanal.**

- Snapshot polling ve delta senkronu olduğu gibi kalır.
- Kutu bilmediği alanı, entity tipini ve değişiklik türünü atlar ve atladığını kanal sağlığına
  raporlar.
- Bulut, kutunun protokol sürümünü eşitlikle değil, desteklenen bir aralıkla kontrol eder.
- Kutu sürümü değişince her aşağı kanal bir kez tam eşitleme yapar. Böylece eski sürümün attığı
  veri, güncellemeden sonra kutuya gelir.

**Sınır.** Merkez, şubenin sahip olduğu bir aggregate'i değiştirmek isterse doğrudan yazmaz;
kutuya komut gönderir (`BranchCommand`). Kararı kutu verir, sonuç yeni bir durum olarak yukarı
akar.

Bu ADR, ADR 0010'un yerine geçer. ADR 0010'un ilkesi ("bulut kutunun stok kararını geri
çevirmez") burada bütün iş kararlarına genişletilmiştir.

## Consequences

**Kazanılanlar:**

- Kutuda fiilen gerçekleşmiş bir iş, iş kuralı yüzünden buluta girmekten alıkonmaz. Şubenin
  kuyruğu bir siparişin sorunu yüzünden durmaz.
- Domain senkronu bilmez. Replay dalları, katalog koruması, sonuç karşılaştırması ve satır kimliği
  eşlemesi silinir. Yeni özellik yazarken "bulutta da aynı sonucu verir mi?" sorusu ortadan kalkar.
- Kutu ile bulutun farklı kod sürümünde çalışması tutar uyuşmazlığı üretmez, çünkü bulut
  hesaplamaz.
- Uygulama servislerinde yapılan refactor (parametre adı, metot bölme) senkronu etkilemez.
- Projektör hatası düzeltilebilir: olaylar saklandığı için hata düzeltilip ilgili aggregate'ler
  yeniden yansıtılır. Eski modelde replay hatası kalıcı ret ve elle mutabakat demekti.
- Varsayılan değer ve zorunluluk bilgisi tek yerde, entity modelinde durur.
- Bulut güncellemesi eski kutuların aşağı kanalını durdurmaz.

**Bedeller:**

- **Sözleşme entity'ye bağlanır.** Yukarı akan bir entity'de alan adı değiştirmek bir upcaster
  gerektirir. Bunu fark ettirmek için yukarı akan aggregate'lerin EF şekli üzerinde bir şema
  anlık görüntü testi tutulur. Test, her şekil değişikliğinde kırılır ve bilinçli onay ister.
- **Projektör ikinci bir yazma yoludur.** Bir alanın yansıtılmaması bulutta sessiz veri
  eksikliği üretir. Buna karşı her fazın bitti ölçütü, kutuda ve bulutta oluşan aggregate'i EF
  metadata'sı üzerinden alan alan karşılaştıran uçtan uca eşitlik testidir.
- **Bulut olay işleyicilerinin her biri sınıflanmak zorundadır:** projeksiyonda çalışır ya da
  çalışmaz. Sınıflanmamış işleyiciyi bir tarama testi yakalar.
- **Bulut kutuya güvenir.** Kimliği doğrulanmış ama ele geçirilmiş bir kutu sahte satış
  yazabilir. Koruma kutu kimliği, revoke ve arka plan mutabakatıdır. Bu risk bilinçli olarak
  kabul edilir; mali gerçeklik zaten şubedeki ÖKC'dedir.
- **Merkez, şube verisini yalnız kutuya komutla düzeltebilir.** Kutu kapalıyken düzeltme bekler.
- **Olay, iş anlamı taşıyan bir olay değil bir durum kopyasıdır.** Raporlama ve mutabakat için
  yeterli, ama "satır eklendi, sonra iptal edildi" gibi bir geçmişi yalnız stok hareketleri taşır.
- **Toleranslı okuma veri kaybını sessiz yapar.** Kutu güncellenene kadar atlanan veri kutuda
  yoktur. Bunu tam eşitleme ve atlanan sayının raporlanması sınırlar, ortadan kaldırmaz.
- **Dönüşüm büyüktür.** 36 replay komutu fazlara bölünerek taşınır. Geçiş boyunca eski ve yeni
  yol aynı göndericide birlikte yaşar.
- **İşaretin bir bilinmeyeni var.** Şemaya dokunmayan işaretin EF model snapshot'ına girip boş
  migration üretip üretmediği doğrulanmadı. Üretiyorsa işaret, model kurulduktan sonra bir
  convention ile eklenir; tanım yine model creation'da kalır.

## Alternatives considered

- **Replay'i koruyup "kutu kararı" moduna geçmek.** Bulut aynı servisleri çalıştırır, ama fiyat,
  vergi, maliyet, modifier, kampanya ve ürün kontrolleri kutunun sonucundan okunur. Sahadaki
  retleri büyük ölçüde azaltırdı ve küçük adımlarla yapılabilirdi. Kaybetti, çünkü domain'deki
  replay dallarını artırır ve uygulama servisi ile senkron arasındaki örtük sözleşmeyi korur:
  bakım maliyeti düşmez, yükselir.
- **Kutuya ayrı bir application katmanı yazmak.** Bulut kutunun sonucunu yeniden yargılamaya devam
  ettiği sürece retleri durdurmaz. Orkestrasyonu kopyalar ve iki tarafın zamanla birbirinden
  uzaklaşmasına yol açar. Akışı gerçekten farklı olan işler (PIN girişi, kesintide manuel kart
  tutarı) için kutuya özel servis yazmak bu ADR'yle çelişmez.
- **Açık sözleşme DTO'ları.** Entity refactor'ünü sözleşmeden ayırırdı. Kaybetti: kutu ve bulut
  aynı entity'leri ve aynı migration setini kullandığı için ayrı bir sözleşme katmanı kazanmadan
  maliyet ekler. Aggregate başına DTO, eşleme kodu ve DTO ile entity arasında ayrı bir eşitlik
  testi gerektirir. Ayrıca varsayılan değeri entity modelinden ayırırdı.
- **Varsayılan değer için EF `HasDefaultValue`.** Model creation'da tanımlanırdı. Kaybetti, çünkü
  bütün uygulamada yan etkisi var. EF, CLR varsayılanına eşit değeri (0, `false`) INSERT'e koymaz
  ve veritabanının varsayılanı yazılır: `HasDefaultValue(true)` tanımlı bir alana bilerek yazılan
  `false` sessizce `true` olur. Ayrıca her varsayılan, paylaşılan migration setine bir şema
  değişikliği ekler.
- **Çok yazarlı model (CRDT).** Domain invariant'ları ifade edilemediği için daha önce reddedildi
  (ADR.md, şube kutusu kararı).

## Revisit triggers

- Kutu ve bulutun ayrı migration setlerine geçmesi. Satır biçimi bu durumda çalışmaz; açık
  sözleşme DTO'larına geçilir.
- Eşitlik testine rağmen sahada yansıtılmayan bir alanın bulunması.
- Bir aggregate için upcaster sayısının 5'i geçmesi.
- Merkezin şube verisine doğrudan yazma ihtiyacının, kutuya komut gönderip beklemeyi işletme
  açısından kabul edilemez kılması.
- Olaylardan iş anlamı çıkaracak bir tüketicinin gelmesi (ör. olay tabanlı analitik). Durum
  kopyası buna yetmez.
- Bulutun kendisinin şube adına sipariş alması (çevrimiçi sipariş). O siparişlerin sahibi bulut
  olur; sahipliğin aggregate örneği bazında tutulduğu doğrulanmalıdır.
