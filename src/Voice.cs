using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Ostrovok;

/// <summary>
/// Речь через Chrome и Edge: у них лучшее бесплатное распознавание и живые голоса, и хотя бы один из них есть на любой Windows 10 и 11.
/// Браузер запускается скрытым окном с отдельным профилем и общается с островом только внутри компьютера.
/// </summary>
static class Voice
{
    public record Speaker(string Id, string Lang, string Name, bool Woman, params string[] Names);
    /// <summary>Живые голоса Edge. Имя зависит от языка Windows, поэтому ищем по нескольким написаниям.</summary>
    public static readonly Speaker[] Speakers =
    [
        new("svetlana", "ru", "Светлана", true, "Светлана", "Svetlana"), new("dmitry", "ru", "Дмитрий", false, "Дмитрий", "Dmitry"),
        new("polina", "uk", "Поліна", true, "Поліна", "Polina"), new("ostap", "uk", "Остап", false, "Остап", "Ostap"),
        new("alina", "ro", "Alina", true, "Alina"), new("emil", "ro", "Emil", false, "Emil"),
        new("ava", "en", "Ava", true, "Ava"), new("andrew", "en", "Andrew", false, "Andrew"), new("emma", "en", "Emma", true, "Emma"), new("brian", "en", "Brian", false, "Brian"), new("sonia", "en", "Sonia (UK)", true, "Sonia"), new("ryan", "en", "Ryan (UK)", false, "Ryan"),
        new("zofia", "pl", "Zofia", true, "Zofia"), new("marek", "pl", "Marek", false, "Marek"),
        new("kalina", "bg", "Калина", true, "Калина", "Kalina"), new("borislav", "bg", "Борислав", false, "Борислав", "Borislav"),
        new("vlasta", "cs", "Vlasta", true, "Vlasta"), new("antonin", "cs", "Antonín", false, "Antonín", "Antonin"),
        new("viktoria", "sk", "Viktória", true, "Viktória", "Viktoria"), new("lukas", "sk", "Lukáš", false, "Lukáš", "Lukas"),
        new("sophie", "sr", "Софија", true, "Софија", "Sophie"), new("nicholas", "sr", "Никола", false, "Никола", "Nicholas"),
        new("gabrijela", "hr", "Gabrijela", true, "Gabrijela"), new("srecko", "hr", "Srećko", false, "Srećko", "Srecko"),
        new("petra", "sl", "Petra", true, "Petra"), new("rok", "sl", "Rok", false, "Rok")
    ];
    public static readonly (string Code, string Name, string Locale)[] Langs =
    [
        ("ru", "Русский", "ru-RU"), ("uk", "Українська", "uk-UA"), ("ro", "Română", "ro-RO"), ("en", "English", "en-US"), ("pl", "Polski", "pl-PL"), ("bg", "Български", "bg-BG"),
        ("cs", "Čeština", "cs-CZ"), ("sk", "Slovenčina", "sk-SK"), ("sr", "Српски", "sr-RS"), ("hr", "Hrvatski", "hr-HR"), ("sl", "Slovenščina", "sl-SI")
    ];
    public static string Locale(string code) => Langs.FirstOrDefault(l => l.Code == code).Locale ?? code;

    /// <summary>Голос для языка: выбранный пользователем, а для чужого языка — того же пола.</summary>
    public static Speaker For(string lang)
    {
        var mine = Speakers.FirstOrDefault(v => v.Id == Settings.S.Voice); if (mine?.Lang == lang) return mine;
        return Speakers.FirstOrDefault(v => v.Lang == lang && v.Woman == (mine?.Woman ?? true)) ?? Speakers.FirstOrDefault(v => v.Lang == lang);
    }

