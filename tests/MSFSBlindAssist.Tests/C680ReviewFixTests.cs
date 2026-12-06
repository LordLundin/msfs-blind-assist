using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>Defects the 2026-12-06 C680 code review found, pinned so they stay fixed.</summary>
public class C680ReviewFixTests
{
    [Fact]
    public void AltimeterRangeMessageNamesTheRangeTheValidatorTakes()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("Enter 850 to 1090 hPa, 25.00 to 32.00 inches, or std", SkywardC680Definition.BaroRangeMessage);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
