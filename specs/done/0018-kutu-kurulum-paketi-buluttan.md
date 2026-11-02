# Spec 0018 — Kutu kurulum paketi buluttan tek zip olarak iner

- Status: Shipped
- Approved by / on: Talip, 2026-10-28 (öz-eleştirideki dört öneri işlendi)
- Mode: lite
- Plan: `specs/plans/0018-plan.md`
- Source: Talip, 2026-10-28 (sohbet). Yöntem kararı: buluttan kutuya özel tek zip; masaüstü
  sihirbazı ve PowerShell sihirbazı seçilmedi. Anahtar ve derleme kararları (S2, S3) öneriyle
  kabul edildi. Jira kaydı yok.

## Intent

Platform ekibi bir şube kutusunu kurmak için bugün bir ayar dosyasını elle dolduruyor, imza
anahtar çiftini komut satırından üretiyor, paketi derliyor ve host ekranından indirdiği kurulum
dosyasını pakete elle ekliyor. Başarı şudur: sürüm hazırlığı sürüm başına bir kez ve yalnız sürüm
numarasıyla yapılır; host bir kutu için bulut ekranından tek zip indirir; kurucu bu zipi kutuya
taşır ve hiçbir dosya eklemeden ya da düzenlemeden kurar. İmza anahtarı şubeye değil sürüm hattına
aittir ve yalnız sürümü hazırlayan makinede kalır. Bu iş kutudaki kurulum adımlarını
(`INSTALL.cmd`), geçiş akışını ve filo güncellemesinin dağıtım kurallarını değiştirmez.

## Terimler

- **Sürüm hazırlığı:** kutu yazılımının bir sürümünü kaynak koddan derleyen, imzalayan ve
  kurulum paketini üreten işlem. Kaynak kodun bulunduğu makinede, sürüm başına bir kez çalışır.
- **İmza anahtar çifti:** sürüm paketlerini imzalayan özel anahtar ve kutuların imzayı doğruladığı
  açık anahtar. Bir çift bütün kutuların bütün sürümlerini imzalar.
- **Genel kurulum paketi:** sürüm hazırlığının çıktısı (`BranchBox-Installer-<sürüm>.zip`). Şube
  bilgisi, token ve özel anahtar taşımaz.
- **Kutu kurulum paketi:** host'un bir kutu için bulut ekranından indirdiği zip. Genel kurulum
  paketinin içeriğine o kutunun kurulum dosyası (`branchbox-install.json`) eklenmiş hâlidir.
- **Kurulum dosyası:** spec 0017'deki tanım; değişmez.

## Requirements

**Sürüm hazırlığı**

- R1. Sürüm hazırlığı sürüm numarasından başka zorunlu girdi istemez. Elle doldurulan paket ayar
  dosyası kalkar. Yükseltilebilecek en düşük ve en yüksek sürüm sınırları isteğe bağlı girdi
  olarak kalır.
- R2. İmza anahtar çifti yoksa sürüm hazırlığı çifti ilk çalıştırmada üretir ve depo dışındaki,
  çalıştıran kullanıcıya özel `%LOCALAPPDATA%\Restaurant\BranchBox\release-keys` klasörüne
  yazar; özel anahtara yalnız o kullanıcı erişir. Çift varsa onu kullanır; var olan çiftin
  üzerine hiçbir durumda yazmaz.
- R3. Sürüm hazırlığı sonunda genel kurulum paketinin yolunu ve kullanılan açık anahtar dosyasının
  yolunu yazar. Açık anahtar bulutun imza doğrulama klasörüne konacak dosyadır.
- R4. Özel anahtar genel kurulum paketine, imzalı sürüm zipine ve kutu kurulum paketine girmez
  (bugünkü kural, korunur).

**Bulutta sürüm**

- R5. Host genel kurulum paketini bugünkü "Yeni Sürüm Yükle" eylemiyle yükler. Tek yükleme
  sürümü hem filo güncellemesine hem kutu kurulum paketine açar.
