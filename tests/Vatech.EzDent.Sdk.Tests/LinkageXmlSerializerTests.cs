using System;
using System.IO;
using System.Xml.Linq;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Xml;
using Xunit;

namespace Vatech.EzDent.Sdk.Tests;

public sealed class LinkageXmlSerializerTests
{
    [Fact]
    public void Serialize_MatchesGoldenXmlFixture()
    {
        var patient = new EzDentPatient
        {
            ChartNumber = "123",
            FirstName = "John",
            LastName = "Smith",
            Birthday = new DateTime(1972, 12, 18),
            Address = "123 Main St, Salem, OR",
            ZipCode = "97302",
            Phone = "(503)363-5432",
            Mobile = "(503)215-3215",
            SocialId = "123456789",
            Gender = EzDentGender.Male
        };

        var actualXml = NormalizeLineEndings(LinkageXmlSerializer.Serialize(patient));
        var goldenPath = Path.Combine(AppContext.BaseDirectory, "TestData", "linkage.golden.xml");
        var goldenXml = NormalizeLineEndings(File.ReadAllText(goldenPath));

        Assert.Equal(goldenXml, actualXml);
    }

    [Fact]
    public void SerializeAndDeserialize_PreservesMarathiDevanagariAndApostrophe()
    {
        var patient = new EzDentPatient
        {
            ChartNumber = "P-404",
            FirstName = "आरव",
            LastName = "D'Souza",
            Birthday = new DateTime(1995, 3, 9),
            Gender = EzDentGender.Female,
            Address = "साने गुरुजी मार्ग & फ्लॅट <4>",
            Mobile = "+91-9876543210"
        };

        var xml = LinkageXmlSerializer.Serialize(patient);
        var roundTripped = LinkageXmlSerializer.Deserialize(xml);

        Assert.Equal(patient.ChartNumber, roundTripped.ChartNumber);
        Assert.Equal("आरव", roundTripped.FirstName);
        Assert.Equal("D'Souza", roundTripped.LastName);
        Assert.Equal(patient.Birthday, roundTripped.Birthday);
        Assert.Equal(patient.Gender, roundTripped.Gender);
        Assert.Equal(patient.Address, roundTripped.Address);
        Assert.Equal(patient.Mobile, roundTripped.Mobile);

        var doc = XDocument.Parse(xml);
        Assert.Equal("utf-8", doc.Declaration?.Encoding);
    }

    private static string NormalizeLineEndings(string text)
    {
        return text.Replace("\r\n", "\n").Trim();
    }
}
