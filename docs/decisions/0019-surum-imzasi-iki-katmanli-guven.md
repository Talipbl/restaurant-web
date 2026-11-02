# ADR 0019 — Kutu sürüm imzası iki katmanlı güvene dayanır; sürüm paketi yalnız CI'da üretilir

- Status: Superseded by ADR-0020
- Date: 2026-10-28

## Context
Kutu, kurulumda ve her otomatik güncellemede sürüm paketinin imzasını doğrular. Güncellemeyi kutuda
yönetici yetkisiyle çalışan `Restaurant BranchBox UpdateAgent` servisi uygular. İmzayı geçen bir paket
bütün filoda yönetici yetkisiyle çalışır.

Bugünkü düzende (spec 0018) tek bir RSA anahtar çifti bütün filonun güvenini taşır:
- Özel anahtar, paketi hazırlayan geliştirici makinesinde düz bir dosyadır
  (`%LOCALAPPDATA%\Restaurant\BranchBox\release-keys`). Şifre ve donanım koruması yoktur; kopyalanabilir.
- Kutu, güvendiği açık anahtarları yalnız kurulumda `config\update-keys` klasörüne alır. Güncellemeler bu
  klasöre anahtar eklemez. Çift değişirse ya da kaybolursa kurulu kutular yeni imzalı güncellemeyi reddeder.
  Her kutuya yeni açık anahtarı elle götürmek gerekir.
- Sızan bir özel anahtarı iptal etmenin yolu yoktur. Sızıntı fark edilmezse kopya süresiz geçerlidir.
- Paket geliştirici makinesinde derlenir. 2026-10-28'deki derlemede betik "UI çalışma ağacı kirli" uyarısı
  verdi: imzalı paket commit edilmemiş kodu içerdi. Paket ile commit arasında izlenebilir bağ yoktur.
- Paketi kim hazırlarsa kendi çiftini üretir. İki makinede hazırlanan paketler filoyu ikiye böler.

Sistem canlıda değil ve sahada kurulmuş kutu yok (`project_not_in_production`). Pilot kutusu kurulmadan
değişen güven kökünün geçiş maliyeti sıfırdır; kurulduktan sonra her kutuya elle gitmek gerekir.

## Decision
Kutular yalnız **kök anahtara** güvenir. Kök anahtar, güvenilen **sürüm imza anahtarlarının listesini**
imzalar. Sürüm paketlerini o listedeki bir anahtar imzalar ve paketi yalnız CI üretir.

1. **Kök anahtar.** Proje sahibi kök özel anahtarı iki YubiKey'de tutar: biri kullanımda, biri kasada
   yedek. Kök özel anahtar hiçbir sunucuya, CI sistemine ya da geliştirici makinesine girmez. Kurulum
   paketi kök açık anahtarı kutuya yazar; kök açık anahtar kutunun ömrü boyunca değişmez.
2. **Güvenilen anahtar listesi.** Liste şunları taşır: liste sürüm numarası, her sürüm imza anahtarının
   kimliği ve açık anahtarı, her anahtarın geçerlilik tarihleri ve iptal edilen anahtar kimlikleri.
   Proje sahibi listeyi kök anahtarla imzalar. Liste her sürüm paketiyle kutuya gider. Kutu yeni listeyi
   şu iki koşul sağlanınca kabul eder: kök imzası doğrudur ve liste sürüm numarası kutudakinden büyüktür.
   Kutu iptal listesindeki ya da süresi geçmiş bir anahtarın imzaladığı paketi reddeder.
3. **Sürüm paketi yalnız CI'da üretilir.** Bir GitHub Actions iş akışı, korumalı bir `v*` etiketinden
   temiz checkout yapar, paketi derler ve imzalar. İş akışı ADR 0007'ye uyar: yalnız elle tetiklenir
   (`workflow_dispatch`).
4. **Aşama 1 — imza anahtarı GitHub'da.** Sürüm imza özel anahtarı bir GitHub Environment secret'ıdır.
   Environment yalnız korumalı `v*` etiketlerine açılır ve her çalıştırmada proje sahibinin onayını ister.
   İş akışı dosyası `CODEOWNERS` ile korunur.
5. **Aşama 2 — imza anahtarı HSM'de.** Revisit triggers bölümündeki koşullardan biri gerçekleşince sürüm
   imza anahtarı dışarı çıkarılamayan bir HSM'e (Azure Key Vault Premium ya da AWS KMS) taşınır. Kök yeni
   anahtarı listeye ekler; kutular onu bir sonraki güncellemeyle alır. Kutulara elle dokunulmaz.

Spec 0018 bugünkü tek çiftli düzenle kapanır. `branchbox-20261028` çifti yalnız geliştirme ve VM testinde
kullanılır. Bu karar ayrı bir spec ile ANALYZE'dan başlar. Pilot kutusu kurulmadan biter.

## Consequences
Kazançlar:
- Sürüm imza anahtarını değiştirmek ve sızan bir anahtarı iptal etmek kutulara elle gitmeden yapılır.
  Kök yeni listeyi imzalar; kutular onu bir sonraki güncellemede alır.
- Hiçbir geliştirici makinesi sürüm imzalayamaz. "Sürüm hangi makinede hazırlanır" sorusu kalkar;
  filonun iki çifte bölünmesi imkânsızlaşır.
