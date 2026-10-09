# Spec 0009 — Kutuda olay yakalama, akış bazında gönderim ve bulutta yansıtma

- Status: Shipped
  <!-- 2026-10-09'da Talip'in kararıyla kapatıldı. Bir inceleme turu (13 bulgu) ve bir düzeltme turu
       yapıldı: gerçek işaretlenen 6 bulgu düzeltildi (dfefd6a..7c599e6). Düzeltme farkı yeniden
       incelenmedi, VERIFY yapılmadı. Gürültü (10, 11, 13) ve incelenecek (5, 6, 8, 9) bulgular
       docs/analysis/sync-bekleyen-bulgular.md B15–B20'de. -->
- Approved by / on: Talip, 2026-10-09 (altı karar: olay hattı ayarı varsayılan kapalı · eşitlik testi ayrı bulut veritabanı ve gerçek projektörle · kasa hareketi yeni olay tipi · liste testi komut yolu işaretlerini tarar · mutabakat yalnız eksik alan ve aktör işaretleri · satınalma siparişi gerekçeli istisna; öz-eleştiriden beş düzeltme: yeniden deneme süresi sayıyla · silme yalnız soft delete · kalıcı ret akışı yeniden denenmez · iş kuralı örneği pasif ürün · saklama süresi REST-353). Revizyon 1 — Talip, 2026-10-09, plan onayıyla: dört spec boşluğu kapatıldı (sahiplik bulutta kalır · akış sırası şube başına · bağlı aggregate eksikse geçici ret · kalıcı silme envanteri). Revizyon 2 — Talip, 2026-10-09, BUILD adım 2'de (R-07): satır anahtarı olmayan envanter belgeleri bulutta bekletilir (R14b, AC-57 daraltıldı, AC-57a)
- Mode: lite
- Plan: `specs/plans/0009-plan.md`
- Source: REST-351 + REST-352 (epic REST-347, fazlar F3 + F4; karar: `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`). İki iş Talip'in kararıyla (2026-10-09) tek spec'te ele alınır.

## Intent

Kutuda fiilen yazılan bir aggregate durumu, hangi uygulama servisi metodundan geldiğine
bakılmadan, iş işlemiyle aynı transaction içinde olaya dönüşür. Böylece yeni bir metodun olay
üretmeyi unutması mümkün olmaz. Kutu olayları aggregate akışı bazında gönderir: bir akışın
bekletilmesi şubenin diğer işlerini durdurmaz. Bulut olayı alır, eski biçimdeyse yükseltir, akış
sırasıyla ve iş kuralı çalıştırmadan kendi tablolarına aynen yansıtır; iş kuralı açısından tutarsız
durumu reddetmez, mutabakat işareti olarak kaydeder. Kutuda ve bulutta oluşan aggregate'in alan
alan aynı olduğunu bir uçtan uca eşitlik testi kanıtlar; bu test sonraki her fazın bitti ölçütüdür.

Bu iş hattı kurar ama sahada açmaz: şube ayarı varsayılan olarak kapalıdır, çünkü ayar açıkken
eski komut yolu da çalıştığı için bulutta aynı tablolara iki yazar olur. Hattın sahada açılması,
gölge mod ve siparişin taşınması REST-353'tür. Kasa ve gün (REST-354), envanter (REST-355), eski
yolun sökümü (REST-356) ve mutabakat ekranı (REST-300 / FED-181) bu işin konusu değildir.

## Terimler

Spec 0008'deki terimler (olay, gövde, zarf, olay tipi, şema sürümü, yukarı akan aggregate,
varsayılan işareti, yükseltici, okuma kararı, altın örnek) aynı anlamla kullanılır. Ek olarak:

- **Akış:** tek bir aggregate'in olayları; zarftaki `StreamId` ile tanınır (olay tipi + aggregate kimliği).
- **Olay yakalama:** kutuda, bir iş işleminin kaydedildiği anda değişen yukarı akan aggregate'ler
  için olay üretilmesi.