- R6. Bulut, yüklenen paketteki imzalı sürümü bugünkü kuralla doğrular. Paketin içerik listesi
  paketteki dosyalarla tutmazsa yükleme reddedilir. Reddedilen yükleme hiçbir şey saklamaz.

**Kutu kurulum paketi**

- R7. Host'un kutu ekranında **Kurulum paketini indir** eylemi vardır. Eylem kurulum dosyasıyla
  aynı izni ister ve `Revoked` durumundaki kutuda yoktur.
- R8. Eylem sürüm seçtirir. Listede geri çekilmemiş ve kurulum paketi olan sürümler bulunur.
  Varsayılan seçim bunların en yenisidir.
- R9. Listede sürüm yoksa eylem çalışmaz ve host'a önce bir sürüm yüklemesini söyler.
- R10. İnen zip açıldığında kutunun kurulum dosyası `INSTALL.cmd` ile aynı klasördedir. Kurulum
  dosyasının içeriği ve token kuralı spec 0017 R1–R3 ile aynıdır: kutu `Pending` ise her indirme
  yeni token üretir ve önceki token'ı geçersiz kılar; değilse zip token taşımaz.
- R11. Zipin adı kutunun adını ve sürümü taşır. Kutu adındaki Türkçe harfler ASCII karşılığına
  çevrilir (`ç ğ ı İ ö ş ü` → `c g i I o s u`); ASCII harf ve rakam dışında kalan karakterler
  tireye çevrilir.
- R12. Zip, genel kurulum paketi gibi üst klasör olmadan açılır ve kutudaki bütünlük kontrolünden
  değişiklik olmadan geçer.
- R13. Host ekranındaki ayrı **Kurulum dosyasını indir** eylemi kalır. Token süresi dolduğunda
  kurucu yalnız bu dosyayı yeniler; zipi yeniden indirmesi gerekmez.

**Belgeler**

- R14. Kurulum paketindeki `README.txt` ve `KUTU-REHBERI.md`'nin paket hazırlama ve kurulum
  bölümleri yeni akışa göre yazılır. Elle doldurulan paket ayar dosyası ve elle anahtar üretimi
  belgelerde geçmez.

## Constraints & out of scope

- Kutu kurulum paketi özel anahtar, kutunun kalıcı sırrı ya da SQL parolası taşımaz. Token
  taşıdığı için indirme denetim kaydına içeriğiyle girmez (kurulum dosyasıyla aynı kural).
- Bulut paketi imzalamaz; yalnız doğrular. Özel anahtar buluta gelmez (`docs/security.md`).
- Bulutun imza doğrulama klasörünün yapılandırılması ortamın kurulumudur; bu iş yalnız hangi
  dosyanın oraya konacağını söyler.
- Ekran metinleri `tr/en/ru` üçlüsüyle eklenir.
- Bulut yüklenen paketi bugün en çok 512 MiB okur. Plan genel kurulum paketinin gerçek boyutunu
  ölçer; paket bu sınırı aşıyorsa iş durur ve sınır kararı kullanıcıya getirilir.
- **Kanıt:** AC-14 temiz bir Windows VM'de kanıtlanır; adımı kullanıcı çalıştırır ve kurulum
  logunu ile bulut ekranındaki kutu durumunu geri getirir. Kalan kriterler otomatik testle
  kanıtlanır.
- **Kapsam dışı:** masaüstü kurulum sihirbazı; kurulum klasörü, LAN portu ve SQL bağlantısının
  bulut ekranından girilmesi (şube ayar dosyası isteğe bağlı kalır); sürüm hazırlığının bir CI
  hattına taşınması; imza anahtarının değiştirilmesi (anahtar rotasyonu); bulutta daha önce
  yüklenmiş, kurulum iskeleti olmayan sürümlerin dönüştürülmesi (sistem canlıda değil).

## Risk areas

