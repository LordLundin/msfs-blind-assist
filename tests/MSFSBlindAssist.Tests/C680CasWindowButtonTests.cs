using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Alt+E window's acknowledge buttons (C680-BUGS "Acknowledge a caution or warning from the Alt+E window",
/// 2026-12-11): each presses a glareshield acknowledge button through the panel's own path, so its write is that
/// control's write in <see cref="C680Commands"/> ([C680-1]), and each has its own access key.
/// </summary>
public class C680CasWindowButtonTests
{
    private static char AccessKey(string label) => char.ToUpperInvariant(label[label.IndexOf('&') + 1]);

    [Fact]
    public void EachButtonPressesAGlareshieldMomentaryButtonWithItsOwnWrite()
    {
        var vars = new SkywardC680Definition().GetVariables();
        foreach (var (_, key) in SkywardC680Definition.CasWindowButtons)
        {
            Assert.True(vars.TryGetValue(key, out var def), key);
            Assert.True(def!.IsMomentary && def.RenderAsButton, key);
            foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
                Assert.NotEmpty(C680Commands.For(key, 1, sim));
        }
        Assert.Equal(new[] { "C680_MASTER_CAUT_ACK", "C680_MASTER_WARN_ACK" }, SkywardC680Definition.CasWindowButtons.Select(b => b.controlKey));
    }

    [Fact]
    public void EachButtonHasItsOwnAccessKey()
    {
        var keys = SkywardC680Definition.CasWindowButtons.Select(b => b.label).ToList();
        Assert.All(keys, l => Assert.Equal(1, l.Count(c => c == '&')));
        var letters = keys.Select(AccessKey).ToList();
        Assert.Equal(letters.Count, letters.Distinct().Count());
        Assert.Equal(new[] { 'C', 'W' }, letters);
    }
}
