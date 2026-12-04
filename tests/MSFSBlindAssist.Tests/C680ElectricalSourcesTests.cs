using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Sovereign+ electrical rows per simulator (<see cref="C680ElectricalSources"/>). MSFS 2024 keeps
/// upstream PR #233's rows exactly; MSFS 2020 reads the sources measured there on 2026-12-03, because
/// it refuses LINE CONNECTION ON, ELECTRICAL GENERATOR VOLTAGE and ELECTRICAL GENERATOR AMPS.
/// </summary>
public class C680ElectricalSourcesTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    // The names MSFS 2020 answered NAME_UNRECOGNIZED for (measured 2026-12-03, package 1.0.7).
    private static readonly string[] RefusedBy2020 = { "LINE CONNECTION ON", "ELECTRICAL GENERATOR VOLTAGE", "ELECTRICAL GENERATOR AMPS" };

    [Theory]
    [InlineData("FS2020", C680Sim.Fs2020)]
    [InlineData("FS2024", C680Sim.Fs2024)]
    [InlineData("Unknown", C680Sim.Fs2024)]
    [InlineData(null, C680Sim.Fs2024)]
    public void SimComesFromTheDetectedVersion(string? detected, C680Sim expected)
        => Assert.Equal(expected, C680ElectricalSources.SimFrom(detected));

    [Fact]
    public void Msfs2024KeepsThePrsElectricalRows()
    {
        var expected = new[]
        {
            "C680_BATT_L_V", "C680_BATT_R_V",
            "C680_GEN_L_ON", "C680_GEN_L_V", "C680_GEN_L_A", "C680_GEN_R_ON", "C680_GEN_R_V", "C680_GEN_R_A", "C680_APU_V", "C680_APU_A",
            "C680_EXT_PWR_AVAIL", "C680_EXT_PWR_ON", "C680_EXT_PWR_V", "C680_BUS_TIE_CONN", "C680_AVN_POWER",
            "C680_STBY_LED_G", "C680_STBY_LED_A"
        };
        Assert.Equal(expected, C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2024));
    }

    [Fact]
    public void Msfs2024KeepsThePrsApuRows()
        => Assert.Equal(new[] { "C680_APU_RPM", "C680_APU_GEN_ON", "C680_APU_BLEED_ON", "C680_APU_FIRE" },
            C680ElectricalSources.Keys(C680ElectricalSources.Apu, C680Sim.Fs2024));

    [Fact]
    public void Msfs2024RowsKeepTheirMeasuredNames()
    {
        Assert.Equal("LINE CONNECTION ON:409", Vars["C680_GEN_L_ON"].Name);
        Assert.Equal("LINE CONNECTION ON:86", Vars["C680_GEN_R_ON"].Name);
        Assert.Equal("LINE CONNECTION ON:639", Vars["C680_APU_GEN_ON"].Name);
        Assert.Equal("LINE CONNECTION ON:637", Vars["C680_EXT_PWR_ON"].Name);
        Assert.Equal("LINE CONNECTION ON:473", Vars["C680_BUS_TIE_CONN"].Name);
        Assert.Equal("ELECTRICAL GENERATOR VOLTAGE:3", Vars["C680_APU_V"].Name);
        Assert.Equal("ELECTRICAL GENERATOR AMPS:3", Vars["C680_APU_A"].Name);
        Assert.True(Vars["C680_EXT_PWR_ON"].ExcludeFromBatch);
    }

    [Fact]
    public void Msfs2020ShowsNoNameItRefuses()
    {
        foreach (var rows in new[] { C680ElectricalSources.Electrical, C680ElectricalSources.Apu })
            foreach (var key in C680ElectricalSources.Keys(rows, C680Sim.Fs2020))
                Assert.DoesNotContain(RefusedBy2020, n => Vars[key].Name.StartsWith(n, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("C680_GEN_L_ON_FS2020", "SW_SOV_L_ELEC_BUS_TO_GEN", SimVarType.LVar)]
    [InlineData("C680_GEN_R_ON_FS2020", "SW_SOV_R_ELEC_BUS_TO_R_GEN_CONN", SimVarType.LVar)]
    [InlineData("C680_APU_GEN_ON_FS2020", "SW_SOV_APU_GEN_CONN", SimVarType.LVar)]
    [InlineData("C680_EXT_PWR_ON_FS2020", "SW_SOV_EXT_GEN_CONN", SimVarType.LVar)]
    [InlineData("C680_BUS_TIE_CONN_FS2020", "SW_SOV_BUS_TIE_CONN", SimVarType.LVar)]
    [InlineData("C680_GEN_L_V_FS2020", "ELECTRICAL GENALT BUS VOLTAGE:1", SimVarType.SimVar)]
    [InlineData("C680_GEN_R_A_FS2020", "ELECTRICAL GENALT BUS AMPS:2", SimVarType.SimVar)]
    [InlineData("C680_APU_V_FS2020", "ELECTRICAL GENALT BUS VOLTAGE:3", SimVarType.SimVar)]
    [InlineData("C680_APU_A_FS2020", "ELECTRICAL GENALT BUS AMPS:3", SimVarType.SimVar)]
    [InlineData("C680_BATT_L_A_FS2020", "SW_SOV_ELECTRICAL_BATT_L_AMPS", SimVarType.LVar)]
    [InlineData("C680_BUS_L_ELEC_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:6", SimVarType.SimVar)]
    [InlineData("C680_BUS_R_EMER_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:13", SimVarType.SimVar)]
    [InlineData("C680_BUS_R_AVN_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:4", SimVarType.SimVar)]
    public void Msfs2020ReadsTheMeasuredSources(string key, string name, SimVarType type)
    {
        Assert.Equal(name, Vars[key].Name);
        Assert.Equal(type, Vars[key].Type);
    }

    [Fact]
    public void Msfs2020RowsReadLikeTheir2024Counterparts()
    {
        foreach (var row in C680ElectricalSources.Electrical.Concat(C680ElectricalSources.Apu))
        {
            if (row.Fs2024 == null || row.Fs2020 == null || row.Fs2024 == row.Fs2020) continue;
            var a = Vars[row.Fs2024]; var b = Vars[row.Fs2020];
            Assert.Equal(a.DisplayName, b.DisplayName);
            Assert.Equal(a.ValueDescriptions, b.ValueDescriptions);
        }
    }

    [Fact]
    public void Msfs2020OnlyRowsNeverJoinTheBatch()
    {
        foreach (var key in C680ElectricalSources.Fs2020OnlyKeys)
        {
            var d = Vars[key];
            Assert.Equal(UpdateFrequency.OnRequest, d.UpdateFrequency);
            Assert.False(d.IsAnnounced);
            Assert.True(d.RenderAsReadOnlyStatus);
        }
    }

    [Fact]
    public void EveryMappedKeyIsAVariable()
    {
        foreach (var row in C680ElectricalSources.Electrical.Concat(C680ElectricalSources.Apu))
            foreach (var key in new[] { row.Fs2024, row.Fs2020 }.OfType<string>())
                Assert.True(Vars.ContainsKey(key), key);
    }

    [Fact]
    public void Msfs2020ShowsBusesAndBatteryAmps()
    {
        var shown = C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2020);
        foreach (var key in new[] { "C680_BATT_L_A_FS2020", "C680_BATT_R_A_FS2020", "C680_BUS_L_ELEC_V_FS2020", "C680_BUS_R_ELEC_V_FS2020",
                     "C680_BUS_L_EMER_V_FS2020", "C680_BUS_R_EMER_V_FS2020", "C680_BUS_L_AVN_V_FS2020", "C680_BUS_R_AVN_V_FS2020" })
            Assert.Contains(key, shown);
        Assert.Equal(shown.Count, shown.Select(k => Vars[k].DisplayName).Distinct().Count());
    }

    [Fact]
    public void ADefinitionNotYetStartedShowsThe2024Rows()
        => Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2024),
            new SkywardC680Definition().GetPanelDisplayVariables()["Electrical"]);

    // SwitchAircraft attaches the sim source before its re-registration pump builds MainForm's
    // display-list cache; Start() came too late, and a switch on 2020 cached the 2024 rows.
    [Fact]
    public void AnAttachedDefinitionShowsTheRunningSimsRowsBeforeStart()
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => "FS2020");
        var panels = def.GetPanelDisplayVariables();
        Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2020), panels["Electrical"]);
        Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Apu, C680Sim.Fs2020), panels["APU"]);
    }

    [Fact]
    public void TheRowsFollowTheSimLive()
    {
        string? sim = "Unknown";
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => sim);
        Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2024), def.GetPanelDisplayVariables()["Electrical"]);
        sim = "FS2020";
        Assert.Equal(C680ElectricalSources.Keys(C680ElectricalSources.Electrical, C680Sim.Fs2020), def.GetPanelDisplayVariables()["Electrical"]);
    }
}
