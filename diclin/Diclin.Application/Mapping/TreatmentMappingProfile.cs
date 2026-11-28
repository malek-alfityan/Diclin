using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for visits (Treatment = medical record of one visit) and treatment plans.
/// Used by: Treatment service (Dentist writes; Secretary and Patient read).
///
///   Treatment              → TreatmentDto      (visit history)
///   CreateTreatmentDto     → Treatment         (dentist records a visit)
///   UpdateTreatmentDto     → Treatment         (dentist edits a visit)
///   TreatmentPlan          → TreatmentPlanDto  (plans list)
///   CreateTreatmentPlanDto → TreatmentPlan     (dentist creates a plan)
///   UpdateTreatmentPlanDto → TreatmentPlan     (dentist edits a plan)
///
/// Not mapped on purpose (set by the service): DentistId (the signed-in dentist),
/// CreateTreatmentDto.Services (becomes the visit invoice lines), CompletedAt (set when Status becomes Completed).
/// </summary>
public class TreatmentMappingProfile : Profile
{
    public TreatmentMappingProfile()
    {
        CreateMap<Treatment, TreatmentDto>()
            .ForMember(dto => dto.PatientName, options => options.MapFrom(treatment => treatment.Patient.User.FullName))
            .ForMember(dto => dto.DentistName, options => options.MapFrom(treatment => treatment.Dentist.User.FullName))
            .ForMember(dto => dto.TreatmentPlanTitle, options => options.MapFrom(treatment => treatment.TreatmentPlan != null ? treatment.TreatmentPlan.Title : null))
            .ForMember(dto => dto.InvoiceId, options => options.MapFrom(treatment => treatment.Invoice != null ? treatment.Invoice.Id : (int?)null))
            .ForMember(dto => dto.InvoiceTotal, options => options.MapFrom(treatment => treatment.Invoice != null ? treatment.Invoice.TotalAmount : (decimal?)null));

        CreateMap<CreateTreatmentDto, Treatment>(MemberList.Source)
            .ForSourceMember(dto => dto.Services, options => options.DoNotValidate());

        CreateMap<UpdateTreatmentDto, Treatment>(MemberList.Source);

        CreateMap<TreatmentPlan, TreatmentPlanDto>()
            .ForMember(dto => dto.PatientName, options => options.MapFrom(plan => plan.Patient.User.FullName))
            .ForMember(dto => dto.DentistName, options => options.MapFrom(plan => plan.Dentist.User.FullName))
            .ForMember(dto => dto.ServiceName, options => options.MapFrom(plan => plan.Service != null ? plan.Service.Name : null));

        CreateMap<CreateTreatmentPlanDto, TreatmentPlan>(MemberList.Source);

        CreateMap<UpdateTreatmentPlanDto, TreatmentPlan>(MemberList.Source);
    }
}
