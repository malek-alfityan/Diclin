using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for the waiting queue and treatment rooms.
/// Used by: Queue service (Secretary, Dentist; Patient and the public screen read).
///
///   QueueTicket         → QueueTicketDto  (staff queue page)
///   DentalRoom          → DentalRoomDto   (rooms page, waiting screen)
///   CreateDentalRoomDto → DentalRoom      (Admin adds a room)
///   UpdateRoomStatusDto → DentalRoom      (room status change; NewStatus → Status)
///
/// Not mapped on purpose (calculated by the service): PeopleAhead, StatusChangedAt,
/// and the summary screens (QueueDisplayDto, DentistQueueSummaryDto, MyQueueStatusDto).
/// </summary>
public class QueueMappingProfile : Profile
{
    public QueueMappingProfile()
    {
        CreateMap<QueueTicket, QueueTicketDto>()
            .ForMember(dto => dto.PatientName, options => options.MapFrom(ticket => ticket.Patient.User.FullName))
            .ForMember(dto => dto.DentistName, options => options.MapFrom(ticket => ticket.Dentist.User.FullName))
            .ForMember(dto => dto.AppointmentTime, options => options.MapFrom(ticket => ticket.Appointment != null ? ticket.Appointment.StartTime : (TimeOnly?)null))
            .ForMember(dto => dto.DentalRoomName, options => options.MapFrom(ticket => ticket.DentalRoom != null ? ticket.DentalRoom.Name : null))
            .ForMember(dto => dto.PeopleAhead, options => options.Ignore());

        CreateMap<DentalRoom, DentalRoomDto>()
            .ForMember(dto => dto.CurrentDentistName, options => options.MapFrom(room => room.CurrentDentist != null ? room.CurrentDentist.User.FullName : null));

        CreateMap<CreateDentalRoomDto, DentalRoom>(MemberList.Source);

        CreateMap<UpdateRoomStatusDto, DentalRoom>(MemberList.Source)
            .ForMember(room => room.Status, options => options.MapFrom(dto => dto.NewStatus));
    }
}
