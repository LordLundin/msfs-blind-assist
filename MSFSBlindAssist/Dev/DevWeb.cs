using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.WinForms;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// Walks a BA window's web page (a WebView2: the EFB windows, the flyPad, documents) the way a
/// keyboard and screen reader user does, through the browser's own DevTools protocol: keys go
/// in as real key events (the page's own handlers run, focus mode as NVDA uses it), and the
/// focused element comes back as the accessibility tree hands it to the screen reader (role,
/// name, value, states). Needs neither the mouse nor the window's focus. NVDA's browse mode
/// (arrowing through the page) is NVDA's own and never reaches the page; <c>tree</c> gives the
/// page in reading order for that. All calls run on the UI thread (CoreWebView2 requires it).
/// </summary>
internal static class DevWeb
{
    public static WebView2? Find(Form form, string? controlSpec)
    {
        var all = new List<WebView2>();
        void Walk(Control c)
        {
            if (c is WebView2 w) all.Add(w);
            foreach (Control child in c.Controls) Walk(child);
        }
        Walk(form);
        if (!string.IsNullOrEmpty(controlSpec))
            return all.FirstOrDefault(w => string.Equals(w.Name, controlSpec, StringComparison.OrdinalIgnoreCase)
                                        || string.Equals(w.AccessibleName, controlSpec, StringComparison.OrdinalIgnoreCase));
        return all.FirstOrDefault(w => w.Visible && w.CoreWebView2 != null) ?? all.FirstOrDefault();
    }

    /// <summary>The focused element as the screen reader gets it, and the page title.</summary>
    public static async Task<string> FocusedAsync(WebView2 web)
    {
        var core = web.CoreWebView2 ?? throw new InvalidOperationException("the page has not loaded yet");
        string? objectId = await EvaluateObjectAsync(web, "document.activeElement");
        string focused = objectId == null ? "nothing focused" : await DescribeNodeAsync(web, objectId) + MaskedNote(await MaskedLengthAsync(web, objectId));
        return "page: " + core.DocumentTitle + "\nfocus: " + focused;
    }

