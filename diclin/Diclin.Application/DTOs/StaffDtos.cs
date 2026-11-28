namespace Diclin.Application.DTOs;

/// <summary>
/// Read model of a dentist (name, specialization, license).
/// Used by: Patient and Secretary (choose dentist), Admin (list).
/// Used for: Dentist dropdowns when booking, and dentists list.
/// </summary>
public class DentistDto
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Specialization { get; set; }
    public string? LicenseNumber { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>
/// Read model of a secretary.
/// Used by: Admin.
/// Used for: Secretaries list.
/// </summary>
public class SecretaryDto
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public DateOnly? HireDate { get; set; }
    public bool IsActive { get; set; }
}
