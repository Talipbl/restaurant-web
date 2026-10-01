# ADR 0007 — CI iş akışları otomatik çalışmaz; yalnız elle tetiklenir

- Status: Accepted
- Date: 2026-10-01

## Context
ADR 0005 ve 0006 ile iki iş akışı kuruldu: `check.yml` (her PR'da ve `development`'a push'ta
`doctor --strict` ile derleme) ve `tests.yml` (`development`'a her birleştirmeden sonra tam test
koşusu). İlk gün, iki PR'ın açılıp birleştirilmesi dokuz iş akışı koşusu üretti; Windows runner'da
derleme koşusu yaklaşık 6 dakika, test koşusu 18 dakikadan uzun sürdü. Proje sahibi Actions
sekmesinin dolmasını ve otomatik koşuları istemedi.

## Decision
`check.yml` ve `tests.yml`'in otomatik tetikleyicileri (`pull_request`, `push`) kaldırılır; ikisi de
yalnız `workflow_dispatch` ile elle çalışır. Doğrulama yerelde yapılır: `scripts/check`,
`scripts/doctor --strict` ve gerekirse `scripts/test`; çıktıları PR açıklamasına yazılır.

Bu karar ADR 0005'in "CI'da `check.yml` PR'ı derlemeyle kapılar; `tests.yml` birleştirmeden sonra
çalışır" kısmının ve ADR 0006'daki CI satırının yerine geçer.

## Consequences
- Kazanç: Actions sekmesi yalnız istenen koşuları gösterir; runner dakikası harcanmaz.
- Bedel: **hiçbir doğrulama artık otomatik değildir.** Derlemeyi bozan, spec/plan kapısını atlayan
  (`doctor --strict`) ya da testi kıran bir değişiklik, biri komutu elle çalıştırmadıkça fark edilmez.
  ADR 0004'ün "kurallar araçla zorlanır" hedefinden geriye yalnız Claude Code hook'u ve izin yasakları
  kalır; spec/plan kapıları ajanın ve insanın disiplinine bağlıdır.
- ADR 0006'daki "`development` için dal koruması (`doctor` ve `check` zorunlu denetim)" maddesi
  uygulanamaz hale gelir: zorunlu durum denetimi, PR'da otomatik çalışan bir iş akışı ister.
- Elle tetikleme düğmesi GitHub'da iş akışı varsayılan dalda bulunduğunda görünür. Varsayılan dal
  `master` ve ilk commit'te duruyor; `development` varsayılan dal yapılmadıkça düğme görünmeyebilir.

## Alternatives considered
- **Yalnız `tests.yml`'i elle yapmak, `check.yml`'i PR'da tutmak:** derleme ve `doctor` kapısı kalırdı
  (PR başına ~6 dk'lık tek koşu). Proje sahibi otomatik koşu istemediği için uygulanmadı; kapı geri
  istenirse ilk seçenek budur.
- **`check.yml`'i daha ucuz yapmak** (Linux runner, yalnız `doctor`): ölçülmedi; kutu projeleri
  `win-x64` olduğu için derlemenin Linux'ta geçtiği doğrulanmadı.
- **Olduğu gibi bırakmak:** reddedildi.

## Revisit triggers
- `development`'a derlenmeyen ya da spec/plan kapısını atlamış bir değişiklik girerse.
- Kırmızı bir test sevkten sonra fark edilirse.
- Ekip tek geliştiriciden büyürse.
