using Vatech.EzDent.LocalBridge;
using Vatech.EzDent.Sdk.Models;
using Xunit;

namespace Vatech.EzDent.Sdk.Tests;

public sealed class UriProtocolHandlerTests
{
    [Fact]
    public void TryParseAndValidate_AcceptsValidUri()
    {
        const string uri = "vatech-ezdent://open?chartNumber=P-101&firstName=Aarav&lastName=D%27Souza&dob=1992-05-14&gender=Male";

        var ok = UriProtocolHandler.TryParseAndValidate(uri, out var patient, out var err);

        Assert.True(ok, err);
        Assert.NotNull(patient);
        Assert.Equal("P-101", patient!.ChartNumber);
        Assert.Equal("Aarav", patient.FirstName);
        Assert.Equal("D'Souza", patient.LastName);
        Assert.Equal(EzDentGender.Male, patient.Gender);
    }

    [Fact]
    public void TryParseAndValidate_RejectsUnknownParametersAndControlChars()
    {
        Assert.False(UriProtocolHandler.TryParseAndValidate(
            "vatech-ezdent://open?chartNumber=P1&firstName=A&evil=1",
            out _,
            out _));

        Assert.False(UriProtocolHandler.TryParseAndValidate(
            "vatech-ezdent://open?chartNumber=P1%0A&firstName=A",
            out _,
            out _));
    }
}
