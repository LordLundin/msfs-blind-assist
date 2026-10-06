using System.Globalization;
using System.Reflection;
using System.Text;
using System.Runtime.InteropServices;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// Reads and drives the app's own WinForms windows for the developer server. Everything here
/// runs on the UI thread (the server marshals it there). It reports what the app's controls
/// HOLD and what their accessibility objects say; for what a screen reader is actually handed
/// through the native accessibility tree, see <see cref="DevMsaaWalker"/>.
/// </summary>
internal static class DevFormInspector
{
    // ---- finding things ------------------------------------------------------------------

    public static IReadOnlyList<Form> OpenForms() => Application.OpenForms.Cast<Form>().ToList();

    /// <summary>
    /// A form by index in <see cref="OpenForms"/>, by type name, or by a case-insensitive part of
    /// its title. "active" means the focused form. Null when nothing matches.
    /// </summary>
    public static Form? FindForm(string? spec)
    {
        var forms = OpenForms();
        if (string.IsNullOrWhiteSpace(spec) || spec.Equals("active", StringComparison.OrdinalIgnoreCase))
            return Form.ActiveForm ?? forms.LastOrDefault(f => f.Visible);
        if (int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i))
            return i >= 0 && i < forms.Count ? forms[i] : null;
        return forms.FirstOrDefault(f => f.GetType().Name.Equals(spec, StringComparison.OrdinalIgnoreCase))
            ?? forms.FirstOrDefault(f => f.Text.Contains(spec, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A control inside <paramref name="form"/>: by its Name, its AccessibleName, its Text, or
    /// "focused". Exact matches win over partial ones; visible controls win over hidden ones.
    /// </summary>
    public static Control? FindControl(Form form, string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec) || spec.Equals("focused", StringComparison.OrdinalIgnoreCase))
            return Focused(form);
        var all = Descendants(form).ToList();
        bool Exact(Control c) =>
            c.Name.Equals(spec, StringComparison.OrdinalIgnoreCase)
            || (c.AccessibleName?.Equals(spec, StringComparison.OrdinalIgnoreCase) ?? false)
            || c.Text.Equals(spec, StringComparison.OrdinalIgnoreCase);
        bool Partial(Control c) =>
            (c.AccessibleName?.Contains(spec, StringComparison.OrdinalIgnoreCase) ?? false)
            || c.Text.Contains(spec, StringComparison.OrdinalIgnoreCase);
        return all.Where(Exact).OrderByDescending(c => c.Visible).FirstOrDefault()
            ?? all.Where(Partial).OrderByDescending(c => c.Visible).FirstOrDefault();
    }

