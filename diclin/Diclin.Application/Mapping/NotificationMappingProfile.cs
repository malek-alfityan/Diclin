using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for patient notifications (in-app and SMS).
/// Used by: NotificationService (Secretary and Admin send and list; Patient reads own inbox).
///
///   Notification          → NotificationDto  (notification list, sending history, patient inbox)
///   CreateNotificationDto → Notification     (secretary writes a message; one row per chosen channel)
///
/// Not mapped on purpose (set by the service): Channel (one row per channel in Channels), Status, ScheduledAt,
/// SentAt, SentToPhoneNumber (copied at send time), CreatedByUserId, AttemptCount, LastError.
/// RecallCandidateDto is built in the repository query; RecallResultDto and UnreadCountDto by the service.
/// </summary>
public class NotificationMappingProfile : Profile
{
    public NotificationMappingProfile()
    {
        CreateMap<Notification, NotificationDto>()
            .ForMember(dto => dto.PatientName, options => options.MapFrom(notification => notification.Patient.User.FullName))
            .ForMember(dto => dto.CreatedByName, options => options.MapFrom(notification => notification.CreatedByUser != null ? notification.CreatedByUser.FullName : null));

        CreateMap<CreateNotificationDto, Notification>(MemberList.Source)
            .ForSourceMember(dto => dto.Channels, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.ScheduledAt, options => options.DoNotValidate())
            .ForMember(notification => notification.ScheduledAt, options => options.Ignore());
    }
}
