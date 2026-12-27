using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
public record Item
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public string Kind { get; init; } = "";
    public string Parent { get; init; } = "";
    public string Text { get; init; } = "";
    public string Color { get; init; } = "";
    public string Stroke { get; init; } = "";
    public string Group { get; init; } = "";
    public string Note { get; init; } = "";
    public string Data { get; init; } = "";
    public string A { get; init; } = "";
    public string B { get; init; } = "";
    public string StartPort { get; init; } = "auto";
    public string EndPort { get; init; } = "auto";
    public string Arrow { get; init; } = "end";
    public string Resource { get; init; } = "";
    public string Route { get; init; } = "";
    public string Points { get; init; } = "";
    public string Body { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }
    public double W { get; init; } = 180; public double H { get; init; } = 110;
    public double WrapWidth { get; init; } = -1;
    public double Angle { get; init; }
    public double Opacity { get; init; } = 1;
    public double Font { get; init; } = 16; public bool Locked { get; init; }
}
public record Snapshot(List<Item> Items, string State, List<string[]> Edges, string Error);
public sealed class Core : SafeHandleZeroOrMinusOneIsInvalid
{
    const string Lib = "blank_core";
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr blank_open([MarshalAs(UnmanagedType.LPUTF8Str)] string path);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr blank_call(Core h, [MarshalAs(UnmanagedType.LPUTF8Str)] string json);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern void blank_free(IntPtr p);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern void blank_close(IntPtr p);
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public Core(string path) : base(true) { SetHandle(blank_open(path)); if (IsInvalid) throw new IOException("Ошибка запуска ядра"); }
    protected override bool ReleaseHandle() { blank_close(handle); return true; }
    public Snapshot Call(object command)
    {
        var p = blank_call(this, JsonSerializer.Serialize(command, Options));
        try
        {
            var result = JsonSerializer.Deserialize<Snapshot>(Marshal.PtrToStringUTF8(p) ?? "{}", Options);
            if (result.Error != null || result.Items == null) throw new IOException(result.Error ?? "Ошибка ABI");
            return result;
        }
        finally { blank_free(p); }
    }
}