| Area | Touched | Why |
|---|---|---|
| Kiracı/şube izolasyonu | Evet | Zip bir kiracının kutusuna ait token'ı taşır; yalnız izinli host kullanıcısı indirebilir. |
| Senkron/replikasyon | Hayır | Kutu ile bulut arasındaki veri akışına dokunulmaz. |
| EF migration | Dolaylı | Sürüm kaydının kurulum paketi olup olmadığını bilmesi gerekebilir; plan karar verir. |
| Auth/CSRF | Evet | Yeni bir indirme eylemi ve izin denetimi eklenir. |
| Kutunun çevrimdışı çalışması | Hayır | Kurulum zaten bulut bağlantısı ister; kutunun çalışma zamanı değişmez. |

## Acceptance criteria

**Sürüm hazırlığı**
- [ ] AC-1 — Anahtar çifti yokken sürüm hazırlığı yalnız sürüm numarasıyla çalışır, çifti depo dışındaki sabit klasöre yazar ve genel kurulum paketini üretir.
- [ ] AC-2 — Çift varken ikinci sürüm hazırlığı aynı çifti kullanır; iki paketin açık anahtarı aynıdır ve çift dosyalarının değişiklik zamanı değişmez.
- [ ] AC-3 — Genel kurulum paketinde ve kutu kurulum paketinde özel anahtar içeren dosya bulunmaz.

**Bulutta sürüm**
- [ ] AC-4 — Genel kurulum paketi "Yeni Sürüm Yükle" ile yüklendiğinde sürüm hem filo güncellemesi sürüm listesinde hem kurulum paketi sürüm listesinde görünür.
- [ ] AC-5 — İmzası doğrulanamayan ya da içerik listesi tutmayan paket reddedilir ve ne sürüm kaydı ne dosya saklanır.

**Kutu kurulum paketi**
- [ ] AC-6 — Host kutu ekranında Kurulum paketini indir ile seçtiği sürümün zipini indirir; zipte genel kurulum paketinin bütün dosyaları ve `INSTALL.cmd` yanında kutunun kurulum dosyası vardır.
- [ ] AC-7 — Sürüm listesi geri çekilmiş sürümü göstermez ve varsayılan olarak geri çekilmemiş en yeni sürümü seçer.
- [ ] AC-8 — Kurulum paketi olan sürüm yokken eylem zip üretmez ve host'a önce sürüm yüklemesini söyler.
- [ ] AC-9 — `Pending` kutu için iki ardışık indirmede ikinci zipin token'ı geçerlidir, birincisininki geçersizdir.
- [ ] AC-10 — `Enrolled` ya da `Active` kutu için inen zipin kurulum dosyası token taşımaz.
- [ ] AC-11 — `Revoked` kutu için indirme reddedilir.
- [ ] AC-12 — Kurulum dosyası iznine sahip olmayan host kullanıcısı ve kiracı kullanıcısı zipi indiremez.
- [ ] AC-13 — Zipin adı kutu adını ve sürümü taşır; "Kadıköy Şube 1" adlı kutu için ad `Kadikoy-Sube-1` parçasını taşır ve yalnız ASCII harf, rakam, tire ve nokta içerir.

**Uçtan uca**
- [ ] AC-14 — Temiz bir Windows VM'de inen zip açılır ve başka hiçbir dosya eklenmeden `INSTALL.cmd` ile kurulur; kutu bulut ekranında `Enrolled` görünür.
- [ ] AC-15 — `README.txt` ve `KUTU-REHBERI.md` paket hazırlama bölümleri elle ayar dosyası ve elle anahtar üretimi anlatmaz.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent verification by QA done; every gap fixed or accepted by the human
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Learning pass only if a trigger occurred (`docs/conventions.md` "Öğrenme turu"); otherwise skip this line
- [ ] Spec moved to `specs/done/` in the same commit as the code (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise | |
| Regressions introduced | |
| Bugs escaped to production | |
