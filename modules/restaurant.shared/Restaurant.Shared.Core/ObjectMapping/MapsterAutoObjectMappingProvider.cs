using Mapster;
using Volo.Abp.ObjectMapping;

namespace Restaurant.Shared.Core.ObjectMapping
{
    /// <summary>
    /// ABP'nin <see cref="IObjectMapper"/> soyutlamasını Mapster'a bağlar; böylece
    /// AppService'lerdeki <c>ObjectMapper.Map&lt;TSource, TDestination&gt;(...)</c> çağrıları
    /// değişmeden çalışmaya devam eder.
    ///
    /// Mapster convention tabanlı olduğu için adı birebir eşleşen alanlar kendiliğinden
    /// eşlenir ve kaynağı olmayan hedef alanlar sessizce atlanır - bu yüzden AutoMapper'daki
    /// gibi her tip çifti için profil/<c>Ignore</c> tanımı gerekmez. Yalnızca hesaplanmış ya
    /// da farklı isimli alanlar için ilgili modülde bir <see cref="IRegister"/> sınıfı yazılır.
    /// Koleksiyon eşlemeleri (List&lt;TSource&gt; -&gt; List&lt;TDestination&gt;) Mapster
    /// tarafından doğrudan desteklenir, ek kod gerektirmez.
    /// </summary>
    public class MapsterAutoObjectMappingProvider : IAutoObjectMappingProvider
    {
        protected TypeAdapterConfig Config { get; }

        public MapsterAutoObjectMappingProvider(TypeAdapterConfig config)
        {
            Config = config;
        }

        public virtual TDestination Map<TSource, TDestination>(object source)
        {
            return ((TSource)source).Adapt<TSource, TDestination>(Config);
        }

        public virtual TDestination Map<TSource, TDestination>(TSource source, TDestination destination)
        {
            return source.Adapt(destination, Config);
        }
    }

    /// <summary>
    /// Modül kapsamlı sağlayıcı. AppService'ler <c>ObjectMapperContext</c>'i kendi modüllerine
    /// ayarladığı için ABP <see cref="IAutoObjectMappingProvider{TContext}"/> üzerinden çözer;
    /// bu sayede ABP'nin kendi modülleri (Identity, Account, TenantManagement) AutoMapper'da
    /// kalırken bu çözümün modülleri Mapster kullanır.
    /// </summary>
    public class MapsterAutoObjectMappingProvider<TContext> : MapsterAutoObjectMappingProvider, IAutoObjectMappingProvider<TContext>
    {
        public MapsterAutoObjectMappingProvider(TypeAdapterConfig config)
            : base(config)
        {
        }
    }
}
