using System.Runtime.InteropServices;
using System.Text;
using Accessibility;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// Walks a window's MSAA accessibility tree, the same tree a screen reader is handed: names,
/// roles, values and states as the native proxies (and a WebView2's browser) report them, not
/// as the WinForms objects hold them. This is how the developer driver checks reading order,
/// labels and the flyPad/EFB pages. NVDA reads some controls through UI Automation instead, so a
/// node that looks right here can still read differently; this is the closest view available
/// without a screen-reader add-on.
/// </summary>
internal static class DevMsaaWalker
{
    private const uint OBJID_CLIENT = 0xFFFFFFFC;
    private static readonly Guid IID_IAccessible = new("618736E0-3C3D-11CF-810C-00AA00389B71");

    private const int STATE_UNAVAILABLE = 0x1, STATE_SELECTED = 0x2, STATE_FOCUSED = 0x4, STATE_CHECKED = 0x10,
        STATE_READONLY = 0x40, STATE_EXPANDED = 0x200, STATE_COLLAPSED = 0x400, STATE_INVISIBLE = 0x8000,
        STATE_OFFSCREEN = 0x10000, STATE_FOCUSABLE = 0x100000, STATE_LINKED = 0x400000, STATE_PROTECTED = 0x20000000;

    /// <summary>
    /// The tree under <paramref name="hwnd"/>, one node per line, indented by depth, invisible
    /// nodes left out unless <paramref name="includeInvisible"/>. Stops at
    /// <paramref name="maxNodes"/> so a large web page cannot stall the caller.
    /// </summary>
    public static string Walk(IntPtr hwnd, int maxDepth, int maxNodes, bool includeInvisible)
    {
        if (AccessibleObjectFromWindow(hwnd, OBJID_CLIENT, IID_IAccessible, out object? obj) != 0 || obj is not IAccessible root)
            return "error: no accessible object for that window\n";

        var sb = new StringBuilder();
        int count = 0;
        WalkNode(root, 0, 0, maxDepth, maxNodes, includeInvisible, sb, ref count);
        if (count >= maxNodes) sb.Append($"# stopped at {maxNodes} nodes (raise max=)\n");
        return sb.ToString();
    }

    private static void WalkNode(IAccessible acc, int childId, int depth, int maxDepth, int maxNodes, bool includeInvisible,
        StringBuilder sb, ref int count)
    {
        if (count >= maxNodes) return;
        int state = Safe(() => Convert.ToInt32(acc.get_accState(childId)), 0);
        if ((state & STATE_INVISIBLE) != 0 && !includeInvisible) return;

        count++;
        sb.Append(' ', depth * 2).Append(Line(acc, childId, state)).Append('\n');
        if (childId != 0 || depth >= maxDepth) return;

        int n = Safe(() => acc.accChildCount, 0);
        if (n <= 0) return;
        var children = new object[n];
        if (AccessibleChildren(acc, 0, n, children, out int got) != 0) return;
        for (int i = 0; i < got && count < maxNodes; i++)
        {
            switch (children[i])
            {
                case IAccessible child:
                    WalkNode(child, 0, depth + 1, maxDepth, maxNodes, includeInvisible, sb, ref count);
                    break;
                case int id:
                    WalkNode(acc, id, depth + 1, maxDepth, maxNodes, includeInvisible, sb, ref count);
                    break;
            }
        }
    }

    private static string Line(IAccessible acc, int childId, int state)
    {
        var parts = new List<string>();
        int role = Safe(() => Convert.ToInt32(acc.get_accRole(childId)), -1);
        parts.Add(role >= 0 ? RoleText(role) : Safe(() => acc.get_accRole(childId)?.ToString(), "?") ?? "?");
        string? name = Safe(() => acc.get_accName(childId), null);
        string? value = Safe(() => acc.get_accValue(childId), null);
        string? desc = Safe(() => acc.get_accDescription(childId), null);
        if (!string.IsNullOrEmpty(name)) parts.Add($"\"{OneLine(name)}\"");
        if (!string.IsNullOrEmpty(value)) parts.Add($"value=\"{OneLine(value)}\"");
        if (!string.IsNullOrEmpty(desc)) parts.Add($"desc=\"{OneLine(desc)}\"");
        string states = States(state);
        if (states.Length > 0) parts.Add("[" + states + "]");
        return string.Join("  ", parts);
    }

    private static string States(int s)
    {
        var l = new List<string>();
        if ((s & STATE_FOCUSED) != 0) l.Add("focused");
        if ((s & STATE_SELECTED) != 0) l.Add("selected");
        if ((s & STATE_CHECKED) != 0) l.Add("checked");
        if ((s & STATE_EXPANDED) != 0) l.Add("expanded");
        if ((s & STATE_COLLAPSED) != 0) l.Add("collapsed");
        if ((s & STATE_UNAVAILABLE) != 0) l.Add("unavailable");
        if ((s & STATE_READONLY) != 0) l.Add("readonly");
        if ((s & STATE_LINKED) != 0) l.Add("link");
        if ((s & STATE_PROTECTED) != 0) l.Add("protected");
        if ((s & STATE_OFFSCREEN) != 0) l.Add("offscreen");
        if ((s & STATE_INVISIBLE) != 0) l.Add("invisible");
        if ((s & STATE_FOCUSABLE) != 0) l.Add("focusable");
        return string.Join(",", l);
    }

    private static string RoleText(int role)
    {
        var sb = new StringBuilder(64);
        return GetRoleText((uint)role, sb, (uint)sb.Capacity) > 0 ? sb.ToString() : "role " + role;
    }

    private static string OneLine(string s) => s.Replace("\r\n", " / ").Replace('\n', ' ').Replace('\r', ' ');

    private static T Safe<T>(Func<T> read, T fallback)
    {
        try { return read(); } catch { return fallback; }
    }

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.IUnknown)] out object? ppvObject);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleChildren(IAccessible paccContainer, int iChildStart, int cChildren,
        [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object[] rgvarChildren, out int pcObtained);

    [DllImport("oleacc.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetRoleText(uint dwRole, StringBuilder lpszRole, uint cchRoleMax);
}
