using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for user accounts and the signed-in user.
/// Used by: AuthService, user management service (Admin).
///
///   User          → UserDto          (Admin users list/details)
///   User          → CurrentUserDto   (login response, GET auth/me)
///   CreateUserDto → User             (Admin creates a staff account)
///   UpdateUserDto → User             (Admin edits an account)
///
/// Not mapped on purpose (set by the service): PasswordHash (hashed from Password/NewPassword),
/// Specialization/LicenseNumber (go to the Dentist profile), Id, CreatedAt.
/// </summary>
public class UserMappingProfile : Profile
{
    public UserMappingProfile()
    {
        CreateMap<User, UserDto>();

        CreateMap<User, CurrentUserDto>()
            .ForMember(dto => dto.UserId, options => options.MapFrom(user => user.Id))
            .ForMember(dto => dto.DentistId, options => options.MapFrom(user => user.Dentist != null ? user.Dentist.Id : (int?)null))
            .ForMember(dto => dto.IsHeadDentist, options => options.MapFrom(user => user.Dentist != null && user.Dentist.IsHeadDentist))
            .ForMember(dto => dto.SecretaryId, options => options.MapFrom(user => user.Secretary != null ? user.Secretary.Id : (int?)null))
            .ForMember(dto => dto.PatientId, options => options.MapFrom(user => user.Patient != null ? user.Patient.Id : (int?)null));

        CreateMap<CreateUserDto, User>(MemberList.Source)
            .ForSourceMember(dto => dto.Password, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.Specialization, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.LicenseNumber, options => options.DoNotValidate());

        CreateMap<UpdateUserDto, User>(MemberList.Source)
            .ForSourceMember(dto => dto.NewPassword, options => options.DoNotValidate());
    }
}
