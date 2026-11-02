# Kutu sürüm imzası — açık anahtarlar

Bu klasör üretim sürüm paketlerini doğrulayan **açık** anahtarları tutar (`<anahtar-kimliği>.pem`).
Özel anahtar buraya hiçbir koşulda konmaz; GitHub'da `branchbox-release` ortamının
`BRANCHBOX_SIGNING_KEY` secret'ındadır (spec 0019, ADR 0020).

- Bulut bu dosyaları derleme çıktısına (`branchbox-keys/`) alır ve yüklenen paketi bunlarla doğrular.
- CI her sürüm paketine bu klasördeki bütün anahtarları koyar; kutu sağlıklı güncellemeden sonra
  bilmediklerini ekler. Anahtar değişimi böyle yürür.
- İlk kurulum ve anahtar değişimi: `etc/branchbox/REST-331-fleet-rollout-runbook.md` §3.1 ve §3.2.

Bir anahtarı buradan silmek kutulardan silmez; kutular yalnız ekler.
