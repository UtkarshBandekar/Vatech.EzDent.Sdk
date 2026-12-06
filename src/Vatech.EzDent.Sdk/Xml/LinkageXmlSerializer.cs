using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml.Linq;
using Vatech.EzDent.Sdk.Models;

namespace Vatech.EzDent.Sdk.Xml
{
    /// <summary>
    /// Serializes and deserializes Vatech EzDent-i <c>linkage.xml</c> payloads.
    /// </summary>
    public static class LinkageXmlSerializer
    {
        /// <summary>
        /// Standard filename expected by Vatech EzDent-i loaders.
        /// </summary>
        public const string LinkageFileName = "linkage.xml";

        /// <summary>
        /// Serializes an <see cref="EzDentPatient"/> into the Vatech <c>&lt;LinkageParameter&gt;</c> XML format.
        /// </summary>
        /// <param name="patient">The patient demographics to serialize.</param>
        /// <param name="birthdayFormat">Date format string for <c>&lt;Birthday&gt;</c> (default <c>dd/MM/yyyy</c>).</param>
        /// <param name="encodingName">XML encoding name (default <c>utf-8</c>).</param>
        /// <returns>Formatted XML string.</returns>
        public static string Serialize(
            EzDentPatient patient,
            string birthdayFormat = "dd/MM/yyyy",
            string encodingName = "utf-8")
        {
            if (patient == null)
            {
                throw new ArgumentNullException(nameof(patient));
            }

            if (string.IsNullOrWhiteSpace(birthdayFormat))
            {
                birthdayFormat = "dd/MM/yyyy";
            }

            var encoding = ResolveEncoding(encodingName);

            var patientElement = new XElement(
                "Patient",
                new XAttribute("LastName", patient.LastName ?? string.Empty),
                new XAttribute("FirstName", patient.FirstName ?? string.Empty),
                new XAttribute("ChartNumber", patient.ChartNumber ?? string.Empty));

            if (patient.Birthday.HasValue)
            {
                patientElement.Add(new XElement(
                    "Birthday",
                    patient.Birthday.Value.ToString(birthdayFormat, CultureInfo.InvariantCulture)));
            }
            else
            {
                patientElement.Add(new XElement("Birthday", string.Empty));
            }

            AddOptionalElement(patientElement, "Address", patient.Address);
            AddOptionalElement(patientElement, "ZipCode", patient.ZipCode);
            AddOptionalElement(patientElement, "Phone", patient.Phone);
            AddOptionalElement(patientElement, "Mobile", patient.Mobile);
            AddOptionalElement(patientElement, "SocialID", patient.SocialId);

            if (patient.Gender != EzDentGender.Unknown)
            {
                patientElement.Add(new XElement("Gender", patient.Gender.ToString()));
            }
            else
            {
                patientElement.Add(new XElement("Gender", string.Empty));
            }

            var document = new XDocument(
                new XDeclaration("1.0", encoding.WebName, null),
                new XElement("LinkageParameter", patientElement));

            using (var writer = new EncodedStringWriter(encoding))
            {
                document.Save(writer, SaveOptions.None);
                return writer.ToString();
            }
        }

        /// <summary>
        /// Resolves a text <see cref="Encoding"/> by name, defaulting to UTF-8 without BOM.
        /// </summary>
        public static Encoding ResolveEncoding(string? encodingName)
        {
            var trimmed = encodingName?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) ||
                string.Equals(trimmed, "utf-8", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "utf8", StringComparison.OrdinalIgnoreCase))
            {
                return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            }

            return Encoding.GetEncoding(trimmed!);
        }

        /// <summary>
        /// Parses a <c>linkage.xml</c> string back into an <see cref="EzDentPatient"/>.
        /// </summary>
        public static EzDentPatient Deserialize(string xml, string birthdayFormat = "dd/MM/yyyy")
        {
            if (string.IsNullOrWhiteSpace(xml))
            {
                throw new ArgumentException("XML content cannot be empty.", nameof(xml));
            }

            var document = XDocument.Parse(xml);
            var patientEl = document.Root?.Element("Patient")
                ?? throw new InvalidDataException("Missing <Patient> element inside <LinkageParameter>.");

            var patient = new EzDentPatient
            {
                LastName = (string?)patientEl.Attribute("LastName") ?? string.Empty,
                FirstName = (string?)patientEl.Attribute("FirstName") ?? string.Empty,
                ChartNumber = (string?)patientEl.Attribute("ChartNumber") ?? string.Empty,
                Address = NullIfEmpty((string?)patientEl.Element("Address")),
                ZipCode = NullIfEmpty((string?)patientEl.Element("ZipCode")),
                Phone = NullIfEmpty((string?)patientEl.Element("Phone")),
                Mobile = NullIfEmpty((string?)patientEl.Element("Mobile")),
                SocialId = NullIfEmpty((string?)patientEl.Element("SocialID"))
            };

            var birthdayText = NullIfEmpty((string?)patientEl.Element("Birthday"));
            if (birthdayText != null)
            {
                string[] formats = { birthdayFormat, "dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd" };
                if (DateTime.TryParseExact(birthdayText, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDob))
                {
                    patient.Birthday = parsedDob;
                }
            }

            var genderText = NullIfEmpty((string?)patientEl.Element("Gender"));
            if (genderText != null && Enum.TryParse<EzDentGender>(genderText, ignoreCase: true, out var parsedGender))
            {
                patient.Gender = parsedGender;
            }

            return patient;
        }

        private static void AddOptionalElement(XElement parent, string name, string? value)
        {
            parent.Add(new XElement(name, value ?? string.Empty));
        }

        private static string? NullIfEmpty(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private sealed class EncodedStringWriter : StringWriter
        {
            public EncodedStringWriter(Encoding encoding)
            {
                Encoding = encoding;
            }

            public override Encoding Encoding { get; }
        }
    }
}