- **Olay outbox'ı:** kutuda gönderilmeyi bekleyen olayların tutulduğu yer.
- **Gönderici:** olay outbox'ındaki olayları buluta ileten kutu süreci.
- **Olay gelen kutusu:** bulutta alınan olayların tutulduğu yer.
- **Projektör:** olay gövdesini bulut tablolarına yazan bileşen.
- **Mutabakat işareti:** bulutun bir olayı uyguladığını ya da beklettiğini ama bir tutarsızlık
  gördüğünü söyleyen kayıt. Ret değildir.
- **Olay hattı ayarı:** şube bazında, olay yakalamayı, göndericiyi ve projeksiyonu açan ayar.
  Varsayılan: kapalı.
- **Komut yolu:** bugünkü yukarı kanal (`[SyncCommand]` metot kaydı, şube başına tek sıra, bulutta replay).
- **Satır anahtarı (`LineKey`):** sipariş satırının kutuda üretilen, her veritabanında aynı kalan kimliği.

## Requirements

### Kutu

**R1 — Olay yakalama.** Olay hattı ayarı açıkken, yukarı akan bir aggregate ya da onun owned
çocuğu eklenince, değişince ya da soft delete ile silinince kutu, iş işlemiyle aynı transaction içinde o aggregate
için tek olay yazar. Aynı kayıt işleminde aynı aggregate'e birden çok değişiklik olursa tek olay
yazılır. İş işlemi geri alınırsa olay da yazılmamış olur. Yakalama hiçbir uygulama servisi
metoduna bağlı değildir. Yukarı akan bir aggregate'in veritabanından kalıcı olarak silinmesi bu
işte olay üretmez. Plan aşamasındaki envantere göre listedeki hiçbir aggregate kutuda kalıcı
olarak silinmez (sipariş ve envanter belgeleri soft delete kullanır; kasa hareketi ve stok hareketi
hiç silinmez); yalnız owned satırlar (ör. sipariş satırı) silinir ve bu silme gövdeyle taşınır.

**R2 — Olayın içeriği.** Gövde, aggregate'in kayıttan sonraki durumudur (spec 0008 R3: bildiği her
alan, `null` dahil). Zarf, spec 0008 R1'deki alanları taşır. `StreamSeq` her akışta 1'den başlar ve
boşluksuz birer artar. `ActorUserId` ve `TerminalId` işlemi yapan kullanıcı ve terminaldir; işlem
bir merkez komutundan (`BranchCommand`) geliyorsa `CausationId` o komutun kimliğidir.

**R3 — Olay üretmeyen yazımlar.** Başlangıç paketinin içe aktarılması ve aşağı kanalların kutuya
yazdığı veri olay üretmez.

**R4 — Ayar kapalıyken.** Olay hattı ayarı kapalıyken kutu olay yazmaz ve göndermez; komut yolu
bugünkü gibi çalışır.

**R5 — Gönderici.** Gönderici olayları akış bazında sırayla gönderir: bir akışta önceki olay bulutta
kabul edilmeden sonraki gönderilmez. Bir akış beklerken ya da reddedilmişken diğer akışların
gönderimi sürer. Geçici retle karşılaşan akış komut yoluyla aynı kuralla yeniden denenir: ilk
bekleme 15 saniyedir, her denemede ikiye katlanır ve en çok 15 dakika olur. Kalıcı retle
karşılaşan akış durur, kendiliğinden yeniden denenmez ve kanal sağlığına raporlanır; çünkü bu
retlerin nedeni (zarf, kutu kimliği, bütünlük) aynı olay yeniden gönderilince değişmez.

**R6 — Satır anahtarı.** Kutu her yeni sipariş satırına bir satır anahtarı üretir. Satır anahtarı
satırın ömrü boyunca değişmez. Bu işten önce oluşmuş satırlar satır anahtarını veritabanı
güncellemesinde alır.

**R7 — Satır kimliği envanteri.** Siparişin dışındaki owned satırların (mal kabul, tedarikçi
iadesi, sayım, transfer, üretim satırları) ve yerel satır kimliğine bakan alanların (stok
hareketinin sipariş satırı, tüketim planının sipariş satırı, tedarikçi iadesi satırının mal kabul
satırı) satır anahtarı ihtiyacı analiz belgesine yazılır. Bu satırlara anahtar eklenmez.

