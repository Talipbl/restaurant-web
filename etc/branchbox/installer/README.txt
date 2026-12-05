RESTAURANT BRANCHBOX — KUTU KURULUM PAKETİ
==========================================

Kurulum (kutuda, yerel yönetici hesabıyla):

  1. Bulut host ekranında Şube kutuları > bu kutu > "Kurulum Paketini İndir" ile bu kutuya özel zip'i
     indirdiyseniz kurulum dosyası (branchbox-install.json) zaten bu klasördedir. Dosya kutunun kiracı,
     şube ve kutu kimliğini, bulut adresini ve (kutu henüz kaydolmadıysa) tek kullanımlık token'ı taşır;
     token 24 saat geçerlidir. Süresi dolduysa aynı ekrandan "Kurulum dosyasını indir" ile yalnız bu
     dosyayı yeniden indirip INSTALL.cmd'nin yanındakinin üzerine koyun.
  2. INSTALL.cmd dosyasına çift tıklayın. Kurulum adım adım ilerler ve sonunda bir sonraki adımı
     söyler. Her kurulumun kaydı bu klasörde install-<tarih>.log dosyasındadır.
  3. Terminal adresi ve QR kodu bulut kutu ekranındadır; kutu buluta bağlandıktan sonra görünür.

İsteğe bağlı: kurulum klasörü, LAN portu ya da SQL bağlantısı varsayılandan farklıysa
branch-settings.template.json dosyasını branch-settings.json adıyla kopyalayıp değiştirin (yollarda ters
bölü iki kez yazılır: "C:\\ProgramData\\Restaurant\\BranchBox"). Kimlik alanları bu dosyaya yazılmaz.

Ön koşullar: 64 bit Windows, SQL Server Express (kuran hesap sysadmin), şube ağı "Özel" profilde.
Kurulum bunları kendisi kontrol eder ve eksik olanı söyler; ön kontrolde sisteme dokunmaz.

Kaldırma: UNINSTALL.cmd (onay ister; veri, kimlik, ayar ve veritabanı korunur).

INSTALL.cmd, internetten indirilen dosyalara Windows'un koyduğu engeli kendisi kaldırır. Windows ilk
çift tıklamada "Çalıştır" diye sorarsa onaylayın.
