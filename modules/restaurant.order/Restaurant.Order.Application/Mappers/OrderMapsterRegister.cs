using Mapster;
using Restaurant.Order.Dtos;

namespace Restaurant.Order.Mappers
{
    public class OrderMapsterRegister : IRegister
    {
        public void Register(TypeAdapterConfig config)
        {
            config.NewConfig<Entities.Order, OrderDto>()
                .Map(dest => dest.Status, src => (int)src.Status)
                .Map(dest => dest.ServiceType, src => (int)src.ServiceType)
                .Map(dest => dest.SalesChannel, src => (int)src.SalesChannel);

            config.NewConfig<Entities.Order, OrderReportDetailDto>()
                .Map(dest => dest.Status, src => (int)src.Status)
                .Map(dest => dest.ServiceType, src => (int)src.ServiceType)
                .Map(dest => dest.SalesChannel, src => (int)src.SalesChannel)
                .Map(dest => dest.OpenedAt, src => src.CreationTime)
                .Map(dest => dest.OpenedByUserId, src => src.CreatorId);
        }
    }
}
