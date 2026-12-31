using System.Runtime.InteropServices;
using D = System.Drawing;

namespace Ostrovok;

/// <summary>Основной экран. Размер каждый раз спрашивается у Windows: стандартные классы помнят старый после подключения монитора.</summary>
static class Scr
{
    [StructLayout(LayoutKind.Sequential)] struct INFO { public int Size; public Native.RECT Mon, Work; public uint Flags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Native.POINT p, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr m, ref INFO i);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();

    /// <summary>Только для самопроверки: притвориться другим экраном.</summary>
    public static D.Rectangle? Fake;
    static INFO Get() { var i = new INFO { Size = Marshal.SizeOf<INFO>() }; GetMonitorInfo(MonitorFromPoint(default, 1), ref i); return i; }
    static D.Rectangle Rect(Native.RECT r) => D.Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
    public static D.Rectangle Bounds => Fake ?? Rect(Get().Mon);
    public static D.Rectangle Work => Fake is { } f ? new(f.X, f.Y, f.Width, f.Height - 40) : Rect(Get().Work);
    /// <summary>Где начинается панель задач, в пикселях от верха экрана.</summary>
    public static int Ground { get { var b = Bounds; return Math.Clamp(Work.Bottom - b.Top, 100, b.Height); } }
    // То же в единицах WPF
    public static double Scale => K;
    static double K => Math.Max(1, GetDpiForSystem() / 96.0);
    public static double W => Bounds.Width / K; public static double H => Bounds.Height / K; public static double WorkBottom => Work.Bottom / K;
    public static (double X, double Y)? FakeMouse;
    public static (double X, double Y) Mouse { get { if (FakeMouse is { } f) return f; Native.CursorPos(out var p); return (p.X / K, p.Y / K); } }
}

/// <summary>Куда выводится звук: ноутбук, монитор, колонка, наушники.</summary>
static class AudioOut
{
    public record Device(string Id, string Name, string Via, bool Current);

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyClient { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { [PreserveSig] int Enum(int flow, int mask, out ICollection c); [PreserveSig] int GetDefault(int flow, int role, out IDevice d); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection { [PreserveSig] int Count(out int n); [PreserveSig] int Item(int i, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, out IntPtr o); [PreserveSig] int Open(int access, out IStore s); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStore { [PreserveSig] int Count(out int n); [PreserveSig] int At(int i, out Key k); [PreserveSig] int Get(ref Key k, out Value v); }
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicy
    {
        [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int C(); [PreserveSig] int D(); [PreserveSig] int E(); [PreserveSig] int F(); [PreserveSig] int G(); [PreserveSig] int H(); [PreserveSig] int I(); [PreserveSig] int J();
        [PreserveSig] int SetDefault([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Id; public int Pid; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] struct Value { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public IntPtr Ptr; }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value v);

    static string Text(IStore s, string guid, int pid)
    {
        var k = new Key { Id = new(guid), Pid = pid }; if (s.Get(ref k, out var v) != 0) return ""; try { return v.Type == 31 ? Marshal.PtrToStringUni(v.Ptr) ?? "" : ""; } finally { PropVariantClear(ref v); }
    }
    public static List<Device> All()
    {
        var l = new List<Device>();
        try
        {
            var e = (IEnumerator)Volume.NewEnumerator(); string cur = null; if (e.GetDefault(0, 1, out var def) == 0) def.GetId(out cur);
            if (e.Enum(0, 1, out var c) != 0) return l; c.Count(out var n);
            for (int i = 0; i < n; i++)
            {
                if (c.Item(i, out var d) != 0 || d.GetId(out var id) != 0 || d.Open(0, out var s) != 0) continue;
                l.Add(new(id, Text(s, "a45c254e-df1c-4efd-8020-67d146a850e0", 2), Text(s, "026e516e-b814-414b-83cd-856d6fef4822", 2), id == cur));
            }
        }
        catch (Exception e) { Program.Log("audio: " + e.Message); }
        return l;
    }
    /// <summary>Делает устройство основным, как в панели звука Windows.</summary>
    public static bool Use(string id)
    {
        try { var p = (IPolicy)new PolicyClient(); bool ok = true; foreach (var role in new[] { 0, 1, 2 }) ok &= p.SetDefault(id, role) == 0; return ok; }
        catch (Exception e) { Program.Log("audio set: " + e.Message); return false; }
    }
}
