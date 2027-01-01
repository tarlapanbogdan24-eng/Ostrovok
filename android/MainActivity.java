package app.ostrovok.remote;

import android.app.Activity;
import android.content.ClipData;
import android.content.Intent;
import android.content.SharedPreferences;
import android.net.Uri;
import android.os.Bundle;
import android.webkit.*;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.concurrent.atomic.AtomicBoolean;
import org.json.*;

/** Пульт Островка: показывает свою страницу и сам находит компьютер в домашней сети. Чужие страницы не открывает. */
public class MainActivity extends Activity {
    private WebView web;
    private SharedPreferences prefs;
    private ValueCallback<Uri[]> files;
    private final AtomicBoolean scanning = new AtomicBoolean();

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        prefs = getSharedPreferences("ostrovok", MODE_PRIVATE);
        web = new WebView(this);
        web.setBackgroundColor(0xFF0B0D14);
        web.setOverScrollMode(WebView.OVER_SCROLL_NEVER);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setAllowFileAccess(false);
        s.setTextZoom(100);
        web.addJavascriptInterface(new Bridge(), "OstrovokApp");
        web.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest q) { return true; }
            @Override public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest q) {
                if (!"/icon-192.png".equals(q.getUrl().getPath())) return null;
                try { return new WebResourceResponse("image/png", null, getAssets().open("icon-192.png")); } catch (IOException e) { return null; }
            }
            @Override public boolean onRenderProcessGone(WebView v, RenderProcessGoneDetail d) { recreate(); return true; }
        });
        web.setWebChromeClient(new WebChromeClient() {
            @Override public boolean onShowFileChooser(WebView v, ValueCallback<Uri[]> cb, FileChooserParams p) {
                if (files != null) files.onReceiveValue(null);
                files = cb;
                Intent i = new Intent(Intent.ACTION_GET_CONTENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
                try { startActivityForResult(i, 1); } catch (RuntimeException e) { files = null; return false; }
                return true;
            }
        });
        setContentView(web);
        load();
    }

    /** Страница лежит внутри приложения, а её адресом считается компьютер: поэтому она может говорить только с ним. */
    private void load() {
        String host = prefs.getString("host", "");
        try (InputStream in = getAssets().open("index.html")) {
            web.loadDataWithBaseURL("http://" + (host.isEmpty() ? "ostrovok.invalid" : host) + "/", read(in, 1 << 20), "text/html", "utf-8", null);
        } catch (IOException e) { throw new IllegalStateException(e); }
    }

    private static String read(InputStream in, int max) throws IOException {
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        byte[] b = new byte[8192];
        for (int n; o.size() < max && (n = in.read(b)) > 0; ) o.write(b, 0, n);
        return o.toString("UTF-8");
    }

    @Override protected void onActivityResult(int code, int res, Intent d) {
        if (code != 1 || files == null) return;
        List<Uri> l = new ArrayList<>();
        if (res == RESULT_OK && d != null) {
            ClipData c = d.getClipData();
            if (c != null) for (int i = 0; i < c.getItemCount(); i++) { Uri u = c.getItemAt(i).getUri(); if (u != null) l.add(u); }
            else if (d.getData() != null) l.add(d.getData());
        }
        files.onReceiveValue(l.isEmpty() ? null : l.toArray(new Uri[0]));
        files = null;
    }

    @Override public void onBackPressed() {
        web.evaluateJavascript("window.onBack?onBack():false", r -> { if (!"true".equals(r)) moveTaskToBack(true); });
    }
    @Override protected void onPause() { web.onPause(); super.onPause(); }
    @Override protected void onResume() { super.onResume(); web.onResume(); }
    @Override protected void onDestroy() { web.destroy(); super.onDestroy(); }

    /** То, что страница может попросить у приложения. */
    private class Bridge {
        @JavascriptInterface public String get(String k) { return prefs.getString(k, ""); }
        @JavascriptInterface public void set(String k, String v) { if (k.equals("token") || k.equals("pc")) prefs.edit().putString(k, v).apply(); }
        @JavascriptInterface public void open(String host) {
            if (!host.matches("([0-9]{1,3}([.][0-9]{1,3}){3}(:[0-9]{1,5})?)?")) return;
            prefs.edit().putString("host", host).apply();
            runOnUiThread(MainActivity.this::load);
        }
        @JavascriptInterface public void file(String path, String name, String type, String how) {
            if (loading || !path.matches("[a-z0-9]{11}/get/[0-9a-f]{12}")) return;
            loading = true;
            new Thread(() -> fetch(path, name, type == null || type.isEmpty() ? "application/octet-stream" : type, "share".equals(how))).start();
        }
        @JavascriptInterface public void scan() {
            if (!scanning.compareAndSet(false, true)) return;
            new Thread(() -> {
                JSONArray r = new JSONArray();
                try { r = search(); } catch (Exception e) { android.util.Log.w("Ostrovok", "scan", e); } finally { scanning.set(false); }
                String js = "window.found&&found(" + r + ")";
                runOnUiThread(() -> web.evaluateJavascript(js, null));
            }).start();
        }
    }

    private volatile boolean loading;
    private void tell(String state, int percent) {
        String js = "window.fileState&&fileState(" + JSONObject.quote(state) + "," + percent + ")";
        runOnUiThread(() -> web.evaluateJavascript(js, null));
    }
    private static void wipe(File f) { File[] l = f.listFiles(); if (l != null) for (File x : l) wipe(x); f.delete(); }

    /** Скачивает файл с компьютера во временную папку и отдаёт его другой программе: открыть или отправить. */
    private void fetch(String path, String name, String type, boolean share) {
        HttpURLConnection h = null;
        try {
            String clean = name.replaceAll("[\\\\/:*?\"<>|\\p{Cntrl}]", "_").trim();
            if (clean.isEmpty() || clean.equals(".") || clean.equals("..")) clean = "file";
            if (clean.length() > 90) clean = clean.substring(clean.length() - 90);
            File root = Files.dir(this);
            File[] old = root.listFiles();
            if (old != null) for (File f : old) if (System.currentTimeMillis() - f.lastModified() > 86400000L) wipe(f);
            File dir = new File(root, Long.toHexString(System.currentTimeMillis())), to = new File(dir, clean);
            if (!dir.mkdirs()) throw new IOException("mkdir");
            h = (HttpURLConnection) new URL("http://" + prefs.getString("host", "") + "/" + path).openConnection(Proxy.NO_PROXY);
            h.setConnectTimeout(5000); h.setReadTimeout(20000); h.setInstanceFollowRedirects(false);
            if (h.getResponseCode() != 200) { tell("Компьютер не отдал файл: обновите список", 0); return; }
            long size = h.getContentLengthLong(), got = 0; int shown = -1;
            if (size > root.getUsableSpace()) { tell("На телефоне мало места", 0); return; }
            try (InputStream in = h.getInputStream(); FileOutputStream out = new FileOutputStream(to)) {
                byte[] b = new byte[65536];
                for (int n; (n = in.read(b)) > 0; ) { out.write(b, 0, n); got += n; int p = size > 0 ? (int) (got * 100 / size) : 50; if (p != shown) { shown = p; tell("load", p); } }
            }
            if (size > 0 && got != size) throw new IOException("short");
            Uri u = Files.uri(to, type);
            Intent i = share ? new Intent(Intent.ACTION_SEND).setType(type).putExtra(Intent.EXTRA_STREAM, u) : new Intent(Intent.ACTION_VIEW).setDataAndType(u, type);
            i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION); i.setClipData(ClipData.newRawUri(clean, u));
            Intent go = share ? Intent.createChooser(i, null).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION) : i;
            runOnUiThread(() -> { try { startActivity(go); tell("ok", 0); } catch (RuntimeException e) { tell("Нет программы для такого файла. Попробуйте «Отправить»", 0); } });
        } catch (IOException | RuntimeException e) { android.util.Log.w("Ostrovok", "file", e); tell("Не получилось скачать", 0); } finally { if (h != null) h.disconnect(); loading = false; }
    }

    /** Спрашивает все адреса домашней сети, нет ли там Островка. */
    private JSONArray search() throws Exception {
        Set<String> hosts = new LinkedHashSet<>();
        for (NetworkInterface n : Collections.list(NetworkInterface.getNetworkInterfaces())) {
            if (!n.isUp() || n.isLoopback()) continue;
            for (InetAddress a : Collections.list(n.getInetAddresses())) {
                if (!(a instanceof Inet4Address) || !a.isSiteLocalAddress()) continue;
                String ip = a.getHostAddress(), net = ip.substring(0, ip.lastIndexOf('.') + 1);
                for (int i = 1; i < 255; i++) if (!ip.equals(net + i)) hosts.add(net + i);
            }
        }
        ExecutorService pool = Executors.newFixedThreadPool(48);
        List<Future<JSONObject>> jobs = new ArrayList<>();
        for (String h : hosts) jobs.add(pool.submit(() -> ask(h, 47620)));
        pool.shutdown();
        JSONArray r = new JSONArray();
        for (Future<JSONObject> j : jobs) { JSONObject o = j.get(); if (o != null) r.put(o); }
        return r;
    }

    private static JSONObject ask(String ip, int port) {
        try (Socket s = new Socket()) { s.connect(new InetSocketAddress(ip, port), 900); } catch (IOException e) { return null; }
        HttpURLConnection h = null;
        try {
            h = (HttpURLConnection) new URL("http://" + ip + ":" + port + "/hello").openConnection(Proxy.NO_PROXY);
            h.setConnectTimeout(2000); h.setReadTimeout(4000); h.setInstanceFollowRedirects(false);
            JSONObject o = new JSONObject(read(h.getInputStream(), 4096));
            return "ostrovok".equals(o.optString("app")) ? new JSONObject().put("host", ip + ":" + port).put("pc", o.optString("pc")) : null;
        } catch (IOException | JSONException e) { return null; } finally { if (h != null) h.disconnect(); }
    }
}
