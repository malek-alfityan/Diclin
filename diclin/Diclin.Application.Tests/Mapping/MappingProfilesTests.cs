using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Diclin.Application.Tests.Mapping;

/// <summary>
/// Checks every AutoMapper profile in Diclin.Application.
/// - AllProfiles_AreValid fails if any DTO field has no source (read maps) or any input DTO field
///   is silently dropped (write maps). Run it after changing any entity, DTO or profile.
/// - The other tests check the rules that matter most (privacy, protected fields, renamed fields).
/// </summary>
// ───── Value reference ─────
// mapper         = AutoMapper built from all profiles of the Application layer (same as the running app)
// mappedDto      = result of mapping an entity to a DTO
// mappedEntity   = result of mapping an input DTO onto an entity
public class MappingProfilesTests
{
    private static readonly MapperConfiguration MapperConfiguration =
        new(config => config.AddMaps(typeof(Diclin.Application.DependencyInjection).Assembly), NullLoggerFactory.Instance);

    private readonly IMapper mapper = MapperConfiguration.CreateMapper();

    [Fact]
    public void AllProfiles_AreValid()
    {
        MapperConfiguration.AssertConfigurationIsValid();
    }

    [Fact]
    public void Patient_ToPatientDto_TakesNameAndPhoneFromUserAccount()
    {
        var guardian = new Patient { Id = 1, User = new User { FirstName = "Omar", LastName = "Haddad" } };
        var patient = new Patient
        {
            Id = 2,
            UserId = 20,
            User = new User { FirstName = "Lina", LastName = "Haddad", PhoneNumber = "0791234567", PasswordHash = "hash" },
            DateOfBirth = DateOnly.FromDateTime(DateTime.Today.AddYears(-10)),
            Gender = Gender.Female,
            NotificationPhoneNumber = "0797777777",
            GuardianId = 1,
            Guardian = guardian
        };

        var mappedDto = mapper.Map<PatientDto>(patient);

        Assert.Equal("Lina Haddad", mappedDto.FullName);
        Assert.Equal("0791234567", mappedDto.PhoneNumber);
        Assert.Equal("Omar Haddad", mappedDto.GuardianName);
        Assert.True(mappedDto.HasLogin);
        Assert.True(mappedDto.IsMinor);
    }

    [Fact]
    public void PublicScheduleSlot_HasNoPatientData_AndCancelledSlotIsFree()
    {
        var cancelledAppointment = new Appointment
        {
            DentistId = 5,
            Dentist = new Dentist { User = new User { FirstName = "Sara", LastName = "Ali" } },
            Patient = new Patient { User = new User { FirstName = "Secret", LastName = "Patient" } },
            Date = new DateOnly(2026, 12, 1),
            StartTime = new TimeOnly(10, 0),
            EndTime = new TimeOnly(10, 30),
            Status = AppointmentStatus.Cancelled
        };

        var mappedDto = mapper.Map<PublicScheduleSlotDto>(cancelledAppointment);

        Assert.Equal("Sara Ali", mappedDto.DentistName);
        Assert.False(mappedDto.IsBooked);
        // The public DTO must never get a patient field
        Assert.DoesNotContain(typeof(PublicScheduleSlotDto).GetProperties(), property => property.Name.Contains("Patient"));
    }

    [Fact]
    public void User_ToCurrentUserDto_IncludesHeadDentistFlag()
    {
        var headDentistUser = new User
        {
            Id = 7,
            FirstName = "Sara",
            LastName = "Ali",
            Role = UserRole.Dentist,
            Dentist = new Dentist { Id = 3, IsHeadDentist = true }
        };

        var mappedDto = mapper.Map<CurrentUserDto>(headDentistUser);

        Assert.Equal(7, mappedDto.UserId);
        Assert.Equal(3, mappedDto.DentistId);
        Assert.True(mappedDto.IsHeadDentist);
        Assert.Null(mappedDto.PatientId);
    }

    [Fact]
    public void UpdatePatientDto_DoesNotOverwriteProtectedFields()
    {
        var existingPatient = new Patient { Id = 9, UserId = 90, NotificationPhoneNumber = "0790000000" };
        var updatePatientDto = new UpdatePatientDto
        {
            FirstName = "New",
            LastName = "Name",
            NotificationPhoneNumber = null,
            Gender = Gender.Male,
            DateOfBirth = new DateOnly(1990, 1, 1)
        };

        var mappedEntity = mapper.Map(updatePatientDto, existingPatient);

        Assert.Equal(9, mappedEntity.Id);
        Assert.Equal(90, mappedEntity.UserId);
        Assert.Equal("0790000000", mappedEntity.NotificationPhoneNumber);
        Assert.Equal(Gender.Male, mappedEntity.Gender);
    }

    [Fact]
    public void AdjustStockDto_ChangeBecomesQuantityChange()
    {
        var adjustStockDto = new AdjustStockDto { Change = -3, MovementType = StockMovementType.Usage, Reason = "Fillings" };

        var mappedEntity = mapper.Map<StockMovement>(adjustStockDto);

        Assert.Equal(-3, mappedEntity.QuantityChange);
        Assert.Equal(StockMovementType.Usage, mappedEntity.MovementType);
    }

    [Fact]
    public void RecordPaymentDto_LeavesPatientAndRecorderToTheService()
    {
        var recordPaymentDto = new RecordPaymentDto { Amount = 25m, PaymentMethod = PaymentMethod.Card };

        var mappedEntity = mapper.Map<PatientPayment>(recordPaymentDto);

        Assert.Equal(25m, mappedEntity.Amount);
        Assert.Equal(PaymentMethod.Card, mappedEntity.PaymentMethod);
        Assert.Equal(0, mappedEntity.PatientId);
        Assert.Equal(0, mappedEntity.RecordedByUserId);
    }
}