### Yukarı akan aggregate listesi

**R8 — Liste tamlığı.** Kasa hareketi yeni bir olay tipi olarak listeye eklenir; şema anlık
görüntüsü ve v1 altın örneği vardır. Komut yolunda aggregate tipi bildiren her kutu işlemi listede
bir olay tipine eşlenir. Satınalma siparişi bu kuralın tek istisnasıdır: otoritesi duruma göre
değişir (ADR 0011) ve bu işte komut yoluyla akmaya devam eder. İstisna gerekçesiyle tek yerde yazılır.

### Bulut

**R9 — Alım ve kalıcı ret.** Bulut olayı yalnız şu üç durumda kalıcı olarak reddeder: zarf bozuk
(spec 0008 R5 adım 1), kutu kimliği doğrulanmıyor, bütünlük özeti tutmuyor. Kutu kimliği komut
yoluyla aynı kuralla doğrulanır: kutu bilinmiyor, iptal edilmiş, kiracısı ya da şubesi zarftakiyle
farklı, kimlik bilgisi geçersiz.

**R10 — Kiracı ve şube sınırı.** Gövdedeki (owned çocuklar dahil) kiracı ve şube değerleri,
doğrulanmış kutunun kiracısı ve şubesiyle aynı olmak zorundadır. Farklıysa olay kalıcı ret alır ve
hiçbir satır yazılmaz.

**R11 — İdempotentlik.** Aynı `EventId` ikinci kez gelirse bulut olayı yeniden uygulamaz ve kabul
yanıtı verir. Aynı `EventId` farklı bütünlük özetiyle gelirse kalıcı ret (neden: çakışma) verir.

**R12 — Akış sırası.** Bulut bir akışın olaylarını `StreamSeq` sırasıyla uygular. Sıra şube
başına tutulur: iki şubenin aynı aggregate için gönderdiği olaylar (ör. stok transferinin kaynak ve
hedef şubesi) ayrı sıralardır. Beklenen sıradan büyük bir `StreamSeq` gelirse olay geçici ret alır
ve akış eksik olay gelene kadar bekler. Bir akışın beklemesi diğer akışları etkilemez. İki şubenin
aynı aggregate'e yazdığı durumların birbirini ezmesi bu işte çözülmez (bekleyen bulgu B13).

**R12a — Bağlı aggregate.** Olay, bulutta henüz bulunmayan başka bir aggregate'e bağlıysa (ör.
ödeme, siparişi gelmeden) geçici ret alır ve kutu yeniden dener. Kendi gövdesinde şube alanı
olmayan olayın (ödeme) şube sınırı, bağlı olduğu aggregate'in bulutta kayıtlı şubesiyle kontrol
edilir; o aggregate başka bir şubeninse olay kalıcı ret alır.

**R13 — Okuma kararının uygulanması.** Bulut her olaya spec 0008 R5'teki okuma kararını uygular:
*uygulanabilir* → yansıtılır; *bekletilmeli* → akış bekler ve eksik alanların adıyla mutabakat
işareti açılır; *geçici ret* → kutu yeniden dener; *kalıcı ret* → olay uygulanmaz.

**R14 — Projeksiyon.** Projektör gövdeyi bulut tablolarına EF modeli üzerinden yazar: yeni
aggregate'i ekler, var olanı günceller, owned çocukları anahtarla eşler (sipariş satırlarını satır
anahtarıyla), gövdede olmayan çocuğu siler. Oluşturma ve değiştirme bilgileri (kim, ne zaman)
kutudaki değerdir. Projektör iş kuralı, fiyat, vergi, maliyet ya da yetki kontrolü çalıştırmaz.
Yansıtılan aggregate'in alanı eklenmiş bir alan listesine bağlı değildir: modeldeki her alan yazılır.

