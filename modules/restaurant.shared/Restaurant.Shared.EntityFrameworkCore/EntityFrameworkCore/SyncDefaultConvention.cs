using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Restaurant.Shared.Sync;

namespace Restaurant.Shared.EntityFrameworkCore;

/// <summary>
/// Senkron işaretlerini (<see cref="SyncDefaultPropertyBuilderExtensions.HasSyncDefault{TProperty}"/>,
/// <see cref="SyncMatchKeyPropertyBuilderExtensions.IsSyncMatchKey{TProperty}"/>) model kurulunca
/// çalışma zamanı annotation'ına taşır.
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
    private static readonly string[] AnnotationNames = { SyncDefaultAnnotation.Name, SyncMatchKeyAnnotation.Name };

    private readonly Dictionary<(string EntityType, string Property, string Annotation), object?> _staged = new();

    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in ((IMutableModel)modelBuilder.Metadata).GetEntityTypes())
        {
            foreach (var property in entityType.GetDeclaredProperties())
            {
                foreach (var name in AnnotationNames)
                {
                    var annotation = property.FindAnnotation(name);

                    if (annotation == null)
                    {
                        continue;
                    }

                    _staged[(entityType.Name, property.Name, name)] = annotation.Value;
                    property.RemoveAnnotation(name);
                }
            }
        }
    }

    public IModel ProcessModelFinalized(IModel model)
    {
        foreach (var ((entityTypeName, propertyName, name), value) in _staged)
        {
            var property = model.FindEntityType(entityTypeName)?.FindProperty(propertyName);

            // Tasarım zamanı modeli değiştirilebilir sınıflarla, çalışma zamanı modeli salt okunur
            // sınıflarla kurulur; ikisinin ortak tabanı yoktur.
            switch (property)
            {
                case AnnotatableBase designTime:
                    designTime.SetRuntimeAnnotation(name, value);
                    break;
                case RuntimeAnnotatableBase runtime:
                    runtime.SetRuntimeAnnotation(name, value);
                    break;
            }
        }

        return model;
    }
}
