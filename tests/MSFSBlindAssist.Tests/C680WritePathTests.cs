using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [C680-24]: every C680 calculator write goes through the unique path. MobiFlight drops a write byte-identical to
/// the one before it ([VAR-4], [SIM-17]), so a second press of the same button in a row, or the same pick after the
/// switch was moved in the cockpit, would otherwise do nothing.
/// </summary>
public class C680WritePathTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    /// <summary>The C680 code that writes: the definition's folder and its windows.</summary>
    private static IEnumerable<string> C680SourceFiles()
    {
        string root = Bbs757SeamsTests.RepoRoot();
        foreach (string dir in new[] { "MSFSBlindAssist/Aircraft/Citation680", "MSFSBlindAssist/Forms/Citation680" })
            foreach (string f in Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs"))
                yield return f;
    }

    // ExecuteCalculatorCodeUnique( does not match: the name runs on before its parenthesis.
    private static readonly Regex PlainCalculatorCall = new(@"\bExecuteCalculatorCode\(", RegexOptions.Compiled);

    [Fact]
    public void NoC680CodeWritesThroughThePlainCalculatorPath()
    {
        var offenders = C680SourceFiles()
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (File: Path.GetFileName(f), Line: i + 1, Text: line)))
            .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && PlainCalculatorCall.IsMatch(x.Text))
            .Select(x => $"{x.File}:{x.Line}")
            .ToList();
        Assert.True(offenders.Count == 0, "Plain ExecuteCalculatorCode in C680 code (use ExecuteCalculatorCodeUnique): "
            + string.Join(", ", offenders));
    }

    /// <summary>
    /// Generated from the definition: a momentary button is valueless (every press writes the same thing), so it
    /// never takes the plain SetLVar path, whose calculator form would repeat byte-identical.
    /// </summary>
    [Fact]
    public void NoMomentaryButtonIsAPlainLVarWrite()
    {
        var buttons = Vars.Where(kv => kv.Value.IsMomentary).Select(kv => kv.Key).ToList();
        Assert.NotEmpty(buttons);
        Assert.DoesNotContain(buttons, SkywardC680Definition.IsPlainLVarWrite);
    }

    [Fact]
    public void APulsePressesAndReleasesTheLVarByCalculator()
        => Assert.Equal(("1 (>L:FADEC_RESET_L)", "0 (>L:FADEC_RESET_L)"), SkywardC680Definition.PulseCodes("FADEC_RESET_L"));
}
