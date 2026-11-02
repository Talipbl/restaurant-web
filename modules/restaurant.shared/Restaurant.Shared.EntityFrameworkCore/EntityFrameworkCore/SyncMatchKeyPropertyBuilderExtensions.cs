using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Shared.Sync;

namespace Restaurant.Shared.EntityFrameworkCore;

public static class SyncMatchKeyPropertyBuilderExtensions
{
    /// <summary>
    /// Owned çocuğun bu alanını yukarı kanal projeksiyonunun eşleme anahtarı yapar. İşaret şemaya
    /// girmez; <see cref="SyncDefaultConvention"/> onu model kurulunca migration snapshot'ının
    /// göremeyeceği yere taşır.
    /// </summary>
    public static PropertyBuilder<TProperty> IsSyncMatchKey<TProperty>(this PropertyBuilder<TProperty> builder)
    {
        return builder.HasAnnotation(SyncMatchKeyAnnotation.Name, true);
    }
}
