# Spec 0002 — Kutu kurulum paketi
<!-- Content in the document language from AGENTS.md; headings, labels and Status values stay English (protocol). -->

- Status: Shipped
  <!-- Talip'in açık onayıyla kapatıldı, 2026-10-03. Commit'ler `d243a50` (REST-339) ve `559655a`
       (REST-343), dal `REST-339`; PR açılmadı. Bağımsız inceleme ve QA doğrulaması YAPILMADAN
       kapatıldı (kullanıcı kararı) — DoD'deki açık maddelere bakın. -->
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Source: REST-339 (epic REST-338 [E7]; dal `REST-339`, `development`'tan)

## Intent
Şube kutusunu bugün kurmak, 29-30 Eylül 2026'da temiz VM'de kanıtlanan 6 aşamalı ve 19 adımlı
elle yürütülen bir süreç gerektiriyor: dosyalar elle toplanıyor, özel anahtarın karışmadığı elle
kontrol ediliyor, kurulum komutu altı yol parametresiyle elle yazılıyor ve kurulum sonrası
kontroller tek tek çalıştırılıyor. Release sorumlusu ve sahadaki kurulumcu, bu süreci iki aşamaya
indirmek istiyor: **paketin hazırlanması** (release makinesinde tek komut) ve **paketin kurulması**
(kutuda tek çift tık). Şubeye özel her bilgi komut satırından değil, şablondan doldurulan bir ayar
dosyasından gelir; her aşama ne yaptığını numaralı adımlarla anlatır ve bitince ya da düştüğünde bir
sonraki adımı söyler. Başarı: VM'deki "Temiz Windows" checkpoint'inden yalnız paket ve doldurulmuş
ayar dosyasıyla, komut satırına tek parametre yazmadan çalışan bir kutuya ulaşılması. Kutunun
kurulum mantığı (SQL hazırlığı, izinler, servisler, güvenlik duvarı, ilk sürüm) yeniden yazılmaz;
VM'de kanıtlanmış mevcut kurulum ve kaldırma betikleri iç motor olarak korunur.

## Requirements

### Aşama 1 — Paket hazırlama (release makinesi)
- R-1 — Hazırlama tek komutla çalışır ve tek girdisi, şablondan doldurulan bir **paket ayar
  dosyasıdır** (sürüm, imza anahtarı kimliği ve özel anahtar yolu, asgari/azami geçerli sürüm, UI
  deposu yolu). Şablon depoda durur; doldurulmuş kopya depo dışında tutulur.
- R-2 — Ayar dosyasında doldurulmamış yer tutucu, eksik zorunlu alan, bulunamayan özel anahtar ya
  da açık anahtar varsa hazırlama hiçbir şey derlemeden durur ve hangi alanın sorunlu olduğunu söyler.
- R-3 — Hazırlama bugünkü sürüm paketi üretimini (UI kutu build'i, self-contained yayın, imza)
  aynen kullanır; çıktısı **tek bir kurulum paketi** (zip) ve onun SHA-256 özet dosyasıdır.
- R-4 — Kurulum paketi **geneldir**: bir sürüm için tek paket bütün şubelere gider. İçinde şubeye
  özel bilgi, enrollment token'ı ve özel anahtar bulunmaz. Paket şunları taşır: kurulum ve kaldırma
  başlatıcıları, şube ayar şablonu, kısa kullanım notu, imzalı sürüm paketi, araçlar (bootstrapper,
  updater, update-agent), açık imza anahtarı, iç motor betikleri ve paket içi dosya özet listesi.
- R-5 — Hazırlama, oluşturduğu paketin içinde özel anahtar olabilecek bir dosya (adında `private`
  geçen ya da içeriği özel anahtar PEM başlığı taşıyan) bulursa paketi silerek hata verir.
- R-6 — Hazırlama bitince paketin yolunu, özetini ve bir sonraki adımı yazar: paketi ve özetini
  kutuya taşı, özeti karşılaştır, paketi aç, şablonu doldur, kurulumu başlat.

### Aşama 2 — Kurulum (kutu)
- R-7 — Kurulum, paket klasöründeki başlatıcıya çift tıklanarak ya da parametresiz çalıştırılarak
  başlar. Yönetici yetkisi yoksa Windows yetki yükseltme isteği açılır; reddedilirse anlaşılır bir
  mesajla durur. Betik çalıştırma izni yalnız o süreç için verilir; makinenin kalıcı çalıştırma
  ilkesi değiştirilmez. Paket dosyalarındaki "başka bilgisayardan geldi" işareti kurulum tarafından
  kaldırılır.
- R-8 — Kurulumun tek bilgi kaynağı paket klasöründeki **şube ayar dosyasıdır** (şablonun
  doldurulmuş kopyası). Tek dosya iki bölüm taşır: kurulum bölümü (kurulum klasörü, LAN portu) ve
  kutu ayarları (bağlantı dizesi, kiracı, şube, kutu kimliği, bulut adresi, LAN adresi). Kutunun
  `config/appsettings.json`'u bu dosyanın kurulum bölümü dışındaki kısmından üretilir.
- R-9 — Ayar dosyası yoksa kurulum durur ve şablonu hangi adla kopyalayıp nereyi dolduracağını söyler.
- R-10 — Kurulum sisteme dokunmadan önce **ön kontrol** yapar ve her maddeyi geçti/kaldı olarak
  listeler: yönetici yetkisi, 64 bit işletim sistemi, ayar dosyası doğrulaması (bugünkü kurallar:
  yer tutucu, boş/geçersiz GUID, HTTPS olmayan bulut adresi, eksik bağlantı dizesi, sır alanı),
  paket dosyalarının bütünlüğü (paket içi özet listesi), SQL Server'a bağlanabilme ve Windows kimlik
  doğrulamalı bağlantıda kurulumu yapanın `sysadmin` olması. Durdurucu bir madde kalırsa kurulum
  sisteme hiçbir değişiklik yapmadan, tüm kalan maddeleri birlikte göstererek durur.
- R-11 — Ön kontrol uyarı niteliğindeki maddeleri de gösterir ama kurulumu durdurmaz: Genel
  profilde ağ bağlantısı (düzeltme komutuyla birlikte), BitLocker'ın kurulum sürücüsünde kapalı olması.
- R-12 — Enrollment token'ı isteğe bağlıdır ve paket klasörüne bilinen adla konan ayrı bir dosyadan
  okunur; ayar dosyasına yazılmaz. Token kutuya kopyalanırsa kaynak dosya kurulum başarıyla
  bittikten sonra silinir. Kutunun kimliği ya da kurulu bir token'ı zaten varsa token kullanılmaz,
  kaynak dosya silinmez ve bu durum söylenir. Token içeriği hiçbir çıktıya ve loga yazılmaz.
- R-13 — Kurulum adımları numaralı ilerler (ör. `[3/6]`) ve her adımın sonucunu yazar. Bir adım
  düşerse kurulum orada durur ve şunları söyler: hangi adımın düştüğü, sebebi, bakılacak dosya ya da
  günlük, **dokunulmaması gereken** şeyler (ör. bakım kilidi dosyası) ve tekrar çalıştırmanın güvenli
  olup olmadığı.
- R-14 — Kurulum bitince otomatik **doğrulama** yapar: iki servis çalışıyor, sağlık ucu `Healthy`
  ya da `Degraded` dönüyor, güvenlik duvarı kuralı etkin. Doğrulama kalırsa kurulum başarılı
  sayılmaz.
- R-15 — Kurulum son satırlarında duruma göre **sonraki adımı** söyler:
  token yoksa ve kimlik yoksa → bulutta token üret, dosyaya koy, kurulumu tekrar çalıştır;
  token kullanıldıysa → bulutta kutu `Enrolled` görünmeli, nerede bakılacağı;
  kimlik zaten varsa → kutu kayıtlı, bulutta durumunu kontrol et;
  ayrıca terminallerden açılacak adres ve geçici sertifika uyarısı.
- R-16 — Kurulum tekrar çalıştırılabilir. Kutuda kurulu ayar dosyası varsa korunur; şube ayar
  dosyası kurulu olandan farklıysa kurulumun kurulu olanı kullandığı uyarısı verilir.
- R-17 — Kurulumun bütün konsol çıktısı paket klasöründe tarihli bir log dosyasına da yazılır.
- R-17a — Bağlantı dizesi hiçbir konsol çıktısına ve loga yazılmaz (SQL kimlik doğrulamasında
  parola taşıyabilir); gerektiğinde yalnız sunucu ve veritabanı adı gösterilir.

### Kaldırma
- R-18 — Kaldırma başlatıcısı da parametresizdir; kurulum klasörünü aynı şube ayar dosyasından okur.
  Yalnız bugünkü güvenli kaldırmayı yapar (servisler ve güvenlik duvarı kuralı; dosya, veri, kimlik
  ve veritabanı kalır). Şubenin satışı durduğu için işlem öncesinde ne olacağını yazar ve açık bir
  onay ister; onay verilmezse hiçbir şey yapmadan çıkar.

### Korunan davranış
- R-19 — Mevcut kurulum ve kaldırma betiklerinin parametreli kullanımı ve davranışı değişmez
  (KUTU-REHBERI §7.4 ve runbook'taki komutlar çalışmaya devam eder).
- R-20 — Mevcut sürüm paketi üretimi tek başına da çalışmaya devam eder; filo güncellemesinin
  kullandığı imzalı sürüm paketi biçimi değişmez.

## Constraints & out of scope
- Kutu tarafındaki her şey Windows PowerShell 5.1'de çalışmalıdır (PowerShell 7 ve .NET kurulmaz);
  Türkçe Windows'ta Türkçe karakterli çıktılar bozulmadan görünmelidir.
- Özel anahtar hiçbir koşulda kurulum paketine girmez; token ve sırlar ayar dosyasına yazılmaz.
- Paket hazırlama release makinesinde çalışır (PowerShell 7, .NET SDK, Node mevcut).
- **Kapsam dışı:** imza anahtarı üretimi (tek seferlik, `new-signing-key.ps1` olarak kalır); bulutta
  kutu kaydı ve token üretiminin otomasyonu; SQL Server Express kurulumu; ağ profilinin otomatik
  değiştirilmesi; geliştirme ortamına özgü adımlar (`hosts` yönlendirmesi, mkcert kök sertifikası);
  uygulama dosyalarını silen kaldırma kipi (motor betikle elle kalır); filo güncellemesi
  (kurulum paketi araçları yeniler ama güncelleme hattını değiştirmez); grafik arayüzlü kurulum
  sihirbazı; şubeye özel paket üretimi.

## Acceptance criteria
<!-- Kanıt ortamı: Hyper-V "Temiz Windows" checkpoint'i (Türkçe Win11, SQL Express, PS 5.1). -->
- [x] AC-1 — Doldurulmuş paket ayar dosyasıyla hazırlama tek komutla kurulum paketi ve özet dosyası
  üretir; paket R-4'teki bileşenleri içerir, şubeye özel bilgi ve token içermez; son satırlar R-6'daki
  sonraki adımı yazar.
- [x] AC-2 — Paket ayar dosyasında yer tutucu kaldığında ya da özel anahtar yolu yanlış olduğunda
  hazırlama derleme başlamadan, alan adını söyleyerek durur.
- [x] AC-3 — Pakete özel anahtar sızdırılmaya çalışıldığında (açık anahtar klasörüne özel anahtar
  konarak) hazırlama hata verir ve geride paket bırakmaz.
- [x] AC-4 — Temiz VM'de, paket açılıp şablon doldurulduktan sonra yalnız başlatıcıya çift
  tıklanarak (komut satırına parametre yazmadan) kurulum tamamlanır; doğrulama adımı iki servisin
  çalıştığını, sağlık ucunun `Healthy`/`Degraded` döndüğünü ve güvenlik duvarı kuralını gösterir.
- [x] AC-5 — Kurulumdan sonra makinenin kalıcı betik çalıştırma ilkesi kurulum öncesiyle aynıdır.
- [ ] AC-6 — Yönetici olmayan oturumda başlatıcı yetki yükseltme ister; istek reddedilince
  anlaşılır mesajla durur.
- [x] AC-7 — Şube ayar dosyası yokken kurulum, şablondan kopyalama talimatıyla durur.
- [x] AC-8 — Ayar dosyasında yer tutucu, boş `BoxId` ya da `http` bulut adresi varken kurulum ön
  kontrolde durur; bütün durdurucu maddeler birlikte listelenir; sistemde değişiklik olmaz (servis,
  kurulum klasörü, veritabanı, güvenlik duvarı kuralı oluşmamış).
- [ ] AC-9 — Paket içinden bir dosya bozulduğunda ya da silindiğinde ön kontrol bütünlük hatasıyla
  durur.
- [x] AC-10 — `sysadmin` olmayan bir hesapla ya da SQL Server kapalıyken kurulum ön kontrolde
  durur, sistemde değişiklik olmaz.
- [x] AC-11 — Ağ Genel profildeyken kurulum düzeltme komutunu içeren uyarıyı gösterir ve tamamlanır.
- [x] AC-12 — Token'sız kurulum sonunda R-15'teki "token üret, dosyaya koy, tekrar çalıştır"
  yönlendirmesi görünür.
- [x] AC-13 — Token dosyasıyla yeniden kurulumda token kutuya kopyalanır, kaynak dosya silinir,
  kutu bulutta `Enrolled` olur; mevcut kutu ayarı korunur; token içeriği konsolda ve logda geçmez.
- [x] AC-14 — Kimliği olan kutuda token dosyasıyla yeniden kurulumda token kullanılmaz, kaynak dosya
  kalır ve durum söylenir.
- [x] AC-15 — Şube ayar dosyası kurulu ayardan farklıyken yeniden kurulumda "kurulu ayar kullanılıyor"
  uyarısı görünür ve kurulu ayar değişmez.
- [x] AC-16 — Kurulum bir adımda düştüğünde (ör. sağlık kontrolü geçmez) çıktı düşen adımın
  numarasını, sebebini, bakılacak yeri ve dokunulmaması gerekenleri gösterir; kurulum başarılı
  mesajı görünmez.
- [x] AC-17 — Kurulum çıktısının tamamı paket klasöründeki tarihli log dosyasında bulunur.
- [ ] AC-17a — SQL kimlik doğrulamalı (parolalı) bir bağlantı dizesiyle yapılan kurulumda (başarılı
  ya da ön kontrolde düşen) parola ve bağlantı dizesinin tamamı konsolda ve log dosyasında geçmez.
- [x] AC-18 — Kaldırma başlatıcısı onay ister; onay verilmezse hiçbir şey değişmez; onay verilince
  servisler ve güvenlik duvarı kuralı silinir, kurulum klasöründeki veri, kimlik, ayar ve veritabanı
  kalır.
- [ ] AC-19 — Mevcut `install-service.ps1` / `uninstall-service.ps1` / `build-package.ps1`
  parametreli komutları (KUTU-REHBERI §7.3–7.4) bugünkü sonucu verir.

## Evidence (2026-10-03, BUILD)
<!-- Ham kanıt: C:\secureranchbox-test
est-339\kanit\ (VM logları, konsol kayıtları) ve scratchpad
     derleme çıktıları. Ortam: yeni Hyper-V VM, Türkçe Win11, SQL Express, PS 5.1, ağ Genel profilde. -->

| Kriter | Kanıt |
|---|---|
| AC-1 | Geliştirme makinesi: `build-installer.ps1` 7 kez (1.1.0–1.1.2) — zip + `.sha256`, 695 dosya, şube ayarı/token/özel anahtar yok, sonraki adım satırları |
| AC-2 | Şablonla (8 hata, derleme başlamadı) ve yanlış özel anahtar yoluyla (alan adıyla durdu) |
| AC-3 | Açık anahtar yerine özel anahtar → derlemeden durdu, çıktı klasörü oluşmadı; tarama işlevi ad/içerik/zip içi için PS 5.1+7'de sınandı |
| AC-4 | VM: çift tıkla kurulum (16:10), doğrulama iki servis + `Degraded` + kural |
| AC-5 | VM: kurulumlardan sonra `Get-ExecutionPolicy -List` hepsi `Undefined` |
| AC-6 | **Kanıtlanmadı** (UAC reddi denenmedi). Yükseltme yolu (çift tık → UAC "Evet" → yönetici penceresi) 2. adımda görüldü |
| AC-7 | VM log `kurulum-20261003-153414.log` |
| AC-8 | VM logları `…153718`, `…154027` (yer tutucu, boş BoxId, http birlikte; sistem değişmedi); ayrıca bozuk JSON `…171600` (içerik basılmadı) |
| AC-9 | **VM logu yok** (kullanıcı "beklenen şekilde" dedi, toplanan loglarda bütünlük hatalı çalıştırma bulunmadı). Bütünlük işlevi geliştirme makinesinde sınanmadı; VM'de her çalıştırmada `Paket dosyaları bütün` olumlu yolu görüldü |
| AC-10 | VM log `…173908`: SQL kapalı → SQL Server'ın kendi mesajı (error 26), sistem değişmedi |
| AC-11 | VM: ağ Genel'de uyarı + `'Ethernet'` adlı hazır komut, kurulum tamamlandı |
| AC-12 | VM: token'sız kurulumda üç maddelik yönlendirme |
| AC-13 | VM: token kutuya kopyalandı, kaynak silindi, logda token yok; kayıt bulut logunda 16:53:13 `enroll 200`, sonra heartbeat ve kanallar 200 |
| AC-14 | VM log `…173715`: kimlikli kutuda token kullanılmadı/silinmedi |
| AC-15 | VM: kurulu ayar (port 44365) farklıyken uyarı, kurulu ayar değişmedi; v6'dan itibaren farklı alan adları listelenir (`…175523`) |
| AC-16 | VM log `…174048`: 8443 tutulurken 5/6 doğrulamada düştü, `TAMAMLANDI` yok; port bırakılınca `…174307` tamamlandı. Yarıda kesilen yükseltme (`…175351`) yeniden çalıştırmayla tamamlandı (`…175523`) |
| AC-17 | Updater satırları VM loglarında (ör. `Güncelleme tamamlandı`) |
| AC-17a | Ön kontrol yarısı kanıtlandı (`…174528`, `konsol-17a.txt`, `konsol-A.txt`: parola konsolda ve logda yok). **Parolalı dizeyle tamamlanan kurulum denenmedi** |
| AC-18 | VM logları `kaldirma-…171546`, `…175658` (onayla kaldırma; kayıt sonrası doğrulama). "Vazgeç" yolu kullanıcı beyanı, log toplanmadı |
| AC-19 | `install-service.ps1`'in parametreli arayüzü her `INSTALL.cmd` çalıştırmasında ayrı süreçte aynı parametrelerle çağrıldı (10+ kez); `build-package.ps1` `build-installer.ps1` içinden parametreleriyle çağrıldı. **Doğrudan elle komut olarak çalıştırılmadı** |

**Testte bulunup düzeltilenler:** zip iç içe açılıyordu (üst klasörsüz zip); özel anahtar taraması
`System.Private.*.dll`'leri yakalıyordu; SQL ön kontrolü PowerShell'in sözlük atama tuzağıyla hep
düşüyordu ve hata metni gerçek sebebi gizliyordu; ön kontrol yeniden kurulumda kullanılmayacak
bağlantı dizesini sınıyordu (artık kurulu ayarınkini); null alanlı karşılaştırma düşüyordu; "farklı"
uyarısı hangi alanın farklı olduğunu söylemiyordu (44365 portu bu yüzden geç bulundu); motor düşünce
servislerin durduğu söylenmiyordu; `→` ve motorun iki uyarı metni.

**Kalan / kapsam dışı:** AC-6, AC-9'un olumsuz yolu, AC-17a başarılı yolu ve AC-19'un doğrudan çalıştırılması VM'de
denenmedi (kullanıcı kararıyla test kapatıldı, 2026-10-03). UI deposu `development` dalı (`f3e9301`)
derlenmiyor — test paketleri `673fd82`'den üretildi. `isCloudConnected` yanlış raporlama (Eylül'den açık).

## Definition of Done
- [ ] Every acceptance criterion mapped to proof — **kısmen**: 19 kriterin 16'sı kanıtlı; AC-6, AC-9'un
  olumsuz yolu, AC-17a'nın başarılı yolu ve AC-19'un elle çalıştırılması kanıtsız (Evidence bölümü).
  Dosya ve JSON anahtarı adlandırması (İngilizce) yalnız yerelde sınandı, VM'de yeniden kurulmadı.
- [ ] `scripts/check` green — **son çalıştırma `build-web` adımında kırmızı**; çalışan bulutun dosya
  kilidi olduğu varsayılıyor, doğrulanmadı. Daha önceki iki çalıştırma yeşildi.
- [ ] Independent review done — **yapılmadı** (kullanıcı kararıyla atlandı).
- [x] Docs / ADRs updated (KUTU-REHBERI §7, README, runbook §9, docs/pitfalls.md)
- [x] Learning pass done: docs/pitfalls.md'ye PS 5.1 tuzakları (JSON hata metni sızıntısı,
  `*private*` kalıbı, boş nesne, transcript/stderr, SqlConnectionStringBuilder sözlük ataması) eklendi.
- [x] Spec moved to `specs/done/`

## Clarify decisions (2026-10-03, Talip — önerilerin tamamı onaylandı)
1. Kurulum paketi **geneldir** (sürüm başına bir paket); şube bilgisi kurulumda ayar dosyasından
   gelir (R-4).
2. Şube ayar dosyası **tek dosyadır**; kutu `appsettings.json`'u bundan üretilir (R-8).
3. Token ayrı dosyadır; kutuya kopyalandıktan sonra **kaynak kopya silinir** (R-12).
4. Mevcut kurulum/kaldırma betikleri **iç motor olarak korunur**, yeni katman onları sarar (R-19).
5. İş yeni Jira kayıtlarında yürür: epic REST-338 [E7], story REST-339; REST-332'ye eklenmez, dal `development`'tan.
6. Kaldırma başlatıcısı evet/hayır onayı ister; bu bir bilgi girişi değil, kazara çift tıkla
   şubenin satışının durmasını önleyen güvenliktir (R-18).
7. Genel profilde ağ bağlantısı **uyarıdır**, kurulumu durdurmaz (R-11).
8. BitLocker'ın kapalı olması pilotta **uyarıdır** (R-11); filo aşamasında durdurucuya çevrilmesi
   ayrı karardır.
9. Bağlantı dizesi konsola ve loga yazılmaz (R-17a, AC-17a).

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 2 (öz eleştiri açıkları, adlandırma) |
| Fix rounds | 7 paket sürümü; VM testinde kendi kodunda 9 hata düzeltildi (zip iç içe, `*private*` taraması, SQL sözlük ataması, hata metni gizleme, kullanılmayan bağlantı dizesinin sınanması, null karşılaştırma, belirsiz "farklı" uyarısı, servis durdu uyarısı, `→` kodlaması) |
| Review findings: real / noise | inceleme yapılmadı |
| Regressions introduced | bilinmiyor (inceleme/QA yok) |
| Bugs escaped to production | 0 (sahaya çıkmadı) |
| Yan bulgular | REST-340, REST-341, REST-342, REST-343 (düzeltildi), release blob sağlayıcısı (öneri kartı) |
