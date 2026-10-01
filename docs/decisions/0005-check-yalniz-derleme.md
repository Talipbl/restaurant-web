# ADR 0005 — `scripts/check` yalnız derlemeyi doğrular; testler `scripts/test`'te

- Status: Accepted
- Date: 2026-10-01

## Context
ADR 0004 ile `scripts/check` tek doğrulama sözleşmesi oldu ve ilk halinde solution build'i ile 11 test
projesinin tamamını çalıştırıyordu: 13 adım, yaklaşık 10 dakika. Pilot işte (REST-332, spec 0001) bu
komut her build adımından ve düzeltme turundan sonra çalıştı; küçük bir değişiklik için toplam bekleme
40 dakikayı geçti ve koşu, ajan araçlarının 10 dakikalık zaman aşımı sınırına denk geldi. Proje sahibi
komutu "çok uzun sürüyor" diye daraltmaya karar verdi.

## Decision
`scripts/check` yalnız iki çalıştırılabilir uygulamayı — bulut (`apps/Restaurant.Web`) ve kutu
(`apps/Restaurant.BranchBox`) — temizler, paketlerini geri yükler ve derler (6 adım, yaklaşık 45 sn).
Testler sözleşmenin dışındadır ve ayrı bir komutla çalışır: `scripts/test` (hepsi) ya da
`scripts/test <ad>` (tek proje; adlar `scripts/test.conf`'ta). CI'da `check.yml` PR'ı derleme ile
kapılar; `tests.yml` tam test koşusunu `development`'a birleştirmeden sonra ve elle tetiklenince çalıştırır,
PR'ı bloklamaz.

## Consequences
- Kazanç: kontrol 10 dakikadan 45 saniyeye indi; ajan her adımdan sonra çalıştırabilir, PR hızlı geri
  bildirim alır.
- Bedel: **kırmızı test hiçbir kapıda birleştirmeden önce otomatik yakalanmaz.** Test projeleri iki
  uygulamanın bağımlılığı olmadığı için `scripts/check`'te derlenmez; bir arayüz değişikliği başka
  modülün test double'ını sessizce kırabilir. Bu geçişte çözülen "16 test bir aydır kırmızı" durumu
  yeniden oluşabilir; onu yalnız `tests.yml`'in birleştirme sonrası koşusu ve elle çalıştırma görünür kılar.
- AGENTS.md'nin 4. değişmez kuralı ("done" = `scripts/check` yeşil **ve** her kriter kanıta bağlı)
  geçerlidir, ama ilk yarısı artık test kanıtı taşımaz: kriter ↔ test eşlemesindeki testler ve dokunulan
  modülün test projesi her işte ayrıca çalıştırılır ve çıktısı gösterilir (`docs/testing.md`).
- ADR 0004'ün "insan, ajan ve CI aynı `scripts/check` komutunu çalıştırır" kazanımı derleme için sürer,
  testler için artık geçerli değildir.

## Alternatives considered
- **Tam koşuyu hızlandırmak** (test projelerini paralel çalıştırmak, ortak tek derleme ve `--no-build`):
  ölçülmedi. Reddedilmedi; ertelendi — süre sorunu çözülürse testler sözleşmeye geri alınabilir.
- **`scripts/check`'te yalnız dokunulan modülün testlerini çalıştırmak:** hangi modüle dokunulduğunu
  güvenilir biçimde belirlemek gerekir (modüller arası test double'ları bunu zorlaştırır); kapsam dışı bırakıldı.
- **Olduğu gibi bırakmak:** reddedildi — 10 dakikalık kontrol çalışma döngüsünü fiilen durduruyordu.

## Revisit triggers
- `tests.yml` `development` üzerinde kırmızıya döner ve bu birden fazla işte tekrarlanırsa.
- Bir test kırmızısı üretime kadar fark edilmeden ulaşırsa.
- Tam test koşusu 3 dakikanın altına indirilebilirse: testler `scripts/check`'e geri alınır.
- Ekip tek geliştiriciden büyürse.