- Her sürüm paketi bir commit'e ve etikete bağlanır. Commit edilmemiş kod imzalı pakete giremez.
- Bulutun ele geçirilmesi bugünkü gibi sahte paket dağıtmaya yetmez. Bulutta ne kök ne sürüm özel
  anahtarı vardır.
- Aşama 2'ye geçiş kutuları etkilemez.

Bedeller:
- **Aşama 1'de sürüm imza anahtarı kopyalanabilir.** Secret CI makinesinin belleğine yüklenir. İş akışını
  değiştirebilen ve onayı geçen biri anahtarı dışarı çıkarabilir; GitHub'ın log maskelemesi `base64` gibi
  bir dönüşümle aşılır. Bu risk iptal listesiyle sınırlanır ama sıfırlanmaz: sızıntı fark edilene kadar
  saldırgan geçerli paket imzalayabilir.
- **Kök anahtarın kaybı geri alınamaz.** İki YubiKey birlikte kaybolursa kurulu kutular yeni listeyi kabul
  etmez. Kurtarma, her kutuya yeni kök açık anahtarı elle götürmektir. Yedek YubiKey'in ayrı bir yerde
  durması bu yüzden zorunludur.
- Kutuya yeni bir doğrulama katmanı eklenir: liste doğrulaması, sürüm karşılaştırması, iptal ve geçerlilik
  kontrolü. `Restaurant.Device.Packaging`, `Restaurant BranchBox UpdateAgent`, updater ve kurulum betikleri
  değişir. Bu kodda bir hata, kutuların bütün güncellemeleri reddetmesine yol açar.
- Sürüm çıkarmak artık bir etiket, bir iş akışı çalıştırması ve bir onay ister. Windows runner'da derleme
  süresi ve Actions dakikası harcanır.
- Kök anahtarla liste imzalamak için ayrı, elle yürütülen bir prosedür ve aracı gerekir. Prosedür nadir
  kullanıldığı için unutulma riski taşır; yazılı runbook ister.

## Alternatives considered
- **Bugünkü düzen: geliştirici makinesinde düz dosya.** Context bölümündeki beş sorunun hiçbirini çözmez.
  Reddedildi.
- **Özel anahtarı parolalı dosyada tutmak.** Dosya yine kopyalanır; parola anahtarla birlikte saklanır ya da
  her derlemede elle girilir. Anahtar değiştirme ve iptal sorununu çözmez. Reddedildi.
- **GitHub Deploy keys.** Deploy keys, bir sunucuya depoya SSH erişimi veren anahtarlardır; GitHub yalnız açık
  yarısını tutar. İmza anahtarı saklamak için bir yer değildir. Reddedildi.
- **Kök katmanı olmadan, imza anahtarını doğrudan HSM'e koymak.** Anahtar kopyalanamaz olur, ama anahtar
  değiştirme ve iptal yine her kutuya elle gitmeyi ister; HSM hesabı ve erişimi kaybolursa filo güncellenemez.
  Kök katmanı bu iki sorunu çözdüğü için önce kök kurulur, HSM Aşama 2'ye bırakılır.
- **Tam TUF (The Update Framework).** Bu kararın modeli TUF'un kök ve hedef rollerinden alınmıştır. Tam TUF
  ayrıca snapshot ve timestamp rolleri, eşik imzaları ve dondurma saldırısı koruması getirir. .NET için olgun
  ve bakımı süren bir TUF istemcisi bulunmadı (Doğrulanmadı: yalnız bilinen kütüphaneler değerlendirildi);
  dört rolün anahtar yönetimi tek kişilik ekip için ağırdır. Model alındı, kütüphane alınmadı.
- **Sigstore / cosign (anahtarsız imza).** Uzun ömürlü imza anahtarı ortadan kalkar ve şeffaflık kaydı
  sağlar. Doğrulama Fulcio sertifika zinciri ve Rekor kaydı ister. Kesintiye açık şube LAN'ında çevrimdışı
  doğrulama için güven kökünün kutuya ayrıca dağıtılması ve güncellenmesi gerekir; .NET doğrulama
  kütüphaneleri olgun değildir. Reddedildi.
- **Yalnız Authenticode (Azure Trusted Signing).** Windows'un exe güvenini ve SmartScreen uyarısını çözer.
  Sürüm paketinin ve manifestin bütünlüğünü, sürüm sınırlarını ve iptali kapsamaz. Bu kararın yerine geçmez;
  ileride tamamlayıcı olarak eklenebilir.

## Revisit triggers
Aşağıdakilerden biri olunca Aşama 2'ye (HSM) geçilir:
- Filo 10 kutuyu geçer.
- Depoya proje sahibi dışında yazma yetkisi olan bir kişi eklenir.
- Bir müşteri sözleşmesi ya da denetim, imza anahtarının donanımda tutulmasını ister.
- GitHub secret'ının sızdığından şüphelenilir. Bu durumda önce anahtar iptal listesine eklenir.

Bu kararın kendisi şu durumlarda yeniden açılır:
- .NET için bakımı süren bir TUF istemcisi çıkar. Tam TUF'a geçiş değerlendirilir.
- Kutular kalıcı olarak çevrimiçi çalışmaya başlar. Sigstore yeniden değerlendirilir.
- Kök anahtarla liste imzalama prosedürü yılda birden fazla kez gerekir. Kök katmanının tasarımı gözden
  geçirilir.
