using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for patient notifications (SMS / in-app).
/// Used by: Notification service (Secretary sends; Patient reads own).
///
///   Notification          → NotificationDto  (notification list, sending history)
///   CreateNotificationDto → Notification     (secretary sends a notification)
///
/// Not mapped on purpose (set by the service): ScheduledAt when empty (= now),
/// SentToPhoneNumber (patient's notification phone), Status (Scheduled → Sent/Failed).
/// </summary>
public class NotificationMappingProfile : Profile
{
    public NotificationMappingProfile()
    {
        CreateMap<Notification, NotificationDto>();

        CreateMap<CreateNotificationDto, Notification>(MemberList.Source)
            .ForSourceMember(dto => dto.ScheduledAt, options => options.DoNotValidate())
            .ForMember(notification => notification.ScheduledAt, options => options.Ignore());
    }
}
