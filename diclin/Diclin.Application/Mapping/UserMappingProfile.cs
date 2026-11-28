using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for user accounts, staff profiles and the signed-in user.
/// Used by: AuthService, StaffService (Admin).
///
///   User          → UserDto          (basic account data)
///   User          → StaffUserDto     (staff list/details: account + Dentist or Secretary profile)
///   User          → CurrentUserDto   (login response, GET auth/me)
///   CreateUserDto → User             (Admin creates a staff account: account part)
///   UpdateUserDto → User             (Admin edits a staff account: account part)
///
/// Not mapped on purpose (set by the service): PasswordHash (hashed from Password/NewPassword),
/// Specialization/LicenseNumber (Dentist profile), HireDate (Secretary profile), Role, IsActive, Id, CreatedAt.
/// </summary>
public class UserMappingProfile : Profile
{
    public UserMappingProfile()
    {
        CreateMap<User, UserDto>();

        CreateMap<User, StaffUserDto>()
            .IncludeBase<User, UserDto>()
            .ForMember(dto => dto.DentistId, options => options.MapFrom(user => user.Dentist != null ? user.Dentist.Id : (int?)null))
            .ForMember(dto => dto.Specialization, options => options.MapFrom(user => user.Dentist != null ? user.Dentist.Specialization : null))
            .ForMember(dto => dto.LicenseNumber, options => options.MapFrom(user => user.Dentist != null ? user.Dentist.LicenseNumber : null))
            .ForMember(dto => dto.IsHeadDentist, options => options.MapFrom(user => user.Dentist != null && user.Dentist.IsHeadDentist))
            .ForMember(dto => dto.SecretaryId, options => options.MapFrom(user => user.Secretary != null ? user.Secretary.Id : (int?)null))
            .ForMember(dto => dto.HireDate, options => options.MapFrom(user => user.Secretary != null ? user.Secretary.HireDate : null));

        CreateMap<User, CurrentUserDto>()
            .ForMember(dto => dto.UserId, options => options.MapFrom(user => user.Id))
            .ForMember(dto => dto.DentistId, options => options.MapFrom(user => user.Dentist != null ? user.Dentist.Id : (int?)null))
            .ForMember(dto => dto.IsHeadDentist, options => options.MapFrom(user => user.Dentist != null && user.Dentist.IsHeadDentist))
            .ForMember(dto => dto.SecretaryId, options => options.MapFrom(user => user.Secretary != null ? user.Secretary.Id : (int?)null))
            .ForMember(dto => dto.PatientId, options => options.MapFrom(user => user.Patient != null ? user.Patient.Id : (int?)null));

        CreateMap<CreateUserDto, User>(MemberList.Source)
            .ForSourceMember(dto => dto.Password, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.Specialization, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.LicenseNumber, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.HireDate, options => options.DoNotValidate());

        CreateMap<UpdateUserDto, User>(MemberList.Source)
            .ForSourceMember(dto => dto.NewPassword, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.Specialization, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.LicenseNumber, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.HireDate, options => options.DoNotValidate());
    }
}
