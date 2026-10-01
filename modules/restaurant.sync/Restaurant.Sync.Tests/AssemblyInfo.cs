using Xunit;

// Device.Tests ile aynı gerekçe: test sınıfları paylaşılan (shared-cache) SQLite veritabanı
// kullanıyor; xUnit'in sınıfları paralel koşturması şema oluşturma ile sorguları karıştırır.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
