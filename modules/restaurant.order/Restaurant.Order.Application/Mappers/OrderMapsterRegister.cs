using Mapster;
using Restaurant.Order.Dtos;

namespace Restaurant.Order.Mappers
{
    /// <summary>
    /// Mapster adı birebir eşleşen alanları kendiliğinden eşlediği için burada YALNIZCA tip
    /// dönüşümü gereken (enum -> int) Status alanı tanımlanır. OrderLine -> OrderLineDto,
    /// nullable UnitCost dahil tüm alanlar bire bir eşleştiğinden hiçbir tanım gerektirmez.
    ///
    /// Bu sınıf modül assembly'si taranarak otomatik uygulanır
    /// (bkz. AddMapsterObjectMapper - OrderApplicationModule).
    /// </summary>
    public class OrderMapsterRegister : IRegister
    {
        public void Register(TypeAdapterConfig config)
        {
            config.NewConfig<Entities.Order, OrderDto>()
                .Map(dest => dest.Status, src => (int)src.Status)
                .Map(dest => dest.ServiceType, src => (int)src.ServiceType)
                .Map(dest => dest.SalesChannel, src => (int)src.SalesChannel);
        }
    }
}
