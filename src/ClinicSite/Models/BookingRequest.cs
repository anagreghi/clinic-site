using System.ComponentModel.DataAnnotations;

namespace ClinicSite.Models;

/// <summary>Data entered in the booking form.</summary>
public sealed class BookingRequest
{
    [Required(ErrorMessage = "Please choose a service.")]
    public string? ServiceId { get; set; }

    [Required(ErrorMessage = "Please choose a professional.")]
    public string? ProfessionalId { get; set; }

    public AppointmentMode Mode { get; set; } = AppointmentMode.InPerson;

    [Required(ErrorMessage = "Please choose a date.")]
    public DateOnly? Date { get; set; }

    [Required(ErrorMessage = "Please choose a time.")]
    public TimeOnly? Time { get; set; }

    [Required(ErrorMessage = "Please enter your name.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "The name must be between 3 and 100 characters long.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Please enter your email address.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Please enter your phone number.")]
    [RegularExpression(@"^\(?\d{2}\)?[\s-]?9?\d{4}[\s-]?\d{4}$",
        ErrorMessage = "Please enter the phone number with its area code, e.g. (43) 99999-9999.")]
    public string Phone { get; set; } = "";

    [StringLength(500, ErrorMessage = "The message can be at most 500 characters long.")]
    public string? Message { get; set; }

    [MustBeTrue(ErrorMessage = "You must consent to the use of your data for the booking (LGPD).")]
    public bool PrivacyConsent { get; set; }
}

/// <summary>Requires a boolean field to be checked (e.g. accepting terms).</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class MustBeTrueAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) => value is true;
}
