using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The CPDLC message call's wiring: one read of the aircraft's CPDLC threads per GPS frame (once a second, over the
/// definition's one MFD client, [C680-4]) fed to <see cref="C680CpdlcMessages"/>, and its notice spoken unless its
/// Ctrl+M row ("CPDLC Message") is unticked. It speaks from a SimConnect callback, outside MainForm's mute wrap, so
/// it checks the row itself, as the waypoint passing call does.
/// </summary>
public partial class SkywardC680Definition
{
    internal const string CpdlcMessageKey = "C680_CPDLC_MESSAGE";

    private readonly C680CpdlcMessages _cpdlcMessages = new();
    private SimConnectManager? _cpdlcSource;
    private bool _cpdlcReading;

    /// <summary>From <see cref="Start"/>: follow the GPS frames of this connection.</summary>
    private void StartCpdlcMessages(SimConnectManager simConnect)
    {
        StopCpdlcMessages();
        _cpdlcSource = simConnect;
        simConnect.GpsWaypointReceived += OnCpdlcFrame;
    }

    /// <summary>From <see cref="StopCasMonitor"/>: the aircraft is no longer current.</summary>
    private void StopCpdlcMessages()
    {
        if (_cpdlcSource != null) _cpdlcSource.GpsWaypointReceived -= OnCpdlcFrame;
        _cpdlcSource = null;
        _cpdlcMessages.Reset();
    }

    private async void OnCpdlcFrame(object? sender, SimConnectManager.GpsWaypointData data)
    {
        // One read at a time: a slow answer never queues the frames behind it.
        if (_cpdlcReading) return;
        _cpdlcReading = true;
        try
        {
            string reply = await MfdClient.InvokeAsync("__MSFSBA_C680_EIS && __MSFSBA_C680_EIS.cpdlc ? __MSFSBA_C680_EIS.cpdlc() : ''");
            if (_cpdlcSource == null) return;   // stopped while the read was out
            if (_cpdlcMessages.Feed(reply, Environment.TickCount64) is { } line && !IsMuted(CpdlcMessageKey)) _backgroundAnnouncer?.Announce(line);
        }
        catch (Exception ex) { Log.Debug("C680", $"CPDLC messages: {ex.Message}"); }
        finally { _cpdlcReading = false; }
    }
}