    /// <summary>
    /// A password box's text is kept out of the accessibility tree: it reads value "" whatever it
    /// holds, so typed text looks lost (2026-12-23, the C680 EFB's masked SimBrief User ID). This
    /// says how much it holds, never what.
    /// </summary>
    internal static string MaskedNote(int? length) => length is not { } n ? ""
        : ", masked: holds " + n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " character" : " characters");

    /// <summary>The number of characters in a password box; null for anything else.</summary>
    private static async Task<int?> MaskedLengthAsync(WebView2 web, string objectId)
    {
        using var doc = JsonDocument.Parse(await SendAsync(web, "Runtime.callFunctionOn", new Dictionary<string, object?>
        {
            ["objectId"] = objectId, ["returnByValue"] = true,
            ["functionDeclaration"] = "function () { return this.tagName === 'INPUT' && this.type === 'password' ? this.value.length : -1; }",
        }));
        return doc.RootElement.TryGetProperty("result", out var res) && res.TryGetProperty("value", out var v)
            && v.ValueKind == JsonValueKind.Number && v.GetInt32() >= 0 ? v.GetInt32() : null;
    }

    /// <summary>
    /// One key as a keyboard sends it: keyDown (with the character it types, so Enter and
    /// Space activate as they do for a user), then keyUp. Modifiers: 1 Alt, 2 Ctrl, 4 Meta, 8 Shift.
    /// </summary>
    public static async Task KeyAsync(WebView2 web, string name, int modifiers)
    {
        var (key, code, vk, text) = KeyInfo(name);
        await SendAsync(web, "Input.dispatchKeyEvent", new Dictionary<string, object?>
        {
            ["type"] = text != null ? "keyDown" : "rawKeyDown", ["modifiers"] = modifiers, ["key"] = key, ["code"] = code,
            ["windowsVirtualKeyCode"] = vk, ["nativeVirtualKeyCode"] = vk, ["text"] = text, ["unmodifiedText"] = text,
        });
        await SendAsync(web, "Input.dispatchKeyEvent", new Dictionary<string, object?>
        {
            ["type"] = "keyUp", ["modifiers"] = modifiers, ["key"] = key, ["code"] = code,
            ["windowsVirtualKeyCode"] = vk, ["nativeVirtualKeyCode"] = vk,
        });
    }

    /// <summary>Types text one character at a time, each a keyDown with its text and a keyUp.</summary>
    public static async Task TypeAsync(WebView2 web, string text)
    {
        foreach (char ch in text)
        {
            string s = ch.ToString();
            await SendAsync(web, "Input.dispatchKeyEvent", new Dictionary<string, object?> { ["type"] = "keyDown", ["key"] = s, ["text"] = s, ["unmodifiedText"] = s });
            await SendAsync(web, "Input.dispatchKeyEvent", new Dictionary<string, object?> { ["type"] = "keyUp", ["key"] = s });
        }
    }

    /// <summary>The page's accessibility tree in reading order, ignored nodes left out: what browse mode reads.</summary>
    public static async Task<string> TreeAsync(WebView2 web, int max)
    {
        using var doc = JsonDocument.Parse(await SendAsync(web, "Accessibility.getFullAXTree", new Dictionary<string, object?>()));
        var nodes = doc.RootElement.GetProperty("nodes").EnumerateArray().ToList();
        // A node id can repeat (seen on the Fenix EFB's Takeoff page): the first one wins, and
        // each node is walked once.
        var byId = new Dictionary<string, JsonElement>();
        foreach (var n in nodes) byId.TryAdd(n.GetProperty("nodeId").GetString()!, n);
        var seen = new HashSet<string>();
        var sb = new StringBuilder();
        int count = 0;
        void Walk(JsonElement n, int depth, string parentName)
        {
            if (count >= max || !seen.Add(n.GetProperty("nodeId").GetString()!)) return;
            bool ignored = n.TryGetProperty("ignored", out var ig) && ig.GetBoolean();
            string role = Str(n, "role");
            string name = Str(n, "name");
            // Text that only repeats its parent's name (a button's own label) is not read twice.
            bool echo = role == "StaticText" && parentName.Contains(name.Trim(), StringComparison.Ordinal);
            string line = ignored || echo || role is "none" or "generic" or "InlineTextBox" or "LineBreak" ? "" : Line(n);
            if (line.Length > 0)
            {
                sb.Append(new string(' ', Math.Min(depth, 20) * 2)).Append(line).Append('\n');
                count++;
            }
            if (n.TryGetProperty("childIds", out var kids))
                foreach (var k in kids.EnumerateArray())
                    if (byId.TryGetValue(k.GetString()!, out var child))
                        Walk(child, line.Length > 0 ? depth + 1 : depth, line.Length > 0 ? name + " " + Str(n, "value") : parentName);
        }
        if (nodes.Count > 0) Walk(nodes[0], 0, "");
        if (count >= max) sb.Append("# more; raise max=\n");
        return sb.ToString();
    }

    // ---- protocol helpers --------------------------------------------------------------------

    private static async Task<string?> EvaluateObjectAsync(WebView2 web, string expression)
    {
        using var doc = JsonDocument.Parse(await SendAsync(web, "Runtime.evaluate", new Dictionary<string, object?> { ["expression"] = expression }));
        return doc.RootElement.GetProperty("result").TryGetProperty("objectId", out var id) ? id.GetString() : null;
    }

    private static async Task<string> DescribeNodeAsync(WebView2 web, string objectId)
    {
        using var doc = JsonDocument.Parse(await SendAsync(web, "Accessibility.getPartialAXTree",
            new Dictionary<string, object?> { ["objectId"] = objectId, ["fetchRelatives"] = false }));
        var nodes = doc.RootElement.GetProperty("nodes");
        if (nodes.GetArrayLength() == 0) return "(no accessibility node)";
        // The page body has no role of its own: nothing in the page holds focus.
        return Str(nodes[0], "role") is "none" or "generic" or "" ? "nothing (the page itself)" : Line(nodes[0]);
    }

    /// <summary>"role \"name\" value=…, states" as a screen reader would be handed it.</summary>
    private static string Line(JsonElement n)
    {
        var sb = new StringBuilder(Str(n, "role"));
        string name = Str(n, "name");
        if (name.Length > 0) sb.Append(" \"").Append(name).Append('"');
        string value = Str(n, "value");
        if (value.Length > 0) sb.Append(" value=\"").Append(value).Append('"');
        if (n.TryGetProperty("properties", out var props))
        {
            foreach (var p in props.EnumerateArray())
            {
                string pn = p.GetProperty("name").GetString() ?? "";
                if (pn is "focusable" or "level" or "readonly" or "settable" or "editable" or "multiline" or "url") continue;
                string pv = p.GetProperty("value").TryGetProperty("value", out var v) ? v.ToString() : "";
                if (pv is "false" or "" && pn is not ("checked" or "pressed" or "expanded" or "selected")) continue;
                sb.Append(", ").Append(pv == "true" ? pn : pn + "=" + pv);
            }
        }
        return sb.ToString();
    }

    private static string Str(JsonElement n, string prop) =>
        n.TryGetProperty(prop, out var o) && o.TryGetProperty("value", out var v) ? v.ToString() : "";

    private static async Task<string> SendAsync(WebView2 web, string method, Dictionary<string, object?> args)
    {
        var core = web.CoreWebView2 ?? throw new InvalidOperationException("the page has not loaded yet");
        var clean = args.Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => kv.Value);
        return await core.CallDevToolsProtocolMethodAsync(method, JsonSerializer.Serialize(clean));
    }

    private static (string Key, string Code, int Vk, string? Text) KeyInfo(string name) => name.ToLowerInvariant() switch
    {
        "tab" => ("Tab", "Tab", 9, null),
        "enter" or "return" => ("Enter", "Enter", 13, "\r"),
        "space" => (" ", "Space", 32, " "),
        "escape" or "esc" => ("Escape", "Escape", 27, null),
        "backspace" => ("Backspace", "Backspace", 8, null),
        "delete" => ("Delete", "Delete", 46, null),
        "up" or "arrowup" => ("ArrowUp", "ArrowUp", 38, null),
        "down" or "arrowdown" => ("ArrowDown", "ArrowDown", 40, null),
        "left" or "arrowleft" => ("ArrowLeft", "ArrowLeft", 37, null),
        "right" or "arrowright" => ("ArrowRight", "ArrowRight", 39, null),
        "home" => ("Home", "Home", 36, null),
        "end" => ("End", "End", 35, null),
        "pageup" => ("PageUp", "PageUp", 33, null),
        "pagedown" => ("PageDown", "PageDown", 34, null),
        _ when name.Length == 1 => (name, "Key" + name.ToUpperInvariant(), char.ToUpperInvariant(name[0]), name),
        _ when name.Length > 1 && name[0] is 'F' or 'f' && int.TryParse(name[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int f) && f is >= 1 and <= 12
            => ("F" + f.ToString(CultureInfo.InvariantCulture), "F" + f.ToString(CultureInfo.InvariantCulture), 111 + f, null),
        _ => throw new ArgumentException($"unknown key \"{name}\" (Tab, Enter, Space, Escape, Backspace, Delete, Up, Down, Left, Right, Home, End, PageUp, PageDown, F1-F12, or one character)"),
    };
}
