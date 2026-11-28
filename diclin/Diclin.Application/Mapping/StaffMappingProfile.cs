using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for dentists, secretaries and the dentist's weekly working hours.
/// Used by: Staff service (Admin), dentist schedule service (Dentist), booking (Patient, Secretary).
///
///   Dentist             → DentistDto           (dentist lists and dropdowns)
///   Secretary           → SecretaryDto         (Admin secretaries list)
///   Dentist             → DentistScheduleDto   (working hours page, booking forms)
///   DentistWorkingHours → WorkingDayDto        (one working day)
///   WorkingDayDto       → DentistWorkingHours  (dentist saves the schedule)
///   SetHeadDentistDto   → Dentist              (Admin toggles head dentist)
///
/// Name, phone and active state come from the linked User account.
/// </summary>
public class StaffMappingProfile : Profile
{
    public StaffMappingProfile()
    {
        CreateMap<Dentist, DentistDto>()
            .ForMember(dto => dto.FullName, options => options.MapFrom(dentist => dentist.User.FullName))
            .ForMember(dto => dto.PhoneNumber, options => options.MapFrom(dentist => dentist.User.PhoneNumber))
            .ForMember(dto => dto.IsActive, options => options.MapFrom(dentist => dentist.User.IsActive));

        CreateMap<Secretary, SecretaryDto>()
            .ForMember(dto => dto.FullName, options => options.MapFrom(secretary => secretary.User.FullName))
            .ForMember(dto => dto.PhoneNumber, options => options.MapFrom(secretary => secretary.User.PhoneNumber))
            .ForMember(dto => dto.IsActive, options => options.MapFrom(secretary => secretary.User.IsActive));

        CreateMap<DentistWorkingHours, WorkingDayDto>();

        CreateMap<WorkingDayDto, DentistWorkingHours>(MemberList.Source);

        CreateMap<Dentist, DentistScheduleDto>()
            .ForMember(dto => dto.DentistId, options => options.MapFrom(dentist => dentist.Id))
            .ForMember(dto => dto.DentistName, options => options.MapFrom(dentist => dentist.User.FullName))
            // Always Sunday → Saturday, so the page shows days in order
            .ForMember(dto => dto.WorkingDays, options => options.MapFrom(dentist => dentist.WorkingHours.OrderBy(day => day.DayOfWeek)));

        CreateMap<SetHeadDentistDto, Dentist>(MemberList.Source);
    }
}
