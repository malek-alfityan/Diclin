using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for patients and the patient file.
/// Used by: Patient service (Secretary, Dentist; Patient for own data).
///
///   Patient          → PatientDto         (patient lists, search results)
///   Patient          → PatientDetailsDto  (patient file: visits, plans, invoices, dependents)
///   Patient          → FamilyMemberDto    ("book for" dropdown: me + my dependents)
///   CreatePatientDto → User + Patient     (Secretary registers a patient: account part + medical part)
///   UpdatePatientDto → User + Patient     (Secretary edits a patient)
///
/// A patient's name, phone and email live on the User account; medical data lives on Patient.
/// Not mapped on purpose (set by the service): Password (hashed), NotificationPhoneNumber
/// (defaults to the login phone unless a custom one is given), Role (always Patient).
/// </summary>
public class PatientMappingProfile : Profile
{
    public PatientMappingProfile()
    {
        CreateMap<Patient, PatientDto>()
            .ForMember(dto => dto.FirstName, options => options.MapFrom(patient => patient.User.FirstName))
            .ForMember(dto => dto.MiddleName, options => options.MapFrom(patient => patient.User.MiddleName))
            .ForMember(dto => dto.LastName, options => options.MapFrom(patient => patient.User.LastName))
            .ForMember(dto => dto.FullName, options => options.MapFrom(patient => patient.User.FullName))
            .ForMember(dto => dto.PhoneNumber, options => options.MapFrom(patient => patient.User.PhoneNumber))
            .ForMember(dto => dto.Email, options => options.MapFrom(patient => patient.User.Email))
            .ForMember(dto => dto.HasLogin, options => options.MapFrom(patient => patient.User.CanLogin))
            .ForMember(dto => dto.GuardianName, options => options.MapFrom(patient => patient.Guardian != null ? patient.Guardian.User.FullName : null));

        CreateMap<Patient, PatientDetailsDto>()
            .IncludeBase<Patient, PatientDto>()
            .ForMember(dto => dto.CreatedAt, options => options.MapFrom(patient => patient.User.CreatedAt))
            .ForMember(dto => dto.ArchivedByName, options => options.MapFrom(patient => patient.ArchivedByUser != null ? patient.ArchivedByUser.FullName : null))
            // Newest first in the patient file
            .ForMember(dto => dto.Appointments, options => options.MapFrom(patient => patient.Appointments.OrderByDescending(a => a.Date).ThenByDescending(a => a.StartTime)))
            .ForMember(dto => dto.Treatments, options => options.MapFrom(patient => patient.Treatments.OrderByDescending(t => t.VisitDate)))
            .ForMember(dto => dto.TreatmentPlans, options => options.MapFrom(patient => patient.TreatmentPlans.OrderByDescending(p => p.CreatedAt)))
            .ForMember(dto => dto.Invoices, options => options.MapFrom(patient => patient.Invoices.OrderByDescending(i => i.IssueDate)));

        // "Book for" dropdown row; IsSelf is set by the service
        CreateMap<Patient, FamilyMemberDto>()
            .ForMember(dto => dto.PatientId, options => options.MapFrom(patient => patient.Id))
            .ForMember(dto => dto.FullName, options => options.MapFrom(patient => patient.User.FullName))
            .ForMember(dto => dto.IsSelf, options => options.Ignore());

        MapPatientForm<CreatePatientDto>();
        MapPatientForm<UpdatePatientDto>();
    }

    /// <summary>Create and update forms share the same fields (PatientInfoDto), so they share the same rules.</summary>
    private void MapPatientForm<TPatientForm>() where TPatientForm : PatientInfoDto
    {
        // Account part: name, email, login phone
        var userMap = CreateMap<TPatientForm, User>(MemberList.Source)
            .ForSourceMember(dto => dto.NotificationPhoneNumber, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.DateOfBirth, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.Gender, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.MedicalHistory, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.GuardianId, options => options.DoNotValidate());

        // Medical part: birth date, gender, history, guardian
        var patientMap = CreateMap<TPatientForm, Patient>(MemberList.Source)
            .ForSourceMember(dto => dto.FirstName, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.MiddleName, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.LastName, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.Email, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.PhoneNumber, options => options.DoNotValidate())
            .ForSourceMember(dto => dto.NotificationPhoneNumber, options => options.DoNotValidate())
            .ForMember(patient => patient.NotificationPhoneNumber, options => options.Ignore());

        // Password is hashed by the service into User.PasswordHash; it is never copied by mapping
        if (typeof(TPatientForm) == typeof(CreatePatientDto))
        {
            userMap.ForSourceMember(nameof(CreatePatientDto.Password), options => options.DoNotValidate());
            patientMap.ForSourceMember(nameof(CreatePatientDto.Password), options => options.DoNotValidate());
        }
    }
}
