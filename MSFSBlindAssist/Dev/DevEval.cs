using System.Reflection;
using System.Text;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// The globals a script sent to the developer server's <c>/eval</c> can use. Scripts compile into
/// their own assembly and see PUBLIC members only, while most of the app is private or internal;
/// <see cref="Get"/>, <see cref="Set"/> and <see cref="Call"/> reach past that by reflection
/// rather than making the app's members public for a developer tool.
/// </summary>
public sealed class DevEvalGlobals
{
    private readonly Func<global::MSFSBlindAssist.SimConnect.SimConnectManager?> _sim;
    private readonly Func<global::MSFSBlindAssist.Aircraft.IAircraftDefinition?> _aircraft;
    private readonly Func<global::MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer?> _announcer;

    // Read on each access, never captured: a script state outlives an aircraft switch.
    public DevEvalGlobals(MainForm main, Func<global::MSFSBlindAssist.SimConnect.SimConnectManager?> sim, Func<global::MSFSBlindAssist.Aircraft.IAircraftDefinition?> aircraft, Func<global::MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer?> announcer)
    {
        Main = main;
        _sim = sim;
        _aircraft = aircraft;
        _announcer = announcer;
    }

    /// <summary>The main window (MainForm).</summary>
    public MainForm Main { get; }
    /// <summary>The SimConnectManager.</summary>
    public global::MSFSBlindAssist.SimConnect.SimConnectManager? Sim => _sim();
    /// <summary>The current aircraft definition.</summary>
    public global::MSFSBlindAssist.Aircraft.IAircraftDefinition? Aircraft => _aircraft();
    /// <summary>The ScreenReaderAnnouncer.</summary>
    public global::MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer? Announcer => _announcer();

    /// <summary>Text written here is returned with the result.</summary>
    public StringBuilder Out { get; } = new();

    public void Print(object? value) => Out.AppendLine(value?.ToString() ?? "null");

    /// <summary>A field or property of any visibility, by name (static when <paramref name="target"/> is a Type).</summary>
    public object? Get(object target, string member)
    {
        var (type, instance) = Split(target);
        for (var t = type; t != null; t = t.BaseType)
        {
            if (t.GetField(member, All) is { } f) return f.GetValue(instance);
            if (t.GetProperty(member, All) is { } p) return p.GetValue(instance);
        }
        throw new MissingMemberException(type.FullName, member);
    }

    public void Set(object target, string member, object? value)
    {
        var (type, instance) = Split(target);
        for (var t = type; t != null; t = t.BaseType)
        {
            if (t.GetField(member, All) is { } f) { f.SetValue(instance, value); return; }
            if (t.GetProperty(member, All) is { } p) { p.SetValue(instance, value); return; }
        }
        throw new MissingMemberException(type.FullName, member);
    }

    /// <summary>A method of any visibility, chosen by name and argument count.</summary>
    public object? Call(object target, string method, params object?[] args)
    {
        var (type, instance) = Split(target);
        for (var t = type; t != null; t = t.BaseType)
        {
            var m = t.GetMethods(All).FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args.Length);
            if (m != null) return m.Invoke(instance, args);
        }
        throw new MissingMethodException(type.FullName, method);
    }

    /// <summary>A type of the app by full or short name, for static access through Get/Call.</summary>
    public Type? Type(string name) =>
        typeof(DevEvalGlobals).Assembly.GetType(name)
        ?? typeof(DevEvalGlobals).Assembly.GetTypes().FirstOrDefault(t => t.Name == name);

    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static (Type type, object? instance) Split(object target) =>
        target is Type t ? (t, null) : (target.GetType(), target);
}

/// <summary>
/// Runs C# against the live app for <c>/eval</c>, keeping the script state between calls so a
/// variable declared in one call is there in the next. Built only into a Debug build (the Roslyn
/// scripting package is referenced only there).
/// </summary>
internal sealed class DevEval
{
    private readonly IDevHost _host;
#if DEBUG
    private Microsoft.CodeAnalysis.Scripting.ScriptState<object>? _state;
#endif

    public DevEval(IDevHost host) => _host = host;

    public void Reset()
    {
#if DEBUG
        _state = null;
#endif
    }

    /// <summary>Runs on the UI thread (the server puts it there), so scripts may touch any control.</summary>
    public async Task<string> RunAsync(string code)
    {
#if DEBUG
        var globals = (DevEvalGlobals)_host.EvalGlobals;
        globals.Out.Clear();
        try
        {
            if (_state == null)
            {
                var options = Microsoft.CodeAnalysis.Scripting.ScriptOptions.Default
                    .WithReferences(typeof(DevEvalGlobals).Assembly, typeof(Form).Assembly, typeof(Enumerable).Assembly)
                    .WithImports("System", "System.Linq", "System.Collections.Generic", "System.Windows.Forms", "System.Threading.Tasks",
                        "MSFSBlindAssist", "MSFSBlindAssist.SimConnect", "MSFSBlindAssist.Aircraft", "MSFSBlindAssist.Hotkeys");
                _state = await Microsoft.CodeAnalysis.CSharp.Scripting.CSharpScript.RunAsync(code, options, globals, typeof(DevEvalGlobals));
            }
            else
            {
                _state = await _state.ContinueWithAsync(code);
            }
            var sb = new StringBuilder(globals.Out.ToString());
            if (_state.ReturnValue != null) sb.Append(Render(_state.ReturnValue));
            return sb.Length == 0 ? "(no result)" : sb.ToString();
        }
        catch (Microsoft.CodeAnalysis.Scripting.CompilationErrorException ex)
        {
            return "compile error:\n" + string.Join("\n", ex.Diagnostics);
        }
        catch (Exception ex)
        {
            return globals.Out + "exception: " + ex;
        }
#else
        await Task.CompletedTask;
        return "eval is available in a Debug build only";
#endif
    }

    private static string Render(object value)
    {
        if (value is string s) return s;
        if (value is System.Collections.IEnumerable list)
        {
            var sb = new StringBuilder();
            int i = 0;
            foreach (var item in list)
            {
                if (i++ >= 500) { sb.Append("…\n"); break; }
                sb.Append(item).Append('\n');
            }
            return sb.ToString();
        }
        return value.ToString() ?? "";
    }
}
