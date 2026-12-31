// Маленькая программа первого запуска. Распаковывает Ostrovok.pack рядом с собой, ставит на своё место настоящий Ostrovok.exe и открывает его.
// Собирается компилятором, который есть в каждой Windows 10 и 11 (.NET Framework 4.8), поэтому ничего устанавливать не нужно.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Островок: первый запуск")]
[assembly: AssemblyProduct("Островок")]
[assembly: AssemblyVersion("2.2.1.0")]
[assembly: AssemblyFileVersion("2.2.1.0")]

static class Launcher
{
    // Распаковщик встроен в Windows, начиная с версии 8
    [DllImport("cabinet.dll", SetLastError = true)] static extern bool CreateDecompressor(uint algorithm, IntPtr routines, out IntPtr handle);
    [DllImport("cabinet.dll", SetLastError = true)] static extern bool Decompress(IntPtr handle, byte[] data, IntPtr size, byte[] to, IntPtr room, out IntPtr done);
    [DllImport("cabinet.dll")] static extern bool CloseDecompressor(IntPtr handle);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    const string Name = "Островок";

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware(); Application.EnableVisualStyles();
        string me = Assembly.GetExecutingAssembly().Location, dir = Path.GetDirectoryName(me), pack = Path.Combine(dir, "Ostrovok.pack");
        if (!File.Exists(pack)) { MessageBox.Show("Рядом нет файла Ostrovok.pack.\n\nСначала распакуйте архив целиком, потом откройте Ostrovok.exe из распакованной папки.", Name, MessageBoxButtons.OK, MessageBoxIcon.Information); return 1; }
        while (Running(dir)) if (MessageBox.Show("Островок сейчас открыт. Закройте его (правая кнопка по острову → «Отключить») и нажмите «Повторить».", Name, MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry) return 1;
        string error = null;
        using (var f = new Form { Text = Name, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(360, 120), BackColor = Color.FromArgb(16, 18, 24), ShowInTaskbar = true, TopMost = true })
        {
            f.Icon = Icon.ExtractAssociatedIcon(me);
            f.Controls.Add(new Label { Text = "Готовлю Островок к первому запуску…", ForeColor = Color.White, Font = new Font("Segoe UI", 11f), AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, 22, 360, 32) });
            f.Controls.Add(new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 25, Bounds = new Rectangle(40, 70, 280, 12) });
            f.Shown += delegate { var t = new Thread(delegate() { try { Unpack(me, dir, pack); } catch (Exception e) { error = e.Message; try { if (!File.Exists(me)) foreach (var o in Directory.GetFiles(dir, "Ostrovok.exe.*.old")) { File.Move(o, me); break; } } catch { } } f.BeginInvoke(new Action(f.Close)); }); t.IsBackground = true; t.Start(); };
            Application.Run(f);
        }
        if (error != null) { MessageBox.Show("Не получилось распаковать Островок.\n\n" + error + "\n\nПроверьте, что на диске есть 300 МБ свободного места, а папка не защищена от записи.", Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); return 1; }
        Process.Start(new ProcessStartInfo(Path.Combine(dir, "Ostrovok.exe"), string.Join(" ", args)) { UseShellExecute = false, WorkingDirectory = dir }); return 0;
    }

    static bool Running(string dir)
    {
        int mine = Process.GetCurrentProcess().Id;
        foreach (var p in Process.GetProcessesByName("Ostrovok")) try { if (p.Id != mine && string.Equals(Path.GetDirectoryName(p.MainModule.FileName), dir, StringComparison.OrdinalIgnoreCase)) return true; } catch { }
        return false;
    }

    static void Unpack(string me, string dir, string pack)
    {
        byte[] small = File.ReadAllBytes(pack); string sum; using (var h = SHA256.Create()) sum = BitConverter.ToString(h.ComputeHash(small)).Replace("-", "").ToLowerInvariant();
        if (sum != Sum.Pack) throw new IOException("Файл Ostrovok.pack повреждён. Скачайте архив ещё раз.");
        var raw = new byte[Sum.Size]; IntPtr d, n; if (!CreateDecompressor(5, IntPtr.Zero, out d)) throw new IOException("Windows не смогла открыть распаковщик."); bool ok = Decompress(d, small, (IntPtr)small.Length, raw, (IntPtr)raw.Length, out n); CloseDecompressor(d); if (!ok || (long)n != raw.Length) throw new IOException("Файл Ostrovok.pack не распаковался."); small = null;
        string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\", temp = Path.Combine(dir, "unpack.tmp"); if (Directory.Exists(temp)) Directory.Delete(temp, true);
        using (var r = new BinaryReader(new MemoryStream(raw)))
        {
            int count = r.ReadInt32(); var names = new string[count]; var sizes = new int[count]; for (int i = 0; i < count; i++) { names[i] = r.ReadString(); sizes[i] = r.ReadInt32(); }
            for (int i = 0; i < count; i++) { string to = Path.GetFullPath(Path.Combine(temp, names[i])); if (!to.StartsWith(root + "unpack.tmp\\", StringComparison.OrdinalIgnoreCase)) throw new IOException("Неверное имя файла."); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.WriteAllBytes(to, r.ReadBytes(sizes[i])); }
        }
        // Компилятор графики есть в самой Windows, поэтому в архиве его нет
        string dx = Path.Combine(Environment.SystemDirectory, "d3dcompiler_47.dll"); foreach (var x in Directory.GetDirectories(Path.Combine(temp, @"dotnet\shared\Microsoft.WindowsDesktop.App"))) if (File.Exists(dx)) File.Copy(dx, Path.Combine(x, "D3DCompiler_47_cor3.dll"), true);
        // Старая среда .NET меняется целиком, папка data с настройками не трогается
        string net = Path.Combine(dir, "dotnet"); if (Directory.Exists(net)) Directory.Delete(net, true); File.Move(me, me + "." + DateTime.Now.ToString("HHmmss") + ".old");
        foreach (var x in Directory.GetFiles(temp)) { string to = Path.Combine(dir, Path.GetFileName(x)); if (File.Exists(to)) File.Delete(to); File.Move(x, to); }
        foreach (var x in Directory.GetDirectories(temp)) Directory.Move(x, Path.Combine(dir, Path.GetFileName(x))); Directory.Delete(temp, true); try { File.Delete(pack); } catch { }
    }
}
