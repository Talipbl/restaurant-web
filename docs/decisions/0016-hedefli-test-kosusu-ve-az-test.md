# ADR 0016 — Yalnız hedefli test koşusu, test metodu yalnız gerektiğinde

- Status: Accepted
- Date: 2026-10-23

## Context
Testler üç kademede çalışıyordu: her adımda değişen sınıflar, iş sonunda dokunulan projeler
(1–4 dk) ve tetikleyicilerde tam koşu (~10 dk). "Her kabul kriteri en az bir teste bağlanır" kuralı
ve geniş bir "test edilmesi gerekenler" listesi her işte çok sayıda test metodu üretiyordu.
restaurant-web oturumları dna projesine göre 3 kat daha çok çağrı yapıyordu; test yazmak ve koşmak
bu farkın bir parçasıydı. Talip tam koşunun hiç yapılmamasını ve testin yalnız gerektiğinde
yazılmasını istedi.

## Decision
Ajan yalnız değiştirdiği mantığı sınayan test sınıflarını `./scripts/test <proje> "<filtre>"` ile
çalıştırır. Betik filtresiz çağrıyı reddeder; tam koşu ve proje koşusu yoktur. Bir arayüz ya da
test tabanı değişince ilgili test projeleri yalnız derlenir.

Ajan bir kabul kriteri için en fazla bir test metodu yazar, o da mevcut bir test ya da gözlem
kriteri kanıtlamıyorsa. Zorunlu testler: iş kuralı, negatif izolasyon, hata reproduksiyonu, yeni
entity'nin replikasyon round-trip'i. Plan "kriter ↔ test" yerine "kriter ↔ kanıt" eşlemesi taşır.

## Consequences
- Test koşuları saniyeler-dakika düzeyinde kalır; test metodu sayısı ve onları yazan çağrılar azalır.
- Değişen sınıfın dışındaki kırılmalar (başka modülün davranışı, ortak modüldeki değişikliğin
  yan etkisi) hiçbir aşamada test koşusuyla yakalanmaz. Yalnız derleme kırılmaları yakalanır.
- Daha az test, gelecekteki değişikliklerde daha az koruma demektir.

## Alternatives considered
- **Tam koşuyu yalnız tetikleyicilerde tutmak:** kullanıcı tam koşunun hiç yapılmamasını seçti.
- **Proje koşusunu teslimde bir kez tutmak:** aynı gerekçeyle seçilmedi.

## Revisit triggers
- DEV'de ya da sahada, değişen sınıfın dışındaki bir testin yakalayacağı bir hata çıkarsa.
- Elle tetiklenen `tests` iş akışının hedefli koşusu bir kırılmayı geç gösterirse.
