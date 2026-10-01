using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Updater.Tests;

/// <summary>
/// Süre sınırları sahadaki ölçüme dayanır: yeni açılmış bir sürümün ilk migration çalıştırması VM'de
/// 126 sn sürdü (sıcakta 4 sn) ve eski ortak 2 dakikalık sınır her güncellemeyi geri aldırdı. Birim
/// testler bunu göstermez (sahte migration anında biter); varsayılanın sessizce daraltılmasını bu test
/// yakalar.
/// </summary>
public sealed class UpdateOptionsTests
{
    [Fact]
    public void Migration_and_health_should_tolerate_a_cold_first_start()
    {
        var options = new BranchBoxUpdateOptions
        {
            RootPath = @"C:\kutu",
            SigningKeysPath = @"C:\kutu\config\update-keys",
            ConnectionString = "Server=.;Database=x;Trusted_Connection=True"
        };

        options.MigrationTimeout.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMinutes(10));
        options.HealthTimeout.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMinutes(5));
    }
}