    public static Control? Focused(Form form)
    {
        Control? c = form.ActiveControl;
        while (c is ContainerControl { ActiveControl: { } inner }) c = inner;
        return c;
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control c in root.Controls)
        {
            yield return c;
            foreach (var d in Descendants(c)) yield return d;
        }
    }

    // ---- describing ------------------------------------------------------------------------

    public static string DescribeForms()
    {
        var sb = new StringBuilder();
        var active = Form.ActiveForm;
        var forms = OpenForms();
        for (int i = 0; i < forms.Count; i++)
        {
            var f = forms[i];
            sb.Append(i).Append(": ").Append(f.GetType().Name)
              .Append(" \"").Append(f.Text).Append('"')
              .Append(f.Visible ? "" : " (hidden)")
              .Append(f == active ? " (active)" : "")
              .Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>
    /// The control tree of a form, one control per line, indented by depth. A line starts with
    /// <c>*</c> for the focused control. Hidden controls are left out unless
    /// <paramref name="includeHidden"/>; <paramref name="withItems"/> lists every item of a list
    /// or combo rather than only the selected one.
    /// </summary>
    public static string DescribeForm(Form form, bool includeHidden, bool withItems)
    {
        var sb = new StringBuilder();
        var focused = Focused(form);
        sb.Append(form.GetType().Name).Append(" \"").Append(form.Text).Append("\"\n");
        foreach (Control c in form.Controls) Describe(c, 1, sb, focused, includeHidden, withItems);
        return sb.ToString();
    }

    private static void Describe(Control c, int depth, StringBuilder sb, Control? focused, bool includeHidden, bool withItems)
    {
        if (!c.Visible && !includeHidden) return;
        sb.Append(c == focused ? '*' : ' ').Append(' ', depth * 2 - 1);
        sb.Append(DescribeOne(c, withItems)).Append('\n');
        // A WebView2 hosts a browser: its children are not WinForms controls (use /msaa).
        if (IsWebView(c)) return;
        foreach (Control child in c.Controls) Describe(child, depth + 1, sb, focused, includeHidden, withItems);
    }

    public static string DescribeOne(Control c, bool withItems = false)
    {
        var parts = new List<string> { c.GetType().Name };
        if (!string.IsNullOrEmpty(c.Name)) parts.Add("#" + c.Name);

        string? accName = SafeAcc(() => c.AccessibilityObject.Name);
        string? role = SafeAcc(() => c.AccessibilityObject.Role.ToString());
        if (!string.IsNullOrEmpty(accName)) parts.Add($"name=\"{accName}\"");
        if (!string.IsNullOrEmpty(role)) parts.Add("role=" + role);

        string? value = ValueOf(c, withItems);
        if (value != null) parts.Add(value);
        else if (!string.IsNullOrEmpty(c.Text) && c.Text != accName) parts.Add($"text=\"{OneLine(c.Text)}\"");

        if (!c.Enabled) parts.Add("disabled");
        if (!c.Visible) parts.Add("hidden");
        if (c.CanSelect && !c.TabStop) parts.Add("no-tabstop");
        if (!string.IsNullOrEmpty(c.AccessibleDescription)) parts.Add($"desc=\"{OneLine(c.AccessibleDescription)}\"");
        return string.Join("  ", parts);
    }

    private static string? ValueOf(Control c, bool withItems)
    {
        switch (c)
        {
            case TextBoxBase t:
                return $"value=\"{Clip(OneLine(t.Text), withItems ? 20000 : 400)}\"" + (t.ReadOnly ? " readonly" : "");
            case ComboBox cb:
                return $"selected=[{cb.SelectedIndex}] \"{cb.GetItemText(cb.SelectedItem)}\" of {cb.Items.Count}"
                    + (withItems ? ItemList(cb.Items.Cast<object>().Select(cb.GetItemText)) : "");
            case CheckedListBox clb:
                return $"selected=[{clb.SelectedIndex}] of {clb.Items.Count}, {clb.CheckedIndices.Count} checked"
                    + (withItems ? ItemList(clb.Items.Cast<object>().Select((o, i) => (clb.GetItemChecked(i) ? "[x] " : "[ ] ") + clb.GetItemText(o))) : "");
            case ListBox lb:
                return $"selected=[{lb.SelectedIndex}] \"{(lb.SelectedIndex >= 0 ? lb.GetItemText(lb.SelectedItem) : "")}\" of {lb.Items.Count}"
                    + (withItems ? ItemList(lb.Items.Cast<object>().Select(lb.GetItemText)) : "");
            case ListView lv:
                return $"{lv.Items.Count} item(s), selected={string.Join(",", lv.SelectedIndices.Cast<int>())}"
                    + (withItems ? ItemList(lv.Items.Cast<ListViewItem>().Select(it => string.Join(" | ", it.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text)))) : "");
            case CheckBox chk:
                return $"checked={chk.CheckState}";
            case RadioButton rb:
                return $"checked={rb.Checked}";
            case NumericUpDown nud:
                return "value=" + nud.Value.ToString(CultureInfo.InvariantCulture);
            case TrackBar tb:
                return $"value={tb.Value} ({tb.Minimum}..{tb.Maximum})";
            case TabControl tc:
                return $"tab=[{tc.SelectedIndex}] \"{tc.SelectedTab?.Text}\" of {tc.TabCount}";
            case TreeView tv:
                return $"selected=\"{tv.SelectedNode?.FullPath}\", {tv.Nodes.Count} root node(s)"
                    + (withItems ? ItemList(TreeLines(tv.Nodes, 0)) : "");
        }
        if (IsWebView(c))
        {
            var src = c.GetType().GetProperty("Source")?.GetValue(c);
            return $"web source=\"{src}\" (read its content with /msaa)";
        }
        return null;
    }

    private static IEnumerable<string> TreeLines(TreeNodeCollection nodes, int depth)
    {
        foreach (TreeNode n in nodes)
        {
            yield return new string(' ', depth * 2) + (n.IsExpanded ? "- " : n.Nodes.Count > 0 ? "+ " : "  ") + n.Text;
            if (n.IsExpanded)
                foreach (var l in TreeLines(n.Nodes, depth + 1)) yield return l;
        }
    }

    private static string ItemList(IEnumerable<string?> items)
    {
        var sb = new StringBuilder();
        int i = 0;
        foreach (var it in items) sb.Append("\n        [").Append(i++).Append("] ").Append(OneLine(it ?? ""));
        return sb.ToString();
    }

    private static bool IsWebView(Control c) => c.GetType().FullName?.Contains("WebView2", StringComparison.Ordinal) == true;
    private static string OneLine(string s) => s.Replace("\r\n", " / ").Replace('\n', ' ').Replace('\r', ' ');
    private static string Clip(string s, int max) => s.Length <= max ? s : s[..max] + $"… ({s.Length} chars)";

    private static string? SafeAcc(Func<string?> read)
    {
        try { return read(); } catch { return null; }
    }

    // ---- acting -----------------------------------------------------------------------------

    /// <summary>
    /// Performs one action on a control the way a user would cause it, so the app's own handlers
    /// run. Returns what happened, or why not.
    /// </summary>
    public static string Act(Form form, Control c, string action, string? value)
    {
        switch (action.ToLowerInvariant())
        {
            case "focus":
                ActivateForm(form);
                return c.Focus() ? "focused " + DescribeOne(c) : "could not focus " + DescribeOne(c);

            case "click":
                if (!c.Enabled) return "refused: control is disabled";
                switch (c)
                {
                    case IButtonControl b: b.PerformClick(); break;
                    case CheckBox chk: chk.Checked = !chk.Checked; break;
                    case RadioButton rb: rb.Checked = true; break;
                    default: Invoke(c, "OnClick", EventArgs.Empty); break;
                }
                return "clicked " + DescribeOne(c);

            case "select":
                return Select(c, value);

            case "settext":
                c.Text = value ?? "";
                return "text set: " + DescribeOne(c);

            case "type":
                // WM_CHAR per character: the control's KeyPress/TextChanged run as if typed.
                foreach (char ch in value ?? "")
                    SendMessage(c.Handle, WM_CHAR, (IntPtr)ch, IntPtr.Zero);
                return "typed into " + DescribeOne(c);

            case "key":
                return Key(c, value);

            default:
                return "unknown action (focus, click, select, settext, type, key)";
        }
    }

    private static string Select(Control c, string? value)
    {
        if (value == null) return "select needs value= (an index or item text)";
        switch (c)
        {
            case ComboBox cb:
            {
                int idx = IndexOf(cb.Items.Cast<object>().Select(cb.GetItemText).ToList(), value);
                if (idx < 0) return $"no item \"{value}\" in {DescribeOne(cb)}";
                cb.SelectedIndex = idx;
                // A user's pick raises SelectionChangeCommitted as well; the panel combos act on it.
                Invoke(cb, "OnSelectionChangeCommitted", EventArgs.Empty);
                return "selected " + DescribeOne(cb);
            }
            case ListBox lb:
            {
                int idx = IndexOf(lb.Items.Cast<object>().Select(lb.GetItemText).ToList(), value);
                if (idx < 0) return $"no item \"{value}\" in {DescribeOne(lb)}";
                lb.SelectedIndex = idx;
                return "selected " + DescribeOne(lb);
            }
            case TabControl tc:
            {
                int idx = IndexOf(tc.TabPages.Cast<TabPage>().Select(t => (string?)t.Text).ToList(), value);
                if (idx < 0) return $"no tab \"{value}\"";
                tc.SelectedIndex = idx;
                return "selected " + DescribeOne(tc);
            }
            case NumericUpDown nud when decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var d):
                nud.Value = Math.Clamp(d, nud.Minimum, nud.Maximum);
                return "set " + DescribeOne(nud);
            case TrackBar tb when int.TryParse(value, out var v):
                tb.Value = Math.Clamp(v, tb.Minimum, tb.Maximum);
                return "set " + DescribeOne(tb);
        }
        return "select works on a combo, list, tab control, numeric box or slider";
    }

    private static int IndexOf(List<string?> items, string value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) && i >= 0 && i < items.Count
            && !items.Any(s => (s ?? "").Equals(value, StringComparison.OrdinalIgnoreCase)))
            return i;
        int exact = items.FindIndex(s => (s ?? "").Equals(value, StringComparison.OrdinalIgnoreCase));
        return exact >= 0 ? exact : items.FindIndex(s => (s ?? "").Contains(value, StringComparison.OrdinalIgnoreCase));
    }

    private static string Key(Control c, string? value)
    {
        if (string.IsNullOrEmpty(value)) return "key needs value= (a Keys name: Enter, Escape, Down, F2, PageDown…)";
        if (!Enum.TryParse(value, ignoreCase: true, out Keys key) || (key & Keys.Modifiers) != 0)
            return $"unknown key \"{value}\" (a Keys name without modifiers; a global hotkey goes through /hotkey)";
        // Posted to the control's own queue, so WinForms runs its normal key processing
        // (ProcessCmdKey, KeyDown, IsInputKey) for it. Modifier state cannot be faked this way.
        PostMessage(c.Handle, WM_KEYDOWN, (IntPtr)(int)key, (IntPtr)1);
        PostMessage(c.Handle, WM_KEYUP, (IntPtr)(int)key, unchecked((IntPtr)(int)0xC0000001));
        return $"posted {key} to {DescribeOne(c)}";
    }

    private static void ActivateForm(Form form)
    {
        if (!form.Visible) form.Show();
        form.Activate();
    }

    private static void Invoke(Control c, string method, EventArgs e)
    {
        var m = c.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(EventArgs) }, null);
        m?.Invoke(c, new object[] { e });
    }

    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_CHAR = 0x0102;

    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
