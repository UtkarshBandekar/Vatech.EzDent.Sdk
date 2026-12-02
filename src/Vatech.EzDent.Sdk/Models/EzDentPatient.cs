using System;
using System.Collections.Generic;

namespace Vatech.EzDent.Sdk.Models
{
    /// <summary>
    /// Patient demographic payload sent to Vatech EzDent-i via <c>linkage.xml</c>.
    /// </summary>
    public sealed class EzDentPatient
    {
        /// <summary>
        /// Unique chart number or patient identifier in the Practice Management System (PMS).
        /// Required by EzDent-i to match or create the patient record.
        /// </summary>
        public string ChartNumber { get; set; } = string.Empty;

        /// <summary>
        /// Patient first (given) name.
        /// </summary>
        public string FirstName { get; set; } = string.Empty;

        /// <summary>
        /// Patient last (family) name.
        /// </summary>
        public string LastName { get; set; } = string.Empty;

        /// <summary>
        /// Patient date of birth.
        /// </summary>
        public DateTime? Birthday { get; set; }

        /// <summary>
        /// Patient gender.
        /// </summary>
        public EzDentGender Gender { get; set; } = EzDentGender.Unknown;

        /// <summary>
        /// Street address.
        /// </summary>
        public string? Address { get; set; }

        /// <summary>
        /// Postal or ZIP code.
        /// </summary>
        public string? ZipCode { get; set; }

        /// <summary>
        /// Landline or primary telephone number.
        /// </summary>
        public string? Phone { get; set; }

        /// <summary>
        /// Mobile telephone number.
        /// </summary>
        public string? Mobile { get; set; }

        /// <summary>
        /// National/regional ID or social security number (optional).
        /// </summary>
        public string? SocialId { get; set; }

        /// <summary>
        /// Validates that required patient demographic fields are present before bridging to EzDent-i.
        /// </summary>
        /// <returns>A list of validation error messages; empty when valid.</returns>
        public IReadOnlyList<string> Validate()
        {
            var errors = new List<string>();

            if (string.IsNullOrWhiteSpace(ChartNumber))
            {
                errors.Add("ChartNumber is required so EzDent-i can uniquely match or create the patient.");
            }

            if (string.IsNullOrWhiteSpace(FirstName) && string.IsNullOrWhiteSpace(LastName))
            {
                errors.Add("At least one of FirstName or LastName must be provided.");
            }

            return errors;
        }
    }
}
