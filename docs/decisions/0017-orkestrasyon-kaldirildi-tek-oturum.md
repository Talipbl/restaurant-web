# ADR 0017 — Orkestrasyon kaldırıldı; bir iş baştan sona tek oturumda yürür

- Status: Accepted
- Date: 2026-10-23

## Context
`/new-feature` her aşamayı ayrı bir alt ajana veriyordu: analiz + plan, her geliştirme dilimi ve
doğrulama için yeni bir ajan. REST-359'un (spec 0017) kayıtları ölçüldü (`session_cost.py` ve alt
ajan transcript'leri, 2026-10-23):

- Oturumun $61.75'inin $50.55'i alt ajanlardaydı. Geliştirme dilimleri 107–170 çağrı yaptı, bağlam
  her dilimde ~60k'dan başlayıp 340–450k'ya çıktı.
- Her yeni ajan önceki ajanın öğrendiğini dosyalardan yeniden kurdu: araç çıktısının ~%75'i aynı
  kodu yeniden aramak ve okumaktı (dilim başına 39–68 `grep`).
- Alt ajanlar 5 dakikalık önbellek kullanıyor. Kullanıcının KAPI cevabını beklerken önbellek düştü ve
  400k'yı aşan bağlam iki kez tam fiyatla yeniden yazıldı.
- Brief, devir notu, KAPI protokolü ve model matrisi, işin kendisi kadar süreç metni üretiyordu.

Talip orkestrasyonun bağımsız doğrulama dahil tamamen kaldırılmasını seçti.

## Decision
`/new-feature` bütün aşamaları kullanıcının açtığı oturumda kendisi yürütür: analiz + plan, spec +
plan onayı, geliştirme, doğrulama, teslim onayı ve tek commit. Alt ajan, brief, KAPI bloğu ve model
matrisi yoktur.

Buna ek olarak:
- AGENTS.md kural 3 değişir: doğrulamayı geliştiren oturum yapar. Her kabul kriteri
  `NNNN-verify.md`'de gerçek komut çıktısına bağlanır; kanıtı olmayan kriter açık kalır.
- Bağımsız inceleme yalnız kullanıcı `/review`'u çalıştırınca yapılır (salt okunur `reviewer` ajanı).
- `NNNN-devir.md` yalnız iş teslimden önce başka bir oturumda sürecekse yazılır.
- `workflows/orchestration.md` ve `analyst`, `developer`, `qa` ajan tanımları silinir.

## Consequences
- Kod bilgisi oturumda kalır: aşamalar arasında yeniden keşif ve başlangıç bağlamı tekrarı olmaz.
  KAPI beklemesi yoktur; onay ana oturumda sorulur.
- Bağlam iş boyunca tek oturumda birikir. ADR 0014 ölçümünde, orkestrasyondan önceki tek oturumlu
  akışta harcamanın %65'i bağlamı 400k'yı aşan çağrılardaydı. Bu risk geri gelir.
- Bağımsız denetim kalkar. Üreten oturum kendi işini doğrular; gerekçesini okuduğu kodu "doğru"
  görme eğilimi taşır. Kiracı/şube izolasyonu deliği P0'dır ve artık yalnız elle `/review` ile ya da
  teslimden sonra yakalanır.
- Bütün aşamalar oturumun modeliyle ve effort'uyla çalışır; basit adım için daha ucuz model seçilmez.
- AGENTS.md "değişmez kurallar" listesinin kural 3'ü zayıflar. Bu, kullanıcının açık kararıdır.

## Alternatives considered
- **Yalnız doğrulamayı salt okunur alt ajanda tutmak:** kural 3'ü korurdu ve maliyeti tek bir kısa
  ajanla sınırlardı. Kullanıcı bağımsız doğrulamanın da kalkmasını seçti.
- **Aşama başına ayrı oturum:** bağlam küçük kalırdı ama her aşamada kullanıcının oturum açması ve
  devirlerin dosyayla yapılması gerekirdi; orkestrasyonun yeniden keşif maliyeti sürerdi.
- **Orkestrasyonu sıkılaştırmak** (dilim = bir plan adımı, 80 çağrı tavanı, devirde kod haritası,
  geç KAPI cevabında yeni ajan): taslak olarak yazıldı, uygulanmadan geri alındı.

## Revisit triggers
- Bir işin oturumunda zirve bağlam 400k'yı aşarsa ya da kabul kriteri başına maliyet ADR 0014'teki
  taban ortancanın (~$1,1) üstünde kalırsa.
- Teslimden sonra bağımsız bir doğrulamanın yakalayacağı bir hata çıkarsa (özellikle izolasyon ya da
  güvenlik).
