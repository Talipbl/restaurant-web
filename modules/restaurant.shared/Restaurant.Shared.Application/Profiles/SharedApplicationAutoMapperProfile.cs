using AutoMapper;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Samples.Dtos;
using Volo.Abp.AutoMapper;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Profiles
{
    public class SharedApplicationAutoMapperProfile : Profile
    {
        public SharedApplicationAutoMapperProfile()
        {
            CreateMap<OrganizationUnit, OrganizationUnitDto>()
                .ForMember(dest => dest.MemberCount, opt => opt.Ignore())
                .ForMember(dest => dest.ChildCount, opt => opt.Ignore());

            CreateMap<IdentityUser, OrganizationUnitUserDto>();

            CreateMap<IdentityUser, UserLookupDto>();
        }
    }
}