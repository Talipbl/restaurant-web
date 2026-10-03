RESTAURANT BRANCHBOX — KUTU KURULUM PAKETİ
==========================================

Kurulum (kutuda, yerel yönetici hesabıyla):

  1. Bu klasördeki branch-settings.template.json dosyasını branch-settings.json adıyla kopyalayın
     ve <...> alanlarını doldurun:
       - TenantId, OrganizationUnitId, BoxId : bulut host ekranı > Şube kutuları > bu kutu
       - CloudBaseUrl                        : kiracının bulut adresi (https://...)
       - Yollarda ters bölü iki kez yazılır  : "C:\\ProgramData\\Restaurant\\BranchBox"
  2. (İsteğe bağlı) Bulutta üretilen enrollment token'ını bu klasöre enrollment-token.txt
     adıyla kaydedin. Token yoksa kurulum yine tamamlanır; kurulum sonunda ne yapılacağı yazılır.
  3. INSTALL.cmd dosyasına çift tıklayın. Kurulum adım adım ilerler ve sonunda bir sonraki adımı
     söyler. Her kurulumun kaydı bu klasörde install-<tarih>.log dosyasındadır.

Ön koşullar: 64 bit Windows, SQL Server Express (kuran hesap sysadmin), şube ağı "Özel" profilde.
Kurulum bunları kendisi kontrol eder ve eksik olanı söyler; ön kontrolde sisteme dokunmaz.

Kaldırma: UNINSTALL.cmd (onay ister; veri, kimlik, ayar ve veritabanı korunur).

Windows "Bu dosya başka bir bilgisayardan geldi" uyarısı gösterirse: zip'e sağ tık > Özellikler >
"Engellemeyi kaldır" işaretleyip Tamam, sonra zip'i yeniden ayıklayın.
