using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Shared.Sync;

namespace Restaurant.Shared.EntityFrameworkCore;

public static class SyncDefaultPropertyBuilderExtensions
{
    /// <summary>
    /// Alanın yukarı kanaldaki olayda eksik gelmesi hâlinde alacağı değeri modele yazar. Değer
    /// sütuna varsayılan olarak girmez ve migration üretmez; <see cref="SyncDefaultConvention"/>
    /// onu model kurulunca migration snapshot'ının göremeyeceği yere taşır.
    /// </summary>
    public static PropertyBuilder<TProperty> HasSyncDefault<TProperty>(
        this PropertyBuilder<TProperty> builder,
        TProperty value)
    {
        return builder.HasAnnotation(SyncDefaultAnnotation.Name, value);
    }
}
