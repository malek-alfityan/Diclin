using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for the waiting queue and treatment rooms.
/// Used by: QueueService and DentalRoomService (Secretary, Dentist; the patient reads own status).
///
///   QueueTicket         → QueueTicketDto  (queue board rows)
///   DentalRoom          → DentalRoomDto   (rooms list, queue board)
///   CreateDentalRoomDto → DentalRoom      (Admin adds a room)
///   UpdateDentalRoomDto → DentalRoom      (Admin renames / archives a room)
///
/// Not mapped on purpose (set or calculated by the services): PeopleAhead, EstimatedWaitMinutes,
/// the ticket's invoice fields, room Status / StatusChangedAt (rules in DentalRoomService and QueueService),
/// QueueBoardDto, DentistQueueDto and MyQueueStatusDto (built by QueueService).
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
            .ForMember(dto => dto.PeopleAhead, options => options.Ignore())
            .ForMember(dto => dto.EstimatedWaitMinutes, options => options.Ignore())
            .ForMember(dto => dto.InvoiceId, options => options.Ignore())
            .ForMember(dto => dto.InvoicePaymentStatus, options => options.Ignore())
            .ForMember(dto => dto.InvoiceRemainingAmount, options => options.Ignore());

        CreateMap<DentalRoom, DentalRoomDto>()
            .ForMember(dto => dto.CurrentDentistName, options => options.MapFrom(room => room.CurrentDentist != null ? room.CurrentDentist.User.FullName : null));

        CreateMap<CreateDentalRoomDto, DentalRoom>(MemberList.Source);

        CreateMap<UpdateDentalRoomDto, DentalRoom>(MemberList.Source);
    }
}
