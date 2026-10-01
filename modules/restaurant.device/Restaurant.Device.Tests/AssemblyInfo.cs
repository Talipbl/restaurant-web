using Xunit;

// Shared.Tests'teki AYNI gerekçe: tüm test sınıfları TEK bir paylaşılan (shared-cache) SQLite
// veritabanını kullanıyor. xUnit farklı test sınıflarını varsayılan olarak paralel çalıştırdığı
// için hem şema oluşturma hem sorgular birbirine karışıyor. Sıralı çalıştırmak bu paylaşılan
// veritabanı tasarımıyla tutarlı.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
