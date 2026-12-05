# ADR 0015 — Geliştirme akışı iki onaya ve tek commit'e indirildi

- Status: Accepted — alt ajan, orkestrasyon matrisi ve bağımsız QA maddeleri ADR 0017 ile kalktı
- Date: 2026-10-23

## Context
ADR 0014'ten sonra bir iş hâlâ dört onay noktasından (spec, plan, triyaj, teslim) ve en az beş
ajandan geçiyordu. İnceleme ve düzeltme turları riskli işte ajan sayısını 8–10'a çıkarıyordu.
Doğrulama aşaması tam test koşusu (~10 dk) yapıyordu. Her plan adımı ayrı commit olunca teslimde
spec'in `specs/done/`'a taşınması ayrı bir iş olarak kalıyordu. Talip akışı sadeleştirmeyi istedi.

## Decision
`/new-feature` akışı dört aşamadır: analiz + plan, geliştirme, doğrulama, teslim.

- Analist spec'i ve planı aynı aşamada yazar (Opus / high). Kullanıcı ikisini tek seferde onaylar;
  onay geliştirmeyi de başlatır.
- Geliştirme orkestrasyon matrisine göre alt ajanlara verilir, en fazla Opus / high. Dilimler
  commit atmaz.
- Ayrı inceleme ve triyaj aşaması yoktur. Bağımsız denetimi QA ajanı yapar: üreten ajanın
  sohbetini görmez (AGENTS.md kural 3).
- Doğrulama yalnız bu işte yazılan ya da değişen test sınıflarını koşar.
- Teslim onayı tek commit'in iznidir: kod, testler, iş dosyaları ve `specs/done/`'a taşınan spec
  aynı commit'tedir.

## Consequences
- Onay noktası dörtten ikiye, en az ajan sayısı beşten dörde iner; düzeltme turu yalnız doğrulama
  açığı çıkarsa olur.
- Kod okuyan bağımsız inceleme kalkar. Güvenlik, kiracı/şube izolasyonu ve bakım bulgularını
  yakalayan aşama artık yoktur; doğrulama yalnız kabul kriterlerine bakar. İzolasyon deliği
  P0 olduğu için riskli işte kullanıcı `/review`'u elle çalıştırabilir.
- Tam test koşusu akıştan çıkar. Başka modülün test double'ının kırılması gibi modüller arası
  hatalar yalnız `docs/testing.md`'deki T3 tetikleyicilerinde, geliştirmenin sonunda yakalanır.
- Tek commit ara geri alma noktası bırakmaz. Geliştirme boyunca değişiklik commit'siz çalışma
  ağacındadır; `git checkout` ya da dal değişimi bütün işi silebilir.

## Alternatives considered
- **İncelemeyi yalnız riskli işte tutmak:** kullanıcı incelemenin akıştan tamamen çıkmasını seçti;
  elle `/review` bu seçeneğin yerini tutar.
- **Plan adımı başına commit:** ara geri alma noktası verir ama teslimde spec taşımasını ayrı
  commit'e böler; kullanıcı tek commit'i seçti.

## Revisit triggers
- Teslimden sonra inceleme yapılsaydı yakalanacak bir hata (özellikle izolasyon ya da güvenlik) çıkarsa.
- Tam koşuda kırılan ama doğrulamada görünmeyen bir test PR'da ya da DEV'de ortaya çıkarsa.
- Commit'siz çalışma ağacında iş kaybı yaşanırsa.