    // ---------- браузеры ----------
    static string FindBrowser(string exe, params string[] tails)
    {
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            try { using var k = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe); if (k?.GetValue(null) is string p && File.Exists(p.Trim('"'))) return p.Trim('"'); } catch { }
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
            foreach (var t in tails) { var p = Path.Combine(Environment.GetFolderPath(root), t); if (File.Exists(p)) return p; }
        return null;
    }
    static readonly Lazy<string> chrome = new(() => FindBrowser("chrome.exe", @"Google\Chrome\Application\chrome.exe")), edge = new(() => FindBrowser("msedge.exe", @"Microsoft\Edge\Application\msedge.exe"));
    public static bool HasChrome => chrome.Value != null; public static bool HasEdge => edge.Value != null;
    /// <summary>Много ли памяти: на слабых ПК два браузера сразу не запускаем.</summary>
    static bool Roomy => Pc.RamTotal > 6;

    static HttpListener http; static int port; static readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    static readonly string profiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ostrovok", Program.Testing ? "voice-test" : "voice");
    public static string TestWav; // только для самопроверки: звук из файла вместо микрофона

    static bool Serve()
    {
        if (http != null) return true;
        // Порт постоянный: браузер помнит разрешение на микрофон именно для этого адреса
        foreach (var p in new[] { 47613, 47614, 47615, 47616 })
        {
            var h = new HttpListener(); h.Prefixes.Add($"http://localhost:{p}/");
            try { h.Start(); http = h; port = p; _ = Accept(); return true; } catch { try { h.Close(); } catch { } }
        }
        Program.Log("voice: нет свободного порта"); return false;
    }
    public static string LocalUrl(string page) => Serve() ? $"http://localhost:{port}/{token}/{page}" : null;
    public static string Browser => chrome.Value ?? edge.Value;
    static async Task Accept()
    {
        while (http is { IsListening: true })
        {
            HttpListenerContext c; try { c = await http.GetContextAsync(); } catch { return; }
            try
            {
                // Адрес содержит секрет, поэтому посторонние сайты сюда не попадут
                var path = c.Request.Url.AbsolutePath.Trim('/').Split('/'); var e = path.Length >= 2 && path[0] == token ? path[1] == "chrome" ? Chrome : path[1] == "edge" ? Edge : null : null;
                if (path.Length == 3 && path[0] == token && path[1] == "play" && c.Request.IsLocal && Pip.Page(path[2]) is { } video) { c.Response.ContentType = "text/html; charset=utf-8"; await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(video)); c.Response.Close(); continue; }
                if (e == null || !c.Request.IsLocal) { c.Response.StatusCode = 404; c.Response.Close(); continue; }
                if (c.Request.IsWebSocketRequest)
                {
                    if (c.Request.Headers["Origin"] != $"http://localhost:{port}") { c.Response.StatusCode = 403; c.Response.Close(); continue; }
                    var ws = await c.AcceptWebSocketAsync(null); _ = e.Talk(ws.WebSocket); continue;
                }
                var data = path.Length > 2 && path[2] == "wav" && TestWav != null ? File.ReadAllBytes(TestWav) : Encoding.UTF8.GetBytes(Page.Replace("%PATH%", token + "/" + path[1]).Replace("%KIND%", path[1]));
                c.Response.ContentType = path.Length > 2 ? "audio/wav" : "text/html; charset=utf-8"; await c.Response.OutputStream.WriteAsync(data); c.Response.Close();
            }
            catch (Exception ex) { Program.Log("voice http: " + ex.Message); try { c.Response.Abort(); } catch { } }
        }
    }

    public sealed class Engine(string kind, Func<string> exe)
    {
        public readonly string Kind = kind; WebSocket ws; Process proc; Task<bool> starting; TaskCompletionSource<bool> hello; public DateTime Used; readonly SemaphoreSlim gate = new(1, 1);
        public bool Alive => ws?.State == WebSocketState.Open; public event Action<string, JsonElement> Got;
        string Title => "Островок: голос " + Kind; string Profile => Path.Combine(profiles, Kind);

        public Task<bool> Ensure() { Used = DateTime.Now; if (Alive) return Task.FromResult(true); if (starting is { IsCompleted: false }) return starting; return starting = Start(); }
        async Task<bool> Start()
        {
            if (exe() == null || !Serve()) return false; var before = Native.GetForegroundWindow(); hello = new();
            try
            {
                Directory.CreateDirectory(Profile); var si = new ProcessStartInfo(exe()) { UseShellExecute = false };
                foreach (var a in new[] { $"--app=http://localhost:{port}/{token}/{Kind}", "--user-data-dir=" + Profile, "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-sync", "--disable-default-apps", "--hide-crash-restore-bubble", "--window-size=460,330", "--window-position=-3000,-3000", "--autoplay-policy=no-user-gesture-required", "--disable-backgrounding-occluded-windows", "--disable-renderer-backgrounding", "--disable-background-timer-throttling", "--renderer-process-limit=1", "--disable-gpu" }) si.ArgumentList.Add(a);
                proc = Process.Start(si);
            }
            catch (Exception e) { Program.Log("voice start: " + e.Message); return false; }
            // Окно прячем сразу, чтобы оно не мелькало и не отбирало фокус у текущей программы
            for (int i = 0; i < 125 && !hello.Task.IsCompleted; i++) { await Task.Delay(200); if (Native.FindByTitle(Title) is var h && h != IntPtr.Zero && h != tucked) Tuck(h, before); }
            if (!hello.Task.IsCompleted) { Program.Log("voice: браузер " + Kind + " не ответил"); Stop(); return false; }
            if (Native.FindByTitle(Title) is var w && w != IntPtr.Zero && w != tucked) Tuck(w, before); return true;
        }
        IntPtr tucked;
        void Tuck(IntPtr h, IntPtr before)
        {
            tucked = h; Native.ShowWindow(h, 0); Native.AddEx(h, Native.EX_TOOL); Native.SetWindowPos(h, IntPtr.Zero, -3000, -3000, 460, 330, 0x14); Native.ShowWindow(h, 4);
            if (before != IntPtr.Zero && Native.GetForegroundWindow() == h) Native.SetForegroundWindow(before);
        }
        /// <summary>Показывает окно, когда браузеру нужно спросить разрешение на микрофон.</summary>
        public void Reveal(bool show)
        {
            var h = Native.FindByTitle(Title); if (h == IntPtr.Zero) return; var b = Scr.Work;
            if (show) { Native.SetWindowPos(h, (IntPtr)(-1), b.X + (b.Width - 460) / 2, b.Y + 120, 460, 330, 0x40); Native.SetForegroundWindow(h); } else Native.SetWindowPos(h, IntPtr.Zero, -3000, -3000, 460, 330, 0x14);
        }
        public async Task Talk(WebSocket s)
        {
            ws = s; var buf = new byte[16384]; var ms = new MemoryStream();
            try
            {
                while (s.State == WebSocketState.Open)
                {
                    var r = await s.ReceiveAsync(new ArraySegment<byte>(buf), default); if (r.MessageType == WebSocketMessageType.Close) break; ms.Write(buf, 0, r.Count); if (!r.EndOfMessage) continue;
                    using var d = JsonDocument.Parse(ms.ToArray()); ms.SetLength(0); var j = d.RootElement; var t = j.GetProperty("t").GetString(); Used = DateTime.Now;
                    if (t == "hello") hello?.TrySetResult(true); else if (t == "perm") Reveal(j.GetProperty("s").GetString() == "prompt"); else Got?.Invoke(t, j);
                }
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
            catch (Exception e) { Program.Log("voice talk: " + e.Message); }
            if (ws == s) { ws = null; using var none = JsonDocument.Parse("{\"e\":\"closed\"}"); Got?.Invoke("error", none.RootElement); }
        }
        public async Task Send(object o)
        {
            if (!Alive) return; Used = DateTime.Now; await gate.WaitAsync();
            try { await ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(o), WebSocketMessageType.Text, true, default); } catch (Exception e) { Program.Log("voice send: " + e.Message); } finally { gate.Release(); }
        }
        int raw;
        /// <summary>Кусок звука для перевода видео. Если браузер не успевает, лишнее выбрасывается.</summary>
        public async Task SendRaw(byte[] b)
        {
            if (!Alive || Volatile.Read(ref raw) > 4) return; Used = DateTime.Now; Interlocked.Increment(ref raw); await gate.WaitAsync(); try { await ws.SendAsync(b, WebSocketMessageType.Binary, true, default); } catch { } finally { gate.Release(); Interlocked.Decrement(ref raw); }
        }
        public void Stop()
        {
            tucked = IntPtr.Zero; var p = proc; proc = null; var s = ws; ws = null; try { s?.Abort(); } catch { }
            // Процесс наш: у него отдельный профиль, обычный браузер пользователя это не затрагивает
            try { if (p is { HasExited: false }) p.Kill(true); } catch { }
        }
        public void Forget() { Stop(); try { Thread.Sleep(400); if (Directory.Exists(Profile)) Directory.Delete(Profile, true); } catch (Exception e) { Program.Log("voice profile: " + e.Message); } }
    }
    static readonly Engine Chrome = new("chrome", () => chrome.Value), Edge = new("edge", () => edge.Value); public static Engine ForSubs => Chrome;

    /// <summary>Раз в секунду: закрывает браузеры, которыми давно не пользовались, чтобы освободить память.</summary>
    public static void Tick()
    {
        var first = Ears().FirstOrDefault(); if (Ready && first is { Alive: false } && !Commands.Dry && (DateTime.Now - warmed).TotalMinutes > 2) { warmed = DateTime.Now; _ = first.Ensure(); }
        foreach (var e in new[] { Chrome, Edge }) if (!(Ready && e == first) && e.Alive && listening == null && (DateTime.Now - e.Used).TotalMinutes > (Roomy ? 8 : 3)) e.Stop();
    }
    /// <summary>Держать распознавание открытым: тогда помощник слушает сразу, а не через несколько секунд.</summary>
    public static bool Ready => Settings.S.EarReady ?? Roomy; static DateTime warmed = DateTime.Now.AddMinutes(-1.7);
    public static void Shutdown() { Chrome.Stop(); Edge.Stop(); try { http?.Close(); } catch { } }
    public static void ForgetMic() { Chrome.Forget(); Edge.Forget(); }

    // ---------- распознавание ----------
    public record Heard(string[] Texts, string Error);
    static TaskCompletionSource<Heard> listening; static Engine ear;
    static IEnumerable<Engine> Ears()
    {
        var both = Settings.S.Ear == 2 ? new[] { Edge, Chrome } : [Chrome, Edge];
        return both.Where(e => e == Chrome ? HasChrome : HasEdge);
    }

    /// <summary>Слушает одну фразу. onText получает слова по мере речи, onLevel — громкость от 0 до 1.</summary>
    public static async Task<Heard> Listen(string lang, Action<bool> onReady, Action<string> onText, Action<double> onLevel)
    {
        if (listening != null) return new([], "busy"); Heard last = new([], "nobrowser");
        foreach (var e in Ears().ToList())
        {
            var wait = listening = new(); ear = e;
            void Got(string t, JsonElement j)
            {
                switch (t)
                {
                    case "ready": e.Reveal(false); onReady(true); break;
                    case "text": onText(j.GetProperty("s").GetString()); break;
                    case "level": onLevel(j.GetProperty("v").GetDouble()); break;
                    case "final": wait.TrySetResult(new(j.GetProperty("a").EnumerateArray().Select(x => x.GetString().Trim()).Where(x => x != "").Distinct().ToArray(), null)); break;
                    case "error": wait.TrySetResult(new([], j.GetProperty("e").GetString())); break;
                }
            }
            e.Got += Got;
            try
            {
                onReady(false); if (Roomy && Settings.S.SpeakOn && HasEdge && e != Edge) _ = Edge.Ensure();
                if (!await e.Ensure()) { last = wait.Task.IsCompleted ? await wait.Task : new([], "nobrowser"); if (last.Error == "cancel") return last; continue; }
                if (!wait.Task.IsCompleted) await e.Send(new { cmd = "listen", lang = Locale(lang), wav = TestWav != null });
                await Task.WhenAny(wait.Task, Task.Delay(90000)); last = wait.Task.IsCompleted ? await wait.Task : new([], "timeout");
            }
            finally { e.Got -= Got; listening = null; e.Reveal(false); }
            if (last.Error is not ("network" or "service-not-allowed" or "language-not-supported" or "closed")) return last;
        }
        return last;
    }
    /// <summary>Заканчивает фразу сразу, не дожидаясь тишины.</summary>
    public static void Finish() { if (listening != null && ear != null) _ = ear.Send(new { cmd = "stop" }); }
    public static void Cancel() { var l = listening; if (l == null) return; if (ear != null) _ = ear.Send(new { cmd = "cancel" }); l.TrySetResult(new([], "cancel")); }

    // ---------- голос ----------
    static int job; static global::Windows.Media.Playback.MediaPlayer player;
    public static async Task Speak(string text, string lang, Action started = null)
    {
        int my = ++job; if (string.IsNullOrWhiteSpace(text)) return; var v = For(lang);
        if (HasEdge && !Settings.S.LocalVoice)
        {
            var asked = DateTime.Now; bool ok = await Edge.Ensure(); if (my != job) return;
            if (ok && (DateTime.Now - asked).TotalSeconds < 20)
            {
                var done = new TaskCompletionSource<bool>(); void Got(string t, JsonElement j) { if (t == "speaking") started?.Invoke(); else if (t == "spoke") done.TrySetResult(j.GetProperty("ok").GetBoolean()); else if (t == "error" && !Edge.Alive) done.TrySetResult(false); }
                Edge.Got += Got;
                try
                {
                    await Edge.Send(new { cmd = "speak", text, lang, names = v?.Names ?? [], rate = Settings.S.VoiceRate, vol = Commands.Dry ? 0 : 1 });
                    await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(15 + text.Length / 6.0))); if (my != job || (done.Task.IsCompleted && await done.Task)) return;
                }
                finally { Edge.Got -= Got; }
            }
        }
        await SpeakLocal(text, lang, my, started);
    }
    /// <summary>Голос самой Windows: проще, зато без интернета. Есть не для всех языков.</summary>
    static async Task SpeakLocal(string text, string lang, int my, Action started)
    {
        try
        {
            using var s = new global::Windows.Media.SpeechSynthesis.SpeechSynthesizer(); var woman = For(Settings.S.AsstLang)?.Woman ?? true;
            var all = global::Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.Where(x => x.Language.StartsWith(lang, StringComparison.OrdinalIgnoreCase)).ToList();
            var pick = all.FirstOrDefault(x => (x.Gender == global::Windows.Media.SpeechSynthesis.VoiceGender.Female) == woman) ?? all.FirstOrDefault(); if (pick == null) return;
            s.Voice = pick; s.Options.SpeakingRate = Settings.S.VoiceRate; var st = await s.SynthesizeTextToStreamAsync(text); if (my != job) return;
            player ??= new(); var end = new TaskCompletionSource(); void Ended(global::Windows.Media.Playback.MediaPlayer a, object b) => end.TrySetResult();
            player.CommandManager.IsEnabled = false; player.MediaEnded += Ended; player.Source = global::Windows.Media.Core.MediaSource.CreateFromStream(st, st.ContentType); player.Play(); started?.Invoke(); await Task.WhenAny(end.Task, Task.Delay(60000)); player.MediaEnded -= Ended;
        }
        catch (Exception e) { Program.Log("voice local: " + e.Message); }
    }
    /// <summary>Самопроверка без звука: голос Windows и проигрыватель.</summary>
    public static async Task<string> TestLocal() { player ??= new(); player.Volume = 0; bool on = false; var sw = System.Diagnostics.Stopwatch.StartNew(); await SpeakLocal("Проверка голоса", "ru", job, () => on = true); player.Volume = 1; return $"голос Windows: начал {on}, закончил за {sw.ElapsedMilliseconds} мс"; }
    public static void Hush() { job++; try { player?.Pause(); } catch { } _ = Edge.Send(new { cmd = "hush" }); }

    const string Page = """
<!doctype html><html lang="ru"><meta charset="utf-8"><title>Островок: голос %KIND%</title>
<style>body{margin:0;background:#0b0c11;color:#f4f6fb;font:15px/1.5 "Segoe UI",sans-serif;display:grid;place-items:end center;height:100vh;text-align:center}p{margin:0 28px 26px;color:#a3acbe}b{color:#f4f6fb;font-size:18px;display:block;margin-bottom:4px}</style>
<p id="tr" hidden><b>Переводчик для видео</b><span id="trs">Chrome скачает его один раз и будет переводить прямо на компьютере.</span><br><button id="trb" style="margin-top:12px;border:0;border-radius:12px;padding:11px 22px;font:600 15px Segoe UI;background:#6cb8ff">Скачать переводчик</button></p><p id="mic"><b>Разрешите микрофон</b>Нажмите «Разрешить» вверху окна. Островок слушает, только когда вы сами его зовёте.</p>
<script>
const kind='%KIND%',ws=new WebSocket(`ws://${location.host}/%PATH%/ws`),send=o=>{if(ws.readyState===1)ws.send(JSON.stringify(o))};
const Rec=window.SpeechRecognition||window.webkitSpeechRecognition;let now=null;speechSynthesis.getVoices();
ws.onopen=()=>send({t:'hello'});ws.onclose=()=>window.close();
ws.binaryType='arraybuffer';ws.onmessage=e=>{if(e.data instanceof ArrayBuffer){sub?.push(e.data);return}const m=JSON.parse(e.data);if(m.cmd==='listen')listen(m);else if(m.cmd==='subs')subs(m);else if(m.cmd==='trget')trget(m);else if(m.cmd==='stop')now?.stop();else if(m.cmd==='cancel')now?.cancel();else if(m.cmd==='speak')speak(m);else if(m.cmd==='hush'){turn++;speechSynthesis.cancel()}};

async function source(m){
  if(!m.wav)return navigator.mediaDevices.getUserMedia({audio:{echoCancellation:true,noiseSuppression:true,autoGainControl:true,channelCount:1}});
  const ac=new AudioContext(),b=await ac.decodeAudioData(await(await fetch('/%PATH%/wav')).arrayBuffer()),d=ac.createMediaStreamDestination(),s=ac.createBufferSource();s.buffer=b;s.connect(d);d.stream.play=()=>s.start(ac.currentTime+.3);return d.stream;
}
async function listen(m){
  now?.cancel();sub?.hold(true);turn++;speechSynthesis.cancel();if(!Rec){send({t:'error',e:'service-not-allowed'});return}
  let dead=false,stream=null,rec=null,quiet=0,limit=0,meter=0,ac=null,text='',alts=[],err=null;
  const clean=()=>{dead=true;clearTimeout(quiet);clearTimeout(limit);clearInterval(meter);stream?.getTracks().forEach(t=>t.stop());ac?.close();if(now===me){now=null;sub?.hold(false)}};
  const me=now={stop(){try{rec?.stop()}catch{}},cancel(){clean();try{rec?.abort()}catch{}}};
  if(!m.wav)try{send({t:'perm',s:(await navigator.permissions.query({name:'microphone'})).state})}catch{}
  try{stream=await source(m)}catch(e){if(!dead){clean();send({t:'error',e:e.name})}return}
  if(dead){stream.getTracks().forEach(t=>t.stop());return}
  const track=stream.getAudioTracks()[0];
  ac=new AudioContext();const an=ac.createAnalyser(),buf=new Float32Array(an.fftSize=512);ac.createMediaStreamSource(stream).connect(an);
  meter=setInterval(()=>{an.getFloatTimeDomainData(buf);let s=0;for(const x of buf)s+=x*x;send({t:'level',v:Math.min(1,Math.sqrt(s/buf.length)*9)})},130);
  rec=new Rec();rec.lang=m.lang;rec.continuous=true;rec.interimResults=true;rec.maxAlternatives=5;
  const arm=ms=>{clearTimeout(quiet);quiet=setTimeout(()=>me.stop(),ms)};
  rec.onaudiostart=()=>{if(dead)return;send({t:'ready'});stream.play?.();arm(9000)};
  rec.onspeechstart=()=>arm(9000);
  rec.onresult=e=>{if(dead)return;let done='',open='';for(const r of e.results){if(r.isFinal)done+=r[0].transcript+' ';else open+=r[0].transcript}
    text=(done+open).replace(/\s+/g,' ').trim();alts=e.results.length===1?[...e.results[0]].map(a=>a.transcript):[];send({t:'text',s:text});arm(open?1700:1200)};
  rec.onerror=e=>{if(e.error!=='no-speech'&&e.error!=='aborted')err=e.error};
  rec.onend=()=>{if(dead)return;clean();if(text)send({t:'final',a:[text,...alts]});else send({t:'error',e:err||'no-speech'})};
  limit=setTimeout(()=>me.stop(),45000);
  // Chrome принимает уже очищенный от шума звук, Edge умеет слушать только микрофон напрямую
  try{if(kind==='chrome'||m.wav)rec.start(track);else rec.start()}catch(e){try{rec.start()}catch(x){clean();send({t:'error',e:'service-not-allowed'})}}
}

// Перевод видео: сюда приходит звук компьютера, обратно уходит переведённый текст
let sub=null;
async function subs(m){
  sub?.end();sub=null;if(!m.on)return;const ac=new AudioContext(),d=ac.createMediaStreamDestination();let at=0,over=false,held=false,rec=null,tr=null,want=null,busy=false,bad=0,shown='';
  const me=sub={push(b){const p=new Int16Array(b),f=ac.createBuffer(1,p.length,16000),c=f.getChannelData(0);for(let i=0;i<p.length;i++)c[i]=p[i]/32768;const s=ac.createBufferSource();s.buffer=f;s.connect(d);if(at<ac.currentTime+.05||at>ac.currentTime+2)at=ac.currentTime+.15;s.start(at);at+=f.duration},
    end(){over=true;try{rec?.abort()}catch{}ac.close()},hold(v){held=v;if(v)try{rec?.abort()}catch{}else if(!over)setTimeout(go,300)}};
  try{if('Translator'in self){const o={sourceLanguage:m.from,targetLanguage:m.to},s=await Translator.availability(o);send({t:'subtr',s:s==='available'?'ready':s});if(s==='available')tr=await Translator.create(o)}else send({t:'subtr',s:'unavailable'})}catch{}
  async function pump(){if(busy)return;busy=true;while(want&&!over){const w=want;want=null;let r='';if(tr)try{r=await tr.translate(w.x)}catch{}if(over)break;if(tr||w.f)send({t:'sub',o:w.x,r,f:w.f});await new Promise(k=>setTimeout(k,120))}busy=false}
  function go(){if(over||held||sub!==me)return;const q=rec=new Rec();q.lang=m.lang;q.continuous=true;q.interimResults=true;
    q.onresult=e=>{if(rec!==q)return;bad=0;const r=e.results[e.results.length-1];let x=r[0].transcript.trim();if(!x||(r.isFinal&&r[0].confidence>0&&r[0].confidence<.45))return;if(!r.isFinal&&x.length>150){const i=x.indexOf(' ',x.length-140);x=x.slice(i+1)}if(x===shown&&!r.isFinal)return;shown=x;want={x,f:r.isFinal};pump()};
    q.onerror=e=>{if(e.error!=='no-speech'&&e.error!=='aborted'&&++bad>3)send({t:'suberr',e:e.error})};q.onend=()=>{if(rec===q)setTimeout(go,bad>3?15000:250)};
    try{q.start(d.stream.getAudioTracks()[0])}catch(x){send({t:'suberr',e:'service-not-allowed'})}}
  if(!Rec)send({t:'suberr',e:'service-not-allowed'});else go();
}
async function trget(m){
  const $=i=>document.getElementById(i),back=()=>{$('tr').hidden=true;$('mic').hidden=false};$('mic').hidden=true;$('tr').hidden=false;const o={sourceLanguage:m.from,targetLanguage:m.to};
  try{if(!('Translator'in self)||await Translator.availability(o)==='unavailable'){send({t:'subtr',s:'unavailable'});back();return}}catch{send({t:'subtr',s:'unavailable'});back();return}
  $('trb').onclick=async()=>{$('trb').disabled=true;try{const t=await Translator.create({...o,monitor(q){q.addEventListener('downloadprogress',e=>{const p=Math.round(e.loaded*100);$('trs').textContent='Скачиваю: '+p+'%';send({t:'subtr',s:'Скачиваю: '+p+'%'})})}});await t.translate('hello');send({t:'subtr',s:'available'})}catch(e){send({t:'subtr',s:'Не скачался: '+e.message})}$('trb').disabled=false;back()};
}

let turn=0;
async function speak(m){
  const my=++turn;speechSynthesis.cancel();let list=[];for(let i=0;i<30;i++){list=speechSynthesis.getVoices().filter(v=>v.lang.toLowerCase().startsWith(m.lang));if(list.some(v=>!v.localService)||(i>15&&list.length))break;await new Promise(r=>setTimeout(r,200))}
  if(my!==turn)return;const live=list.filter(v=>!v.localService),voice=live.find(v=>m.names.some(n=>v.name.includes(n)))||live[0]||list[0];if(!voice){send({t:'spoke',ok:false});return}
  // Длинный текст читаем по предложениям: так браузер не обрывает речь
  const parts=m.text.match(/[^.!?…\n]{1,220}(?:[.!?…\n]+|\s|$)|\S{221,}/g)||[m.text];let first=true;
  for(const p of parts){if(my!==turn)return;if(!p.trim())continue;const ok=await new Promise(done=>{const u=new SpeechSynthesisUtterance(p.trim());u.voice=voice;u.lang=voice.lang;u.rate=m.rate;u.volume=m.vol;u.onstart=()=>{if(first){first=false;send({t:'speaking',v:voice.name})}};u.onend=()=>done(true);u.onerror=e=>done(e.error==='interrupted'||e.error==='canceled');speechSynthesis.speak(u)});if(!ok){send({t:'spoke',ok:!first});return}}
  if(my===turn)send({t:'spoke',ok:true});
}
</script></html>
""";
}