**R14a — Sahiplik bulutun otoritesidir.** Projektör sahiplik alanlarını (sahip şube, sahipliğin
alındığı zaman, sahiplik sürümü) yalnız aggregate bulutta ilk kez eklenirken gövdeden alır;
güncellemede bulutun değerini korur. Bulutta aggregate'in sahibi olayı gönderen şube değilse olay
uygulanmaz, akış bekler ve sahiplik mutabakat işareti açılır.

**R14b — Satır anahtarı olmayan belgeler.** Owned satırının kimliği her veritabanında ayrı üretilen
ve satır anahtarı taşımayan bir aggregate'in olayı (mal kabul, tedarikçi iadesi, sayım, transfer,
üretim) bulutta uygulanmaz: akış bekler ve "satır anahtarı yok" mutabakat işareti açılır. Gerekçe:
kutunun satır kimliği bulutta başka şubelerin satırlarıyla çakışır; yeni kimlik vermek tedarikçi
iadesinin mal kabul satırına bağını koparır. Bu belgelerin yansıtılması envanter fazına (REST-355)
kalır (bekleyen bulgu B14).

**R15 — Sahiplik ve merkez komutu.** Kapanmış ya da iptal edilmiş bir siparişin, kapanmış bir kasa
oturumunun ve kapanmış bir iş gününün olayı yansıtılınca bulut o aggregate'in şube sahipliğini
bırakır. Olayın `CausationId`'si bir merkez komutunu gösteriyorsa bulut o komutu tamamlandı olarak
işaretler; komut başka bir kutuya ya da şubeye aitse olay kalıcı ret alır.

**R16 — Olay işleyicileri.** Bulutta her yerel olay işleyicisi projeksiyon sırasında çalışır ya da
çalışmaz diye işaretlidir. İşaretsiz bir işleyici bir tarama testiyle yakalanır. Projeksiyon
sırasında "çalışmaz" işaretli işleyici çalışmaz.

**R17 — Mutabakat işaretleri.** Mutabakat işaretleri bugünkü senkron hata kaydıyla aynı yerde
tutulur; mutabakat ekranı tek kaynaktan okur. Bu işte üç işaret türü vardır:
- eksik alan: olay bekletildi; işaret eksik alanların adını taşır;
- aktör: olaydaki kullanıcı bulutta pasif ya da bulunamıyor; olay yine uygulanır;
- sahiplik: aggregate bulutta başka bir şubenin; olay bekletildi (R14a);
- satır anahtarı yok: belge bu işte yansıtılamıyor; olay bekletildi (R14b).

### Uçtan uca eşitlik

