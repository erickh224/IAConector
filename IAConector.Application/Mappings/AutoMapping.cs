using IAConector.Application.Dtos.Commons;
using IAConector.Application.Modules.Users.Dtos;
using IAConector.Domain.Models;
using IAConector.Domain.Models.Paginations;

namespace IAConector.Application.Mappings;

public class AutoMapping : AutoMapper.Profile {
    public AutoMapping() {
        Initialize();
    }

    private void Initialize() {
        CreateMap(typeof(PaginationDto<>), typeof(Pagination<>)).ReverseMap();

        CreateMap<UserDto, User>().ReverseMap();
        CreateMap<CreateUserDto, User>().ForMember(dest => dest.Id, opt => opt.Ignore());
        CreateMap<UpdateUserDto, User>();
    }
}