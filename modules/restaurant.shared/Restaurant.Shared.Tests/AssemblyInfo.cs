using Xunit;

// Tüm test sınıfları TEK bir paylaşılan SQLite bağlantısını (SharedTestsModule.CreateDatabaseAndGetConnection)
// kullanıyor. xUnit varsayılan olarak farklı test sınıflarını paralel çalıştırdığından, bu paylaşılan
// bağlantı üzerinde eşzamanlı sorgular/transactionlar birbirine karışabiliyor (özellikle OU hiyerarşi
// testlerinde ara sıra gözlemlenen "HasChildren" / "descendant" yanlış negatifleri). Bu assembly içindeki
// test sınıflarını sıralı çalıştırmak bu paylaşılan bağlantı tasarımıyla tutarlı ve flakiness'i ortadan kaldırıyor.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
