# ADR 0020 — Sürüm paketi CI'da tek imza anahtarıyla üretilir; yeni anahtar kutuya imzalı güncellemeyle gider

- Status: Accepted
- Date: 2026-10-28
- Supersedes: ADR 0019

## Context
ADR 0019 iki katmanlı güven öngördü: kutular offline bir kök anahtara (iki YubiKey) güvenecek, kök
imzalı bir anahtar listesi her güncellemeyle kutuya gidecekti. Planlama sırasında proje sahibi bu
modeli işin büyüklüğüne göre fazla buldu. Kök katmanı; YubiKey alımı, liste biçimi, liste imzalama
aracı, kutuda liste saklama ve sürüm karşılaştırması, bulutta liste geçmişi ve ayrı bir geliştirme kökü
istiyordu. Filo küçük, depoya yazan tek kişi proje sahibi ve sahada kurulu kutu yok.

ADR 0019'un Context bölümündeki sorunlar geçerliliğini korur: özel anahtar geliştirici makinesinde düz
dosyadır, paket commit edilmemiş kodu içerebilir, anahtar değişince kurulu kutulara elle gitmek gerekir.

## Decision
Proje sahibi sürüm paketini yalnız GitHub Actions'ta, korumalı bir `v*` etiketinden üretir. İş akışı
paketi GitHub secret'ındaki tek imza anahtarıyla imzalar ve GitHub Release'e ekler. Bulut ve kurulum
paketi, depoya commit edilmiş açık anahtarları kullanır.

1. Üretim imza anahtarının özel yarısı bir GitHub Environment secret'ıdır. Proje sahibi şifreli yedeğini
   parola yöneticisinde tutar; yerel kopya silinir. Açık yarısı depodadır.
2. Secret'ı tutan ortam yalnız `v*` etiketlerinden çalışan işlere açıktır. `v*` etiketlerini yalnız
   proje sahibi oluşturur (etiket kuralı). İş akışı ADR 0007'ye uyar: yalnız elle tetiklenir.
3. Kutu bir güncellemeyi uygularken, imzalı paketin taşıdığı açık anahtarları güvendiği anahtarlar
   klasörüne ekler. Anahtar değişimi iki sürümde yapılır: yeni açık anahtarı taşıyan sürüm eski
   anahtarla imzalanır, sonraki sürümler yeni anahtarla imzalanır.
4. Geliştirme makinesinde `build-installer.ps1` geliştirme anahtarıyla çalışmaya devam eder. Üretim
   bulutu geliştirme anahtarını tanımaz.

## Consequences
Kazançlar:
- Hiçbir geliştirici makinesi üretim paketini imzalayamaz; her paket bir etikete ve commit'e bağlıdır.
- Buluta elle açık anahtar koyma adımı kalkar.
- Anahtar değişimi kutulara elle gitmeden yapılır.
- Ek donanım, liste biçimi ya da imzalama aracı yoktur.

Bedeller:
- **Sızan anahtar iptal edilemez.** Secret'ı ele geçiren biri geçerli paket imzalayabilir ve aynı yolla
  kendi anahtarını kutulara ekleyebilir. Koruma GitHub hesabının güvenliğine (iki adımlı doğrulama) ve
  etiket kuralına dayanır.
- Secret sırasında CI makinesinin belleğine yüklenir; iş akışını değiştirebilen biri anahtarı dışarı
  çıkarabilir.
- Parola yöneticisindeki yedek kaybolur ve secret silinirse kurulu kutular güncellenemez.
- Kutu, güvendiği anahtarları yalnız ekler; eski anahtarı kaldırmak için ayrı bir adım yoktur.

## Alternatives considered
- **ADR 0019: kök anahtar + imzalı liste + YubiKey.** Anahtar iptalini ve sızıntıya dayanıklılığı çözer.
  Bu aşamada işin büyüklüğüne göre fazla bulundu. Revisit triggers koşullarında yeniden ele alınır.
- **Bugünkü düzen: geliştirici makinesinde düz dosya.** Paket commit'e bağlı değildir, anahtar kopyalanabilir
  ve değişim kutulara elle gitmeyi ister. Reddedildi.
- **Anahtarı yalnız GitHub secret'ında tutmak, yedeksiz.** Secret geri okunamaz; silinirse kurulu kutular
  güncellenemez. Reddedildi.

## Revisit triggers
- Filo 10 kutuyu geçer.
- Depoya proje sahibi dışında yazma yetkisi olan bir kişi eklenir.
- Secret'ın sızdığından şüphelenilir.
- Bir müşteri sözleşmesi ya da denetim anahtar iptali ya da donanımda anahtar ister.
