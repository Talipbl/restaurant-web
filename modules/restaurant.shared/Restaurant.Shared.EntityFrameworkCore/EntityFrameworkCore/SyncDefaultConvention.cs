using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Restaurant.Shared.Sync;

namespace Restaurant.Shared.EntityFrameworkCore;

/// <summary>
/// <see cref="SyncDefaultPropertyBuilderExtensions.HasSyncDefault{TProperty}"/> ile yazılan
/// değeri model kurulunca çalışma zamanı annotation'ına taşır.
///
/// <para>
/// Normal annotation migration snapshot'ına yazılır. Snapshot üreteci enum değerini ad alanı
/// olmadan yazdığı için (<c>PaymentType.Cash</c>) snapshot derlenmez. Çalışma zamanı annotation'ı
/// snapshot'a girmez ve migration farkına katılmaz; okuyucu değeri yine modelden alır.
/// </para>
/// </summary>
public sealed class SyncDefaultConvention : IModelFinalizingConvention, IModelFinalizedConvention
{
    // Model sonlanırken normal annotation silinir ve değer burada tutulur. Aynı örnek sonlanma
    // aşamasını da görür: kural, model kurulumu başına bir kez oluşturulur.
    private readonly Dictionary<(string EntityType, string Property), object?> _staged = new();

    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in ((IMutableModel)modelBuilder.Metadata).GetEntityTypes())
        {
            foreach (var property in entityType.GetDeclaredProperties())
            {
                var annotation = property.FindAnnotation(SyncDefaultAnnotation.Name);

                if (annotation == null)
                {
                    continue;
                }

                _staged[(entityType.Name, property.Name)] = annotation.Value;
                property.RemoveAnnotation(SyncDefaultAnnotation.Name);
            }
        }
    }

    public IModel ProcessModelFinalized(IModel model)
    {
        foreach (var ((entityTypeName, propertyName), value) in _staged)
        {
            var property = model.FindEntityType(entityTypeName)?.FindProperty(propertyName);

            // Tasarım zamanı modeli değiştirilebilir sınıflarla, çalışma zamanı modeli salt okunur
            // sınıflarla kurulur; ikisinin ortak tabanı yoktur.
            switch (property)
            {
                case AnnotatableBase designTime:
                    designTime.SetRuntimeAnnotation(SyncDefaultAnnotation.Name, value);
                    break;
                case RuntimeAnnotatableBase runtime:
                    runtime.SetRuntimeAnnotation(SyncDefaultAnnotation.Name, value);
                    break;
            }
        }

        return model;
    }
}
