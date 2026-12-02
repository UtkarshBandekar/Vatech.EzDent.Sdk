using System;
using System.Xml.Linq;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Xml;
using Xunit;

namespace Vatech.EzDent.Sdk.Tests;

public sealed class LinkageXmlSerializerTests
{
    [Fact]
    public void Serialize_ProducesExpectedLinkageParameterSchema()
    {
        var patient = new EzDentPatient
        {
            ChartNumber = "CH-42",
            FirstName = "John",
            LastName = "Smith",
            Birthday = new DateTime(1972, 12, 18),
            Address = "123 Main St",
            ZipCode = "97302",
            Phone = "(503)363-5432",
            Mobile = "(503)215-3215",
            SocialId = "123456789",
            Gender = EzDentGender.Male
        };

        var xml = LinkageXmlSerializer.Serialize(patient);
        var doc = XDocument.Parse(xml);

        Assert.Equal("LinkageParameter", doc.Root?.Name.LocalName);
        var patientEl = doc.Root?.Element("Patient");
        Assert.NotNull(patientEl);
        Assert.Equal("Smith", patientEl!.Attribute("LastName")?.Value);
        Assert.Equal("John", patientEl.Attribute("FirstName")?.Value);
        Assert.Equal("CH-42", patientEl.Attribute("ChartNumber")?.Value);
        Assert.Equal("18/12/1972", patientEl.Element("Birthday")?.Value);
        Assert.Equal("Male", patientEl.Element("Gender")?.Value);
        Assert.Equal("123456789", patientEl.Element("SocialID")?.Value);
    }

    [Fact]
    public void SerializeAndDeserialize_PreservesSpecialCharactersAndFields()
    {
        var patient = new EzDentPatient
        {
            ChartNumber = "P&001",
            FirstName = "Aarav",
            LastName = "O'Connor",
            Birthday = new DateTime(1995, 3, 9),
            Gender = EzDentGender.Female,
            Address = "Flat 4 <East> & Wing",
            Mobile = "+91-9876543210"
        };

        var xml = LinkageXmlSerializer.Serialize(patient);
        var roundTripped = LinkageXmlSerializer.Deserialize(xml);

        Assert.Equal(patient.ChartNumber, roundTripped.ChartNumber);
        Assert.Equal(patient.FirstName, roundTripped.FirstName);
        Assert.Equal(patient.LastName, roundTripped.LastName);
        Assert.Equal(patient.Birthday, roundTripped.Birthday);
        Assert.Equal(patient.Gender, roundTripped.Gender);
        Assert.Equal(patient.Address, roundTripped.Address);
        Assert.Equal(patient.Mobile, roundTripped.Mobile);
    }
}
