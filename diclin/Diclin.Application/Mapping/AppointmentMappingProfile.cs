using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for appointments.
/// Used by: Appointment service (Patient, Secretary, Dentist) and the public schedule (anonymous).
///
///   Appointment           → AppointmentDto         (schedules, lists, patient file)
///   Appointment           → PublicScheduleSlotDto  (public schedule: time + dentist only, NO patient data)
///   RequestAppointmentDto → Appointment            (patient requests a booking → Pending)
///   CreateAppointmentDto  → Appointment            (staff books directly)
///   UpdateAppointmentDto  → Appointment            (staff moves/edits a booking)
///
/// Not mapped on purpose (set by the service): EndTime for patient requests (StartTime + dentist slot length),
/// PatientId for patient requests (the signed-in patient), Status changes (ChangeAppointmentStatusDto has rules).
/// </summary>
public class AppointmentMappingProfile : Profile
{
    public AppointmentMappingProfile()
    {
        CreateMap<Appointment, AppointmentDto>()
            .ForMember(dto => dto.PatientName, options => options.MapFrom(appointment => appointment.Patient.User.FullName))
            .ForMember(dto => dto.DentistName, options => options.MapFrom(appointment => appointment.Dentist.User.FullName));

        CreateMap<Appointment, PublicScheduleSlotDto>()
            .ForMember(dto => dto.DentistName, options => options.MapFrom(appointment => appointment.Dentist.User.FullName))
            // Rejected and cancelled appointments free their slot again
            .ForMember(dto => dto.IsBooked, options => options.MapFrom(appointment =>
                appointment.Status != AppointmentStatus.Rejected && appointment.Status != AppointmentStatus.Cancelled));

        // PatientId is decided by the service (the signed-in patient, or a dependent after checking guardianship)
        CreateMap<RequestAppointmentDto, Appointment>(MemberList.Source)
            .ForSourceMember(dto => dto.PatientId, options => options.DoNotValidate())
            .ForMember(appointment => appointment.PatientId, options => options.Ignore());

        CreateMap<CreateAppointmentDto, Appointment>(MemberList.Source);

        CreateMap<UpdateAppointmentDto, Appointment>(MemberList.Source);
    }
}
