using Mapster;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Shared.Core.ObjectMapping;
using Volo.Abp.ObjectMapping;

namespace Microsoft.Extensions.DependencyInjection
{
    public static class AbpMapsterServiceCollectionExtensions
    {
        /// <summary>
        /// Modülün <c>ObjectMapper</c>'ını Mapster'a yönlendirir ve <typeparamref name="TModule"/>
        /// assembly'sindeki <see cref="IRegister"/> tanımlarını uygular.
        ///
        /// Bire bir eşleşen tipler için hiçbir tanım yazılması gerekmez; modülde
        /// <see cref="IRegister"/> yoksa tarama boş geçer ve tüm eşlemeler convention ile yapılır.
        /// </summary>
        public static IServiceCollection AddMapsterObjectMapper<TModule>(this IServiceCollection services)
        {
            services.GetMapsterConfig().Scan(typeof(TModule).Assembly);

            return services.Replace(
                ServiceDescriptor.Transient<IAutoObjectMappingProvider<TModule>, MapsterAutoObjectMappingProvider<TModule>>());
        }

        /// <summary>
        /// Tüm modüller aynı <see cref="TypeAdapterConfig"/> örneğini paylaşır: her modül kendi
        /// assembly'sini bu ortak yapılandırmaya tarar. Böylece modüller arası tipler
        /// (ör. Recipe -&gt; Inventory) de birbirinin eşlemelerini görebilir.
        /// </summary>
        private static TypeAdapterConfig GetMapsterConfig(this IServiceCollection services)
        {
            var config = services.GetSingletonInstanceOrNull<TypeAdapterConfig>();
            if (config != null)
            {
                return config;
            }

            config = new TypeAdapterConfig();
            services.AddSingleton(config);

            return config;
        }
    }
}