**R18 — Eşitlik testi.** Kutu tarafında bir senaryo çalışır; üretilen olaylar ayrı bir bulut
veritabanında projektörle uygulanır; iki veritabanındaki aggregate EF modeli üzerinden alan alan
(owned çocuklar dahil) karşılaştırılır. Elle tutulan bir alan listesi yoktur; modele eklenen yeni
alan kendiliğinden karşılaştırmaya girer. Yalnız her veritabanında yerel kalan alanlar (sipariş
satırının yerel kimliği, eşzamanlılık damgası) ve bulutun otoritesindeki sahiplik alanları (R14a)
karşılaştırma dışıdır ve bu istisna tek yerde
gerekçesiyle yazılır. Bulutta yansıtılan her olay tipi için (R14b'deki beş belge tipi dışında)
en az bir senaryo vardır.

## Constraints & out of scope

- Olay hattı ayarı varsayılan kapalıdır. Bu iş hiçbir şubede ayarı açmaz.
- Komut yolu (kayıt, sıra, replay) değişmez; ayar kapalıyken davranış bugünküyle aynıdır.
- Fiyatın katalogdan farklı olması ve kasa farkı kontrolleri bu işe girmez (REST-353, REST-354).
- Mutabakat ekranı kapsam dışıdır (REST-300 / FED-181).
- Satınalma siparişi olay olarak akmaz (R8 istisnası).
- Siparişin dışındaki satırlara satır anahtarı eklenmez (R7 yalnız envanterdir).
- Gerçek bir entity alanına varsayılan işareti konmaz; hiçbir olay tipinin şema sürümü 1'in üstüne çıkmaz.
- Tek şema ve tek migration seti kuralı korunur.
- Kutu ile bulutun veritabanı şeması aynıdır; projektör yalnız bulutta, olay yakalama yalnız kutuda çalışır.
- Kutuda gönderilmiş olayların saklama süresi bu işte kararlaştırılmaz (REST-353); ayar kapalı olduğu için olay birikmez.
- Boyut: iş büyüktür; plan kutu, liste, bulut ve eşitlik testi olarak fazlara bölünür.

## Acceptance criteria

**Olay yakalama (kutu)**
- [ ] AC-1 — Ayar açıkken yeni bir sipariş kaydedilince aynı transaction'da o sipariş için bir olay yazılır.
- [ ] AC-2 — Ayar açıkken var olan bir siparişin alanı değişince bir olay yazılır.
- [ ] AC-3 — Ayar açıkken yalnız bir sipariş satırı değişince sipariş için bir olay yazılır.
- [ ] AC-4 — Ayar açıkken bir aggregate soft delete ile silinince bir olay yazılır ve gövde silindi durumunu taşır.
- [ ] AC-5 — Aynı kayıt işleminde aynı siparişe üç değişiklik yapılınca tek olay yazılır.
- [ ] AC-6 — İş işlemi istisnayla geri alınınca olay outbox'ında o işlemden olay kalmaz.
- [ ] AC-7 — Gövde, kayıttan sonraki durumu taşır ve değeri `null` olan alan gövdede `null` olarak bulunur.
- [ ] AC-8 — Aynı akışta art arda üç olayın `StreamSeq` değerleri 1, 2, 3'tür.
- [ ] AC-9 — İki farklı aggregate'in akışları birbirinden bağımsız 1'den başlar.
- [ ] AC-10 — Olay zarfında işlemi yapan kullanıcı ve terminal bulunur.
- [ ] AC-11 — Merkez komutuyla yapılan işlemin olayında `CausationId` o komutun kimliğidir.
- [ ] AC-12a — Başlangıç paketi içe aktarılırken olay yazılmaz.
- [ ] AC-12b — Aşağı kanal kutuya veri yazarken olay yazılmaz.
- [ ] AC-13 — Ayar kapalıyken sipariş kaydedilince olay yazılmaz.
- [ ] AC-14 — Ayar kapalıyken komut yolunun bugünkü testleri değişmeden geçer.
- [ ] AC-15 — Kutunun canlı veritabanı bağlamında olay yakalama kayıtlıdır (kutu uygulamasının
  kendi kaydıyla açılan bağlamda bir sipariş kaydı olay üretir).

**Gönderici (kutu)**
- [ ] AC-16 — Bir akışın 1 numaralı olayı kabul edilmeden 2 numaralı olay gönderilmez.
- [ ] AC-17 — A akışı geçici retle beklerken B akışının olayları gönderilir ve kabul edilir.
- [ ] AC-18 — A akışı kalıcı retle durmuşken B akışının olayları gönderilir.
- [ ] AC-19a — Geçici ret alan olay 15 saniyeden önce yeniden gönderilmez.
- [ ] AC-19b — Art arda geçici ret alan olayın bekleme süresi her denemede ikiye katlanır ve 15 dakikayı geçmez.
- [ ] AC-20a — Kalıcı retle duran akış kanal sağlığında görünür.
- [ ] AC-20b — Kalıcı retle duran akışın olayı 15 dakika sonra da yeniden gönderilmez.

**Satır anahtarı**
- [ ] AC-21 — Yeni sipariş satırı boş olmayan bir satır anahtarıyla kaydedilir.
- [ ] AC-22 — Satır değiştirilince satır anahtarı değişmez.
- [ ] AC-23 — Veritabanı güncellemesinden önce var olan sipariş satırları güncellemeden sonra
  boş olmayan ve birbirinden farklı satır anahtarları taşır.
- [ ] AC-24 — Satır kimliği envanteri analiz belgesinde mal kabul, tedarikçi iadesi, sayım, transfer
  ve üretim satırlarını; stok hareketinin ve tüketim planının sipariş satırı alanlarını listeler.

**Liste**
- [ ] AC-25 — Kasa hareketi olay tipi listededir, şema anlık görüntüsünde bulunur ve v1 altın
  örneği *uygulanabilir* kararı alır.
- [ ] AC-26 — Komut yolunda aggregate tipi bildiren her kutu işlemi listede bir olay tipine eşlenir (test yeşil).
- [ ] AC-27 — Listede karşılığı olmayan yeni bir aggregate tipiyle işaretlenmiş kutu işlemi
  eklenince liste testi kırılır ve mesaj aggregate tipinin adını söyler.
- [ ] AC-28 — Satınalma siparişi istisnası test içinde gerekçesiyle tek yerde yazılıdır.

**Alım ve ret (bulut)**
- [ ] AC-29 — Geçerli bir olay kabul edilir ve aggregate bulut tablolarına yazılır.
- [ ] AC-30 — Zarfı bozuk olay kalıcı ret alır.
- [ ] AC-31a — Bilinmeyen kutudan gelen olay kalıcı ret alır.
- [ ] AC-31b — İptal edilmiş kutudan gelen olay kalıcı ret alır.
- [ ] AC-31c — Kimlik bilgisi geçersiz olan olay kalıcı ret alır.
- [ ] AC-31d — Zarftaki kiracısı kutunun kiracısından farklı olan olay kalıcı ret alır.
- [ ] AC-31e — Zarftaki şubesi kutunun şubesinden farklı olan olay kalıcı ret alır.
- [ ] AC-32 — Bütünlük özeti tutmayan olay kalıcı ret alır.
- [ ] AC-33a — Gövdedeki kiracısı kutunun kiracısından farklı olan olay kalıcı ret alır ve hiçbir satır yazılmaz.
- [ ] AC-33b — Gövdedeki şubesi kutunun şubesinden farklı olan olay kalıcı ret alır ve hiçbir satır yazılmaz.
- [ ] AC-33c — Owned çocuk satırındaki kiracısı kutunun kiracısından farklı olan olay kalıcı ret alır.
- [ ] AC-34 — İş kuralı açısından geçersiz bir durum (ör. bulutta pasif olan ürünün satırı) kalıcı ret almaz, yansıtılır.

**İdempotentlik ve sıra (bulut)**
- [ ] AC-35 — Aynı olay ikinci kez gelince kabul yanıtı alır ve aggregate bir kez yazılmış kalır.
- [ ] AC-36 — Aynı `EventId` farklı özetle gelince kalıcı ret (neden: çakışma) alır.
- [ ] AC-37 — Akışın 2 numaralı olayı 1'den önce gelince geçici ret alır ve uygulanmaz.
- [ ] AC-38 — 1 numaralı olay geldikten sonra yeniden gönderilen 2 numaralı olay uygulanır.
- [ ] AC-39 — A akışı boşluk yüzünden beklerken B akışının olayı uygulanır.
- [ ] AC-39a — İki şubenin aynı aggregate için gönderdiği 1 numaralı olayların ikisi de uygulanır
  (sıra şube başına).
- [ ] AC-39b — Siparişi bulutta bulunmayan ödeme olayı geçici ret alır ve uygulanmaz.
- [ ] AC-39c — Sipariş geldikten sonra yeniden gönderilen ödeme olayı uygulanır.
- [ ] AC-39d — Siparişi bulutta başka bir şubeye kayıtlı ödeme olayı kalıcı ret alır.

**Okuma kararı ve mutabakat (bulut)**
- [ ] AC-40 — Zorunlu bir alanı eksik olan olay uygulanmaz, akış bekler ve eksik alanın adını
  taşıyan mutabakat işareti açılır.
- [ ] AC-41 — Bekletilen akışın sonraki olayı da uygulanmaz.
- [ ] AC-42 — Bilinmeyen olay tipi geçici ret alır.
- [ ] AC-43 — Daha eski şema sürümündeki olay yükselticiyle okunur ve yansıtılır (test olay tipiyle).
- [ ] AC-44a — Aktörü bulutta pasif olan olay uygulanır ve aktör mutabakat işareti açılır.
- [ ] AC-44b — Aktörü bulutta bulunamayan olay uygulanır ve aktör mutabakat işareti açılır.
- [ ] AC-45 — Mutabakat işaretleri komut yolunun hata kayıtlarıyla aynı yerden okunur.

**Projeksiyon (bulut)**
- [ ] AC-46 — Yansıtılan aggregate'in oluşturan kullanıcısı ve oluşturma zamanı kutudaki değerdir.
- [ ] AC-47 — Yansıtılan aggregate'in son değiştiren kullanıcısı ve son değiştirme zamanı kutudaki değerdir.
- [ ] AC-48 — Sipariş satırları satır anahtarıyla eşlenir: aynı anahtarlı satır güncellenir, satır sayısı artmaz.
- [ ] AC-49 — Gövdede olmayan sipariş satırı bulutta silinir.
- [ ] AC-50 — Projeksiyon sırasında "çalışmaz" işaretli bir yerel olay işleyicisi çalışmaz.
- [ ] AC-51 — İşaretsiz bir yerel olay işleyicisi eklenince tarama testi kırılır ve işleyicinin adını söyler.
- [ ] AC-52 — Projeksiyon fiyat, vergi ya da maliyet alanını yeniden hesaplamaz: gövdede katalogdan
  farklı fiyat taşıyan satır o fiyatla yazılır.

**Sahiplik ve merkez komutu (bulut)**
- [ ] AC-53a — Kapanmış siparişin olayı yansıtılınca siparişin şube sahipliği bırakılır.
- [ ] AC-53b — İptal edilmiş siparişin olayı yansıtılınca siparişin şube sahipliği bırakılır.
- [ ] AC-53c — Kapanmış kasa oturumunun olayı yansıtılınca şube sahipliği bırakılır.
- [ ] AC-53d — Kapanmış iş gününün olayı yansıtılınca şube sahipliği bırakılır.
- [ ] AC-54 — Açık siparişin olayı yansıtılınca şube sahipliği bırakılmaz.
- [ ] AC-55 — `CausationId`'si bu kutunun merkez komutunu gösteren olay yansıtılınca komut tamamlandı olur.
- [ ] AC-56 — `CausationId`'si başka bir şubenin merkez komutunu gösteren olay kalıcı ret alır.
- [ ] AC-56a — Bulutta ilk kez eklenen aggregate'in sahiplik alanları gövdedeki değerdir.
- [ ] AC-56b — Var olan aggregate güncellenirken bulutun sahiplik alanları değişmez.
- [ ] AC-56c — Bulutta başka bir şubeye devredilmiş siparişin olayı uygulanmaz, akış bekler ve
  sahiplik mutabakat işareti açılır.

**Uçtan uca eşitlik**
- [ ] AC-57 — Sipariş, ödeme, kasa oturumu, kasa hareketi, iş günü ve stok hareketi olay tiplerinin
  her biri için eşitlik senaryosu vardır ve kutudaki aggregate ile bulutta yansıtılan aggregate alan
  alan aynıdır.
- [ ] AC-57a — Mal kabul, tedarikçi iadesi, sayım, transfer ve üretim olaylarının her biri bulutta
  uygulanmaz, akış bekler ve "satır anahtarı yok" mutabakat işareti açılır; bulutta satır yazılmaz.
- [ ] AC-58 — Projektör bir alanı yazmayacak şekilde bozulunca eşitlik testi kırılır ve mesaj
  aggregate'in ve alanın adını söyler.
- [ ] AC-59 — Owned çocuktaki bir alanın farkı eşitlik testinde alan adıyla raporlanır.
- [ ] AC-60 — Karşılaştırma dışı alanlar test içinde gerekçesiyle tek yerde yazılıdır.

**Değişmeyen davranış**
- [ ] AC-61 — Bugünkü replay, başlangıç paketi ve aşağı kanal testleri değişmeden geçer.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 2 |
| Fix rounds | 1 (düzeltme farkı yeniden incelenmedi) |
| Review findings: real / noise | 6 / 3 (gerekçe yazılmadı) · 4 incelenecek (B15–B20) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | — (henüz sahada değil; olay hattı varsayılan kapalı) |
